using HesabYar.App.Services;
using HesabYar.App.ViewModels;
using HesabYar.App.Views;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Services;
using Microsoft.Extensions.Logging;

namespace HesabYar.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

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

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
