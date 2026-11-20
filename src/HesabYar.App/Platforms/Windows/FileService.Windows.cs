using Windows.Storage;
using Windows.Storage.Pickers;

namespace HesabYar.App.Services;

public sealed partial class FileService
{
    public async partial Task<bool> SaveFileAsync(string sourcePath, string suggestedName, string mimeType)
    {
        var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window
                     ?? throw new InvalidOperationException("پنجره برنامه آماده نیست.");
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);

        var ext = Path.GetExtension(suggestedName);
        var picker = new FileSavePicker
        {
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedName),
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeChoices.Add(ext.TrimStart('.').ToUpperInvariant() + " file", new List<string> { ext });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        StorageFile? file = await picker.PickSaveFileAsync();
        if (file == null) return false;

        await using var input = File.OpenRead(sourcePath);
        await using var output = await file.OpenStreamForWriteAsync();
        output.SetLength(0);
        await input.CopyToAsync(output);
        await output.FlushAsync();
        return true;
    }
}
