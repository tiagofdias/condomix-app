using Condomix.Domain;

namespace Condomix.Tests;

public class DomainTests
{
    [Theory]
    [InlineData(100, new[] { 1, 1, 1 }, new[] { 33.34, 33.33, 33.33 })]
    [InlineData(0.01, new[] { 1, 1 }, new[] { 0.01, 0 })]
    [InlineData(10, new[] { 0, 1 }, new[] { 0.0, 10 })]
    public void Split_gives_the_spare_cents_away(double total, int[] weights, double[] expected) =>
        Assert.Equal(expected.Select(e => (decimal)e), Money.Split((decimal)total, weights.Select(w => (decimal)w).ToArray()));

    [Fact]
    public void Split_never_loses_a_cent()
    {
        var random = new Random(1);
        for (var i = 0; i < 2000; i++)
        {
            var total = random.Next(0, 10_000_000) / 100m;
            var weights = Enumerable.Range(0, random.Next(1, 40)).Select(_ => random.Next(1, 200_000) / 1000m).ToArray();
            var parts = Money.Split(total, weights);
            Assert.Equal(total, parts.Sum());
            for (var j = 0; j < parts.Length; j++) Assert.True(Math.Abs(parts[j] - total * weights[j] / weights.Sum()) < 0.01m);
        }
    }

    [Fact]
    public void Quotas_add_up_and_the_reserve_reaches_the_legal_minimum()
    {
        var shares = Quotas.Share(9_999.99m, 10, [new(Guid.NewGuid(), 333.333m), new(Guid.NewGuid(), 333.333m), new(Guid.NewGuid(), 333.334m)]);
        Assert.Equal(9_999.99m, shares.Sum(s => s.AnnualQuota));
        Assert.True(shares.Sum(s => s.AnnualReserve) >= 999.999m);
    }

    [Fact]
    public void Quotas_refuse_a_bad_total_or_a_small_reserve()
    {
        Assert.Throws<DomainException>(() => Quotas.Share(1000, 10, [new(Guid.NewGuid(), 999)]));
        Assert.Throws<DomainException>(() => Quotas.Share(1000, 9.99m, [new(Guid.NewGuid(), 1000)]));
    }

    [Fact]
    public void Payments_go_to_the_oldest_charge_first()
    {
        var (january, february) = (new OpenCharge(Guid.NewGuid(), new(2026, 1, 8), 50), new OpenCharge(Guid.NewGuid(), new(2026, 2, 8), 50));
        Assert.Equal([new(january.ChargeId, 50), new(february.ChargeId, 20)], PaymentAllocator.OldestFirst(70, [february, january]));
        Assert.Equal(100, PaymentAllocator.OldestFirst(130, [february, january]).Sum(a => a.Amount));
    }

    [Theory]
    [InlineData("500000000", true)]
    [InlineData("123456789", true)]
    [InlineData("123456780", false)]
    [InlineData("12345678", false)]
    [InlineData("", false)]
    public void Tax_numbers_are_checked(string nif, bool valid) => Assert.Equal(valid, Identifiers.IsValidNif(nif));

    [Theory]
    [InlineData("PT50 0002 0123 1234 5678 9015 4", true)]
    [InlineData("PT50000201231234567890155", false)]
    [InlineData("PT5000020123", false)]
    public void Ibans_are_checked(string iban, bool valid) => Assert.Equal(valid, Identifiers.IsValidIban(iban));

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("-45,00 €", -45)]
    [InlineData("1 234,5", 1234.5)]
    [InlineData("1.234", 1234)]
    [InlineData("1.234.567", 1234567)]
    [InlineData("50.00", 50)]
    [InlineData("50", 50)]
    public void Amounts_are_read_in_both_formats(string text, double expected) => Assert.Equal((decimal)expected, BankStatement.ParseAmount(text));

    [Fact]
    public void A_statement_with_a_preamble_and_totals_is_read()
    {
        var lines = BankStatement.Parse("Conta;123\n\nData mov.;Data valor;Descrição;Montante\n08-01-2026;08-01-2026;\"TRF; CDX ABC234\";120,50\n09/01/2026;09/01/2026;Comissão;-2,00\n;;Saldo;118,50\n");
        Assert.Equal([new(new(2026, 1, 8), "TRF; CDX ABC234", 120.5m), new(new(2026, 1, 9), "Comissão", -2m)], lines);
        Assert.Throws<DomainException>(() => BankStatement.Parse("a;b\n1;2"));
    }
}
