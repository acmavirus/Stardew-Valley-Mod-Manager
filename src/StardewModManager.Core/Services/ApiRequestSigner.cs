using System.Security.Cryptography;
using System.Text;

namespace StardewModManager.Core.Services;

public sealed partial class ApiRequestSigner
{
    private readonly byte[]? _explicitSecretBytes;

    public ApiRequestSigner(string? explicitSecret = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitSecret))
            _explicitSecretBytes = Encoding.UTF8.GetBytes(explicitSecret.Trim());
    }

    static partial void PopulateKeyMaterial(List<byte[]> slots);

    public bool HasSigningKey
    {
        get
        {
            var key = ResolveSecretBytes();
            if (key is null) return false;
            CryptographicOperations.ZeroMemory(key);
            return true;
        }
    }

    public void SignRequest(HttpRequestMessage request, byte[]? bodyBytes = null)
    {
        var secretBytes = ResolveSecretBytes();
        if (secretBytes is null || secretBytes.Length == 0)
            return;

        try
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var pathAndQuery = request.RequestUri?.PathAndQuery ?? "/";
            var bodySha256 = ComputeSha256Hex(bodyBytes);

            var canonical = string.Join('\n',
                request.Method.Method.ToUpperInvariant(),
                pathAndQuery,
                timestamp,
                nonce,
                bodySha256);

            using var hmac = new HMACSHA256(secretBytes);
            var sigBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));
            var signatureHex = Convert.ToHexString(sigBytes).ToLowerInvariant();

            request.Headers.Remove("X-Client-Ts");
            request.Headers.Remove("X-Client-Nonce");
            request.Headers.Remove("X-Client-Sig");

            request.Headers.TryAddWithoutValidation("X-Client-Ts", timestamp);
            request.Headers.TryAddWithoutValidation("X-Client-Nonce", nonce);
            request.Headers.TryAddWithoutValidation("X-Client-Sig", signatureHex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    public static string ComputeSha256Hex(byte[]? data)
    {
        var bytes = data is { Length: > 0 } ? data : Array.Empty<byte>();
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private byte[]? ResolveSecretBytes()
    {
        if (_explicitSecretBytes is { Length: > 0 })
        {
            var copy = new byte[_explicitSecretBytes.Length];
            Buffer.BlockCopy(_explicitSecretBytes, 0, copy, 0, copy.Length);
            return copy;
        }

        var slots = new List<byte[]>(2);
        PopulateKeyMaterial(slots);

        if (slots.Count == 2 && slots[0].Length > 0 && slots[0].Length == slots[1].Length)
        {
            var masked = slots[0];
            var mask = slots[1];
            var recovered = new byte[masked.Length];
            for (int i = 0; i < masked.Length; i++)
            {
                recovered[i] = (byte)(masked[i] ^ mask[i] ^ (byte)((i * 31 + 17) & 0xFF));
            }
            return recovered;
        }

#if DEBUG
        var fromEnv = Environment.GetEnvironmentVariable("APP_CLIENT_SECRET");
        if (!string.IsNullOrWhiteSpace(fromEnv))
            return Encoding.UTF8.GetBytes(fromEnv.Trim());
#endif
        return null;
    }
}
