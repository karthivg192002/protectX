using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

/// <summary>Stands between the API and the broker, so that a test can cut the connections at any moment.</summary>
sealed class BrokerProxy : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentBag<TcpClient> _open = [];
    private readonly Uri _broker;
    private volatile bool _down;

    public BrokerProxy(Uri broker)
    {
        _broker = broker;
        _listener.Start();
        _ = AcceptAsync();
    }

    public string Address => new UriBuilder(_broker) { Host = "127.0.0.1", Port = ((IPEndPoint)_listener.LocalEndpoint).Port }.Uri.ToString();

    public void Down() { _down = true; Cut(); }
    public void Up() => _down = false;
    public void Cut() { while (_open.TryTake(out var client)) client.Close(); }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                if (_down) { client.Close(); continue; }
                var server = new TcpClient();
                _open.Add(client);
                _open.Add(server);
                await server.ConnectAsync(_broker.Host, _broker.Port);
                _ = PumpAsync(client, server);
                _ = PumpAsync(server, client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }

    private static async Task PumpAsync(TcpClient from, TcpClient to)
    {
        try { await from.GetStream().CopyToAsync(to.GetStream()); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        finally { from.Close(); to.Close(); }
    }

    public void Dispose() { Down(); _listener.Stop(); }
}
