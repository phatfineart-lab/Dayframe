using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dayframe;

public sealed record SavedLyrics(string Text, string Source);
public sealed record LyricLine(TimeSpan? At, string Text);

public static class LyricReader
{
    internal const int MaxChars = 200_000;
    private static readonly Regex Stamp = new(@"\[(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
    private static readonly Regex Offset = new(@"^\[offset:\s*([+-]?\d{1,8})\s*\]$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static List<LyricLine> Parse(string raw)
    {
        var text = raw.ReplaceLineEndings("\n").Trim();
        if (text.Length > MaxChars) throw new InvalidDataException("This lyric file is too large.");
        var offset = Offset.Match(text);
        int shift = offset.Success ? int.Parse(offset.Groups[1].Value) : 0;
        var timed = new List<LyricLine>();
        foreach (string row in text.Split('\n'))
        {
            var stamps = Stamp.Matches(row);
            if (stamps.Count == 0) continue;
            var words = Stamp.Replace(row, "").Trim();
            foreach (Match tag in stamps)
            {
                long ms = (int.Parse(tag.Groups[1].Value) * 60L + int.Parse(tag.Groups[2].Value)) * 1000
                    + int.Parse(tag.Groups[3].Value.PadRight(3, '0')) - shift;
                timed.Add(new LyricLine(TimeSpan.FromMilliseconds(Math.Max(0, ms)), words));
            }
        }
        return timed.Count > 0 ? timed.OrderBy(line => line.At).ToList() :
            text.Split('\n').Select(line => new LyricLine(null, line.Trim())).ToList();
    }

    public static SavedLyrics FromFile(string path)
    {
        if (new FileInfo(path).Length > MaxChars * 4L) throw new InvalidDataException("Choose a smaller lyric file.");
        var text = File.ReadAllText(path).Trim();
        if (text.Length == 0 || text.Length > MaxChars) throw new InvalidDataException("Choose a lyric file with readable text.");
        return new SavedLyrics(text, Path.GetFileName(path));
    }
}

public sealed record LyricMatch(string TrackName, string ArtistName, string? AlbumName, double Duration,
    string? PlainLyrics, string? SyncedLyrics, bool Instrumental)
{
    public string Label => $"{ArtistName} · {TimeSpan.FromSeconds(Math.Clamp(Duration, 0, 86400)):m\\:ss}" +
        (string.IsNullOrWhiteSpace(AlbumName) ? "" : $" · {AlbumName}");
    public SavedLyrics Save() => new(Instrumental ? "Instrumental" :
        (string.IsNullOrWhiteSpace(SyncedLyrics) ? PlainLyrics! : SyncedLyrics), "LRCLIB · " + ArtistName);
}

public sealed record CockpitConnection(string BaseUrl, string ApiKey)
{
    public const string RelayBase = "https://api.apikey.fan/v1";
    public string Provider => Endpoint().IsLoopback ? "Cockpit" : "APIKEY.FUN";

    public Uri Endpoint(string resource = "audio/transcriptions")
    {
        if (resource is not ("models" or "audio/transcriptions")) throw new ArgumentOutOfRangeException(nameof(resource));
        if (!Uri.TryCreate(BaseUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || uri.Query.Length != 0 ||
            uri.Fragment.Length != 0 || (!uri.IsLoopback && !(uri.Scheme == "https" &&
            uri.IsDefaultPort && uri.IdnHost == "api.apikey.fan" && uri.AbsolutePath is "/" or "/v1/")))
            throw new InvalidDataException("Use https://api.apikey.fan/v1 or the local Cockpit Base URL.");
        return new Uri(uri, uri.AbsolutePath == "/" ? "v1/" + resource : resource);
    }

    public static CockpitConnection? Load(string root)
    {
        var path = Path.Combine(root, "cockpit-lyrics.dat");
        if (!File.Exists(path)) return null;
        var json = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<CockpitConnection>(json);
    }

    public void Save(string root)
    {
        _ = Endpoint();
        var path = Path.Combine(root, "cockpit-lyrics.dat");
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), null, DataProtectionScope.CurrentUser));
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}

public static class LyricSources
{
    private static readonly HttpClient Online = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly HttpClient ProviderHttp = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromMinutes(5) };

    private static HttpRequestMessage AuthorizedRequest(HttpMethod method, CockpitConnection connection, string resource)
    {
        var request = new HttpRequestMessage(method, connection.Endpoint(resource));
        if (!string.IsNullOrWhiteSpace(connection.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.ApiKey);
        return request;
    }

    public static async Task<int> TestConnection(CockpitConnection connection, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var request = AuthorizedRequest(HttpMethod.Get, connection, "models");
        using var response = await ProviderHttp.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
        if (body.RootElement.ValueKind != JsonValueKind.Object ||
            !body.RootElement.TryGetProperty("data", out var models) || models.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The service did not return a model catalog.");
        return models.GetArrayLength();
    }

    public static async Task<List<LyricMatch>> Search(string query, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://lrclib.net/api/search?q=" + Uri.EscapeDataString(query));
        request.Headers.UserAgent.ParseAdd("Dayframe/1.0");
        using var response = await Online.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        var matches = await response.Content.ReadFromJsonAsync<List<LyricMatch>>(cancellationToken: cancel);
        return matches?.Where(x => x.Instrumental || !string.IsNullOrWhiteSpace(x.SyncedLyrics) ||
            !string.IsNullOrWhiteSpace(x.PlainLyrics)).ToList() ?? [];
    }

    public static async Task<SavedLyrics> Transcribe(CockpitConnection connection, string path, CancellationToken cancel)
    {
        var info = new FileInfo(path);
        if (info.Length > 25_000_000) throw new InvalidDataException("For AI transcription, use an audio file under 25 MB.");
        using var request = AuthorizedRequest(HttpMethod.Post, connection, "audio/transcriptions");
        using var form = new MultipartFormDataContent();
        using var stream = File.OpenRead(path);
        using var file = new StreamContent(stream);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", Path.GetFileName(path));
        form.Add(new StringContent("gpt-4o-mini-transcribe"), "model");
        form.Add(new StringContent("json"), "response_format");
        request.Content = form;
        using var response = await ProviderHttp.SendAsync(request, cancel);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed)
            throw new InvalidDataException($"{connection.Provider} does not expose audio transcription on this route (HTTP {(int)response.StatusCode}).");
        response.EnsureSuccessStatusCode();
        using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
        if (!data.RootElement.TryGetProperty("text", out var value) || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException("The transcription service returned no text.");
        var text = value.GetString()!;
        if (text.Length > LyricReader.MaxChars) throw new InvalidDataException("The transcript is too large to save.");
        return new SavedLyrics(text.Trim(), "AI transcript · " + connection.Provider);
    }
}
