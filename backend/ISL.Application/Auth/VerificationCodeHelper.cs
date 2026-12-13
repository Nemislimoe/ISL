using System.Security.Cryptography;
using System.Text;

namespace ISL.Application.Auth;

public static class VerificationCodeHelper
{
    // Повертає код з 6 цифр, наприклад "042917" (з нулями попереду).
    public static string Generate()
    {
        var number = RandomNumberGenerator.GetInt32(0, 1_000_000);
        return number.ToString("D6");
    }

    public static string Hash(Guid userId, string code)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{code}"));
        return Convert.ToHexString(bytes);
    }

    public static bool Verify(Guid userId, string code, string expectedHash)
    {
        var actual = Hash(userId, code);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(actual),
            Encoding.UTF8.GetBytes(expectedHash));
    }
}