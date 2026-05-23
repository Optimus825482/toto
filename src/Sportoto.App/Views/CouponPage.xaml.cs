using Sportoto.App.ViewModels;

namespace Sportoto.App.Views;

public partial class CouponPage : ContentPage
{
    private readonly CouponViewModel _vm;

    public CouponPage(CouponViewModel vm)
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
