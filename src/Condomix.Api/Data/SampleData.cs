using Condomix.Api.Buildings;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using static Condomix.Domain.Language;

namespace Condomix.Api.Data;

/// <summary>Invented data for demos. The names, tax numbers and accounts do not belong to anyone.</summary>
public class SampleData(AppDb db, Tenant tenant, UserManager<AppUser> users, Ledger ledger, LisbonClock clock)
{
    public const string Admin = "admin", Owner = "condomino", Password = "condomix-exemplo";
    public static string Email(string who, string? key) => $"{who}{(key is null ? "" : "." + key)}@exemplo.pt";

    /// <param name="key">Tells the companies of a public demo apart. Without it there is only one, with the accounts in the README.</param>
    public async Task Create(string? key = null)
    {
        string admin = Email(Admin, key), owner = Email(Owner, key);
        if (await db.Users.AnyAsync(u => u.Email == admin)) return;
        var company = new Company { Name = Say("Administração Exemplo", "Example Management"), Nif = key is null ? "500000000" : NewNif() };
        tenant.CompanyId = company.Id;
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            db.Add(company);
            await db.SaveChangesAsync();
            await AddUser(new AppUser { FullName = "Alice Exemplo", Email = admin, Role = UserRole.Admin });
            await transaction.CommitAsync();
        }

        var year = clock.Today.Year;
        string[] names = ["Bruno Teste", "Carla Teste", "Duarte Teste", "Elisa Teste", "Fábio Teste", "Graça Teste", "Hugo Teste", "Inês Teste"];
        var people = names.Select(name => new Person { Name = name, Email = name == names[0] ? owner : null }).ToList();
        db.AddRange(people);
        await db.SaveChangesAsync();
        await AddUser(new AppUser { FullName = names[0], Email = owner, Role = UserRole.Owner, PersonId = people[0].Id });

        var tiles = await AddBuilding("Edifício dos Azulejos", "Rua Inventada 12", "Porto", 14_400m,
            [("R/C Loja", UnitType.Shop, 160), ("1.º Esq", UnitType.Apartment, 145), ("1.º Dto", UnitType.Apartment, 145), ("2.º Esq", UnitType.Apartment, 145), ("2.º Dto", UnitType.Apartment, 145), ("3.º Esq", UnitType.Apartment, 130), ("3.º Dto", UnitType.Apartment, 130)], people, year);
        await AddBuilding("Edifício do Jardim", "Largo Imaginário 3", "Coimbra", 7_200m,
            [("R/C", UnitType.Apartment, 240), ("1.º", UnitType.Apartment, 260), ("2.º", UnitType.Apartment, 260), ("3.º", UnitType.Apartment, 240)], people.AsEnumerable().Reverse().ToList(), year);

        var suppliers = new[] { Say("Elevadores Exemplo", "Example Lifts"), Say("Limpezas Exemplo", "Example Cleaning"), Say("Energia Exemplo", "Example Energy"), Say("Seguros Exemplo", "Example Insurance") }.Select(name => new Supplier { Name = name }).ToList();
        db.AddRange(suppliers);
        await db.SaveChangesAsync();
        for (var month = new DateOnly(year, 1, 5); month <= clock.Today && month.Year == year; month = month.AddMonths(1))
        {
            // The newest invoice of each supplier is still waiting to be paid.
            db.ChangeTracker.Clear();
            MoneyAccount? paid = month.AddMonths(1) <= clock.Today ? MoneyAccount.Bank : null;
            await Expense(0, "6226", Say("Manutenção do elevador", "Lift maintenance"), 410m);
            await Expense(1, "6267", Say("Limpeza das escadas", "Cleaning the stairs"), 240m);
            await Expense(2, "6241", Say("Luz das partes comuns", "Electricity in common areas"), 86.40m + month.Month);

            Task Expense(int supplier, string account, string description, decimal amount) => ledger.AddExpense(new Expense
            {
                BuildingId = tiles.Id, SupplierId = suppliers[supplier].Id, Date = month, DueDate = month.AddDays(20), InvoiceNumber = $"FT {year}/{supplier + 1}{month.Month:00}",
                Account = account, Description = $"{description} {month:MM/yyyy}", Amount = amount,
            }, paid);
        }
        var meeting = new Assembly { BuildingId = tiles.Id, Date = clock.Today.AddDays(18), Time = new TimeOnly(20, 30), Place = Say("Átrio do edifício", "Building lobby"), NoticeSentOn = clock.Today };
        db.Add(meeting);
        db.AddRange(
            new AgendaItem { AssemblyId = meeting.Id, Position = 1, Title = Say("Aprovação das contas do ano anterior", "Approval of last year's accounts"), Majority = Majority.Simple },
            new AgendaItem { AssemblyId = meeting.Id, Position = 2, Title = Say("Pintura da fachada noutra cor", "Painting the facade another colour"), Majority = Majority.TwoThirds },
            new AgendaItem { AssemblyId = meeting.Id, Position = 3, Title = Say("Outros assuntos de interesse", "Any other business"), Majority = Majority.None });
        await db.SaveChangesAsync();
        await ledger.AddExpense(new Expense { BuildingId = tiles.Id, SupplierId = suppliers[3].Id, Date = new DateOnly(year, 1, 2), DueDate = new DateOnly(year, 1, 31), Account = "6263", Description = Say("Seguro do edifício", "Building insurance"), Amount = 980m }, MoneyAccount.Bank);

        Supplier[] painters = [new() { Name = Say("Pinturas Exemplo", "Example Painters") }, new() { Name = Say("Fachadas Exemplo", "Example Facades") }];
        db.AddRange(painters);
        var facade = new Work { BuildingId = tiles.Id, Title = Say("Pintura da fachada", "Painting the facade"), Kind = WorkKind.Extraordinary };
        var regulation = new Document { BuildingId = tiles.Id, Title = Say("Regulamento do condomínio", "Building rules"), Category = DocumentCategory.Regulation, Date = new DateOnly(year - 3, 1, 1), SharedWithOwners = true, FileName = Say("regulamento.txt", "rules.txt") };
        var text = System.Text.Encoding.UTF8.GetBytes(Say("Documento de exemplo.", "Example document."));
        regulation.Size = text.Length;
        db.AddRange(facade, regulation, new DocumentFile { DocumentId = regulation.Id, Content = text },
            new Quote { WorkId = facade.Id, SupplierId = painters[0].Id, Date = clock.Today.AddDays(-12), Amount = 18_450m, Note = Say("Inclui andaimes", "Includes scaffolding") },
            new Quote { WorkId = facade.Id, SupplierId = painters[1].Id, Date = clock.Today.AddDays(-9), Amount = 16_900m });

        var debtor = await (from c in db.Charges join u in db.Units on c.UnitId equals u.Id where u.BuildingId == tiles.Id && c.DueDate < clock.Today && !db.Allocations.Any(a => a.ChargeId == c.Id)
                            orderby c.DueDate select new { c.UnitId, c.PersonId, c.DueDate }).FirstOrDefaultAsync();
        if (debtor is not null)
        {
            var injunction = new LegalCase { BuildingId = tiles.Id, UnitId = debtor.UnitId, PersonId = debtor.PersonId, Kind = CaseKind.Injunction, Title = Say("Cobrança de quotas em atraso", "Collection of overdue fees"), Number = "0000/26.0YIPRT", Court = "Balcão Nacional de Injunções", StartedOn = debtor.DueDate.AddDays(1) };
            db.AddRange(injunction, new CaseEvent { LegalCaseId = injunction.Id, Date = injunction.StartedOn, Text = Say("Requerimento entregue.", "Request filed.") });
        }

        var shop = await db.Units.Where(u => u.BuildingId == tiles.Id && u.Label == "R/C Loja").Join(db.Ownerships.Where(o => o.To == null), u => u.Id, o => o.UnitId, (u, o) => (Guid?)o.PersonId).FirstOrDefaultAsync();
        var lamp = new Incident { BuildingId = tiles.Id, PersonId = shop, Title = Say("Porta da rua não fecha", "Front door does not close"), Description = Say("A mola está partida e a porta fica aberta à noite.", "The spring is broken and the door stays open at night."), ReportedOn = clock.Today.AddDays(-2) };
        var leak = new Incident { BuildingId = tiles.Id, Title = Say("Infiltração na garagem", "Water leak in the garage"), Status = IncidentStatus.InProgress, ReportedOn = clock.Today.AddDays(-20) };
        var lift = new MaintenanceTask { BuildingId = tiles.Id, Title = Say("Revisão do elevador", "Lift inspection"), SupplierId = suppliers[0].Id, EveryMonths = 1, NextOn = clock.Today.AddDays(6) };
        db.AddRange(lamp, leak, new IncidentNote { IncidentId = leak.Id, Date = clock.Today.AddDays(-18), Text = Say("Pedimos orçamento para a reparação.", "We have asked for a quote for the repair."), FromStaff = true },
            lift, new MaintenanceRecord { MaintenanceTaskId = lift.Id, DoneOn = lift.NextOn.AddMonths(-1), Note = Say("Sem problemas", "No problems") },
            new MaintenanceTask { BuildingId = tiles.Id, Title = Say("Revisão dos extintores", "Fire extinguisher inspection"), EveryMonths = 12, NextOn = clock.Today.AddDays(140) },
            new Announcement { BuildingId = tiles.Id, Title = Say("Limpeza das caleiras", "Cleaning the gutters"), Text = Say("Na próxima semana vamos limpar as caleiras.\nPor favor, feche as janelas do último andar.", "We will clean the gutters next week.\nPlease close the windows on the top floor."), PublishedOn = clock.Today.AddDays(-1), Until = clock.Today.AddDays(10) });

        // One owner is selling, and the policy is about to end.
        var selling = await db.Units.Where(u => u.BuildingId == tiles.Id).OrderBy(u => u.Label).FirstAsync();
        var seller = await db.Ownerships.SingleAsync(o => o.UnitId == selling.Id && o.To == null);
        db.Add(new DebtStatement { UnitId = selling.Id, PersonId = seller.PersonId, RequestedOn = clock.Today.AddDays(-6) });
        db.Add(new InsurancePolicy { BuildingId = tiles.Id, Coverage = Coverage.CommonParts, Insurer = Say("Seguros Exemplo", "Example Insurance"), Number = "EX-1001", InsuredAmount = 350_000m, Until = clock.Today.AddDays(20) });
        db.Add(new InsurancePolicy { BuildingId = tiles.Id, Coverage = Coverage.Unit, UnitId = selling.Id, Insurer = Say("Seguros Exemplo", "Example Insurance"), Number = "EX-1002", InsuredAmount = 90_000m, Until = clock.Today.AddDays(200) });
        await db.SaveChangesAsync();
    }

    private async Task<Building> AddBuilding(string name, string address, string city, decimal budget, (string Label, UnitType Type, int Permilage)[] units, List<Person> people, int year)
    {
        var building = new Building { Name = name, Address = address, PostalCode = "0000-000", City = city, Nif = "900000007", Iban = "PT50000000000000000000000" };
        // The zero account needs its own check digits to be a well-formed IBAN.
        building.Iban = Enumerable.Range(2, 97).Select(i => $"PT{i:00}{new string('0', 21)}").First(Domain.Identifiers.IsValidIban);
        db.Add(building);
        var created = units.Select(u => new Unit { BuildingId = building.Id, Label = u.Label, Type = u.Type, Permilage = u.Permilage, PaymentReference = BuildingEndpoints.NewReference() }).ToList();
        db.AddRange(created);
        for (var i = 0; i < created.Count; i++) db.Add(new Ownership { UnitId = created[i].Id, PersonId = people[i].Id, From = new DateOnly(year - 3, 1, 1) });
        await db.SaveChangesAsync();
        await ledger.ApproveBudget(building, year, 1, budget, 10m);
        await ledger.IssueQuotas(building);

        // Unit by unit: how many of the issued months are left unpaid.
        int[] behind = [0, 0, 5, 0, 1, 0, 2];
        for (var i = 0; i < created.Count; i++)
        {
            var unitId = created[i].Id;
            var months = (await db.Charges.Where(c => c.UnitId == unitId).ToListAsync()).GroupBy(c => c.Period).OrderBy(g => g.Key).ToList();
            var paid = months.Take(Math.Max(0, months.Count - behind[i])).ToList();
            foreach (var month in paid)
            {
                // Each save looks at everything still in memory, so finished records would make the next ones slower.
                db.ChangeTracker.Clear();
                var date = month.First().DueDate < clock.Today ? month.First().DueDate : clock.Today;
                await ledger.AddPayment(unitId, null, date, month.Sum(c => c.Amount), PaymentMethod.Transfer, null);
            }
            if (behind[i] == 2 && months.Count > paid.Count) await ledger.AddPayment(unitId, null, clock.Today, 50m, PaymentMethod.Cash, Say("Pagamento parcial", "Partial payment"));
        }
        return building;
    }

    private static string NewNif()
    {
        var digits = $"5{Random.Shared.Next(10_000_000):0000000}";
        return Enumerable.Range(0, 10).Select(check => digits + check).First(Domain.Identifiers.IsValidNif);
    }

    private async Task AddUser(AppUser user)
    {
        (user.UserName, user.CompanyId) = (user.Email, tenant.CompanyId!.Value);
        var result = await users.CreateAsync(user, Password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
