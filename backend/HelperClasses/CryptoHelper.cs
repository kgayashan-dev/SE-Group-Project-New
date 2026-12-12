using System.Security.Cryptography;
using System.Text;
using Isopoh.Cryptography.Argon2;

namespace backend.HelperClasses;

// Defines the crypto behavior and data used by this feature.
public class CryptoHelper
{
    // Performs password hash for this feature.
    public static string PasswordHash(string password, int HashType) //HashType=1 for MD5 2 for BCrypt 3 for Argon2
    {
        if (HashType == 1)
        {
            return PasswordHasher.MD5Hash(password);
        }
        if (HashType == 2)
        {
            return PasswordHasher.BCryptHash(password);
        }
        if (HashType == 3)
        {
            return PasswordHasher.Argon2Hash(password);
        }
        throw new Exception("Invalid hash type for Hash");
    }

    // Performs password verify for this feature.
    public static bool PasswordVerify(string password, string storedHash, int HashType) //HashType=1 for MD5 2 for BCrypt 3 for Argon2
    {
        if (HashType == 1)
        {
            return PasswordHasher.MD5Verify(password, storedHash);
        }
        if (HashType == 2)
        {
            return PasswordHasher.BCryptVerify(password, storedHash);
        }
        if (HashType == 3)
        {
            return PasswordHasher.Argon2Verify(password, storedHash);
        }
        throw new Exception("Invalid hash type for verification");
    }
}

// Defines the password hasher behavior and data used by this feature.
public static class PasswordHasher
{
    // ── MD5 ──────────────────────────────────────────────────────────────
    public static string MD5Hash(string input)
    {
        using (var md5 = MD5.Create())
        {
            var bytes = Encoding.UTF8.GetBytes(input);
            var hashBytes = md5.ComputeHash(bytes);

            var sb = new StringBuilder(hashBytes.Length * 2);
            foreach (var b in hashBytes)
                sb.Append(b.ToString("x2"));

            return sb.ToString();
        }
    }

    // Performs md5 verify for this feature.
    public static bool MD5Verify(string password, string storedHash)
    {
        return string.Equals(storedHash, MD5Hash(password), StringComparison.OrdinalIgnoreCase);
    }

    // ── BCrypt ────────────────────────────────────────────────────────────
    public static string BCryptHash(string password)
    {
        // WorkFactor (cost): 10–12 is recommended
        return BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12);
    }

    // Performs bcrypt verify for this feature.
    public static bool BCryptVerify(string password, string storedHash)
    {
        return BCrypt.Net.BCrypt.Verify(password, storedHash);
    }

    // ── Argon2 ────────────────────────────────────────────────────────────
    public static string Argon2Hash(string password)
    {
        return Argon2.Hash(password);
    }

    // Performs argon2 verify for this feature.
    public static bool Argon2Verify(string password, string storedHash)
    {
        return Argon2.Verify(storedHash, password);
    }
}
