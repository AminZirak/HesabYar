using CommunityToolkit.Mvvm.ComponentModel;
using HesabYar.App.Services;
using HesabYar.Core.Data;

namespace HesabYar.App.ViewModels;

public abstract partial class BaseViewModel : ObservableObject
{
    protected readonly Database Db;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    protected BaseViewModel(Database db)
    {
        Db = db;
    }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _title = "";

    /// <summary>Set by the page once it is on screen; query parameters that arrive later trigger a reload.</summary>
    public bool HasAppeared { get; set; }

    /// <summary>Runs an action with the busy flag and shows errors in a dialog instead of crashing.</summary>
    protected async Task RunAsync(Func<Task> action)
    {
        try
        {
            IsBusy = true;
            await action();
        }
        catch (Exception ex)
        {
            await Dialogs.ErrorAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Called by the page on appearing and after parameters change. Serialised so loads never overlap.</summary>
    public async Task RefreshAsync()
    {
        await _loadLock.WaitAsync();
        try
        {
            await Db.InitializeAsync();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await Dialogs.ErrorAsync(ex);
        }
        finally
        {
            _loadLock.Release();
        }
    }

    protected abstract Task LoadAsync();

    protected void ReloadIfVisible()
    {
        if (HasAppeared) _ = RefreshAsync();
    }
}
