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
    /// <summary>The legal interest rate for civil debts (Civil Code, art. 559, and Portaria 291/2003). Change it here if a new one is published.</summary>
    public const decimal InterestRate = 0.04m;

    /// <summary>Simple interest on what is still unpaid, not yet rounded, from the day after the due date or after the last interest charged.</summary>
    public static decimal Interest(decimal outstanding, DateOnly dueDate, DateOnly? chargedUntil, DateOnly today)
    {
        var from = chargedUntil > dueDate ? chargedUntil.Value : dueDate;
        return today <= from ? 0 : outstanding * InterestRate * (today.DayNumber - from.DayNumber) / 365;
    }

    /// <summary>Months between two notices to the owners about a process (Civil Code, art. 1436).</summary>
    public const int CaseNoticeMonths = 6;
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
