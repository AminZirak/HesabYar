using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

public partial class ExpenseEditPage : PageBase
{
    public ExpenseEditPage(ExpenseEditViewModel vm) : base(vm)
    {
        InitializeComponent();
    }
}
