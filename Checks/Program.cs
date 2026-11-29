using System.Net;
using System.Text.Json;
using Ars.Core;

if (args.Contains("--bridge") || args.Contains("--file-only"))
{
    using var local = args.Contains("--bridge") ? new SyncBridge(new string('a', 32)) : null;
    var file = args.Length > 1 ? new FileColorBridge(args[1]) : null;
    Console.WriteLine("READY");
    while (Console.ReadLine() is { } input && input != "quit")
    {
        Rgb? color = input switch
        {
            "red" => new Rgb(255, 0, 0),
            "blue" => new Rgb(0, 0, 255),
            _ => null
        };
        if (color is not Rgb sample) continue;
        local?.Publish(sample);
        file?.Publish(sample);
    }
    file?.Close();
    return;
}

static void Require(bool check, string purpose)
{
    if (!check) throw new Exception("FAIL: " + purpose);
    Console.WriteLine("OK: " + purpose);
}

var alt = new AltTap();
alt.Press(true);
alt.Press(true);
Require(alt.Release() && !alt.Release(), "a solo Alt tap samples once despite key repeat");
alt.Press(true);
alt.OtherKeyPressed();
alt.Press(true);
Require(!alt.Release(), "another key cancels Alt sampling even if Alt repeats later");
alt.Press(false);
Require(!alt.Release(), "Alt pressed outside the eligible canvas does not sample");

var red = new Rgb(255, 0, 0).Lab();
Require(Math.Abs(red.L - 54.29) < .03 && Math.Abs(red.A - 80.81) < .03 && Math.Abs(red.B - 69.89) < .03,
    "sRGB red → CIE Lab D50");
var white = new Rgb(255, 255, 255).Lab();
Require(Math.Abs(white.L - 100) < 1e-3 && Math.Abs(white.A) < 1e-3 && Math.Abs(white.B) < 1e-3,
    "sRGB reference white");
var rgb = new Rgb(0, 255, 255);
var hue = rgb.Cylindrical();
Require(rgb.Hex == "#00FFFF" && hue.H == 180 && hue.S == 1 && hue.V == 1 && hue.SL == 1 && hue.L == .5,
    "HEX, HSV and HSL cyan");

var example = new Raster(3, 1, [0, 0, 0, 255, 255, 255, 255, 255, 0, 0, 255, 0]);
Require(Pixels.Mean(example, 1, 0, 3, default) == new Rgb(188, 188, 188), "linear light average, transparent pixel skipped");
Require(Pixels.Mean(example, 1, 0, 3, new Crop(.34, 0, 0, 0)) == new Rgb(255, 255, 255),
    "average clipped to crop");
Require(Pixels.Mean(example, 2, 0, 1, default) == null, "transparent point skipped");
var colors = new Raster(3, 1, [0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255]);
var gray = Filters.Apply(colors, new Study { Gray = true });
Require(gray.Read(0, 0) == new Rgb(127, 127, 127) && gray.Bytes[4] > gray.Bytes[0] && gray.Bytes[0] > gray.Bytes[8],
    "gray uses linear light luminance, with source bytes unchanged");
var tonal = Filters.Apply(new Raster(1, 1, [28, 28, 28, 255]), new Study { Tonal = 1 });
Require(tonal.Bytes[0] <= 28, "tonal simplification preserves the dark end");
var soft = Filters.Apply(example, new Study { Blur = 40 });
Require(soft.Bytes[0] == 188 && soft.Bytes[4] == 188 && soft.Bytes[11] == 0, "sliding-window blur respects alpha");
Require(Pixels.Analyze(colors, default).Palette.Length == 3, "dominant color buckets");
Require(Pixels.Analyze(example, default).Histogram.Sum() == 2, "histogram ignores transparent pixels");

var midValue = Pixels.Value(new Rgb(119, 119, 119));
Require(midValue.Gray == new Rgb(119, 119, 119) && Math.Abs(midValue.Value - 5) < .05, "gray keeps L* and maps to value 5");
var redValue = Pixels.Value(new Rgb(255, 0, 0));
Require(Math.Abs(redValue.Value - red.L / 10) < 1e-9 && redValue.Gray.R == redValue.Gray.B, "chromatic value scale uses L*");
byte[] ase = Swatches.Ase("Studio", [new Rgb(255, 0, 0), new Rgb(0, 0, 255)]);
Require(ase.AsSpan(0, 4).SequenceEqual("ASEF"u8) && System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(ase.AsSpan(8)) == 4 &&
        System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(ase.AsSpan(ase.Length - 6)) == 0xC002, "ASE export structure");
var packed = Layout.Pack([(10, 20, 100, 50), (0, 0, 40, 80), (300, 300, 60, 60)], 5);
bool overlap = false;
var sizes = new[] { (100d, 50d), (40d, 80d), (60d, 60d) };
for (int i = 0; i < 3; i++) for (int j = i + 1; j < 3; j++)
    overlap |= packed[i].X < packed[j].X + sizes[j].Item1 && packed[j].X < packed[i].X + sizes[i].Item1 &&
               packed[i].Y < packed[j].Y + sizes[j].Item2 && packed[j].Y < packed[i].Y + sizes[i].Item2;
Require(!overlap && packed.Min(p => p.X) == 0 && packed.Min(p => p.Y) == 0, "packing without overlaps from the top-left corner");
Require(!new Study { GridOpacity = .9 }.Visible && new Study { FlipX = true }.Visible && new Study { Gray = true }.Visible,
    "study badge ignores inactive grid settings");

string folder = Path.Combine(Path.GetTempPath(), "ars-check-" + Guid.NewGuid());
Directory.CreateDirectory(folder);
try
{
    var storage = new Storage(Path.Combine(folder, "one"));
    byte[] source = [98, 117, 110, 100, 108, 101, 100];
    string hash = storage.Import(new MemoryStream(source), ".png");
    var board = new Board();
    board.References.Add(new Reference { Asset = hash, Name = "Immagine.png", Crop = new Crop(.05, 0, 0, .2),
        Study = new Study { Tonal = .7, GridDark = true }, X = -44, Angle = 17, Locked = true });
    board.Palette.Add(new Rgb(31, 75, 168));
    board.Palettes.Add(new PaletteSet { Name = "Seconda" });
    string state = History.Capture(board);
    string target = Path.Combine(folder, "test.arsboard");
    storage.Save(target, board);
    var second = new Storage(Path.Combine(folder, "two"));
    var opened = second.Open(target);
    Require(History.Capture(opened) == state && File.ReadAllBytes(second.AssetPath(hash)).SequenceEqual(source),
        "portable board round-trip including original bytes, crop, filters and named palettes");
    storage.SaveRecovery(state);
    Require(History.Capture(storage.Recover()) == state, "autosave and recovery round-trip");
    try
    {
        Storage.Atomic(target, stream => { stream.WriteByte(3); throw new InvalidOperationException("interrupted"); });
        Require(false, "interruption must throw");
    }
    catch (InvalidOperationException) { }
    Require(History.Capture(second.Open(target)) == state, "interrupted save preserves existing board");
    var history = new History();
    board.References[0].X = 88;
    history.Remember(state, board);
    var undo = history.Step(board, false)!;
    Require(undo.References[0].X == -44 && history.Step(undo, true)!.References[0].X == 88, "undo and redo");

    // A board that fails while unpacking leaves no images behind.
    byte[] other = [1, 2, 3, 4, 5, 6, 7, 8];
    string otherKey = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(other)) + ".png";
    var broken = new Board();
    broken.References.Add(new Reference { Asset = hash, Name = "a.png" });
    broken.References.Add(new Reference { Asset = otherKey, Name = "b.png" });
    string brokenPath = Path.Combine(folder, "broken.arsboard");
    using (var zip = System.IO.Compression.ZipFile.Open(brokenPath, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var index = zip.CreateEntry("board.json").Open()) JsonSerializer.Serialize(index, broken);
        using (var image = zip.CreateEntry("assets/" + hash).Open()) image.Write(source);
    }
    var third = new Storage(Path.Combine(folder, "three"));
    try { third.Open(brokenPath); Require(false, "a board with a missing image must not open"); }
    catch (InvalidDataException) { }
    Require(!File.Exists(third.AssetPath(hash)), "images unpacked by a board that fails to open are removed");

    var named = new Board();
    named.References.Add(new Reference { Asset = hash, Name = new string('n', 5000) + ".png" });
    string namedPath = Path.Combine(folder, "named.arsboard");
    storage.Save(namedPath, named);
    Require(third.Open(namedPath).References[0].Name.Length == Storage.NameLimit, "overlong reference names are shortened");

    string hugePath = Path.Combine(folder, "huge.arsboard");
    using (var zip = System.IO.Compression.ZipFile.Open(hugePath, System.IO.Compression.ZipArchiveMode.Create))
    using (var index = new StreamWriter(zip.CreateEntry("board.json").Open()))
        index.Write(new string(' ', 9 * 1024 * 1024) + "{}");
    try { third.Open(hugePath); Require(false, "an oversized board index must be refused"); }
    catch (InvalidDataException) { Console.WriteLine("OK: an oversized board index is refused"); }
}
finally { Directory.Delete(folder, true); }

using var bridge = new SyncBridge(new string('a', 32), 0);
using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(14) };
string address = $"http://127.0.0.1:{bridge.LocalPort}/v1/color";
var unauthorized = await client.GetAsync(address + "?key=bad");
Require(unauthorized.StatusCode == HttpStatusCode.Forbidden && !bridge.Connected && bridge.Rejected,
    "loopback rejects unpaired requests and reports the wrong code");
async Task<string> Raw(string request)
{
    using var tcp = new System.Net.Sockets.TcpClient();
    await tcp.ConnectAsync(IPAddress.Loopback, bridge.LocalPort);
    var stream = tcp.GetStream();
    await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request));
    using var reader = new StreamReader(stream);
    return await reader.ReadToEndAsync();
}
string valid = $"/v1/color?key={bridge.Token}&session=&after=0";
var fromPage = await Raw($"GET {valid} HTTP/1.1\r\nHost: 127.0.0.1:{bridge.LocalPort}\r\nOrigin: https://example.com\r\n\r\n");
Require(fromPage.StartsWith("HTTP/1.1 403") && !fromPage.Contains("Access-Control") && bridge.Blocked && !bridge.Connected,
    "a web page is refused even with the right code, without CORS headers");
Require((await Raw($"OPTIONS {valid} HTTP/1.1\r\nHost: localhost\r\nOrigin: http://localhost:3000\r\n\r\n")).StartsWith("HTTP/1.1 403"),
    "a browser preflight from a local web page is refused");
Require((await Raw($"GET {valid} HTTP/1.1\r\nHost: rebind.example.com:{bridge.LocalPort}\r\n\r\n")).StartsWith("HTTP/1.1 403") &&
        (await Raw($"GET {valid} HTTP/1.1\r\n\r\n")).StartsWith("HTTP/1.1 403") &&
        (await Raw($"GET http://evil.example/v1/color?key={bridge.Token}&session=&after=0 HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n")).StartsWith("HTTP/1.1 403") &&
        !bridge.Connected, "requests for another host name (DNS rebinding) or without a host are refused");
Require((await Raw("OPTIONS /v1/color HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n")).StartsWith("HTTP/1.1 204"), "CORS preflight is answered");
var absolute = await Raw($"GET http://127.0.0.1:{bridge.LocalPort}/v1/color?key={bridge.Token}&session=&after=0 HTTP/1.1\r\nHost: x\r\n\r\n");
Require(absolute.StartsWith("HTTP/1.1 200") && absolute.Contains("\"session\""), "absolute-form request target is accepted");
var panelLike = await Raw($"GET {valid} HTTP/1.1\r\nHost: localhost:{bridge.LocalPort}\r\nAccept: */*\r\n\r\n");
Require(panelLike.StartsWith("HTTP/1.1 200") && panelLike.Contains("Access-Control-Allow-Origin: *") &&
        !panelLike.Contains("Private-Network"), "the panel's request is answered with CORS for UXP");
if (bridge.DualStack)
{
    using var tcp6 = new System.Net.Sockets.TcpClient(System.Net.Sockets.AddressFamily.InterNetworkV6);
    await tcp6.ConnectAsync(IPAddress.IPv6Loopback, bridge.LocalPort);
    var stream6 = tcp6.GetStream();
    await stream6.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"GET /v1/color?key={bridge.Token}&session=&after=0 HTTP/1.1\r\nHost: localhost\r\n\r\n"));
    Require((await new StreamReader(stream6).ReadToEndAsync()).StartsWith("HTTP/1.1 200"), "the same port answers on the IPv6 loopback for localhost");
    using var tcp6b = new System.Net.Sockets.TcpClient(System.Net.Sockets.AddressFamily.InterNetworkV6);
    await tcp6b.ConnectAsync(IPAddress.IPv6Loopback, bridge.LocalPort);
    var stream6b = tcp6b.GetStream();
    await stream6b.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"GET /v1/color?key={bridge.Token}&session=&after=0 HTTP/1.1\r\nHost: [::1]:{bridge.LocalPort}\r\n\r\n"));
    Require((await new StreamReader(stream6b).ReadToEndAsync()).StartsWith("HTTP/1.1 200"), "Host [::1] with a port is accepted");
}
else Console.WriteLine("SKIP: IPv6 loopback not available in this environment");
using (var first = new SyncBridge(new string('c', 32)))
using (var second = new SyncBridge(new string('d', 32)))
    Require(SyncBridge.Ports.Contains(first.LocalPort) && SyncBridge.Ports.Contains(second.LocalPort) && first.LocalPort != second.LocalPort,
        "a busy candidate port falls through to the next one");
string path = address + "?key=" + bridge.Token;
bridge.Publish(new Rgb(0, 255, 0));
using var subscribe = JsonDocument.Parse(await client.GetStringAsync(path + "&session=&after=0"));
var root = subscribe.RootElement;
string session = root.GetProperty("session").GetString()!;
Require(root.GetProperty("seq").GetInt64() == 1 && !root.TryGetProperty("hex", out _), "subscribe skips stale foreground color");
var wait = client.GetStringAsync(path + $"&session={session}&after=1");
bridge.Publish(new Rgb(255, 0, 0));
using var reply = JsonDocument.Parse(await wait);
Require(reply.RootElement.GetProperty("hex").GetString() == "#FF0000" &&
        Math.Abs(reply.RootElement.GetProperty("l").GetDouble() - red.L) < .00001 && bridge.Connected,
    "local long polling transmits current Lab sample");
