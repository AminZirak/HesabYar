using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

public partial class SettingsPage : PageBase
{
    public SettingsPage(SettingsViewModel vm) : base(vm)
    {
        InitializeComponent();
    }

    protected override bool ShowSettingsButton => false;
}
