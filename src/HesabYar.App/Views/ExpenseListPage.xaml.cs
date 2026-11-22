using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

public partial class ExpenseListPage : PageBase
{
    public ExpenseListPage(ExpenseListViewModel vm) : base(vm)
    {
        InitializeComponent();
    }
}
