using Microsoft.Win32;
using System.Diagnostics;

namespace core.Helpers;

// Source - https://stackoverflow.com/a/71481615
// Posted by Fidel, modified by community. See post 'Timeline' for change history
// Retrieved 2026-02-18, License - CC BY-SA 4.0

public class GpuHelper : IDisposable
{
    private readonly Lock _lock = new();
    private PdhCounterSet? _engineSet;
    private PdhCounterSet? _vramSet;
    private volatile bool _reinitRequested;
    private volatile bool _disposed;

    public GpuHelper() => Task.Run(RunAsync);

    private async Task RunAsync()
    {
        while (!_disposed)
        {
            (PdhCounterSet? engines, PdhCounterSet? vram) = TryBuildSets();

            lock (_lock)
            {
                if (_disposed)
                {
                    engines?.Dispose();
                    vram?.Dispose();
                    return;
                }

                _engineSet?.Dispose();
                _vramSet?.Dispose();
                _engineSet = engines;
                _vramSet = vram;
            }

            if (engines is null && vram is null)
            {
                await Task.Delay(5000);
                continue;
            }

            while (!_disposed && !_reinitRequested)
                await Task.Delay(500);

            _reinitRequested = false;
        }
    }

    private static (PdhCounterSet? Engines, PdhCounterSet? Vram) TryBuildSets()
    {
        PdhCounterSet? engines = null;
        PdhCounterSet? vram = null;

        try
        {
            var paths = new List<string>();
            var category = new PerformanceCounterCategory("GPU Engine");
            foreach (string instance in category.GetInstanceNames())
            {
                if (instance.Contains("luid_") && instance.Contains("engtype_3D"))
                    paths.Add($@"\GPU Engine({instance})\Utilization Percentage");
            }

            if (paths.Count > 0)
            {
                engines = new PdhCounterSet(paths);
                if (!engines.IsValid)
                {
                    engines.Dispose();
                    engines = null;
                }
                else
                {
                    engines.WarmUp();
                }
            }
        }
        catch
        {
            engines = null;
        }

        try
        {
            var paths = new List<string>();
            var category = new PerformanceCounterCategory("GPU Adapter Memory");
            foreach (string instance in category.GetInstanceNames())
            {
                foreach (PerformanceCounter counter in category.GetCounters(instance))
                {
                    if (counter.CounterName.EndsWith("Usage"))
                        paths.Add($@"\GPU Adapter Memory({instance})\{counter.CounterName}");
                    counter.Dispose();
                }
            }

            if (paths.Count > 0)
            {
                vram = new PdhCounterSet(paths);
                if (!vram.IsValid)
                {
                    vram.Dispose();
                    vram = null;
                }
                else
                {
                    vram.WarmUp();
                }
            }
        }
        catch
        {
            vram = null;
        }

        return (engines, vram);
    }

    // One collection per UI cycle feeds both the utilization % and the VRAM readout.
    public (double UsagePercent, double VramUsedMB) GetStats()
    {
        lock (_lock)
        {
            double usage = 0;
            double vramBytes = 0;

            if (_engineSet is { } engines)
            {
                double[]? values = engines.Collect();
                if (values is null)
                {
                    _reinitRequested = true;
                }
                else
                {
                    foreach (double value in values)
                    {
                        if (double.IsNaN(value))
                            _reinitRequested = true;
                        else
                            usage += value;
                    }
                }
            }

            if (_vramSet is { } vram)
            {
                double[]? values = vram.Collect();
                if (values is null)
                    _reinitRequested = true;
                else
                    foreach (double value in values)
                        if (!double.IsNaN(value))
                            vramBytes += value;
            }

            return (Math.Clamp(Math.Round(usage, 0), 0, 100), vramBytes / 1024.0 / 1024.0);
        }
    }

    // not tested on multi-GPU systems, but should return the first GPU's info (maybe igpu idk)
    public static (string gpuName, string driverVer, double totalVramMB) GetGPUInfo()
    {
        const string unknownName = "Unknown GPU";
        const string unknownDriver = "Unknown Driver Version";
        const string basePath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

        using var baseKey = Registry.LocalMachine.OpenSubKey(basePath);
        if (baseKey is null)
            return (unknownName, unknownDriver, 0);

        foreach (var subKeyName in baseKey.GetSubKeyNames())
        {
            if (!int.TryParse(subKeyName, out _))
                continue;

            using var subKey = baseKey.OpenSubKey(subKeyName);
            var name = subKey?.GetValue("DriverDesc")?.ToString();
            if (string.IsNullOrEmpty(name))
                continue;

            var driverVer = subKey!.GetValue("DriverVersion")?.ToString() ?? unknownDriver;
            var totalVramMB = GetVideoMem(subKey);

            return (name, driverVer, totalVramMB);
        }

        return (unknownName, unknownDriver, 0);
    }

    // Source - https://stackoverflow.com/a/75205056
    // Posted by colin lamarre
    // Retrieved 2026-08-15, License - CC BY-SA 4.0
    private static double GetVideoMem(RegistryKey subKey)
    {
        try
        {
            object? vram = subKey.GetValue("HardwareInformation.qwMemorySize");
            if (vram is not null)
                // byte to MB
                return (double) (long) vram / 1024.0 / 1024.0;
        }
        catch { }
        return 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        lock (_lock)
        {
            _engineSet?.Dispose();
            _vramSet?.Dispose();
            _engineSet = null;
            _vramSet = null;
        }
        GC.SuppressFinalize(this);
    }
}
