using Android.Content;

namespace HesabYar.App.Services;

public sealed partial class FileService
{
    public async partial Task<bool> SaveFileAsync(string sourcePath, string suggestedName, string mimeType)
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("برنامه آماده نیست.");

        var tcs = new TaskCompletionSource<Android.Net.Uri?>();
        MainActivity.PendingSave = tcs;

        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(mimeType);
        intent.PutExtra(Intent.ExtraTitle, suggestedName);
        activity.StartActivityForResult(intent, MainActivity.SaveRequestCode);

        var uri = await tcs.Task;
        MainActivity.PendingSave = null;
        if (uri == null) return false;

        await using var output = activity.ContentResolver!.OpenOutputStream(uri, "wt")
                                 ?? throw new IOException("فایل مقصد قابل نوشتن نیست.");
        await using var input = File.OpenRead(sourcePath);
        await input.CopyToAsync(output);
        await output.FlushAsync();
        return true;
    }
}
