using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class BoardViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    private static JobDto Job(int id, int columnId, int position, string title = "Jobb", string customer = "Kund AB", DateOnly? delivery = null) =>
        new(id, $"1001-2611-{id:D2}", 1, customer, title, null, null, null, null, delivery, columnId, position, 1);

    private static FakeApiClient Api()
    {
        var api = new FakeApiClient();
        api.Columns.AddRange([new ColumnDto(10, "Förfrågan", 0), new ColumnDto(20, "Produktion", 1), new ColumnDto(30, "Fakturerad", 2)]);
        return api;
    }

    private static async Task<BoardViewModel> LoadedBoard(FakeApiClient api)
    {
        var board = new BoardViewModel(api, new FixedClock(Now), _ => { });
        await board.LoadAsync();
        return board;
    }

    [Fact]
    public async Task Load_groups_jobs_by_column_in_position_order()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 20, 1, "B"), Job(2, 10, 0, "A"), Job(3, 20, 0, "C")]);

        var board = await LoadedBoard(api);

        Assert.Equal(["Förfrågan", "Produktion", "Fakturerad"], board.Columns.Select(c => c.Name));
        Assert.Equal(["A"], board.Columns[0].Cards.Select(c => c.Title));
        Assert.Equal(["C", "B"], board.Columns[1].Cards.Select(c => c.Title));
        Assert.Empty(board.Columns[2].Cards);
    }

    [Fact]
    public async Task MoveRight_calls_api_with_next_column_and_last_position()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0), Job(2, 20, 0), Job(3, 20, 1)]);
        var board = await LoadedBoard(api);

        await board.MoveRightCommand.ExecuteAsync(board.Columns[0].Cards[0]);

        Assert.Contains((1, new MoveJobRequest(20, 2, 1)), api.Calls.OfType<(int, MoveJobRequest)>());
    }

    [Fact]
    public async Task MoveLeft_calls_api_with_previous_column()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 20, 0));
        var board = await LoadedBoard(api);

        await board.MoveLeftCommand.ExecuteAsync(board.Columns[1].Cards[0]);

        Assert.Contains((1, new MoveJobRequest(10, 0, 1)), api.Calls.OfType<(int, MoveJobRequest)>());
    }

    [Fact]
    public async Task MoveRight_disabled_in_last_column_and_MoveLeft_in_first()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0), Job(2, 30, 0)]);
        var board = await LoadedBoard(api);

        Assert.False(board.MoveLeftCommand.CanExecute(board.Columns[0].Cards[0]));
        Assert.True(board.MoveRightCommand.CanExecute(board.Columns[0].Cards[0]));
        Assert.False(board.MoveRightCommand.CanExecute(board.Columns[2].Cards[0]));
    }

    [Fact]
    public async Task Successful_move_reloads_board()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0));
        var board = await LoadedBoard(api);
        api.Jobs[0] = Job(1, 20, 0);

        await board.MoveAsync(board.Columns[0].Cards[0], 20, 0);

        Assert.Empty(board.Columns[0].Cards);
        Assert.Single(board.Columns[1].Cards);
    }

    [Fact]
    public async Task Conflict_reloads_and_shows_notice()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0, "Gammal"));
        var board = await LoadedBoard(api);
        api.Jobs[0] = Job(1, 10, 0, "Ändrad");
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await board.MoveAsync(board.Columns[0].Cards[0], 20, 0);

        Assert.Equal("Kortet har ändrats av någon annan. Tavlan har laddats om.", board.Notice);
        Assert.Equal("Ändrad", board.Columns[0].Cards[0].Title);
    }

    [Fact]
    public async Task Filter_matches_number_title_and_customer()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0, "Mässmonter", "Alfa AB"), Job(2, 10, 1, "Skylt", "Beta AB"), Job(3, 10, 2, "Film", "Gamma AB")]);
        var board = await LoadedBoard(api);

        board.Filter = "mäss";
        var byTitle = board.Columns[0].Cards.Select(c => c.Id).ToList();
        board.Filter = "beta";
        var byCustomer = board.Columns[0].Cards.Select(c => c.Id).ToList();
        board.Filter = "2611-03";
        var byNumber = board.Columns[0].Cards.Select(c => c.Id).ToList();
        board.Filter = "";

        Assert.Equal([1], byTitle);
        Assert.Equal([2], byCustomer);
        Assert.Equal([3], byNumber);
        Assert.Equal(3, board.Columns[0].Cards.Count);
    }

    [Fact]
    public async Task Overdue_only_when_not_in_last_column()
    {
        var api = Api();
        var yesterday = new DateOnly(2026, 11, 23);
        api.Jobs.AddRange([
            Job(1, 10, 0, delivery: yesterday),
            Job(2, 10, 1, delivery: new DateOnly(2026, 11, 24)),
            Job(3, 30, 0, delivery: yesterday),
            Job(4, 10, 2)]);

        var board = await LoadedBoard(api);

        var overdue = board.Columns.SelectMany(c => c.Cards).Where(c => c.IsOverdue).Select(c => c.Id);
        Assert.Equal([1], overdue);
    }

    [Fact]
    public async Task Open_card_and_new_job_invoke_callback()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0));
        var opened = new List<JobDto?>();
        var board = new BoardViewModel(api, new FixedClock(Now), opened.Add);
        await board.LoadAsync();

        board.OpenJobCommand.Execute(board.Columns[0].Cards[0]);
        board.NewJobCommand.Execute(null);

        Assert.Equal([api.Jobs[0], null], opened);
    }

    [Fact]
    public async Task Load_rejected_by_api_shows_notice_instead_of_throwing()
    {
        var api = Api();
        api.NextError = new ApiException(HttpStatusCode.Unauthorized);

        var board = await LoadedBoard(api);

        Assert.Equal(ErrorMessages.Unexpected, board.Notice);
    }

    [Fact]
    public async Task Board_cards_show_budget_level()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0), Job(2, 10, 1)]);
        api.JobHours.AddRange([new JobHoursDto(1, 34.5m, 40m, 0m, 40m, BudgetLevel.Warning), new JobHoursDto(2, 3m, null, 0m, null, BudgetLevel.None)]);

        var board = await LoadedBoard(api);

        var cards = board.Columns[0].Cards;
        Assert.Equal([null], api.JobHoursRequests);
        Assert.Equal(("34,5/40 h", BudgetLevel.Warning), (cards[0].HoursText, cards[0].Level));
        Assert.Equal((null, BudgetLevel.None), (cards[1].HoursText, cards[1].Level));
    }
}

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

}
