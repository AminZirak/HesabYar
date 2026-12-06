using HesabYar.Core.Services;

namespace HesabYar.App.Services;

/// <summary>"Full delete" of a person: shows exactly what will go, asks twice, takes a safety backup, then deletes.</summary>
public static class PartyPurgeFlow
{
    /// <returns>True when the person was deleted.</returns>
    public static async Task<bool> RunAsync(DocumentService docs, BackupService backup, string partyId)
    {
        var p = await docs.GetPurgePreviewAsync(partyId);

        var msg = $"با «حذف کلی»، «{p.PartyName}» و همه اطلاعات او برای همیشه پاک می‌شود:\n" +
                  $"• {TextTools.FormatInt(p.InvoiceCount)} فاکتور (خرید و فروش)\n" +
                  $"• {TextTools.FormatInt(p.PaymentCount)} پرداخت/دریافت\n" +
                  $"• {TextTools.FormatInt(p.AttachmentCount)} تصویر پیوست\n" +
                  "• خود شخص در همه بخش‌ها (خرید و فروش) و تمام حساب‌های او";
        if (p.LinkedOtherCount > 0)
            msg += $"\n\nهمچنین {TextTools.FormatInt(p.LinkedOtherCount)} سند واریز مستقیم مرتبط در حساب «{string.Join("، ", p.LinkedOtherNames)}» هم حذف می‌شود و مانده حساب آن‌ها تغییر می‌کند.";
        msg += "\n\nاین کار بعد از انجام قابل بازگشت نیست (فقط از پشتیبانی که الان به‌طور خودکار گرفته می‌شود).";

        if (!await Dialogs.ConfirmAsync("هشدار: حذف کلی", msg, "ادامه")) return false;
        if (!await Dialogs.ConfirmAsync("تأیید نهایی", $"آیا مطمئن هستید که همه اطلاعات «{p.PartyName}» پاک شود؟", "بله، همه را حذف کن")) return false;

        await backup.CreateAutoBackupAsync("before-delete");
        await docs.PurgePartyAsync(partyId);
        Toast.Show("حذف کلی با موفقیت انجام شد.");
        return true;
    }
}
