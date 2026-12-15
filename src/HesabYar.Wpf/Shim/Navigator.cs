using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HesabYar.Wpf;

/// <summary>
/// Replaces MAUI's Shell: keeps a stack of view models; the main window shows the top one through a data template.
/// Going back refreshes the page underneath, exactly like a MAUI page "appearing" again.
/// </summary>
public sealed partial class Navigator : ObservableObject
{
    public static Navigator Instance { get; } = new();

    private static readonly Dictionary<string, Type> Routes = new()
    {
        [Nav.Parties] = typeof(PartyListViewModel),
        [Nav.PartyEdit] = typeof(PartyEditViewModel),
        [Nav.PartyDetail] = typeof(PartyDetailViewModel),
        [Nav.DocEdit] = typeof(DocumentEditViewModel),
        [Nav.DocDetail] = typeof(DocumentDetailViewModel),
        [Nav.Image] = typeof(ImageViewerViewModel),
        [Nav.Reports] = typeof(ReportsViewModel),
        [Nav.Backup] = typeof(BackupViewModel),
        [Nav.Conflicts] = typeof(ConflictsViewModel),
        [Nav.Expenses] = typeof(ExpenseListViewModel),
        [Nav.ExpenseEdit] = typeof(ExpenseEditViewModel),
        [Nav.Settings] = typeof(SettingsViewModel),
    };

    private readonly List<BaseViewModel> _stack = new();
    private BaseViewModel? _current;

    public BaseViewModel? Current
    {
        get => _current;
        private set
        {
            if (_current != null) _current.PropertyChanged -= OnCurrentChanged;
            SetProperty(ref _current, value);
            if (_current != null) _current.PropertyChanged += OnCurrentChanged;
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(ShowSettings));
        }
    }

    public string Title => Current?.Title ?? "";
    public bool CanGoBack => _stack.Count > 1;
    public bool ShowSettings => Current is not SettingsViewModel;

    private void OnCurrentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BaseViewModel.Title)) OnPropertyChanged(nameof(Title));
    }

    public void ShowRoot(BaseViewModel root)
    {
        _stack.Clear();
        _stack.Add(root);
        Current = root;
        root.HasAppeared = true;
        _ = root.RefreshAsync();
    }

    public void Push(string route, IDictionary<string, object> args)
    {
        if (!Routes.TryGetValue(route, out var type)) return;
        var vm = (BaseViewModel)App.Services.GetRequiredService(type);
        if (vm is IQueryAttributable q) q.ApplyQueryAttributes(args);

        if (Current != null) Current.HasAppeared = false;
        _stack.Add(vm);
        Current = vm;
        vm.HasAppeared = true;
        _ = vm.RefreshAsync();
    }

    public void Pop()
    {
        if (_stack.Count <= 1) return;
        _stack[_stack.Count - 1].HasAppeared = false;
        _stack.RemoveAt(_stack.Count - 1);
        var prev = _stack[_stack.Count - 1];
        Current = prev;
        prev.HasAppeared = true;
        _ = prev.RefreshAsync();
    }

    public void PopToRoot()
    {
        while (_stack.Count > 1)
        {
            _stack[_stack.Count - 1].HasAppeared = false;
            _stack.RemoveAt(_stack.Count - 1);
        }
        var root = _stack[0];
        Current = root;
        root.HasAppeared = true;
        _ = root.RefreshAsync();
    }

    [RelayCommand]
    private void Back() => Pop();

    [RelayCommand]
    private void OpenSettings()
    {
        if (Current is SettingsViewModel) return;
        Push(Nav.Settings, new Dictionary<string, object>());
    }
}
