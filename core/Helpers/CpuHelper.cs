using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace core.Helpers;

public partial class CpuHelper : IDisposable
{
    private ulong _lastTotal;
    private ulong _lastIdle;
    private bool _seeded;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
        public readonly ulong Value => ((ulong) High << 32) | Low;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

    // Busy % from GetSystemTimes deltas; kernel time includes idle time, so
    // busy = Δ(kernel + user) − Δidle. The first call only seeds the
    // baseline and reports 0.
    public double GetUsage()
    {
        if (!GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user))
            return 0;

        ulong total = kernel.Value + user.Value;
        ulong idleNow = idle.Value;

        if (!_seeded)
        {
            _seeded = true;
            _lastTotal = total;
            _lastIdle = idleNow;
            return 0;
        }

        ulong totalDelta = total - _lastTotal;
        ulong idleDelta = idleNow - _lastIdle;
        _lastTotal = total;
        _lastIdle = idleNow;

        if (totalDelta == 0)
            return 0;

        ulong busy = totalDelta > idleDelta ? totalDelta - idleDelta : 0;
        return Math.Clamp(Math.Round((double) busy / totalDelta * 100, 0), 0, 100);
    }

    public static string GetProcessorCoreName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? "Unknown CPU";
        }
        catch
        {
            return "Unknown CPU";
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct RTL_OSVERSIONINFOW
    {
        public uint dwOSVersionInfoSize;
        public uint dwMajorVersion;
        public uint dwMinorVersion;
        public uint dwBuildNumber;
        public uint dwPlatformId;
        public fixed char szCSDVersion[128];
    }

    [LibraryImport("ntdll.dll")]
    private static partial int RtlGetVersion(ref RTL_OSVERSIONINFOW versionInfo);

    private static uint GetTrueBuildNumber()
    {
        var info = new RTL_OSVERSIONINFOW
        {
            dwOSVersionInfoSize = (uint) Marshal.SizeOf<RTL_OSVERSIONINFOW>()
        };

        int status = RtlGetVersion(ref info);
        if (status != 0)
        {
            throw new InvalidOperationException($"RtlGetVersion failed (NTSTATUS 0x{status:X8}).");
        }

        return info.dwBuildNumber;
    }

    public static string GetOSName()
    {
        var build = GetTrueBuildNumber();
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var productName = key?.GetValue("ProductName") as string ?? "Windows";

        if (build >= 22000 && productName.StartsWith("Windows 10"))
        {
            productName = productName.Replace("Windows 10", "Windows 11");
        }

        var displayVersion = key?.GetValue("DisplayVersion")?.ToString();

        return $"{productName} {displayVersion}";
    }

    public static (string? MainName, string? MainVer, string? BIOSVer) GetMainboardInfo()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        if (key is null)
        {
            return ("Unknown", "Unknown", "Unknown");
        }

        var baseProd = key.GetValue("BaseBoardProduct")?.ToString();
        var baseVer = key.GetValue("BaseBoardVersion")?.ToString();
        var biosVer = key.GetValue("BIOSVersion")?.ToString();

        return (baseProd, baseVer, biosVer);
    }

    // Source - https://stackoverflow.com/a/66459322
    // Posted by Steven Rands
    // Retrieved 2026-02-28, License - CC BY-SA 4.0
    public static TimeSpan GetUptime() => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public void Dispose() => GC.SuppressFinalize(this);
}
