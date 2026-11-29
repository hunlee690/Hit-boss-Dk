using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace HitBoss.Backend;

public sealed class GooglePlayCredentials(IGameApiClient api)
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    static readonly SemaphoreSlim Gate = new(1, 1);
    static readonly Dictionary<string, (string Token, DateTimeOffset Expiry)> Cache = new();
    public async Task<string> AccessToken(IExecutionContext c)
    {
        await Gate.WaitAsync();
        try
        {
            if (Cache.TryGetValue(c.ProjectId, out var cached) && cached.Expiry > DateTimeOffset.UtcNow) return cached.Token;
            var value = (await api.SecretManager.GetSecret(c, "HITBOSS_GOOGLE_PLAY_SERVICE_ACCOUNT")).Value;
            using var secret = JsonDocument.Parse(value);
            var data = secret.RootElement;
            string email = data.GetProperty("client_email").GetString() ?? "";
            if (data.GetProperty("type").GetString() != "service_account" || data.GetProperty("project_id").GetString() != "hit-boss-dk" || !email.EndsWith("@hit-boss-dk.iam.gserviceaccount.com", StringComparison.Ordinal))
                throw new InvalidOperationException();
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string unsigned = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" })) + "." +
                B64(JsonSerializer.SerializeToUtf8Bytes(new { iss = email, scope = "https://www.googleapis.com/auth/androidpublisher", aud = "https://oauth2.googleapis.com/token", iat = now, exp = now + 3600 }));
            using var rsa = RSA.Create();
            rsa.ImportFromPem(data.GetProperty("private_key").GetString());
            string assertion = unsigned + "." + B64(rsa.SignData(Encoding.UTF8.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = assertion });
            using var response = await Http.PostAsync("https://oauth2.googleapis.com/token", form);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException();
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            string token = result.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException();
            int seconds = Math.Clamp(result.RootElement.GetProperty("expires_in").GetInt32() - 120, 30, 3480);
            Cache[c.ProjectId] = (token, DateTimeOffset.UtcNow.AddSeconds(seconds));
            return token;
        }
        catch { throw new InvalidOperationException("PLAY_VERIFICATION_CREDENTIAL_UNAVAILABLE"); }
        finally { Gate.Release(); }
    }
    static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
