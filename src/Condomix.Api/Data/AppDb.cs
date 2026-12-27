using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Condomix.Api.Data;

public class AppDb(DbContextOptions<AppDb> options, Tenant tenant) : IdentityUserContext<AppUser, Guid>(options), IDataProtectionKeyContext
{
    /// <summary>Kept in the database so people stay signed in when the free host restarts.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Person> People => Set<Person>();
    public DbSet<Ownership> Ownerships => Set<Ownership>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<BudgetShare> BudgetShares => Set<BudgetShare>();
    public DbSet<Charge> Charges => Set<Charge>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Allocation> Allocations => Set<Allocation>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<ExpensePayment> ExpensePayments => Set<ExpensePayment>();
    public DbSet<ManualEntry> ManualEntries => Set<ManualEntry>();
    public DbSet<ManualLine> ManualLines => Set<ManualLine>();
    public DbSet<ClosedYear> ClosedYears => Set<ClosedYear>();
    public DbSet<Assembly> Assemblies => Set<Assembly>();
    public DbSet<AgendaItem> AgendaItems => Set<AgendaItem>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<NoticeDelivery> NoticeDeliveries => Set<NoticeDelivery>();
    public DbSet<Vote> Votes => Set<Vote>();
    public DbSet<DebtStatement> DebtStatements => Set<DebtStatement>();
    public DbSet<InsurancePolicy> InsurancePolicies => Set<InsurancePolicy>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentFile> DocumentFiles => Set<DocumentFile>();
    public DbSet<Work> Works => Set<Work>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<LegalCase> LegalCases => Set<LegalCase>();
    public DbSet<CaseEvent> CaseEvents => Set<CaseEvent>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<IncidentNote> IncidentNotes => Set<IncidentNote>();
    public DbSet<MaintenanceTask> MaintenanceTasks => Set<MaintenanceTask>();
    public DbSet<MaintenanceRecord> MaintenanceRecords => Set<MaintenanceRecord>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public Guid? CurrentCompanyId => tenant.CompanyId;

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(12, 2);
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AppUser>(e =>
        {
            e.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Company>().WithMany().HasForeignKey(u => u.CompanyId);
            // One account per owner record.
            e.HasIndex(u => u.PersonId).IsUnique();
        });
        builder.Entity<Company>().HasQueryFilter(c => c.Id == CurrentCompanyId);
        builder.Entity<Company>().HasIndex(c => c.Nif).IsUnique();

        // Links carry the company too, so a record can never point at another company's data.
        Link<Unit, Building>(builder, u => new { u.CompanyId, u.BuildingId });
        Link<Ownership, Unit>(builder, o => new { o.CompanyId, o.UnitId });
        Link<Ownership, Person>(builder, o => new { o.CompanyId, o.PersonId });
        Link<Budget, Building>(builder, b => new { b.CompanyId, b.BuildingId });
        Link<BudgetShare, Budget>(builder, s => new { s.CompanyId, s.BudgetId });
        Link<BudgetShare, Unit>(builder, s => new { s.CompanyId, s.UnitId });
        Link<Charge, Unit>(builder, c => new { c.CompanyId, c.UnitId });
        Link<Charge, Person>(builder, c => new { c.CompanyId, c.PersonId });
        Link<Charge, Budget>(builder, c => new { c.CompanyId, c.BudgetId });
        Link<Payment, Unit>(builder, p => new { p.CompanyId, p.UnitId });
        Link<Payment, Person>(builder, p => new { p.CompanyId, p.PersonId });
        Link<Payment, Payment>(builder, p => new { p.CompanyId, p.ReversesPaymentId });
        Link<Allocation, Payment>(builder, a => new { a.CompanyId, a.PaymentId });
        Link<Allocation, Charge>(builder, a => new { a.CompanyId, a.ChargeId });
        Link<Expense, Building>(builder, x => new { x.CompanyId, x.BuildingId });
        Link<Expense, Expense>(builder, x => new { x.CompanyId, x.ReversesExpenseId });
        Link<Expense, Supplier>(builder, x => new { x.CompanyId, x.SupplierId });
        Link<ExpensePayment, Expense>(builder, p => new { p.CompanyId, p.ExpenseId });
        Link<ExpensePayment, ExpensePayment>(builder, p => new { p.CompanyId, p.ReversesExpensePaymentId });
        Link<ManualEntry, Building>(builder, m => new { m.CompanyId, m.BuildingId });
        Link<ManualEntry, ManualEntry>(builder, m => new { m.CompanyId, m.ReversesManualEntryId });
        Link<ManualLine, ManualEntry>(builder, l => new { l.CompanyId, l.ManualEntryId });
        Link<ClosedYear, Building>(builder, c => new { c.CompanyId, c.BuildingId });
        Link<Assembly, Building>(builder, a => new { a.CompanyId, a.BuildingId });
        Link<AgendaItem, Assembly>(builder, i => new { i.CompanyId, i.AssemblyId });
        Link<Attendance, Assembly>(builder, a => new { a.CompanyId, a.AssemblyId });
        Link<Attendance, Unit>(builder, a => new { a.CompanyId, a.UnitId });
        Link<Attendance, Person>(builder, a => new { a.CompanyId, a.PersonId });
        Link<NoticeDelivery, Assembly>(builder, d => new { d.CompanyId, d.AssemblyId });
        Link<NoticeDelivery, Person>(builder, d => new { d.CompanyId, d.PersonId });
        Link<Vote, AgendaItem>(builder, v => new { v.CompanyId, v.AgendaItemId });
        Link<Vote, Unit>(builder, v => new { v.CompanyId, v.UnitId });
        Link<DebtStatement, Unit>(builder, s => new { s.CompanyId, s.UnitId });
        Link<DebtStatement, Person>(builder, s => new { s.CompanyId, s.PersonId });
        Link<InsurancePolicy, Building>(builder, p => new { p.CompanyId, p.BuildingId });
        Link<InsurancePolicy, Unit>(builder, p => new { p.CompanyId, p.UnitId });
        Link<Document, Building>(builder, d => new { d.CompanyId, d.BuildingId });
        Link<DocumentFile, Document>(builder, f => new { f.CompanyId, f.DocumentId });
        Link<Work, Building>(builder, w => new { w.CompanyId, w.BuildingId });
        Link<Quote, Work>(builder, q => new { q.CompanyId, q.WorkId });
        Link<Quote, Supplier>(builder, q => new { q.CompanyId, q.SupplierId });
        Link<Quote, Document>(builder, q => new { q.CompanyId, q.DocumentId });
        Link<LegalCase, Building>(builder, c => new { c.CompanyId, c.BuildingId });
        Link<LegalCase, Unit>(builder, c => new { c.CompanyId, c.UnitId });
        Link<LegalCase, Person>(builder, c => new { c.CompanyId, c.PersonId });
        Link<CaseEvent, LegalCase>(builder, e => new { e.CompanyId, e.LegalCaseId });
        Link<Charge, Charge>(builder, c => new { c.CompanyId, c.ReversesChargeId });
        Link<Incident, Building>(builder, i => new { i.CompanyId, i.BuildingId });
        Link<Incident, Person>(builder, i => new { i.CompanyId, i.PersonId });
        Link<Incident, Document>(builder, i => new { i.CompanyId, i.DocumentId });
        Link<IncidentNote, Incident>(builder, n => new { n.CompanyId, n.IncidentId });
        Link<MaintenanceTask, Building>(builder, t => new { t.CompanyId, t.BuildingId });
        Link<MaintenanceTask, Supplier>(builder, t => new { t.CompanyId, t.SupplierId });
        Link<MaintenanceRecord, MaintenanceTask>(builder, x => new { x.CompanyId, x.MaintenanceTaskId });
        Link<MaintenanceRecord, Document>(builder, x => new { x.CompanyId, x.DocumentId });
        Link<Announcement, Building>(builder, a => new { a.CompanyId, a.BuildingId });
        Link<BankTransaction, Building>(builder, t => new { t.CompanyId, t.BuildingId });
        Link<BankTransaction, Payment>(builder, t => new { t.CompanyId, t.PaymentId });

        builder.Entity<Unit>(e =>
        {
            e.Property(u => u.Permilage).HasPrecision(7, 3);
            e.HasIndex(u => new { u.BuildingId, u.Label }).IsUnique();
            e.HasIndex(u => new { u.CompanyId, u.PaymentReference }).IsUnique();
        });
        builder.Entity<BudgetShare>().Property(s => s.Permilage).HasPrecision(7, 3);
        builder.Entity<Budget>().Property(b => b.ReservePercent).HasPrecision(5, 2);
        builder.Entity<Budget>().HasIndex(b => new { b.BuildingId, b.Year, b.FromMonth }).IsUnique();
        // One open ownership per unit, one quota per month: the database refuses duplicates.
        builder.Entity<Ownership>().HasIndex(o => o.UnitId).IsUnique().HasFilter("\"To\" IS NULL");
        builder.Entity<Charge>().HasIndex(c => new { c.UnitId, c.Kind, c.Period }).IsUnique().HasFilter("\"BudgetId\" IS NOT NULL");
        builder.Entity<Payment>().HasIndex(p => new { p.CompanyId, p.ReceiptNumber }).IsUnique();
        builder.Entity<Payment>().HasIndex(p => p.ReversesPaymentId).IsUnique();
        builder.Entity<Charge>().HasIndex(c => c.ReversesChargeId).IsUnique();
        builder.Entity<Expense>().HasIndex(x => x.ReversesExpenseId).IsUnique();
        builder.Entity<ExpensePayment>().HasIndex(p => p.ReversesExpensePaymentId).IsUnique();
        builder.Entity<ManualEntry>().HasIndex(m => m.ReversesManualEntryId).IsUnique();
        builder.Entity<ClosedYear>().HasIndex(c => new { c.BuildingId, c.Year }).IsUnique();
        builder.Entity<Attendance>().Property(a => a.Permilage).HasPrecision(7, 3);
        builder.Entity<Attendance>().HasIndex(a => new { a.AssemblyId, a.UnitId }).IsUnique();
        builder.Entity<NoticeDelivery>().HasIndex(d => new { d.AssemblyId, d.PersonId }).IsUnique();
        builder.Entity<Vote>().HasIndex(v => new { v.AgendaItemId, v.UnitId }).IsUnique();
        builder.Entity<DebtStatement>().Property(s => s.Content).HasColumnType("jsonb");
        // One open request per unit, so asking twice does not start two deadlines.
        builder.Entity<DebtStatement>().HasIndex(s => s.UnitId).IsUnique().HasFilter("\"IssuedOn\" IS NULL");
        builder.Entity<DocumentFile>().HasIndex(f => f.DocumentId).IsUnique();
        // The law asks for quotes from different companies.
        builder.Entity<Quote>().HasIndex(q => new { q.WorkId, q.SupplierId }).IsUnique();
        builder.Entity<Quote>().HasIndex(q => q.WorkId).IsUnique().HasFilter("\"Chosen\"").HasDatabaseName("IX_Quotes_Chosen");
        builder.Entity<BankTransaction>().HasIndex(t => new { t.BuildingId, t.Date, t.Description, t.Amount, t.Occurrence }).IsUnique();
        builder.Entity<AuditEntry>().Property(a => a.Changes).HasColumnType("jsonb");
        builder.Entity<AuditEntry>().HasIndex(a => new { a.CompanyId, a.At });

        foreach (var type in builder.Model.GetEntityTypes().Select(t => t.ClrType).Where(typeof(CompanyRecord).IsAssignableFrom).ToList())
        {
            var record = Expression.Parameter(type);
            var filter = Expression.Equal(
                Expression.Convert(Expression.Property(record, nameof(CompanyRecord.CompanyId)), typeof(Guid?)),
                Expression.Property(Expression.Constant(this), nameof(CurrentCompanyId)));
            builder.Entity(type).HasQueryFilter(Expression.Lambda(filter, record));
            builder.Entity(type).HasOne(typeof(Company)).WithMany().HasForeignKey(nameof(CompanyRecord.CompanyId)).OnDelete(DeleteBehavior.Restrict);
        }
    }

    private static void Link<TFrom, TTo>(ModelBuilder builder, Expression<Func<TFrom, object?>> key)
        where TFrom : CompanyRecord where TTo : CompanyRecord =>
        builder.Entity<TFrom>().HasOne<TTo>().WithMany().HasForeignKey(key)
            .HasPrincipalKey(t => new { t.CompanyId, t.Id }).OnDelete(DeleteBehavior.Restrict);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        PrepareChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    private void PrepareChanges()
    {
        var entries = ChangeTracker.Entries<CompanyRecord>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && e.Entity is not AuditEntry).ToList();
        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added)
                entry.Entity.CompanyId = tenant.CompanyId ?? throw new InvalidOperationException("No company in this request.");
            else if (entry.Entity is IAppendOnly)
                throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} records cannot be changed.");

            var changes = entry.Properties.Where(p => (entry.State != EntityState.Modified || p.IsModified) && p.Metadata.ClrType != typeof(byte[]))
                .ToDictionary(p => p.Metadata.Name, p => entry.State == EntityState.Modified
                    ? new { before = p.OriginalValue, after = p.CurrentValue }
                    : p.CurrentValue);
            AuditEntries.Add(new AuditEntry
            {
                CompanyId = entry.Entity.CompanyId,
                UserId = tenant.UserId,
                Action = entry.State.ToString(),
                Entity = entry.Metadata.ClrType.Name,
                EntityId = entry.Entity.Id,
                Changes = JsonSerializer.Serialize(changes),
            });
        }
    }
}
