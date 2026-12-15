using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SentinelDesktop.Services;

public sealed record EcdhKeyPairData(string PublicKeySpkiBase64, ECDiffieHellman PrivateKey) : IDisposable
{
    public void Dispose() => PrivateKey.Dispose();
}

public sealed record EcdhDerivedKeys(byte[] AesKey, string SasCode);

public static class HotspotCrypto
{
    private const int GcmIvLength = 12;
    private const int GcmTagLength = 16;
    private static readonly byte[] EcdhKeyLabelBytes = Encoding.UTF8.GetBytes("SentinelHotspotECDH_v2:");
    private static readonly byte[] EcdhSasLabelBytes = Encoding.UTF8.GetBytes("SentinelHotspotSAS_v2:");

    /// <summary>
    /// Generates an ephemeral ECDH NIST P-256 keypair with X.509 SubjectPublicKeyInfo Base64 encoding.
    /// </summary>
    public static EcdhKeyPairData GenerateEcdhP256KeyPair()
    {
        var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var pubB64 = Convert.ToBase64String(ecdh.PublicKey.ExportSubjectPublicKeyInfo());
        return new EcdhKeyPairData(pubB64, ecdh);
    }

    /// <summary>
    /// Computes ECDH P-256 shared secret and derives a 256-bit AES key plus a 6-digit SAS code
    /// bound to both public keys to match Android SentinelCrypto.deriveEcdhSessionKeys.
    /// </summary>
    public static EcdhDerivedKeys DeriveEcdhSessionKeys(
        ECDiffieHellman privateKey,
        string peerPublicKeySpkiBase64,
        string clientPublicKeyBase64,
        string serverPublicKeyBase64)
    {
        var peerBytes = Convert.FromBase64String(peerPublicKeySpkiBase64.Trim());
        using var peerEcdh = ECDiffieHellman.Create();
        peerEcdh.ImportSubjectPublicKeyInfo(peerBytes, out _);
        if (peerEcdh.KeySize != 256)
        {
            throw new ArgumentException("Peer ECDH public key must use NIST P-256");
        }

        var rawSecret = NormalizeP256Secret(privateKey.DeriveRawSecretAgreement(peerEcdh.PublicKey));
        var transcriptSuffix = Encoding.UTF8.GetBytes($":{clientPublicKeyBase64.Trim()}:{serverPublicKeyBase64.Trim()}");

        var aesInput = new byte[EcdhKeyLabelBytes.Length + rawSecret.Length + transcriptSuffix.Length];
        Buffer.BlockCopy(EcdhKeyLabelBytes, 0, aesInput, 0, EcdhKeyLabelBytes.Length);
        Buffer.BlockCopy(rawSecret, 0, aesInput, EcdhKeyLabelBytes.Length, rawSecret.Length);
        Buffer.BlockCopy(transcriptSuffix, 0, aesInput, EcdhKeyLabelBytes.Length + rawSecret.Length, transcriptSuffix.Length);
        var aesKey = SHA256.HashData(aesInput);

        var sasInput = new byte[EcdhSasLabelBytes.Length + rawSecret.Length + transcriptSuffix.Length];
        Buffer.BlockCopy(EcdhSasLabelBytes, 0, sasInput, 0, EcdhSasLabelBytes.Length);
        Buffer.BlockCopy(rawSecret, 0, sasInput, EcdhSasLabelBytes.Length, rawSecret.Length);
        Buffer.BlockCopy(transcriptSuffix, 0, sasInput, EcdhSasLabelBytes.Length + rawSecret.Length, transcriptSuffix.Length);
        var sasDigest = SHA256.HashData(sasInput);

        uint sasInt = ((uint)sasDigest[0] << 24)
            | ((uint)sasDigest[1] << 16)
            | ((uint)sasDigest[2] << 8)
            | sasDigest[3];
        var sasCode = (sasInt % 1_000_000u).ToString("D6", CultureInfo.InvariantCulture);

        return new EcdhDerivedKeys(aesKey, sasCode);
    }

    private static byte[] NormalizeP256Secret(byte[] secret)
    {
        if (secret.Length == 32) return secret;
        var normalized = new byte[32];
        if (secret.Length > 32)
        {
            Buffer.BlockCopy(secret, secret.Length - 32, normalized, 0, 32);
        }
        else
        {
            Buffer.BlockCopy(secret, 0, normalized, 32 - secret.Length, secret.Length);
        }
        return normalized;
    }

    /// <summary>
    /// Generates a random nonce string for request freshness and replay prevention.
    /// </summary>
    public static string GenerateNonce()
    {
        var nonceBytes = new byte[16];
        RandomNumberGenerator.Fill(nonceBytes);
        return Convert.ToBase64String(nonceBytes)
            .Replace("+", "-").Replace("/", "_").TrimEnd('=');
    }

    /// <summary>
    /// Encrypts plaintext string using AES-256-GCM.
    /// Output format: Base64([12-byte Nonce/IV] + [Ciphertext] + [16-byte Tag])
    /// </summary>
    public static string Encrypt(string plainText, byte[] key)
    {
        var nonce = new byte[GcmIvLength];
        RandomNumberGenerator.Fill(nonce);

        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[GcmTagLength];

        using var aes = new AesGcm(key, GcmTagLength);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[GcmIvLength + cipherBytes.Length + GcmTagLength];
        Buffer.BlockCopy(nonce, 0, combined, 0, GcmIvLength);
        Buffer.BlockCopy(cipherBytes, 0, combined, GcmIvLength, cipherBytes.Length);
        Buffer.BlockCopy(tag, 0, combined, GcmIvLength + cipherBytes.Length, GcmTagLength);

        return Convert.ToBase64String(combined);
    }

    /// <summary>
    /// Decrypts Base64 payload containing [12-byte Nonce/IV] + [Ciphertext] + [16-byte Tag] using AES-256-GCM.
    /// </summary>
    public static string Decrypt(string base64Payload, byte[] key)
    {
        var combined = Convert.FromBase64String(base64Payload.Trim());
        if (combined.Length < GcmIvLength + GcmTagLength)
        {
            throw new ArgumentException("Invalid ciphertext payload: length too short");
        }

        var nonce = combined.AsSpan(0, GcmIvLength);
        var cipherLen = combined.Length - GcmIvLength - GcmTagLength;
        var cipherBytes = combined.AsSpan(GcmIvLength, cipherLen);
        var tag = combined.AsSpan(GcmIvLength + cipherLen, GcmTagLength);

        var plainBytes = new byte[cipherLen];
        using var aes = new AesGcm(key, GcmTagLength);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);

        return Encoding.UTF8.GetString(plainBytes);
    }
}
