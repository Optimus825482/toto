using Sportoto.App.ViewModels;

namespace Sportoto.App.Views;

public partial class MatchListPage : ContentPage
{
    private readonly MatchListViewModel _vm;

    public MatchListPage(MatchListViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadMatchesCommand.ExecuteAsync(null);
    }
}
