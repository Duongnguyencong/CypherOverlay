using System.Security.Cryptography;
using System.Text;

namespace CypherOverlay.Services;

/// <summary>
/// Encrypts and decrypts secrets locally using Windows DPAPI (CurrentUser scope).
/// </summary>
public static class DpapiService
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CypherOverlay.DPAPI.v1");

    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
        byte[] encryptedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encryptedBytes);
    }

    public static string Unprotect(string base64CipherText)
    {
        if (string.IsNullOrEmpty(base64CipherText))
            return string.Empty;

        try
        {
            byte[] encryptedBytes = Convert.FromBase64String(base64CipherText);
            byte[] plainBytes = ProtectedData.Unprotect(encryptedBytes, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException)
        {
            return string.Empty;
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }
}
