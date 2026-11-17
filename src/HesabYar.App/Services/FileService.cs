using HesabYar.Core.Services;

namespace HesabYar.App.Services;

/// <summary>Picking images / backup files and saving exported files. Saving is platform specific.</summary>
public sealed partial class FileService
{
    public async Task<List<NewAttachment>> PickImagesAsync()
    {
        var results = await FilePicker.Default.PickMultipleAsync(new PickOptions
        {
            PickerTitle = "انتخاب تصویر",
            FileTypes = FilePickerFileType.Images
        });
        var list = new List<NewAttachment>();
        if (results == null) return list;
        foreach (var r in results)
            list.Add(await CopyToCacheAsync(r));
        return list;
    }

    public async Task<NewAttachment?> TakePhotoAsync()
    {
        if (!MediaPicker.Default.IsCaptureSupported) return null;
        var photo = await MediaPicker.Default.CapturePhotoAsync();
        return photo == null ? null : await CopyToCacheAsync(photo);
    }

    public bool CanTakePhoto => MediaPicker.Default.IsCaptureSupported;

    /// <summary>Lets the user choose a backup (.zip) file; returns a readable local copy.</summary>
    public async Task<string?> PickBackupFileAsync()
    {
        var zipType = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            { DevicePlatform.Android, new[] { "application/zip", "application/x-zip-compressed", "application/octet-stream" } },
            { DevicePlatform.WinUI, new[] { ".zip" } }
        });
        var r = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "انتخاب فایل پشتیبان", FileTypes = zipType });
        if (r == null) return null;
        return (await CopyToCacheAsync(r)).SourcePath;
    }

    private static async Task<NewAttachment> CopyToCacheAsync(FileResult r)
    {
        var dir = Path.Combine(FileSystem.CacheDirectory, "picked");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, Guid.NewGuid().ToString("N") + Path.GetExtension(r.FileName));
        await using (var src = await r.OpenReadAsync())
        await using (var dst = File.Create(dest))
            await src.CopyToAsync(dst);
        return new NewAttachment { SourcePath = dest, OriginalName = r.FileName };
    }

    public static void TryDelete(string? path)
    {
        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
    }

    /// <summary>Asks the user where to save <paramref name="sourcePath"/>. Returns false if cancelled.</summary>
    public partial Task<bool> SaveFileAsync(string sourcePath, string suggestedName, string mimeType);

    public static string NewTempPath(string fileName)
    {
        var dir = Path.Combine(FileSystem.CacheDirectory, "out");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }
}
