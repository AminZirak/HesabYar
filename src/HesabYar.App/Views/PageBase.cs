using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

/// <summary>Binds the page to its view model and (re)loads data every time the page appears.</summary>
public abstract class PageBase : ContentPage
{
    private readonly BaseViewModel _vm;

    protected PageBase(BaseViewModel vm)
    {
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _vm.HasAppeared = true;
        await _vm.RefreshAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.HasAppeared = false;
    }
}
