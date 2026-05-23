using Sportoto.App.ViewModels;

namespace Sportoto.App.Views;

public partial class BacktestPage : ContentPage
{
    private readonly BacktestViewModel _vm;

    public BacktestPage(BacktestViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadCommand.ExecuteAsync(null);
    }
}
