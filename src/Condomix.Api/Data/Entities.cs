using Condomix.Domain;
using Microsoft.AspNetCore.Identity;

namespace Condomix.Api.Data;

public enum UserRole { Admin, Staff, Owner }

public class AppUser : IdentityUser<Guid>
{
    public Guid CompanyId { get; set; }
    public string FullName { get; set; } = "";
    public UserRole Role { get; set; }
    /// <summary>Set only for owners: the person whose units this account may see.</summary>
    public Guid? PersonId { get; set; }
}

/// <summary>Every business record belongs to one administration company.</summary>
public abstract class CompanyRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CompanyId { get; set; }
}

/// <summary>A financial record: it is added once and never changed or deleted.</summary>
public interface IAppendOnly;

public class Company
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    public string Nif { get; set; } = "";
    public int LastReceiptNumber { get; set; }
    /// <summary>Emails sent on the day EmailsOn, for the daily limit.</summary>
    public int EmailsSent { get; set; }
    public DateOnly? EmailsOn { get; set; }
}

public class Building : CompanyRecord
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string City { get; set; } = "";
    public string Nif { get; set; } = "";
    public string Iban { get; set; } = "";
    /// <summary>Day of the month when each quota is due.</summary>
    public int DueDay { get; set; } = 8;
    /// <summary>Hidden from the list and without new quotas. The money records stay, and it can be restored.</summary>
    public bool Archived { get; set; }
}

public enum UnitType { Apartment, Shop, Garage, Storage, Office, Other }

public class Unit : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public string Label { get; set; } = "";
    public UnitType Type { get; set; }
    public decimal Permilage { get; set; }
    /// <summary>What the owner writes in the bank transfer, so the payment can be recognised.</summary>
    public string PaymentReference { get; set; } = "";
}

public class Person : CompanyRecord
{
    public string Name { get; set; } = "";
    public string? Nif { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
}

/// <summary>Who owned a unit, and when. To is the first day the person no longer owns it.</summary>
public class Ownership : CompanyRecord
{
    public Guid UnitId { get; set; }
    public Guid PersonId { get; set; }
    public DateOnly From { get; set; }
    public DateOnly? To { get; set; }
}

public class Budget : CompanyRecord, IAppendOnly
{
    public Guid BuildingId { get; set; }
    public int Year { get; set; }
    /// <summary>First month this budget applies to. A revision starts later in the same year.</summary>
    public int FromMonth { get; set; } = 1;
    /// <summary>Always the amount for twelve months, even when the budget starts mid-year.</summary>
    public decimal AnnualAmount { get; set; }
    public decimal ReservePercent { get; set; }
    public DateTime ApprovedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A copy of each unit's share on the day the budget was approved.</summary>
public class BudgetShare : CompanyRecord, IAppendOnly
{
    public Guid BudgetId { get; set; }
    public Guid UnitId { get; set; }
    public decimal Permilage { get; set; }
    public decimal AnnualQuota { get; set; }
    public decimal AnnualReserve { get; set; }
}

public enum ChargeKind { Quota, Reserve, Extra, Interest, Penalty }

public class Charge : CompanyRecord, IAppendOnly
{
    public Guid UnitId { get; set; }
    /// <summary>The owner on the first day of the period. The debt stays with this person after a sale.</summary>
    public Guid PersonId { get; set; }
    public Guid? BudgetId { get; set; }
    public ChargeKind Kind { get; set; }
    public DateOnly Period { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>Negative only when this record cancels another charge.</summary>
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public Guid? ReversesChargeId { get; set; }
}

public enum PaymentMethod { Transfer, Cash, Cheque, DirectDebit }

public class Payment : CompanyRecord, IAppendOnly
{
    public Guid UnitId { get; set; }
    public Guid PersonId { get; set; }
    public int ReceiptNumber { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Negative only when this record cancels another payment.</summary>
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public string? Note { get; set; }
    public Guid? ReversesPaymentId { get; set; }
}

public class Allocation : CompanyRecord, IAppendOnly
{
    public Guid PaymentId { get; set; }
    public Guid ChargeId { get; set; }
    public decimal Amount { get; set; }
}

public class Expense : CompanyRecord, IAppendOnly
{
    public Guid BuildingId { get; set; }
    public Guid SupplierId { get; set; }
    /// <summary>The date on the invoice.</summary>
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public string? InvoiceNumber { get; set; }
    /// <summary>A cost account from the chart of accounts.</summary>
    public string Account { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public bool PaidFromReserve { get; set; }
    public Guid? ReversesExpenseId { get; set; }
}

public class Supplier : CompanyRecord
{
    public string Name { get; set; } = "";
    public string? Nif { get; set; }
    public string? Iban { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
}

/// <summary>Where a building keeps its money.</summary>
public enum MoneyAccount { Bank, Reserve, Cash }

/// <summary>Money paid to a supplier for one expense. An invoice can be paid in parts.</summary>
public class ExpensePayment : CompanyRecord, IAppendOnly
{
    public Guid ExpenseId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public MoneyAccount Account { get; set; }
    public Guid? ReversesExpensePaymentId { get; set; }
}

/// <summary>What the app cannot know by itself: opening balances, transfers, bank fees, interest.</summary>
public class ManualEntry : CompanyRecord, IAppendOnly
{
    public Guid BuildingId { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public Guid? ReversesManualEntryId { get; set; }
}

public class ManualLine : CompanyRecord, IAppendOnly
{
    public Guid ManualEntryId { get; set; }
    public string Account { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

/// <summary>The assembly approved these accounts, so nothing can be added to the year.</summary>
public class ClosedYear : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public int Year { get; set; }
}

/// <summary>When too few owners come, the law sets a second call for the week after. It can also be 30 minutes later.</summary>
public enum SecondCall { WeekLater, HalfHourLater }

/// <summary>An owners' meeting: first a draft, then the notice is sent, and at the end the minutes are closed.</summary>
public class Assembly : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly Time { get; set; }
    public string Place { get; set; } = "";
    public string? OnlineLink { get; set; }
    public SecondCall SecondCall { get; set; }
    public DateOnly? NoticeSentOn { get; set; }
    public bool HeldOnSecondCall { get; set; }
    public string? Chair { get; set; }
    /// <summary>The day the minutes were read and approved. Nothing about the meeting changes after it.</summary>
    public DateOnly? ClosedOn { get; set; }

    public DateOnly HeldOn => HeldOnSecondCall && SecondCall == SecondCall.WeekLater ? Date.AddDays(7) : Date;
}

public class AgendaItem : CompanyRecord
{
    public Guid AssemblyId { get; set; }
    public int Position { get; set; }
    public string Title { get; set; } = "";
    public Majority Majority { get; set; }
    /// <summary>What was discussed and decided, for the minutes.</summary>
    public string Notes { get; set; } = "";
}

public enum Presence { Absent, Present, Represented }

/// <summary>A copy of each unit's owner and share on the day of the meeting.</summary>
public class Attendance : CompanyRecord
{
    public Guid AssemblyId { get; set; }
    public Guid UnitId { get; set; }
    public Guid PersonId { get; set; }
    public decimal Permilage { get; set; }
    public Presence Presence { get; set; }
    public string? Representative { get; set; }
    /// <summary>The day an absent owner received the decisions.</summary>
    public DateOnly? InformedOn { get; set; }
}

/// <summary>A notice that went by email, only to owners who asked for it in an earlier meeting (Civil Code, art. 1432). They have to confirm it.</summary>
public class NoticeDelivery : CompanyRecord
{
    public Guid AssemblyId { get; set; }
    public Guid PersonId { get; set; }
    public DateOnly SentOn { get; set; }
    public DateOnly? ConfirmedOn { get; set; }
}

public class Vote : CompanyRecord
{
    public Guid AgendaItemId { get; set; }
    public Guid UnitId { get; set; }
    public VoteChoice Choice { get; set; }
}

/// <summary>The declaration of charges and debts that an owner needs to sell a unit (Civil Code, art. 1424-A).</summary>
public class DebtStatement : CompanyRecord
{
    public Guid UnitId { get; set; }
    public Guid PersonId { get; set; }
    public DateOnly RequestedOn { get; set; }
    public DateOnly? IssuedOn { get; set; }
    /// <summary>What the declaration said on the day it was issued. It stays the same when debts are paid later.</summary>
    public string? Content { get; set; }
}

public enum Coverage { WholeBuilding, CommonParts, Unit }

/// <summary>A fire insurance policy. It is mandatory for the units and for the common parts.</summary>
public class InsurancePolicy : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public Coverage Coverage { get; set; }
    public Guid? UnitId { get; set; }
    public string Insurer { get; set; } = "";
    public string Number { get; set; } = "";
    public decimal InsuredAmount { get; set; }
    public DateOnly Until { get; set; }
}

public enum DocumentCategory { Building, Regulation, Contract, Notification, Quote, Invoice, Other }

/// <summary>A document of the building. The administrator has to keep all of them (Civil Code, art. 1436).</summary>
public class Document : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public string Title { get; set; } = "";
    public DocumentCategory Category { get; set; }
    public DateOnly Date { get; set; }
    public bool SharedWithOwners { get; set; }
    public string FileName { get; set; } = "";
    public int Size { get; set; }
}

/// <summary>The content, apart from the document so that lists stay fast and the change log stays small.</summary>
public class DocumentFile : CompanyRecord
{
    public Guid DocumentId { get; set; }
    public byte[] Content { get; set; } = [];
}

public enum WorkKind { Ordinary, Extraordinary, Innovation }

/// <summary>Work on the building, with the quotes to compare before the owners decide.</summary>
public class Work : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public string Title { get; set; } = "";
    public WorkKind Kind { get; set; }
    /// <summary>The regulation or the owners decided that fewer than three quotes are enough.</summary>
    public bool FewerQuotesAllowed { get; set; }
}

public class Quote : CompanyRecord
{
    public Guid WorkId { get; set; }
    public Guid SupplierId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>With VAT.</summary>
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public Guid? DocumentId { get; set; }
    public bool Chosen { get; set; }
}

public enum CaseKind { Court, Injunction, Arbitration, Offence, Administrative }

/// <summary>A process with the building in it. The owners must be told when it starts and at least every six months (Civil Code, art. 1436).</summary>
public class LegalCase : CompanyRecord
{
    public Guid BuildingId { get; set; }
    /// <summary>Set together when the process is about someone's debt.</summary>
    public Guid? UnitId { get; set; }
    public Guid? PersonId { get; set; }
    public CaseKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string? Number { get; set; }
    public string? Court { get; set; }
    public DateOnly StartedOn { get; set; }
    public DateOnly? ClosedOn { get; set; }
    /// <summary>Judicial secrecy or confidential information: the owners do not see it.</summary>
    public bool Confidential { get; set; }
    public DateOnly? InformedOn { get; set; }
}

public class CaseEvent : CompanyRecord
{
    public Guid LegalCaseId { get; set; }
    public DateOnly Date { get; set; }
    public string Text { get; set; } = "";
}

public enum IncidentStatus { New, InProgress, Solved }

/// <summary>Something broken or wrong in the building, told by an owner or by the staff.</summary>
public class Incident : CompanyRecord
{
    public Guid BuildingId { get; set; }
    /// <summary>The owner who told it. Empty when the staff found it.</summary>
    public Guid? PersonId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public IncidentStatus Status { get; set; }
    public DateOnly ReportedOn { get; set; }
    public DateOnly? SolvedOn { get; set; }
    public Guid? DocumentId { get; set; }
}

public class IncidentNote : CompanyRecord
{
    public Guid IncidentId { get; set; }
    public DateOnly Date { get; set; }
    public string Text { get; set; } = "";
    public bool FromStaff { get; set; }
}

/// <summary>Something that has to be done again and again, such as the lift inspection.</summary>
public class MaintenanceTask : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public string Title { get; set; } = "";
    public Guid? SupplierId { get; set; }
    public int EveryMonths { get; set; }
    public DateOnly NextOn { get; set; }
    /// <summary>No longer needed. The history stays.</summary>
    public bool Stopped { get; set; }
}

public class MaintenanceRecord : CompanyRecord
{
    public Guid MaintenanceTaskId { get; set; }
    public DateOnly DoneOn { get; set; }
    public string? Note { get; set; }
    public Guid? DocumentId { get; set; }
}

/// <summary>A message to all owners of a building, on their first page.</summary>
public class Announcement : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public DateOnly PublishedOn { get; set; }
    public DateOnly? Until { get; set; }
}

public class BankTransaction : CompanyRecord
{
    public Guid BuildingId { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    /// <summary>Tells identical lines of one file apart, so importing the file again adds nothing.</summary>
    public int Occurrence { get; set; }
    public Guid? PaymentId { get; set; }
    public bool Ignored { get; set; }
}

public class AuditEntry : CompanyRecord, IAppendOnly
{
    public Guid? UserId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public Guid EntityId { get; set; }
    public string Changes { get; set; } = "{}";
}
