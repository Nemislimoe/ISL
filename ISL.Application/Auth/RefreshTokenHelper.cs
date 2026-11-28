using System.Security.Cryptography;
using System.Text;

namespace ISL.Application.Auth;

public static class RefreshTokenHelper
{
    // Випадковий токен: 32 байти у форматі base64url.
    public static string Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public static string Hash(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes);
    }
}