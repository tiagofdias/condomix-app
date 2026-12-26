namespace Condomix.Domain;

/// <summary>Splits an amount so that the parts always add up to the total, to the cent.</summary>
public static class Money
{
    public static decimal[] Split(decimal total, IReadOnlyList<decimal> weights)
    {
        if (weights.Count == 0) throw new ArgumentException("At least one weight is needed.", nameof(weights));
        if (weights.Any(w => w < 0)) throw new ArgumentException("Weights cannot be negative.", nameof(weights));
        if (total < 0 || decimal.Round(total, 2) != total) throw new ArgumentException("The total must be a non-negative amount in cents.", nameof(total));
        var sum = weights.Sum();
        if (sum <= 0) throw new ArgumentException("Weights must add up to more than zero.", nameof(weights));

        var cents = total * 100;
        var exact = weights.Select(w => cents * w / sum).ToArray();
        var parts = exact.Select(decimal.Floor).ToArray();
        var missing = (int)(cents - parts.Sum());
        // The cents left over go to the largest remainders; ties go to the first unit, so results never vary.
        foreach (var i in Enumerable.Range(0, parts.Length).OrderByDescending(i => exact[i] - parts[i]).ThenBy(i => i).Take(missing))
            parts[i]++;
        return parts.Select(p => p / 100).ToArray();
    }

    /// <summary>Twelve monthly amounts that add up to the annual amount.</summary>
    public static decimal[] SplitIntoMonths(decimal annual) => Split(annual, Enumerable.Repeat(1m, 12).ToArray());
}
