using HesabYar.App.Services;
using HesabYar.App.ViewModels;
using HesabYar.App.Views;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.LifecycleEvents;

namespace HesabYar.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                // Files live in Resources\Fonts; the second argument is the name used as FontFamily in XAML.
                fonts.AddFont("Vazirmatn-Regular.ttf", "Vazir");
                fonts.AddFont("Vazirmatn-Bold.ttf", "VazirBold");
            });

        // ---- core (no UI dependencies) ----
        builder.Services.AddSingleton<IAppPaths>(_ => new AppPaths(FileSystem.AppDataDirectory));
        builder.Services.AddSingleton<Database>();
        builder.Services.AddSingleton<JalaliDateService>();
        builder.Services.AddSingleton<LedgerService>();
        builder.Services.AddSingleton<PartyService>();
        builder.Services.AddSingleton<DocumentService>();
        builder.Services.AddSingleton<ReportService>();
        builder.Services.AddSingleton<ExportService>();
        builder.Services.AddSingleton<BackupService>();
        builder.Services.AddSingleton<ConflictService>();
        builder.Services.AddSingleton<FileService>();
        builder.Services.AddSingleton<ExpenseService>();
        builder.Services.AddSingleton<SettingsService>();

        // ---- view models and pages ----
        builder.Services.AddTransient<DashboardViewModel>();
        builder.Services.AddTransient<DashboardPage>();
        builder.Services.AddTransient<PartyListViewModel>();
        builder.Services.AddTransient<PartyListPage>();
        builder.Services.AddTransient<PartyEditViewModel>();
        builder.Services.AddTransient<PartyEditPage>();
        builder.Services.AddTransient<PartyDetailViewModel>();
        builder.Services.AddTransient<PartyDetailPage>();
        builder.Services.AddTransient<DocumentEditViewModel>();
        builder.Services.AddTransient<DocumentEditPage>();
        builder.Services.AddTransient<DocumentDetailViewModel>();
        builder.Services.AddTransient<DocumentDetailPage>();
        builder.Services.AddTransient<ImageViewerViewModel>();
        builder.Services.AddTransient<ImageViewerPage>();
        builder.Services.AddTransient<ReportsViewModel>();
        builder.Services.AddTransient<ReportsPage>();
        builder.Services.AddTransient<BackupViewModel>();
        builder.Services.AddTransient<BackupPage>();
        builder.Services.AddTransient<ConflictsViewModel>();
        builder.Services.AddTransient<ConflictsPage>();
        builder.Services.AddTransient<ExpenseListViewModel>();
        builder.Services.AddTransient<ExpenseListPage>();
        builder.Services.AddTransient<ExpenseEditViewModel>();
        builder.Services.AddTransient<ExpenseEditPage>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<SettingsPage>();

        // Text boxes are drawn inside our own outlined border (see InputStyle), so remove the platform's own frame.
#if ANDROID
        // QuestPDF does not support Android, so PDFs are written with Android's own PDF engine
        HesabYar.Core.Services.ExportService.PdfWriterOverride = HesabYar.App.Platforms.Droid.AndroidPdfWriter.Write;
        EntryHandler.Mapper.AppendToMapping("NoChrome", (h, _) => h.PlatformView.Background = null);
        EditorHandler.Mapper.AppendToMapping("NoChrome", (h, _) => h.PlatformView.Background = null);
#elif WINDOWS
        EntryHandler.Mapper.AppendToMapping("NoChrome", (h, _) => RemoveWindowsChrome(h.PlatformView));
        EditorHandler.Mapper.AppendToMapping("NoChrome", (h, _) => RemoveWindowsChrome(h.PlatformView));
        builder.ConfigureLifecycleEvents(events => events.AddWindows(w => w.OnWindowCreated(win => EscapeKeyHook.Attach(win))));
#endif

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
#if WINDOWS
    private static void RemoveWindowsChrome(Microsoft.UI.Xaml.Controls.TextBox box)
    {
        var clear = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        box.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
        box.Background = clear;
        foreach (var key in new[]
                 {
                     "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                     "TextControlBackgroundDisabled", "TextControlBorderBrush", "TextControlBorderBrushPointerOver",
                     "TextControlBorderBrushFocused"
                 })
            box.Resources[key] = clear;
        var none = new Microsoft.UI.Xaml.Thickness(0);
        box.Resources["TextControlBorderThemeThickness"] = none;
        box.Resources["TextControlBorderThemeThicknessFocused"] = none;
    }
#endif
}
