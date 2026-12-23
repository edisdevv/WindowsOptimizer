namespace WindowsOptimizer.App.Services;

using System.Diagnostics;
using System.Net.Sockets;

/// <summary>Times how long each DNS server takes to accept a connection on port 53.</summary>
public static class DnsSpeed
{
    /// <summary>Fastest first. Servers that do not answer are left out.</summary>
    public static async Task<IReadOnlyList<(string Id, int Milliseconds)>> MeasureAsync(IReadOnlyDictionary<string, string> servers)
    {
        var times = await Task.WhenAll(servers.Select(async s => (s.Key, Time: await BestOfThreeAsync(s.Value))));
        return times.Where(t => t.Time != null).Select(t => (t.Key, t.Time!.Value)).OrderBy(t => t.Value).ToList();
    }

    private static async Task<int?> BestOfThreeAsync(string address)
    {
        int? best = null;
        for (var i = 0; i < 3; i++)
        {
            try
            {
                using var client = new TcpClient();
                using var timeout = new CancellationTokenSource(1500);
                var watch = Stopwatch.StartNew();
                await client.ConnectAsync(address, 53, timeout.Token);
                best = Math.Min(best ?? int.MaxValue, (int)watch.ElapsedMilliseconds);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException) { /* no answer this time */ }
        }
        return best;
    }
}
