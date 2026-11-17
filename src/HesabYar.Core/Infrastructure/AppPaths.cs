namespace HesabYar.Core.Infrastructure;

/// <summary>Where the app keeps its files. The MAUI app supplies its private data folder.</summary>
public interface IAppPaths
{
    string RootDirectory { get; }
    string DatabasePath { get; }
    string AttachmentsDirectory { get; }
    string TempDirectory { get; }
    string AutoBackupDirectory { get; }
    void EnsureDirectories();
}

public sealed class AppPaths : IAppPaths
{
    public AppPaths(string rootDirectory)
    {
        RootDirectory = rootDirectory;
    }

    public string RootDirectory { get; }
    public string DatabasePath => Path.Combine(RootDirectory, "hesabyar.db3");
    public string AttachmentsDirectory => Path.Combine(RootDirectory, "attachments");
    public string TempDirectory => Path.Combine(RootDirectory, "tmp");
    public string AutoBackupDirectory => Path.Combine(RootDirectory, "auto-backups");

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(AttachmentsDirectory);
        Directory.CreateDirectory(TempDirectory);
        Directory.CreateDirectory(AutoBackupDirectory);
    }
}

/// <summary>Error whose message is meant to be shown to the user as is.</summary>
public class UserException : Exception
{
    public UserException(string message) : base(message) { }
    public UserException(string message, Exception inner) : base(message, inner) { }
}
