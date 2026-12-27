using System.Text.Json.Serialization;

namespace Condomix.Domain;

public record AccountInfo(string Code, [property: JsonIgnore] string Portuguese, [property: JsonIgnore] string English, bool ManualEntry = true)
{
    public string Name => Language.Say(Portuguese, English);
}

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
        new(Cash, "Caixa", "Cash"), new(Bank, "Conta à ordem", "Current account"), new(ReserveBank, "Conta do fundo de reserva", "Reserve fund account"),
        // These two follow the units and the invoices, so nobody writes in them by hand.
        new(Owners, "Condóminos", "Owners", false), new(Suppliers, "Fornecedores", "Suppliers", false),
        new("24", "Estado", "State"), new("27", "Outros devedores e credores", "Other debtors and creditors"),
        new(ReserveFund, "Fundo comum de reserva", "Reserve fund"), new(Earlier, "Resultados transitados", "Results carried over"),
        new("6221", "Trabalhos especializados", "Specialised work"), new("6223", "Vigilância e segurança", "Surveillance and security"), new("6224", "Honorários", "Professional fees"), new("6226", "Conservação e reparação", "Maintenance and repairs"),
        new("6233", "Material de escritório", "Office supplies"), new("6241", "Eletricidade", "Electricity"), new("6242", "Combustíveis e gás", "Fuel and gas"), new("6243", "Água", "Water"),
        new("6262", "Comunicação", "Communication"), new("6263", "Seguros", "Insurance"), new("6265", "Contencioso e notariado", "Legal and notary costs"), new("6267", "Limpeza, higiene e conforto", "Cleaning and hygiene"), new("6268", "Outros serviços", "Other services"),
        new("63", "Gastos com o pessoal", "Staff costs"), new("681", "Impostos", "Taxes"), new("688", "Outros gastos", "Other costs"), new("6888", "Comissões bancárias", "Bank charges"),
        new(Quotas, "Quotas ordinárias", "Ordinary fees", false), new(ExtraQuotas, "Quotas extraordinárias", "Extra fees", false),
        new("781", "Rendimentos das partes comuns", "Income from common areas"), new(ReserveUsed, "Utilização do fundo de reserva", "Use of the reserve fund", false), new(LateIncome, "Juros e multas por atraso", "Late interest and penalties", false), new("789", "Outros rendimentos", "Other income"), new("791", "Juros recebidos", "Interest received"),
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
        if (lines.Count < 2) throw new DomainException("Um lançamento precisa de, pelo menos, duas linhas.", "An entry needs at least two lines.");
        foreach (var line in lines)
        {
            if (ChartOfAccounts.Find(line.Account) is not { } account) throw new DomainException($"A conta {line.Account} não existe.", $"Account {line.Account} does not exist.");
            if (!account.ManualEntry) throw new DomainException($"A conta {account.Code} {account.Name} é preenchida automaticamente.", $"Account {account.Code} {account.Name} is filled in automatically.");
            if (line.Debit < 0 || line.Credit < 0 || (line.Debit == 0) == (line.Credit == 0)) throw new DomainException("Cada linha tem um valor a débito ou a crédito.", "Each line has either a debit or a credit.");
            if (decimal.Round(line.Debit + line.Credit, 2) != line.Debit + line.Credit || line.Debit + line.Credit >= 1_000_000_000) throw new DomainException("Um dos valores não é válido.", "One of the amounts is not valid.");
        }
        if (lines.Sum(l => l.Debit) != lines.Sum(l => l.Credit)) throw new DomainException("O total a débito tem de ser igual ao total a crédito.", "The total debit must equal the total credit.");
    }
}
