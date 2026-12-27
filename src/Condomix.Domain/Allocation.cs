namespace Condomix.Domain;

public record OpenCharge(Guid ChargeId, DateOnly DueDate, decimal Outstanding);
public record AllocatedAmount(Guid ChargeId, decimal Amount);

public static class PaymentAllocator
{
    /// <summary>Pays the oldest charges first, and keeps the given order inside the same day. Whatever is left over stays as credit.</summary>
    public static IReadOnlyList<AllocatedAmount> OldestFirst(decimal amount, IEnumerable<OpenCharge> charges)
    {
        var result = new List<AllocatedAmount>();
        foreach (var charge in charges.Where(c => c.Outstanding > 0).OrderBy(c => c.DueDate))
        {
            if (amount <= 0) break;
            var part = Math.Min(amount, charge.Outstanding);
            result.Add(new AllocatedAmount(charge.ChargeId, part));
            amount -= part;
        }
        return result;
    }
}

public static class DebtRules
{
    /// <summary>Quotes needed before extraordinary works or innovations are decided (Civil Code, art. 1436).</summary>
    public const int QuotesNeeded = 3;
    /// <summary>Days to issue the declaration an owner needs to sell (Civil Code, art. 1424-A).</summary>
    public const int StatementDays = 10;

    /// <summary>Days after the first default for the administrator to start legal action (DL 268/94, art. 6).</summary>
    public const int LegalActionDays = 90;

    /// <summary>The social support index (IAS) of each year. A new one is published every winter: add it here.</summary>
    private static readonly SortedList<int, decimal> SocialIndex = new() { [2024] = 509.26m, [2025] = 522.50m, [2026] = 537.13m };

    /// <summary>Below this amount the law does not oblige the administrator to go to court. Uses the last known year when needed.</summary>
    public static decimal LegalActionMinimum(int year) => SocialIndex.LastOrDefault(i => i.Key <= year, SocialIndex.First()).Value;

    public static DateOnly LegalActionDeadline(DateOnly firstDefault) => firstDefault.AddDays(LegalActionDays);
}
