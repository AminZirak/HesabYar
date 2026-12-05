using SQLite;

namespace HesabYar.Core.Models;

/// <summary>
/// Common columns of every synchronisable record. Ids are GUID strings so records can be
/// matched across devices. Deletion is "soft" (IsDeleted) so that a deletion can be merged.
/// Revision is 1 for a record that was never edited and grows with each edit; the merge uses it
/// to tell "never touched here" apart from "edited on both devices".
/// </summary>
public abstract class BaseEntity
{
    [PrimaryKey]
    public string Id { get; set; } = Guid.NewGuid().ToString("D");

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int Revision { get; set; } = 1;
    public bool IsDeleted { get; set; }

    public void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        Revision++;
    }
}

[Table("Parties")]
public class Party : BaseEntity
{
    public string Name { get; set; } = "";
    public string? Mobile { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? NationalId { get; set; }
    public string? Notes { get; set; }
}

[Table("PartyRoles")]
public class PartyRole : BaseEntity
{
    public string PartyId { get; set; } = "";
    public PartyRoleType Role { get; set; }

    /// <summary>False = deactivated (kept because financial records exist).</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>Base of invoice / payment / receipt: a dated amount (whole Toman) with notes.</summary>
public abstract class FinancialDocument : BaseEntity
{
    public string PartyId { get; set; } = "";
    public DateTime Date { get; set; }

    /// <summary>Amount in Toman, stored as an integer to avoid floating point errors.</summary>
    public long Amount { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// Shared id of a linked receipt/payment pair: a customer's receipt that was paid into a wholesaler's
    /// account has a mirror payment in that wholesaler's account, and both carry the same LinkId.
    /// The receipt is the master; the mirror payment is maintained automatically.
    /// </summary>
    public string? LinkId { get; set; }
}

[Table("PurchaseInvoices")] public class PurchaseInvoice : FinancialDocument { }
[Table("SalesInvoices")] public class SalesInvoice : FinancialDocument { }
[Table("Payments")] public class Payment : FinancialDocument { }
[Table("Receipts")] public class Receipt : FinancialDocument { }

/// <summary>A business expense (rent, fuel, wages...). Amount is whole Toman.</summary>
[Table("Expenses")]
public class Expense : BaseEntity
{
    public string Title { get; set; } = "";
    public long Amount { get; set; }
    public DateTime Date { get; set; }
    public string? Notes { get; set; }
}

[Table("Attachments")]
public class Attachment : BaseEntity
{
    public string? PurchaseInvoiceId { get; set; }
    public string? SalesInvoiceId { get; set; }
    public string? PaymentId { get; set; }
    public string? ReceiptId { get; set; }

    /// <summary>File name inside the app's attachments folder (e.g. "3f2a...jpg").</summary>
    public string FileName { get; set; } = "";
    public string? OriginalName { get; set; }
    public long SizeBytes { get; set; }

    [Ignore]
    public DocKind OwnerKind =>
        PurchaseInvoiceId != null ? DocKind.PurchaseInvoice :
        SalesInvoiceId != null ? DocKind.SalesInvoice :
        PaymentId != null ? DocKind.Payment : DocKind.Receipt;

    [Ignore]
    public string OwnerId => PurchaseInvoiceId ?? SalesInvoiceId ?? PaymentId ?? ReceiptId ?? "";

    public void SetOwner(DocKind kind, string id)
    {
        PurchaseInvoiceId = SalesInvoiceId = PaymentId = ReceiptId = null;
        switch (kind)
        {
            case DocKind.PurchaseInvoice: PurchaseInvoiceId = id; break;
            case DocKind.SalesInvoice: SalesInvoiceId = id; break;
            case DocKind.Payment: PaymentId = id; break;
            case DocKind.Receipt: ReceiptId = id; break;
        }
    }
}

[Table("AppSettings")]
public class AppSetting
{
    [PrimaryKey]
    public string Key { get; set; } = "";
    public string? Value { get; set; }
}

/// <summary>A record that differs between this device and an imported backup; waits for a user decision.</summary>
[Table("MergeConflicts")]
public class MergeConflict
{
    [PrimaryKey]
    public string Id { get; set; } = Guid.NewGuid().ToString("D");
    public string EntityType { get; set; } = "";
    public string RecordId { get; set; } = "";
    public string IncomingJson { get; set; } = "";
    public DateTime DetectedAt { get; set; }
    public bool IsResolved { get; set; }
}
