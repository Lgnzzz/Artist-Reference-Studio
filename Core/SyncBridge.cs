using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ars.Core;

public sealed class SyncBridge : IDisposable
{
    /// <summary>
    /// Candidate ports, tried in order by both the app and the plugin. The first two sit below the Windows
    /// dynamic range (49152–65535), where Hyper-V, WSL and Docker often reserve blocks that cannot be bound.
    /// 49231 stays last for compatibility with earlier plugins.
    /// </summary>
    public static readonly int[] Ports = [38231, 42231, 49231];
    public const int Port = 49231;
    public string Token { get; }
    readonly CancellationTokenSource stop = new();
    readonly TcpListener listener;
    // "localhost" can resolve to ::1 first, so the same port is also opened on the IPv6 loopback when available.
    readonly TcpListener? listener6;
    public bool DualStack => listener6 != null;
    readonly SemaphoreSlim clients = new(8);
    readonly object state = new();
    string session = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
    SyncColor? latest;
    long seq;
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long lastContact;
    long lastRejected;
    public bool Connected => Environment.TickCount64 - Interlocked.Read(ref lastContact) < 16_000 &&
        Interlocked.Read(ref lastContact) != 0;
    /// <summary>True when a request with a different pairing code arrived recently.</summary>
    public bool Rejected => Interlocked.Read(ref lastRejected) != 0 &&
        Environment.TickCount64 - Interlocked.Read(ref lastRejected) < 16_000 && !Connected;
    public int LocalPort => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <param name="port">A fixed port (0 for an ephemeral one), or -1 to use the first free port in <see cref="Ports"/>.</param>
    public SyncBridge(string token, int port = -1)
    {
        Token = token;
        listener = port >= 0 ? Listen(port) : ListenFirst();
        listener6 = ListenIPv6(LocalPort);
        _ = Run(listener);
        if (listener6 != null) _ = Run(listener6);
    }

    static TcpListener? ListenIPv6(int port)
    {
        if (!Socket.OSSupportsIPv6) return null;
        try { return Listen(port, IPAddress.IPv6Loopback); }
        catch (SocketException) { return null; }
    }

    static TcpListener Listen(int port, IPAddress? address = null)
    {
        var candidate = new TcpListener(address ?? IPAddress.Loopback, port);
        candidate.Server.ExclusiveAddressUse = true;
        try { candidate.Start(8); }
        catch { candidate.Stop(); throw; }
        return candidate;
    }

    static TcpListener ListenFirst()
    {
        SocketException? last = null;
        foreach (int port in Ports)
        {
            try { return Listen(port); }
            catch (SocketException ex) { last = ex; }
        }
        throw last!;
    }

    public void Publish(Rgb color)
    {
        var lab = color.Lab();
        lock (state)
        {
            latest = new SyncColor(session, ++seq, color.Hex, lab.L, lab.A, lab.B);
            changed.TrySetResult();
            changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    async Task Run(TcpListener listener)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(stop.Token);
                if (!clients.Wait(0)) { client.Dispose(); continue; }
                _ = Respond(client);
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException) when (stop.IsCancellationRequested) { }
    }

    async Task Respond(TcpClient client)
    {
        using (client)
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
        {
            try
            {
                client.NoDelay = true;
                deadline.CancelAfter(TimeSpan.FromSeconds(3));
                var stream = client.GetStream();
                string? request = await ReadHeaders(stream, deadline.Token);
                if (request == null) return;
                var parts = request.Split(" ");
                if (parts.Length == 3 && parts[0] == "OPTIONS")
                {
                    // A CORS preflight carries no key and gets no data, only permission to send the GET.
                    await Send(stream, 204, "", deadline.Token);
                    return;
                }
                string target = parts.Length == 3 ? parts[1] : "";
                // Some HTTP stacks send the absolute form (http://127.0.0.1:port/path) instead of the path alone.
                if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    int slash = target.IndexOf('/', 7);
                    target = slash < 0 ? "/" : target[slash..];
                }
                if (parts.Length != 3 || parts[0] != "GET" || !target.StartsWith("/v1/color?", StringComparison.Ordinal))
                {
                    await Send(stream, 404, "", deadline.Token);
                    return;
                }
                var query = target[10..].Split('&');
                string Get(string key)
                {
                    var entry = query.FirstOrDefault(q => q.StartsWith(key + "=", StringComparison.Ordinal));
                    return entry == null ? "" : entry[(key.Length + 1)..];
                }
                var provided = Get("key");
                if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Token), Encoding.ASCII.GetBytes(provided)))
                {
                    Interlocked.Exchange(ref lastRejected, Environment.TickCount64);
                    await Send(stream, 403, "", deadline.Token);
                    return;
                }

                Interlocked.Exchange(ref lastContact, Environment.TickCount64);
                long.TryParse(Get("after"), out long after);
                string version = Get("session");
                SyncColor? color;
                Task wait;
                lock (state)
                {
                    color = latest;
                    wait = changed.Task;
                }
                if (version != session)
                {
                    // On first contact, subscribe to future samples rather than applying stale foreground colors.
                    await Send(stream, 200, JsonSerializer.Serialize(new { session, seq = color?.Seq ?? 0 }), deadline.Token);
                    return;
                }
                deadline.CancelAfter(TimeSpan.FromSeconds(12));
                if (color == null || color.Seq <= after)
                {
                    try { await wait.WaitAsync(TimeSpan.FromSeconds(9), deadline.Token); }
                    catch (TimeoutException) { }
                    lock (state) color = latest;
                }
                if (color != null && color.Seq > after)
                    await Send(stream, 200, JsonSerializer.Serialize(color, JsonSerializerOptions.Web), deadline.Token);
                else
                    await Send(stream, 204, "", deadline.Token);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException) { }
            finally { clients.Release(); }
        }
    }

    static async Task<string?> ReadHeaders(Stream stream, CancellationToken cancel)
    {
        byte[] buffer = new byte[4096];
        int total = 0;
        while (total < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(total), cancel);
            if (count == 0) return null;
            total += count;
            string header = Encoding.ASCII.GetString(buffer, 0, total);
            if (header.Contains("\r\n\r\n", StringComparison.Ordinal))
                return header[..header.IndexOf("\r\n", StringComparison.Ordinal)];
        }
        return null;
    }

    static async Task Send(Stream stream, int status, string body, CancellationToken cancel)
    {
        string reason = status switch { 200 => "OK", 204 => "No Content", 403 => "Forbidden", _ => "Not Found" };
        string headers = $"HTTP/1.1 {status} {reason}\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\n" +
            "Content-Type: application/json\r\nCache-Control: no-store\r\nConnection: close\r\nAccess-Control-Allow-Origin: *\r\n" +
            "Access-Control-Allow-Methods: GET\r\nAccess-Control-Allow-Headers: *\r\nAccess-Control-Allow-Private-Network: true\r\n\r\n";
        await stream.WriteAsync(Encoding.UTF8.GetBytes(headers + body), cancel);
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
        listener6?.Stop();
    }

    sealed record SyncColor(string Session, long Seq, string Hex, double L, double A, double B);
}
