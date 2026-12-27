namespace Condomix.Domain;

public record UnitShare(Guid UnitId, decimal Permilage);
public record UnitQuota(Guid UnitId, decimal AnnualQuota, decimal AnnualReserve);

public static class Quotas
{
    public const decimal TotalPermilage = 1000m;

    /// <summary>Legal minimum for the common reserve fund (DL 268/94, art. 4).</summary>
    public const decimal MinimumReservePercent = 10m;

    /// <summary>
    /// Shares the annual budget by permilage. The reserve fund is charged on top of the quota.
    /// Rounding the reserve up to the cent keeps the building at or above the legal minimum.
    /// </summary>
    public static IReadOnlyList<UnitQuota> Share(decimal annualBudget, decimal reservePercent, IReadOnlyList<UnitShare> units)
    {
        if (annualBudget <= 0) throw new DomainException("O orçamento anual tem de ser superior a zero.", "The yearly budget must be greater than zero.");
        if (reservePercent < MinimumReservePercent) throw new DomainException("O fundo comum de reserva tem de ser, no mínimo, 10%.", "The reserve fund must be at least 10%.");
        var total = units.Sum(u => u.Permilage);
        if (total != TotalPermilage) throw new DomainException($"As permilagens das frações somam {total:0.###} e têm de somar 1000.", $"The shares of the units add up to {total:0.###} and must add up to 1000.");

        var weights = units.Select(u => u.Permilage).ToArray();
        var quotas = Money.Split(annualBudget, weights);
        return units.Select((u, i) => new UnitQuota(u.UnitId, quotas[i],
            decimal.Ceiling(quotas[i] * reservePercent) / 100)).ToList();
    }
}

public class DomainException(string portuguese, string english) : Exception(Language.Say(portuguese, english));
