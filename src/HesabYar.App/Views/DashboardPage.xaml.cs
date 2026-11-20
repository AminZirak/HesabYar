using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

public partial class DashboardPage : PageBase
{
    public DashboardPage(DashboardViewModel vm) : base(vm)
    {
        InitializeComponent();
    }

    protected override bool ShowBackButton => false;
}
