using System.Data;
using Dapper;
using Npgsql;
using Sportoto.Core.Models;

namespace Sportoto.Data.Repositories;

/// <summary>
/// Generic Dapper-based repository with common CRUD operations.
/// </summary>
public abstract class BaseRepository<T> where T : class
{
    protected readonly string _connectionString;

    protected BaseRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    protected IDbConnection CreateConnection() => new NpgsqlConnection(_connectionString);
}

/// <summary>
/// Team repository implementation.
/// </summary>
public class TeamRepository : BaseRepository<Team>, Core.Interfaces.ITeamRepository
{
    public TeamRepository(string connectionString) : base(connectionString) { }

    public async Task<Team?> GetByIdAsync(int id)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<Team>(
            "SELECT * FROM teams WHERE id = @Id", new { Id = id });
    }

    public async Task<IReadOnlyList<Team>> GetAllAsync()
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Team>("SELECT * FROM teams ORDER BY name");
        return list.ToList();
    }

    public async Task<int> AddAsync(Team entity)
    {
        using var conn = new Npgsql.NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        using var cmd = new Npgsql.NpgsqlCommand(
            @"INSERT INTO teams (name, short_name, country, league, fotmob_team_id)
              VALUES (@n, @s, @c, @l, @f);
              SELECT currval('teams_id_seq');", conn);
        cmd.Parameters.AddWithValue("n", entity.Name);
        cmd.Parameters.AddWithValue("s", entity.ShortName);
        cmd.Parameters.AddWithValue("c", entity.Country);
        cmd.Parameters.AddWithValue("l", entity.League);
        cmd.Parameters.AddWithValue("f", (object?)entity.FotmobTeamId ?? DBNull.Value);
        var result = await cmd.ExecuteScalarAsync();
        if (result == null || result == DBNull.Value) return -1;
        return Convert.ToInt32(result);
    }

    public async Task UpdateAsync(Team entity)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync(@"
            UPDATE teams SET name=@Name, short_name=@ShortName, country=@Country,
                league=@League, fotmob_team_id=@FotmobTeamId
            WHERE id=@Id", entity);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync("DELETE FROM teams WHERE id=@Id", new { Id = id });
    }

    public async Task<Team?> GetByNameAsync(string name)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<Team>(
            "SELECT * FROM teams WHERE name = @Name", new { Name = name });
    }

    public async Task<Team?> GetByFotmobIdAsync(int fotmobTeamId)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<Team>(
            "SELECT * FROM teams WHERE fotmob_team_id = @Id", new { Id = fotmobTeamId });
    }
}

/// <summary>
/// Match repository implementation.
/// </summary>
public class MatchRepository : BaseRepository<Match>, Core.Interfaces.IMatchRepository
{
    public MatchRepository(string connectionString) : base(connectionString) { }

    public async Task<Match?> GetByIdAsync(int id)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<Match>(
            "SELECT * FROM matches WHERE id = @Id", new { Id = id });
    }

    public async Task<IReadOnlyList<Match>> GetAllAsync()
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Match>(
            "SELECT * FROM matches ORDER BY season DESC, week, match_order");
        return list.ToList();
    }

    public async Task<int> AddAsync(Match entity)
    {
        using var conn = CreateConnection();
        return await conn.QuerySingleAsync<int>(@"
            INSERT INTO matches (week, season, list_number, match_order, home_team_id, away_team_id,
                match_date, home_score, away_score, result, fotmob_match_id, fotmob_league_id, status)
            VALUES (@Week, @Season, @ListNumber, @MatchOrder, @HomeTeamId, @AwayTeamId,
                @MatchDate, @HomeScore, @AwayScore, @Result, @FotmobMatchId, @FotmobLeagueId, @Status)
            RETURNING id", entity);
    }

    public async Task UpdateAsync(Match entity)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync(@"
            UPDATE matches SET week=@Week, season=@Season, list_number=@ListNumber,
                match_order=@MatchOrder, home_team_id=@HomeTeamId, away_team_id=@AwayTeamId,
                match_date=@MatchDate, home_score=@HomeScore, away_score=@AwayScore,
                result=@Result, fotmob_match_id=@FotmobMatchId, fotmob_league_id=@FotmobLeagueId,
                status=@Status
            WHERE id=@Id", entity);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = CreateConnection();
        await conn.ExecuteAsync("DELETE FROM matches WHERE id=@Id", new { Id = id });
    }

    public async Task<IReadOnlyList<Match>> GetByWeekAsync(int week, string season)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Match>(
            "SELECT * FROM matches WHERE week = @Week AND season = @Season ORDER BY match_order",
            new { Week = week, Season = season });
        return list.ToList();
    }

    public async Task<IReadOnlyList<Match>> GetBySeasonAsync(string season)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Match>(
            "SELECT * FROM matches WHERE season = @Season ORDER BY week, match_order",
            new { Season = season });
        return list.ToList();
    }

    public async Task<IReadOnlyList<Match>> GetUnplayedByWeekAsync(int week, string season)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Match>(
            "SELECT * FROM matches WHERE week = @Week AND season = @Season AND status = 'scheduled' ORDER BY match_order",
            new { Week = week, Season = season });
        return list.ToList();
    }

    public async Task<IReadOnlyList<Match>> GetPlayedByWeekAsync(int week, string season)
    {
        using var conn = CreateConnection();
        var list = await conn.QueryAsync<Match>(
            "SELECT * FROM matches WHERE week = @Week AND season = @Season AND status = 'played' ORDER BY match_order",
            new { Week = week, Season = season });
        return list.ToList();
    }

    public async Task<Match?> GetByFotmobIdAsync(int fotmobMatchId)
    {
        using var conn = CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<Match>(
            "SELECT * FROM matches WHERE fotmob_match_id = @Id",
            new { Id = fotmobMatchId });
    }
}
