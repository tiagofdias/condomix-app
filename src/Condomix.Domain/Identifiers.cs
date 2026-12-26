using System.Text.RegularExpressions;

namespace Condomix.Domain;

public static partial class Identifiers
{
    /// <summary>Portuguese tax number: nine digits, a known prefix and a mod 11 check digit.</summary>
    public static bool IsValidNif(string? nif)
    {
        if (nif is null || !NifPattern().IsMatch(nif)) return false;
        var sum = 0;
        for (var i = 0; i < 8; i++) sum += (nif[i] - '0') * (9 - i);
        var check = 11 - sum % 11;
        return (check >= 10 ? 0 : check) == nif[8] - '0';
    }

    public static bool IsValidIban(string? iban)
    {
        iban = NormalizeIban(iban);
        if (!IbanPattern().IsMatch(iban)) return false;
        if (iban.StartsWith("PT") && iban.Length != 25) return false;
        var remainder = 0;
        foreach (var c in iban[4..] + iban[..4])
        {
            var value = char.IsDigit(c) ? c - '0' : c - 'A' + 10;
            remainder = (remainder * (value > 9 ? 100 : 10) + value) % 97;
        }
        return remainder == 1;
    }

    public static string NormalizeIban(string? iban) => (iban ?? "").Replace(" ", "").ToUpperInvariant();

    [GeneratedRegex(@"^(?:[1235689]\d|45|7[0124579])\d{7}\z", RegexOptions.ECMAScript)]
    private static partial Regex NifPattern();

    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}\z")]
    private static partial Regex IbanPattern();
}
