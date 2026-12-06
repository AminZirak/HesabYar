
namespace HesabYar.App.Services;

/// <summary>
/// QuestPDF cannot see the fonts bundled with the app, so the Vazirmatn files from Resources\Fonts
/// are registered with it once. If the files are missing the PDF falls back to system fonts.
/// </summary>
public static class PdfFonts
{
    private static bool _done;

    public static async Task EnsureRegisteredAsync()
    {
        if (_done) return;
#if ANDROID
        _done = true; // Android draws PDFs with its own font loading (see AndroidPdfWriter)
        await Task.CompletedTask;
        return;
#endif
        foreach (var file in new[] { "Vazirmatn-Regular.ttf", "Vazirmatn-Bold.ttf" })
        {
            try
            {
                await using var stream = await FileSystem.OpenAppPackageFileAsync(file);
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                copy.Position = 0;
                QuestPDF.Drawing.FontManager.RegisterFontWithCustomName("Vazirmatn", copy);
            }
            catch
            {
                // font file not bundled: ignore, system fonts are used
            }
        }
        _done = true;
    }
}
