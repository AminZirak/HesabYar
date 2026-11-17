using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace HesabYar.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    public const int SaveRequestCode = 7301;

    /// <summary>Completed by <see cref="OnActivityResult"/> when the user picks (or cancels) a save location.</summary>
    public static TaskCompletionSource<Android.Net.Uri?>? PendingSave { get; set; }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == SaveRequestCode)
            PendingSave?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
    }
}
