using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nuqla.Infrastructure.Messaging;

/// <summary>Google service account that signs its own short-lived access tokens.</summary>
public sealed class FirebaseAccount : IDisposable
{
    private const string TokenUri = "https://oauth2.googleapis.com/token";
    private readonly RSA _key = RSA.Create();
    private readonly string _email;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _validUntil;

    public FirebaseAccount(string serviceAccountJson)
    {
        try
        {
            using var json = JsonDocument.Parse(serviceAccountJson);
            var root = json.RootElement;
            ProjectId = root.GetProperty("project_id").GetString()!;
            _email = root.GetProperty("client_email").GetString()!;
            if (string.IsNullOrWhiteSpace(ProjectId) || string.IsNullOrWhiteSpace(_email) ||
                root.GetProperty("token_uri").GetString() != TokenUri) throw new FormatException();
            _key.ImportFromPem(root.GetProperty("private_key").GetString());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or ArgumentException or FormatException
            or CryptographicException or InvalidOperationException)
        {
            _key.Dispose();
            throw new InvalidOperationException("Invalid Firebase service account file.");
        }
    }

    public string ProjectId { get; }

    public async Task<string> AccessTokenAsync(HttpClient http, DateTimeOffset now, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is not null && now < _validUntil) return _token;
            var claims = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
            {
                ["iss"] = _email, ["scope"] = "https://www.googleapis.com/auth/firebase.messaging", ["aud"] = TokenUri,
                ["iat"] = now.ToUnixTimeSeconds(), ["exp"] = now.AddHours(1).ToUnixTimeSeconds(),
            });
            var unsigned = Base64Url("{\"alg\":\"RS256\",\"typ\":\"JWT\"}"u8) + "." + Base64Url(claims);
            var assertion = unsigned + "." + Base64Url(_key.SignData(Encoding.ASCII.GetBytes(unsigned),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            using var response = await http.PostAsync(TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = assertion,
            }), ct);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            _token = body.GetProperty("access_token").GetString() ?? throw new InvalidOperationException("No access token.");
            _validUntil = now.AddSeconds(Math.Max(0, body.GetProperty("expires_in").GetInt32() - 120));
            return _token;
        }
        finally { _gate.Release(); }
    }

    private static string Base64Url(ReadOnlySpan<byte> value) => System.Buffers.Text.Base64Url.EncodeToString(value);
    public void Dispose() { _key.Dispose(); _gate.Dispose(); }
}
