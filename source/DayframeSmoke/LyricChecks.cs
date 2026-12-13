using Dayframe;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal static class LyricChecks
{
    public static async Task Run(string root)
    {
        var lines = LyricReader.Parse("[offset:300]\n[00:07.50][00:01.045]First\n[00:04.3]Second");
        if (!lines.Select(x => x.At?.TotalMilliseconds).SequenceEqual(new double?[] { 745, 4000, 7200 }) ||
            lines[2].Text != "First" || LyricReader.Parse("Untimed\nwords").Any(x => x.At != null))
            throw new Exception("LRC timestamp parsing failed.");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var connection = new CockpitConnection($"http://127.0.0.1:{port}/v1", "dayframe-test-key");
        Directory.CreateDirectory(root);
        connection.Save(root);
        if (CockpitConnection.Load(root) != connection ||
            Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root, "cockpit-lyrics.dat"))).Contains(connection.ApiKey))
            throw new Exception("Local connection credential round trip failed.");
        var path = Path.Combine(root, "synthetic.wav");
        File.WriteAllText(path, "audio-fixture");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var transcription = LyricSources.Transcribe(connection, path, timeout.Token);
        using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
        using var wire = peer.GetStream();
        using var reader = new StreamReader(wire, Encoding.ASCII, false, 1024, true);
        var first = await reader.ReadLineAsync(timeout.Token);
        int length = 0;
        bool auth = false;
        while (await reader.ReadLineAsync(timeout.Token) is {Length: > 0} header)
        {
            if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(header.Substring("Content-Length:".Length).Trim());
            if (header.Equals("Authorization: Bearer dayframe-test-key", StringComparison.OrdinalIgnoreCase)) auth = true;
        }
        var chars = new char[length];
        await reader.ReadBlockAsync(chars.AsMemory(), timeout.Token);
        var form = new string(chars);
        if (first != "POST /v1/audio/transcriptions HTTP/1.1" || !auth ||
            !form.Contains("synthetic.wav") || !form.Contains("audio-fixture") || !form.Contains("response_format"))
            throw new Exception("Cockpit multipart request is incorrect.");
        var body = "{\"text\":\"Local fixture transcript\"}";
        await wire.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
        if ((await transcription).Text != "Local fixture transcript") throw new Exception("Transcription response parsing failed.");
        Console.WriteLine("Lyrics sources: LRC offsets/repeats, encrypted connection, loopback multipart upload and transcript passed.");
    }

    public static async Task CheckOnline()
    {
        var matches = await LyricSources.Search("Auld Lang Syne", CancellationToken.None);
        if (!matches.Any(m => m.TrackName.Contains("Auld Lang Syne", StringComparison.OrdinalIgnoreCase) && m.Save().Text.Length > 0))
            throw new Exception("Online search returned no usable match for the public-domain fixture title.");
        Console.WriteLine($"LRCLIB live search: {matches.Count} selectable results; usable lyric text confirmed.");
    }
}
