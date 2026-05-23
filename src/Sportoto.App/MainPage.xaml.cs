using Sportoto.Core.Interfaces;

namespace Sportoto.App;

public partial class MainPage : ContentPage
{
    private readonly ITeamRepository _teamRepo;

    public MainPage(ITeamRepository teamRepo)
    {
        InitializeComponent();
        _teamRepo = teamRepo;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await CheckDatabaseStatus();
    }

    private async Task CheckDatabaseStatus()
    {
        try
        {
            var teams = await _teamRepo.GetAllAsync();
            StatusLabel.Text = $"✓ Veritabanı hazır. {teams.Count} takım kayıtlı.";
            StatusLabel.TextColor = Color.FromArgb("#4ecca3");
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"✗ Bağlantı hatası: {ex.Message}";
            StatusLabel.TextColor = Color.FromArgb("#e94560");
        }
    }

    private async void OnTestConnectionClicked(object? sender, EventArgs e)
    {
        LoadingIndicator.IsVisible = true;
        LoadingIndicator.IsRunning = true;
        StatusLabel.Text = "Test ediliyor...";

        try
        {
            var count = (await _teamRepo.GetAllAsync()).Count;
            StatusLabel.Text = $"✓ Bağlantı başarılı! Veritabanında {count} takım var.";
            StatusLabel.TextColor = Color.FromArgb("#4ecca3");
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"✗ Hata: {ex.Message}";
            StatusLabel.TextColor = Color.FromArgb("#e94560");
        }
        finally
        {
            LoadingIndicator.IsVisible = false;
            LoadingIndicator.IsRunning = false;
        }
    }
}
