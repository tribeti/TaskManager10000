using core.Helpers;
using core.Monitor;

namespace src;

public record SystemStats(
    double Cpu,
    (double UsagePercent, double VramUsedMB) Gpu,
    (double TotalGB, double FreeGB, double UsedPct) Ram,
    (double Download, double Upload) Network,
    (long Ping, int Loss) PingInfo,
    List<DriveMetrics> Drives,
    DiskMetrics Disk
);

public static class StatsCollector
{
    public static volatile SystemStats? Current;
    public static volatile bool StatsDirty = true;
    public static volatile bool ProcDirty = true;
    public static volatile bool PortDirty = true;

    private sealed record PingSample(long Ping, int Loss);
    private sealed record DiskSample(List<DriveMetrics> Drives, DiskMetrics Metrics);

    private static volatile PingSample? _ping;
    private static volatile DiskSample? _disk;

    public static void StartStatsCollector(CpuHelper cpu, GpuHelper gpu, NetworkHelper network, DiskHelper disk)
    {
        // Ping and disk run on their own cadences so a slow probe can never
        // stall the rest of the dashboard; the fast loop just reads their
        // latest sample.
        _ = Task.Run(async () =>
        {
            while (true)
            {
                (long rtt, int loss) = await NetworkHelper.PingOnceAsync();
                _ping = new PingSample(rtt, loss);
                await Task.Delay(5000);
            }
        });

        _ = Task.Run(async () =>
        {
            while (true)
            {
                _disk = new DiskSample(disk.GetAllDrivesUsage(), disk.GetDiskMetrics());
                await Task.Delay(2000);
            }
        });

        _ = Task.Run(async () =>
        {
            while (true)
            {
                PingSample ping = _ping ?? new PingSample(0, 0);
                DiskSample diskSample = _disk ?? new DiskSample([], new DiskMetrics(0, 0, 0, 0));

                Current = new SystemStats(
                    cpu.GetUsage(),
                    gpu.GetStats(),
                    RamHelper.GetMemoryStatus(),
                    network.NetworkSpeed(),
                    (ping.Ping, ping.Loss),
                    diskSample.Drives,
                    diskSample.Metrics
                );

                StatsDirty = true;
                await Task.Delay(1000);
            }
        });
    }

    public static void StartProcessCollector(ProcessMonitor procMonitor)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                procMonitor.Refresh();
                ProcDirty = true;
                await Task.Delay(1000);
            }
        });
    }

    public static void StartPortCollector(ProcessMonitor procMonitor, PortMonitor portMonitor)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                // Names come from the process snapshot the ProcessMonitor is
                // already refreshing every second - no second sweep needed.
                portMonitor.Refresh(procMonitor.Snapshot());
                PortDirty = true;
                await Task.Delay(1000);
            }
        });
    }
}
