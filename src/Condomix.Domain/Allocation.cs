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
    /// <summary>Days after the first default for the administrator to start legal action (DL 268/94, art. 6).</summary>
    public const int LegalActionDays = 90;

    public static DateOnly LegalActionDeadline(DateOnly firstDefault) => firstDefault.AddDays(LegalActionDays);
}
