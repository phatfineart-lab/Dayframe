using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

namespace Dayframe;

internal sealed partial class GoogleCalendarClient
{
    internal const string Scope = "https://www.googleapis.com/auth/calendar.events.owned";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private static readonly HttpClient Live = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 16_000_000 };
    private readonly HttpClient _http;
    private readonly string _path;
    private readonly Action<string> _open;
    private sealed record Credentials(string ClientId, string ClientSecret, string? Refresh);
    private Credentials? _account;
    private string? _access;
    private DateTime _expires;
    public bool Connected => _account?.Refresh is { Length: > 0 };
    public bool Configured => _account != null;
    public bool HasFile => File.Exists(_path);

    public GoogleCalendarClient(string directory, HttpClient? http = null, Action<string>? open = null)
    {
        _path = Path.Combine(directory, "google-calendar.dat");
        _http = http ?? Live;
        _open = open ?? (url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose());
        if (!HasFile) return;
        try
        {
            _account = JsonSerializer.Deserialize<Credentials>(ProtectedData.Unprotect(
                File.ReadAllBytes(_path), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is CryptographicException or IOException or JsonException or UnauthorizedAccessException)
        { /* Remain disconnected. A new import can replace unreadable credentials. */ }
    }

    private void Save(Credentials account)
    {
        var tmp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(tmp, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(account),
                null, DataProtectionScope.CurrentUser));
            File.Move(tmp, _path, true);
            _account = account;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    public void Import(string file)
    {
        if (Connected || new FileInfo(file).Length > 65536) throw new InvalidDataException();
        using var json = JsonDocument.Parse(File.ReadAllBytes(file));
        var app = json.RootElement.GetProperty("installed");
        var id = app.GetProperty("client_id").GetString();
        var secret = app.GetProperty("client_secret").GetString();
        if (string.IsNullOrWhiteSpace(id) || !id.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(secret)) throw new InvalidDataException();
        // Never trust URLs in an imported file. Only the two Desktop client fields are used.
        Save(new(id, secret, null));
        _access = null;
    }

    public void Forget()
    {
        File.Delete(_path);
        _account = null;
        _access = null;
    }

    private static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task SignIn(CancellationToken token)
    {
        var account = _account ?? throw new InvalidOperationException();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(4));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(4);
        string redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var state = Encode(RandomNumberGenerator.GetBytes(32));
        var verifier = Encode(RandomNumberGenerator.GetBytes(48));
        var challenge = Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        _open("https://accounts.google.com/o/oauth2/v2/auth?response_type=code&access_type=offline" +
            "&prompt=select_account%20consent&client_id=" + Uri.EscapeDataString(account.ClientId) +
            "&scope=" + Uri.EscapeDataString(Scope) + "&redirect_uri=" + Uri.EscapeDataString(redirect) +
            "&state=" + state + "&code_challenge_method=S256&code_challenge=" + challenge);
        string code = await ReceiveCode(listener, state, limit.Token);
        listener.Stop();
        await Exchange(new() { ["grant_type"] = "authorization_code", ["code"] = code,
            ["code_verifier"] = verifier, ["redirect_uri"] = redirect }, limit.Token);
    }

    private static async Task<string> ReceiveCode(TcpListener listener, string state, CancellationToken token)
    {
        while (true)
        {
            using var socket = await listener.AcceptTcpClientAsync(token);
            using var stream = socket.GetStream();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(4));
            try
            {
                var buffer = new byte[16384];
                int length = 0;
                while (length < buffer.Length)
                {
                    int n = await stream.ReadAsync(buffer.AsMemory(length), deadline.Token);
                    if (n == 0) break;
                    length += n;
                    if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n")) break;
                }
                var line = Encoding.ASCII.GetString(buffer, 0, length).Split('\r')[0].Split(' ');
                if (line.Length != 3 || line[0] != "GET" || !line[1].StartsWith("/?")) continue;
                var query = HttpUtility.ParseQueryString(line[1][2..]);
                if (query["state"] != state) continue;
                const string page = "HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\n" +
                    "Referrer-Policy: no-referrer\r\nConnection: close\r\n\r\nReturn to Dayframe to check the connection. You can close this tab.";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(page), deadline.Token);
                if (query["code"] is { Length: > 0 } code) return code;
                throw new UnauthorizedAccessException();
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            catch (IOException) { }
        }
    }

    private async Task Exchange(Dictionary<string, string> fields, CancellationToken token)
    {
        var account = _account!;
        fields["client_id"] = account.ClientId;
        fields["client_secret"] = account.ClientSecret;
        using var body = new FormUrlEncodedContent(fields);
        using var response = await _http.PostAsync(TokenEndpoint, body, token);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException();
        response.EnsureSuccessStatusCode();
        using var parsed = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var json = parsed.RootElement;
        var access = json.GetProperty("access_token").GetString();
        var refresh = json.TryGetProperty("refresh_token", out var r) ? r.GetString() :
            fields.ContainsKey("refresh_token") ? account.Refresh : null;
        if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh) ||
            (json.TryGetProperty("scope", out var scopes) && scopes.GetString()?.Split(' ').Contains(Scope) != true))
            throw new UnauthorizedAccessException();
        token.ThrowIfCancellationRequested();
        if (refresh != account.Refresh) Save(account with { Refresh = refresh });
        _expires = DateTime.UtcNow.AddSeconds(json.GetProperty("expires_in").GetInt32() - 90);
        _access = access;
    }
}
