using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

public partial class DocumentEditPage : PageBase
{
    public DocumentEditPage(DocumentEditViewModel vm) : base(vm)
    {
        InitializeComponent();
    }

    // tapping the caption toggles the check box as well
    private void OnLinkCaptionTapped(object? sender, TappedEventArgs e)
    {
        if (BindingContext is DocumentEditViewModel vm) vm.IsLinked = !vm.IsLinked;
    }
}
