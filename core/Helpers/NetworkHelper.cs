using System.Net.NetworkInformation;

namespace core.Helpers;

public class NetworkHelper : IDisposable
{
    private readonly Lock _lock = new();
    private long _lastBytesReceived;
    private long _lastBytesSent;
    private DateTime _lastMeasuredAt;
    private NetworkInterface[] networkInterfaces;

    public NetworkHelper()
    {
        networkInterfaces = GetActiveInterfaces();
        _lastBytesReceived = GetTotalBytesReceived(networkInterfaces);
        _lastBytesSent = GetTotalBytesSent(networkInterfaces);
        _lastMeasuredAt = DateTime.UtcNow;

        NetworkChange.NetworkAddressChanged += NetworkChange_NetworkAddressChanged;
    }

    private void NetworkChange_NetworkAddressChanged(object? sender, EventArgs e)
    {
        lock (_lock)
        {
            UpdateInterfaces();
        }
    }

    private void UpdateInterfaces()
    {
        var currentInterfaces = GetActiveInterfaces();
        if (!currentInterfaces.Select(nic => nic.Id).SequenceEqual(networkInterfaces.Select(nic => nic.Id)))
        {
            networkInterfaces = currentInterfaces;
            _lastBytesReceived = GetTotalBytesReceived(networkInterfaces);
            _lastBytesSent = GetTotalBytesSent(networkInterfaces);
            _lastMeasuredAt = DateTime.UtcNow;
        }
    }

    private static NetworkInterface[] GetActiveInterfaces() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(nic => nic.OperationalStatus == OperationalStatus.Up)
        .ToArray();

    private static long GetTotalBytesReceived(NetworkInterface[] interfaces) => interfaces.Sum(nic => nic.GetIPStatistics().BytesReceived);

    private static long GetTotalBytesSent(NetworkInterface[] interfaces) => interfaces.Sum(nic => nic.GetIPStatistics().BytesSent);

    public (double downloadKBps, double uploadKBps) NetworkSpeed()
    {
        lock (_lock)
        {
            UpdateInterfaces();
            long currentBytesReceived = GetTotalBytesReceived(networkInterfaces);
            long currentBytesSent = GetTotalBytesSent(networkInterfaces);
            DateTime now = DateTime.UtcNow;

            double elapsedSeconds = (now - _lastMeasuredAt).TotalSeconds;

            double downloadKBps = 0;
            double uploadKBps = 0;

            if (elapsedSeconds > 0)
            {
                double receivedDelta = Math.Max(0, currentBytesReceived - _lastBytesReceived);
                double sentDelta = Math.Max(0, currentBytesSent - _lastBytesSent);

                downloadKBps = Math.Round(receivedDelta / 1024.0 / elapsedSeconds, 2);
                uploadKBps = Math.Round(sentDelta / 1024.0 / elapsedSeconds, 2);
            }

            _lastBytesReceived = currentBytesReceived;
            _lastBytesSent = currentBytesSent;
            _lastMeasuredAt = now;

            return (downloadKBps, uploadKBps);
        }
    }

    public static async Task<(long Rtt, int Loss)> PingOnceAsync()
    {
        try
        {
            using Ping p = new();
            PingReply reply = await p.SendPingAsync("8.8.8.8", 1000);
            return reply.Status == IPStatus.Success ? (reply.RoundtripTime, 0) : (0, 100);
        }
        catch
        {
            return (0, 100);
        }
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged;
        GC.SuppressFinalize(this);
    }
}