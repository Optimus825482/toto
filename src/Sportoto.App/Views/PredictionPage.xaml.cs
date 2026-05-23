using Sportoto.App.ViewModels;

namespace Sportoto.App.Views;

public partial class PredictionPage : ContentPage
{
    private readonly PredictionViewModel _vm;
    private bool _loaded;

    public PredictionPage(PredictionViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (_loaded) return;
        _loaded = true;

        try
        {
            await _vm.LoadAsync();
        }
        catch (Exception ex)
        {
            _vm.StatusText = $"❌ OnAppearing: {ex.Message}";
        }
    }

    private void OnMatchSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is PredictionMatchItem item)
            _vm.SelectMatchCommand.Execute(item);
    }
}