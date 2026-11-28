namespace ISL.Application.Auth;

public static class PhoneNormalizer
{
    // Повертає номер у форматі +380XXXXXXXXX або null, якщо номер некоректний.
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        // залишаємо лише цифри (прибираємо пробіли, дужки, дефіси, плюс)
        var digits = new string(input.Where(char.IsDigit).ToArray());

        string national; // 9 цифр без коду країни
        if (digits.Length == 12 && digits.StartsWith("380"))
            national = digits[3..];
        else if (digits.Length == 10 && digits.StartsWith("0"))
            national = digits[1..];
        else
            return null;

        return "+380" + national;
    }
}