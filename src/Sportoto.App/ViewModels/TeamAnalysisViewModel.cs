using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sportoto.Core.Interfaces;

namespace Sportoto.App.ViewModels;

public partial class TeamAnalysisViewModel : ObservableObject
{
    private readonly ITeamRepository _teamRepo;
    private readonly IMatchRepository _matchRepo;
    private readonly ITeamRatingRepository _ratingRepo;

    [ObservableProperty] private string _statusText = "Takım seçin";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _selectedTeam = "";
    [ObservableProperty] private ObservableCollection<string> _availableTeams = new();

    // Team info
    [ObservableProperty] private string _teamName = "-";
    [ObservableProperty] private string _shortName = "-";
    [ObservableProperty] private string _league = "-";

    // Stats
    [ObservableProperty] private string _totalMatches = "-";
    [ObservableProperty] private string _homeRecord = "-";
    [ObservableProperty] private string _awayRecord = "-";
    [ObservableProperty] private string _recentForm = "";

    // Ratings
    [ObservableProperty] private ObservableCollection<RatingItem> _ratings = new();

    public TeamAnalysisViewModel(ITeamRepository teamRepo, IMatchRepository matchRepo, ITeamRatingRepository ratingRepo)
    {
        _teamRepo = teamRepo;
        _matchRepo = matchRepo;
        _ratingRepo = ratingRepo;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            var teams = await _teamRepo.GetAllAsync();
            AvailableTeams.Clear();
            foreach (var t in teams.OrderBy(t => t.Name))
                AvailableTeams.Add(t.Name);
        }
        catch (Exception ex) { StatusText = $"Hata: {ex.Message}"; }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private async Task AnalyzeAsync()
    {
        if (string.IsNullOrEmpty(SelectedTeam)) return;
        IsLoading = true;

        try
        {
            var teams = await _teamRepo.GetAllAsync();
            var team = teams.FirstOrDefault(t => t.Name == SelectedTeam);
            if (team == null) { StatusText = "Takım bulunamadı"; return; }

            TeamName = team.Name;
            ShortName = team.ShortName;
            League = team.League;

            var matches = await _matchRepo.GetAllAsync();
            var teamMatches = matches.Where(m =>
                (m.HomeTeamId == team.Id || m.AwayTeamId == team.Id) && m.HasResult)
                .OrderByDescending(m => m.MatchDate).ToList();

            TotalMatches = teamMatches.Count.ToString();

            // Home/Away record
            var homeMatches = teamMatches.Where(m => m.HomeTeamId == team.Id).ToList();
            var awayMatches = teamMatches.Where(m => m.AwayTeamId == team.Id).ToList();
            var homeWins = homeMatches.Count(m => m.Result == "1");
            var awayWins = awayMatches.Count(m => m.Result == "2");
            var homeDraws = homeMatches.Count(m => m.Result == "0");
            var awayDraws = awayMatches.Count(m => m.Result == "0");

            HomeRecord = $"{homeWins}G {homeDraws}B {homeMatches.Count - homeWins - homeDraws}M";
            AwayRecord = $"{awayWins}G {awayDraws}B {awayMatches.Count - awayWins - awayDraws}M";

            // Recent form (last 10)
            var last10 = teamMatches.Take(10).ToList();
            RecentForm = string.Join(" ", last10.Select(m =>
            {
                if (m.HomeTeamId == team.Id)
                    return m.Result switch { "1" => "🟢", "0" => "🟡", _ => "🔴" };
                else
                    return m.Result switch { "2" => "🟢", "0" => "🟡", _ => "🔴" };
            }));

            // Ratings
            Ratings.Clear();
            try
            {
                var ratingSystems = new[] { "elo", "glicko", "bt", "bradley_terry" };
                foreach (var sys in ratingSystems)
                {
                    var latest = await _ratingRepo.GetLatestByTeamAsync(team.Id, sys);
                    if (latest != null)
                        Ratings.Add(new RatingItem { System = sys, Value = $"{latest.Rating:F1}" });
                }
            }
            catch { /* ratings table may not exist */ }

            StatusText = "Analiz tamamlandı ✅";
        }
        catch (Exception ex) { StatusText = $"Hata: {ex.Message}"; }
        finally { IsLoading = false; }
    }
}

public partial class RatingItem : ObservableObject
{
    [ObservableProperty] private string _system = "";
    [ObservableProperty] private string _value = "-";
}
