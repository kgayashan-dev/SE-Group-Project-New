using System;
using System.Security.Cryptography;
using System.Text;

namespace backend.HelperClasses;

/// <summary>
/// Cryptographic utilities for session fixation prevention, secure token generation,
/// SHA-256 token hashing, and constant-time secret comparison.
/// </summary>
public static class SessionSecurityHelper
{
    /// <summary>
    /// Generates a cryptographically secure 256-bit (32-byte) random session token,
    /// encoded as a URL-safe Base64 string without padding.
    /// </summary>
    public static string GenerateSecureToken()
    {
        var randomBytes = new byte[32];
        RandomNumberGenerator.Fill(randomBytes);
        return Convert.ToBase64String(randomBytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    /// <summary>
    /// Computes the cryptographic SHA-256 hash of a string, returning a lowercase 64-character hex string.
    /// The raw session token is never stored in the database; only this hash is persisted.
    /// </summary>
    public static string ComputeSha256Hash(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var inputBytes = Encoding.UTF8.GetBytes(input);
        var hashBytes = SHA256.HashData(inputBytes);

        var sb = new StringBuilder(64);
        foreach (var b in hashBytes)
        {
            sb.Append(b.ToString("x2"));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Computes the cryptographic SHA-256 hash of a string, returning a raw 32-byte array.
    /// Used for binary hash storage and constant-time validation of session binding tokens.
    /// </summary>
    public static byte[] ComputeSha256RawBytes(string input)
    {
        if (string.IsNullOrEmpty(input))
            return Array.Empty<byte>();

        var inputBytes = Encoding.UTF8.GetBytes(input);
        return SHA256.HashData(inputBytes);
    }

    /// <summary>
    /// Performs constant-time comparison of two byte arrays to prevent timing side-channel attacks.
    /// </summary>
    public static bool ConstantTimeEquals(byte[]? a, byte[]? b)
    {
        if (a == null || b == null)
            return false;

        if (a.Length != b.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>
    /// Performs constant-time comparison of two strings to prevent timing side-channel attacks.
    /// </summary>
    public static bool ConstantTimeEquals(string? a, string? b)
    {
        if (a == null || b == null)
            return false;

        var aBytes = Encoding.UTF8.GetBytes(a);
        var bBytes = Encoding.UTF8.GetBytes(b);

        if (aBytes.Length != bBytes.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }
}
