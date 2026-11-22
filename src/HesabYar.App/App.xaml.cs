using HesabYar.Core.Data;

namespace HesabYar.App;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "حساب‌یار" };
        return window;
    }

    protected override async void OnStart()
    {
        base.OnStart();
        try
        {
            await _services.GetRequiredService<Database>().InitializeAsync();
            await _services.GetRequiredService<HesabYar.Core.Services.SettingsService>().LoadAsync();
        }
        catch (Exception ex)
        {
            if (Shell.Current != null)
                await Shell.Current.DisplayAlert("خطا", "باز کردن پایگاه داده ممکن نشد:\n" + ex.Message, "باشه");
        }
    }
}
