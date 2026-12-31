using System.Security.Cryptography;
using System.Text;

namespace Insait_Access;

/// <summary>
/// Provides PBKDF2-SHA256 password hashing and constant-time password verification.
/// </summary>
public static class PasswordHasher
{
    public const int Iterations = 600_000;
    private const int SaltSizeBytes = 16;
    private const int HashSizeBytes = 32;

    // Pre-generated random dummy salt and hash used to equalize login timing when an email is not found.
    private static readonly byte[] DummySalt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
    private static readonly byte[] DummyHash = Rfc2898DeriveBytes.Pbkdf2(
        Encoding.UTF8.GetBytes("dummy-placeholder-password"),
        DummySalt,
        Iterations,
        HashAlgorithmName.SHA256,
        HashSizeBytes);

    /// <summary>
    /// Hashes a plaintext password using PBKDF2-SHA256 with a cryptographically random salt and 600,000 iterations.
    /// </summary>
    public static (string HashBase64, string SaltBase64, int IterationCount) HashPassword(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        byte[] hash = [];

        try
        {
            hash = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSizeBytes);

            return (Convert.ToBase64String(hash), Convert.ToBase64String(salt), Iterations);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(salt);
            if (hash.Length > 0)
            {
                CryptographicOperations.ZeroMemory(hash);
            }
        }
    }

    /// <summary>
    /// Verifies a plaintext password against a stored Base64 hash and salt using FixedTimeEquals.
    /// </summary>
    public static bool VerifyPassword(string password, string storedHashBase64, string storedSaltBase64, int iterations)
    {
        if (string.IsNullOrEmpty(password) ||
            string.IsNullOrWhiteSpace(storedHashBase64) ||
            string.IsNullOrWhiteSpace(storedSaltBase64) ||
            iterations < Iterations)
        {
            return false;
        }

        byte[] expectedHash;
        byte[] salt;
        try
        {
            expectedHash = Convert.FromBase64String(storedHashBase64);
            salt = Convert.FromBase64String(storedSaltBase64);
        }
        catch (FormatException)
        {
            return false;
        }

        if (expectedHash.Length != HashSizeBytes || salt.Length < SaltSizeBytes)
        {
            CryptographicOperations.ZeroMemory(expectedHash);
            CryptographicOperations.ZeroMemory(salt);
            return false;
        }

        var passwordBytes = Encoding.UTF8.GetBytes(password);
        byte[] computedHash = [];

        try
        {
            computedHash = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            return CryptographicOperations.FixedTimeEquals(computedHash, expectedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(expectedHash);
            CryptographicOperations.ZeroMemory(salt);
            if (computedHash.Length > 0)
            {
                CryptographicOperations.ZeroMemory(computedHash);
            }
        }
    }

    /// <summary>
    /// Performs a dummy PBKDF2-SHA256 computation and FixedTimeEquals check to mitigate timing side-channels
    /// when a login attempt references a non-existent email address.
    /// </summary>
    public static void VerifyDummyPassword(string password)
    {
        var passwordBytes = Encoding.UTF8.GetBytes(password ?? string.Empty);
        byte[] computedHash = [];

        try
        {
            computedHash = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                DummySalt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSizeBytes);

            _ = CryptographicOperations.FixedTimeEquals(computedHash, DummyHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            if (computedHash.Length > 0)
            {
                CryptographicOperations.ZeroMemory(computedHash);
            }
        }
    }
}
