namespace Condomix.Domain;

public record AccountInfo(string Code, string Name, bool ManualEntry = true);

/// <summary>
/// The accounts a residential building needs, numbered after the Portuguese SNC. An accountant should confirm the
/// details, because the SNC has no official plan for condominiums.
/// </summary>
public static class ChartOfAccounts
{
    public const string Cash = "11", Bank = "12", ReserveBank = "13", Owners = "21", Suppliers = "22", ReserveFund = "551", Earlier = "56",
        Quotas = "7221", ExtraQuotas = "7222", ReserveUsed = "788", LateIncome = "7886";

    public static readonly IReadOnlyList<AccountInfo> All =
    [
        new(Cash, "Caixa"), new(Bank, "Conta à ordem"), new(ReserveBank, "Conta do fundo de reserva"),
        // These two follow the units and the invoices, so nobody writes in them by hand.
        new(Owners, "Condóminos", false), new(Suppliers, "Fornecedores", false),
        new("24", "Estado"), new("27", "Outros devedores e credores"),
        new(ReserveFund, "Fundo comum de reserva"), new(Earlier, "Resultados transitados"),
        new("6221", "Trabalhos especializados"), new("6223", "Vigilância e segurança"), new("6224", "Honorários"), new("6226", "Conservação e reparação"),
        new("6233", "Material de escritório"), new("6241", "Eletricidade"), new("6242", "Combustíveis e gás"), new("6243", "Água"),
        new("6262", "Comunicação"), new("6263", "Seguros"), new("6265", "Contencioso e notariado"), new("6267", "Limpeza, higiene e conforto"), new("6268", "Outros serviços"),
        new("63", "Gastos com o pessoal"), new("681", "Impostos"), new("688", "Outros gastos"), new("6888", "Comissões bancárias"),
        new(Quotas, "Quotas ordinárias", false), new(ExtraQuotas, "Quotas extraordinárias", false),
        new("781", "Rendimentos das partes comuns"), new(ReserveUsed, "Utilização do fundo de reserva", false), new(LateIncome, "Juros e multas por atraso", false), new("789", "Outros rendimentos"), new("791", "Juros recebidos"),
    ];

    private static readonly Dictionary<string, AccountInfo> ByCode = All.ToDictionary(a => a.Code);
    public static AccountInfo? Find(string code) => ByCode.GetValueOrDefault(code);
    public static bool IsExpense(string code) => code.StartsWith('6') && ByCode.ContainsKey(code);
    /// <summary>Costs and income start at zero each year. All other accounts carry their balance over.</summary>
    public static bool IsYearly(string code) => code[0] is '6' or '7';
}

public record JournalLine(string Account, decimal Debit, decimal Credit, string? Party = null);
public record JournalEntry(DateOnly Date, string Kind, Guid SourceId, string Description, IReadOnlyList<JournalLine> Lines);
public record AccountBalance(string Code, string Name, decimal Opening, decimal Debit, decimal Credit, decimal Balance);

public static class Books
{
    /// <summary>A line with a negative amount moves to the other side, so a reversal reads as the opposite entry.</summary>
    public static JournalLine Debit(string account, decimal amount, string? party = null) => amount >= 0 ? new(account, amount, 0, party) : new(account, 0, -amount, party);
    public static JournalLine Credit(string account, decimal amount, string? party = null) => Debit(account, -amount, party);

    /// <summary>The trial balance of one year. Earlier results are carried to account 56. Debit balances are positive.</summary>
    public static IReadOnlyList<AccountBalance> TrialBalance(IEnumerable<JournalEntry> entries, int year)
    {
        var (opening, debit, credit) = (new Dictionary<string, decimal>(), new Dictionary<string, decimal>(), new Dictionary<string, decimal>());
        foreach (var entry in entries.Where(e => e.Date.Year <= year))
            foreach (var line in entry.Lines)
                if (entry.Date.Year < year) Add(opening, ChartOfAccounts.IsYearly(line.Account) ? ChartOfAccounts.Earlier : line.Account, line.Debit - line.Credit);
                else { Add(debit, line.Account, line.Debit); Add(credit, line.Account, line.Credit); }
        return ChartOfAccounts.All
            .Select(a => (Info: a, O: opening.GetValueOrDefault(a.Code), D: debit.GetValueOrDefault(a.Code), C: credit.GetValueOrDefault(a.Code)))
            .Where(x => x.O != 0 || x.D != 0 || x.C != 0)
            .Select(x => new AccountBalance(x.Info.Code, x.Info.Name, x.O, x.D, x.C, x.O + x.D - x.C)).ToList();

        static void Add(Dictionary<string, decimal> to, string key, decimal amount) => to[key] = to.GetValueOrDefault(key) + amount;
    }

    public static void CheckManual(IReadOnlyList<JournalLine> lines)
    {
        if (lines.Count < 2) throw new DomainException("Um lançamento precisa de, pelo menos, duas linhas.");
        foreach (var line in lines)
        {
            if (ChartOfAccounts.Find(line.Account) is not { } account) throw new DomainException($"A conta {line.Account} não existe.");
            if (!account.ManualEntry) throw new DomainException($"A conta {account.Code} {account.Name} é preenchida automaticamente.");
            if (line.Debit < 0 || line.Credit < 0 || (line.Debit == 0) == (line.Credit == 0)) throw new DomainException("Cada linha tem um valor a débito ou a crédito.");
            if (decimal.Round(line.Debit + line.Credit, 2) != line.Debit + line.Credit || line.Debit + line.Credit >= 1_000_000_000) throw new DomainException("Um dos valores não é válido.");
        }
        if (lines.Sum(l => l.Debit) != lines.Sum(l => l.Credit)) throw new DomainException("O total a débito tem de ser igual ao total a crédito.");
    }
}
