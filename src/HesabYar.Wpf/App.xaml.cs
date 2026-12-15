using System.Threading;
using System.Windows;
using HesabYar.App.ViewModels;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace HesabYar.Wpf;

public partial class App : Application
{
    private Mutex? _single;

    public static IServiceProvider Services { get; private set; } = null!;

    /// <summary>All data (database, images, automatic backups) lives in this folder.</summary>
    public static string DataDirectory { get; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HesabYar");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _single = new Mutex(true, @"Local\HesabYar.Wpf.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("برنامه حساب‌یار از قبل باز است.", "حساب‌یار", MessageBoxButton.OK, MessageBoxImage.Information,
                MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            try { HesabYar.App.Services.Dialogs.ErrorAsync(args.Exception); }
            catch { MessageBox.Show(args.Exception.Message, "خطا"); }
        };

        try
        {
            Services = BuildServices();
            var db = Services.GetRequiredService<Database>();
            await db.InitializeAsync();
            await Services.GetRequiredService<SettingsService>().LoadAsync();

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            Navigator.Instance.ShowRoot(Services.GetRequiredService<DashboardViewModel>());
        }
        catch (Exception ex)
        {
            MessageBox.Show("برنامه نتوانست شروع شود:\n" + ex.Message, "حساب‌یار", MessageBoxButton.OK, MessageBoxImage.Error,
                MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            Shutdown();
        }
    }

    private static IServiceProvider BuildServices()
    {
        var s = new ServiceCollection();
        var paths = new AppPaths(DataDirectory);
        paths.EnsureDirectories();
        s.AddSingleton<IAppPaths>(paths);
        s.AddSingleton<Database>();
        s.AddSingleton<JalaliDateService>();
        s.AddSingleton<LedgerService>();
        s.AddSingleton<PartyService>();
        s.AddSingleton<DocumentService>();
        s.AddSingleton<ReportService>();
        s.AddSingleton<ExportService>();
        s.AddSingleton<BackupService>();
        s.AddSingleton<ConflictService>();
        s.AddSingleton<HesabYar.App.Services.FileService>();
        s.AddSingleton<ExpenseService>();
        s.AddSingleton<SettingsService>();

        s.AddTransient<DashboardViewModel>();
        s.AddTransient<PartyListViewModel>();
        s.AddTransient<PartyEditViewModel>();
        s.AddTransient<PartyDetailViewModel>();
        s.AddTransient<DocumentEditViewModel>();
        s.AddTransient<DocumentDetailViewModel>();
        s.AddTransient<ImageViewerViewModel>();
        s.AddTransient<ReportsViewModel>();
        s.AddTransient<BackupViewModel>();
        s.AddTransient<ConflictsViewModel>();
        s.AddTransient<ExpenseListViewModel>();
        s.AddTransient<ExpenseEditViewModel>();
        s.AddTransient<SettingsViewModel>();
        return s.BuildServiceProvider();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _single?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
