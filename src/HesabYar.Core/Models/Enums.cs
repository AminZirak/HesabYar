using HesabYar.Core.Services;

namespace HesabYar.Core.Models;

/// <summary>Which half of the app: purchases (wholesalers) or sales (customers).</summary>
public enum PartySide
{
    Purchase = 1,
    Sales = 2
}

public enum PartyRoleType
{
    Wholesaler = 1,
    Customer = 2
}

public enum DocKind
{
    PurchaseInvoice = 1,
    SalesInvoice = 2,
    Payment = 3,
    Receipt = 4
}

public enum BalanceStatus
{
    Settled,
    WeOwe,
    OwedToUs
}

public static class ModelExtensions
{
    public static PartyRoleType Role(this PartySide side) =>
        side == PartySide.Purchase ? PartyRoleType.Wholesaler : PartyRoleType.Customer;

    public static PartySide Side(this DocKind kind) =>
        kind is DocKind.PurchaseInvoice or DocKind.Payment ? PartySide.Purchase : PartySide.Sales;

    public static bool IsInvoice(this DocKind kind) =>
        kind is DocKind.PurchaseInvoice or DocKind.SalesInvoice;

    public static DocKind InvoiceKind(this PartySide side) =>
        side == PartySide.Purchase ? DocKind.PurchaseInvoice : DocKind.SalesInvoice;

    public static DocKind PaymentKind(this PartySide side) =>
        side == PartySide.Purchase ? DocKind.Payment : DocKind.Receipt;

    public static string TableName(this DocKind kind) => kind switch
    {
        DocKind.PurchaseInvoice => "PurchaseInvoices",
        DocKind.SalesInvoice => "SalesInvoices",
        DocKind.Payment => "Payments",
        DocKind.Receipt => "Receipts",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>Column of the Attachments table that references this kind of document.</summary>
    public static string AttachmentColumn(this DocKind kind) => kind switch
    {
        DocKind.PurchaseInvoice => "PurchaseInvoiceId",
        DocKind.SalesInvoice => "SalesInvoiceId",
        DocKind.Payment => "PaymentId",
        DocKind.Receipt => "ReceiptId",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string Title(this DocKind kind) => kind switch
    {
        DocKind.PurchaseInvoice => "فاکتور خرید",
        DocKind.SalesInvoice => "فاکتور فروش",
        DocKind.Payment => "پرداخت",
        DocKind.Receipt => "دریافت",
        _ => ""
    };

    public static string PartyTitle(this PartySide side) =>
        side == PartySide.Purchase ? AppTerms.Wholesaler : AppTerms.Customer;

    public static string PartyTitlePlural(this PartySide side) =>
        side == PartySide.Purchase ? AppTerms.Wholesalers : AppTerms.Customers;

    public static string SideTitle(this PartySide side) =>
        side == PartySide.Purchase ? AppTerms.PurchaseName : AppTerms.SalesName;

    public static Type EntityType(this DocKind kind) => kind switch
    {
        DocKind.PurchaseInvoice => typeof(PurchaseInvoice),
        DocKind.SalesInvoice => typeof(SalesInvoice),
        DocKind.Payment => typeof(Payment),
        DocKind.Receipt => typeof(Receipt),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
