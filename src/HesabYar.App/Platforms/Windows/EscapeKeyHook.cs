using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace HesabYar.App.Services;

/// <summary>Windows: the Escape key goes back to the previous page.</summary>
internal static class EscapeKeyHook
{
    private static bool _hooked;

    public static void Attach(Microsoft.UI.Xaml.Window window)
    {
        void Hook()
        {
            if (_hooked || window.Content is not UIElement root) return;
            _hooked = true;
            // handledEventsToo: still works while a text box has the focus
            root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnKeyDown), true);
        }

        Hook();
        window.Activated += (_, _) => Hook();
    }

    private static void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != global::Windows.System.VirtualKey.Escape) return;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            var shell = Shell.Current;
            if (shell != null && shell.Navigation.NavigationStack.Count > 1)
                await shell.GoToAsync("..");
        });
    }
}
