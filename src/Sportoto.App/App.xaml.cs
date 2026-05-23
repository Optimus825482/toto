namespace Sportoto.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new AppShell())
        {
            Title = "Sportoto Tahmin Sistemi",
            Width = 1280,
            Height = 800,
        };
    }
}
