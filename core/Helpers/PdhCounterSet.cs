using System.Runtime.InteropServices;

namespace core.Helpers;

// One PDH query holding many counters: a single PdhCollectQueryData per cycle
// feeds every counter, instead of one PerformanceCounter (and one collection)
// each. Counter paths use the local single-backslash form, e.g.
// \GPU Engine(pid_1_luid_0x0_engtype_3D)\Utilization Percentage.
public sealed partial class PdhCounterSet : IDisposable
{
    private const int PdhFmtDouble = 0x00000200; // PDH_FMT_DOUBLE

    private IntPtr _query;
    private readonly List<IntPtr> _counters = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [LibraryImport("pdh.dll")]
    private static partial int PdhOpenQuery(IntPtr szDataSource, UIntPtr dwUserData, out IntPtr hQuery);

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int PdhAddCounterW(IntPtr hQuery, string szFullCounterPath, UIntPtr dwUserData, out IntPtr hCounter);

    [LibraryImport("pdh.dll")]
    private static partial int PdhCollectQueryData(IntPtr hQuery);

    [LibraryImport("pdh.dll")]
    private static partial int PdhGetFormattedCounterValue(IntPtr hCounter, int dwFmt, out int counterType, out PdhFmtCounterValue value);

    [LibraryImport("pdh.dll")]
    private static partial int PdhCloseQuery(IntPtr hQuery);

    public PdhCounterSet(IReadOnlyList<string> counterPaths)
    {
        if (PdhOpenQuery(IntPtr.Zero, UIntPtr.Zero, out _query) != 0)
        {
            _query = IntPtr.Zero;
            return;
        }

        foreach (string path in counterPaths)
        {
            if (PdhAddCounterW(_query, path, UIntPtr.Zero, out IntPtr handle) == 0 && handle != IntPtr.Zero)
                _counters.Add(handle);
        }
    }

    public bool IsValid => _query != IntPtr.Zero && _counters.Count > 0;

    // Difference-based counters need a first sample before they can produce a
    // delta; collect once and discard.
    public void WarmUp()
    {
        if (IsValid)
            PdhCollectQueryData(_query);
    }

    // Collects all counters once, then reads every value. Counters whose data
    // is unavailable (e.g. the instance disappeared) come back as NaN; the set
    // counts as dead (null) when nothing at all could be read.
    public double[]? Collect()
    {
        if (!IsValid)
            return null;

        PdhCollectQueryData(_query);

        var values = new double[_counters.Count];
        int readable = 0;
        for (int i = 0; i < _counters.Count; i++)
        {
            values[i] = double.NaN;
            if (PdhGetFormattedCounterValue(_counters[i], PdhFmtDouble, out _, out PdhFmtCounterValue v) == 0
                && v.CStatus is 0 or 1)
            {
                values[i] = v.DoubleValue;
                readable++;
            }
        }
        return readable == 0 ? null : values;
    }

    public void Dispose()
    {
        if (_query == IntPtr.Zero)
            return;

        PdhCloseQuery(_query);
        _query = IntPtr.Zero;
        _counters.Clear();
    }
}
