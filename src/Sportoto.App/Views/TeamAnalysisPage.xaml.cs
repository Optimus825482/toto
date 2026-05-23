using Sportoto.App.ViewModels;

namespace Sportoto.App.Views;

public partial class TeamAnalysisPage : ContentPage
{
    private readonly TeamAnalysisViewModel _vm;

    public TeamAnalysisPage(TeamAnalysisViewModel vm)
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
