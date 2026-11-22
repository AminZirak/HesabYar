using HesabYar.App.Services;
using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

/// <summary>
/// Base of every page: right-to-left layout, a centred title bar with a back button,
/// and binding to the view model (data is (re)loaded every time the page appears).
/// </summary>
public abstract class PageBase : ContentPage
{
    private readonly BaseViewModel _vm;

    protected PageBase(BaseViewModel vm)
    {
        _vm = vm;
        BindingContext = vm;

        // Persian: everything flows from right to left.
        FlowDirection = FlowDirection.RightToLeft;

        // Our own title bar replaces the platform's default back arrow and left-aligned title.
        Shell.SetBackButtonBehavior(this, new BackButtonBehavior { IsVisible = false });
        Shell.SetTitleView(this, BuildTitleBar());
    }

    /// <summary>The dashboard is the root page and has nothing to go back to.</summary>
    protected virtual bool ShowBackButton => true;

    /// <summary>The gear icon (top-left in the right-to-left layout) opens the settings page.</summary>
    protected virtual bool ShowSettingsButton => true;

    private View BuildTitleBar()
    {
        var title = new Label
        {
            FontSize = 18,
            FontFamily = "VazirBold",
            TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation
        };
        title.SetBinding(Label.TextProperty, new Binding(nameof(Title), source: this));

        // Equal-width side columns keep the title exactly in the middle.
        var bar = new Grid
        {
            FlowDirection = FlowDirection.RightToLeft,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(110)),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(new GridLength(110))
            }
        };
        bar.Add(title, 1);

        if (ShowBackButton)
        {
            var back = new Button
            {
                Text = "→  بازگشت",
                FontSize = 14,
                FontFamily = "Vazir",
                TextColor = Colors.White,
                BackgroundColor = Colors.Transparent,
                Padding = new Thickness(8, 0),
                MinimumHeightRequest = 36,
                HorizontalOptions = LayoutOptions.Start,
                VerticalOptions = LayoutOptions.Center,
                Command = new Command(async () => await Nav.BackAsync())
            };
            ToolTipProperties.SetText(back, "بازگشت (Esc)");
            bar.Add(back, 0);
        }

        if (ShowSettingsButton)
        {
            var gear = new Button
            {
                Text = "⚙",
                FontSize = 22,
                TextColor = Colors.White,
                BackgroundColor = Colors.Transparent,
                Padding = new Thickness(8, 0),
                MinimumHeightRequest = 36,
                MinimumWidthRequest = 44,
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Center,
                Command = new Command(async () => await Nav.GoAsync(Nav.Settings))
            };
            ToolTipProperties.SetText(gear, "تنظیمات");
            bar.Add(gear, 2);
        }
        return bar;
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
