using HesabYar.App.Services;
using HesabYar.App.Views;

namespace HesabYar.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(Nav.Parties, typeof(PartyListPage));
        Routing.RegisterRoute(Nav.PartyEdit, typeof(PartyEditPage));
        Routing.RegisterRoute(Nav.PartyDetail, typeof(PartyDetailPage));
        Routing.RegisterRoute(Nav.DocEdit, typeof(DocumentEditPage));
        Routing.RegisterRoute(Nav.DocDetail, typeof(DocumentDetailPage));
        Routing.RegisterRoute(Nav.Image, typeof(ImageViewerPage));
        Routing.RegisterRoute(Nav.Reports, typeof(ReportsPage));
        Routing.RegisterRoute(Nav.Backup, typeof(BackupPage));
        Routing.RegisterRoute(Nav.Conflicts, typeof(ConflictsPage));
        Routing.RegisterRoute(Nav.Expenses, typeof(ExpenseListPage));
        Routing.RegisterRoute(Nav.ExpenseEdit, typeof(ExpenseEditPage));
        Routing.RegisterRoute(Nav.Settings, typeof(SettingsPage));
    }
}
