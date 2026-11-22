using HesabYar.App.ViewModels;

namespace HesabYar.App.Views;

public partial class DashboardPage : PageBase
{
    private bool? _wide;

    public DashboardPage(DashboardViewModel vm) : base(vm)
    {
        InitializeComponent();
        SizeChanged += (_, _) => ArrangeBoxes();
    }

    protected override bool ShowBackButton => false;

    /// <summary>Two columns (2 x 2) when there is room, otherwise the four boxes stack in one column.</summary>
    private void ArrangeBoxes()
    {
        if (Width <= 0) return;
        var wide = Width >= 640;
        if (_wide == wide) return;
        _wide = wide;

        Boxes.ColumnDefinitions.Clear();
        Boxes.RowDefinitions.Clear();
        Boxes.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        View[] items = { PurchaseBox, SalesBox, ExpensesBox, ProfitBox };
        if (wide)
        {
            Boxes.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Boxes.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Boxes.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }
        else
        {
            for (var i = 0; i < 4; i++) Boxes.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }
        for (var i = 0; i < items.Length; i++)
        {
            Grid.SetRow(items[i], wide ? i / 2 : i);
            Grid.SetColumn(items[i], wide ? i % 2 : 0);
        }
    }
}
