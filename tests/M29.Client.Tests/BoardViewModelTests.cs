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

    private const int CurrentUserId = 1;

    private static FakeApiClient Api()
    {
        var api = new FakeApiClient();
        api.Columns.AddRange([new ColumnDto(10, "Förfrågan", 0), new ColumnDto(20, "Produktion", 1), new ColumnDto(30, "Fakturerad", 2, IsDone: true)]);
        return api;
    }

    private static async Task<BoardViewModel> LoadedBoard(FakeApiClient api)
    {
        var board = new BoardViewModel(api, new FixedClock(Now), _ => { }, api.Live, CurrentUserId);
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
        var byTitle = VisibleIds(board.Columns[0]);
        board.Filter = "beta";
        var byCustomer = VisibleIds(board.Columns[0]);
        board.Filter = "2611-03";
        var byNumber = VisibleIds(board.Columns[0]);
        board.Filter = "";

        Assert.Equal([1], byTitle);
        Assert.Equal([2], byCustomer);
        Assert.Equal([3], byNumber);
        Assert.Equal([1, 2, 3], VisibleIds(board.Columns[0]));
    }

    [Fact]
    public async Task Filter_hides_cards_without_recreating_them_and_counts_the_visible_ones()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0, "Mässmonter"), Job(2, 10, 1, "Skylt")]);
        var board = await LoadedBoard(api);
        var column = board.Columns[0];
        var cards = column.Cards.ToList();

        board.Filter = "skylt";

        Assert.Same(column, board.Columns[0]);
        Assert.Equal(cards, column.Cards);
        Assert.Equal((false, true, 1), (cards[0].IsVisible, cards[1].IsVisible, column.VisibleCount));
    }

    [Fact]
    public async Task Filter_survives_a_reload()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0, "Mässmonter"), Job(2, 10, 1, "Skylt")]);
        var board = await LoadedBoard(api);
        board.Filter = "skylt";
        api.Jobs.Add(Job(3, 10, 2, "Mässvägg"));

        await board.LoadAsync();

        Assert.Equal([2], VisibleIds(board.Columns[0]));
    }

    [Fact]
    public async Task Reload_with_unchanged_data_keeps_the_existing_cards()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0));
        var board = await LoadedBoard(api);
        var column = board.Columns[0];

        await board.LoadAsync();

        Assert.Same(column, board.Columns[0]);
    }

    private static List<int> VisibleIds(BoardColumnViewModel column) => column.Cards.Where(c => c.IsVisible).Select(c => c.Id).ToList();

    [Fact]
    public async Task Overdue_only_when_not_in_a_done_column()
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
    public async Task Last_column_without_done_flag_still_shows_overdue_and_delivered_column_does_not()
    {
        var api = new FakeApiClient();
        api.Columns.AddRange([new ColumnDto(10, "Produktion", 0), new ColumnDto(20, "Levererad", 1, IsDone: true), new ColumnDto(30, "Arkiv", 2)]);
        var yesterday = new DateOnly(2026, 11, 23);
        api.Jobs.AddRange([Job(1, 20, 0, delivery: yesterday), Job(2, 30, 0, delivery: yesterday)]);

        var board = await LoadedBoard(api);

        Assert.Equal([2], board.Columns.SelectMany(c => c.Cards).Where(c => c.IsOverdue).Select(c => c.Id));
    }

    [Fact]
    public async Task Open_card_and_new_job_invoke_callback()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0));
        var opened = new List<JobDto?>();
        var board = new BoardViewModel(api, new FixedClock(Now), opened.Add, api.Live);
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

    private static JobDto JobFor(int id, int? responsible) =>
        new(id, $"1001-2611-{id:D2}", 1, "Kund AB", "Jobb", null, null, responsible, null, null, 10, 0, 1);

    [Fact]
    public void HeaderStep_spreads_columns_over_five_steps()
    {
        Assert.Equal([0], Enumerable.Range(0, 1).Select(i => BoardViewModel.HeaderStep(i, 1)));
        Assert.Equal([0, 4], Enumerable.Range(0, 2).Select(i => BoardViewModel.HeaderStep(i, 2)));
        Assert.Equal([0, 1, 2, 2, 3, 4], Enumerable.Range(0, 6).Select(i => BoardViewModel.HeaderStep(i, 6)));
    }

    [Theory]
    [InlineData("Sara Lindqvist", "SL")]
    [InlineData("Erik Åström", "EÅ")]
    [InlineData("Jonas", "J")]
    [InlineData("anna maria öberg", "AÖ")]
    public void Initials_take_first_and_last_word(string name, string expected) =>
        Assert.Equal(expected, BoardViewModel.Initials(name));

    [Fact]
    public async Task Card_shows_initials_of_inactive_responsible()
    {
        var api = Api();
        api.Users.Add(new UserDto(5, "sara@m29.local", "Sara Lindqvist", Roles.Employee, false));
        api.Jobs.Add(JobFor(1, 5));

        var card = (await LoadedBoard(api)).Columns[0].Cards.Single();

        Assert.Equal(("SL", "Sara Lindqvist", true, "Ansvarig: Sara Lindqvist"),
            (card.ResponsibleInitials, card.ResponsibleName, card.HasResponsible, card.ResponsibleLabel));
    }

    [Fact]
    public async Task Card_without_or_with_unknown_responsible_shows_dash()
    {
        var api = Api();
        api.Jobs.AddRange([JobFor(1, null), JobFor(2, 999)]);

        var cards = (await LoadedBoard(api)).Columns[0].Cards;

        Assert.All(cards, c => Assert.Equal(("–", null, false, "Ingen ansvarig"),
            (c.ResponsibleInitials, c.ResponsibleName, c.HasResponsible, c.ResponsibleLabel)));
    }

    [Fact]
    public async Task BudgetPercent_caps_at_100_and_is_null_without_budget()
    {
        var api = Api();
        api.Jobs.AddRange([Job(1, 10, 0), Job(2, 10, 1), Job(3, 10, 2)]);
        api.JobHours.AddRange([new JobHoursDto(1, 27m, 24m, 0m, 24m, BudgetLevel.Over), new JobHoursDto(2, 12m, 60m, 0m, 60m, BudgetLevel.Ok)]);

        var cards = (await LoadedBoard(api)).Columns[0].Cards;

        Assert.Equal([100d, 20d, null], cards.Select(c => c.BudgetPercent));
        Assert.Equal([(false, true), (false, false), (false, false)], cards.Select(c => (c.IsWarning, c.IsOver)));
    }

    [Fact]
    public async Task NarrowColumn_survives_reload_by_id()
    {
        var board = await LoadedBoard(Api());
        Assert.Equal(10, board.NarrowColumn?.Id);

        board.NarrowColumn = board.Columns[1];
        await board.LoadAsync();

        Assert.Equal(20, board.NarrowColumn?.Id);
        Assert.Same(board.Columns[1], board.NarrowColumn);
    }

    [Fact]
    public async Task Live_change_reloads_the_board()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0, "Gammal"));
        var board = await LoadedBoard(api);
        board.LiveDebounce = TimeSpan.Zero;
        await board.AttachLiveAsync();
        api.Jobs[0] = Job(1, 20, 0, "Flyttad");

        api.Live.RaiseChanged();
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal(["Flyttad"], board.Columns[1].Cards.Select(c => c.Title));
    }

    [Fact]
    public async Task A_burst_of_live_changes_causes_one_reload()
    {
        var api = Api();
        var board = await LoadedBoard(api);
        board.LiveDebounce = TimeSpan.FromMilliseconds(80);
        await board.AttachLiveAsync();
        var loadsBefore = api.ColumnLoads;

        api.Live.RaiseChanged();
        api.Live.RaiseChanged();
        api.Live.RaiseChanged();
        await Task.Delay(400, TestContext.Current.CancellationToken);

        Assert.Equal(loadsBefore + 1, api.ColumnLoads);
    }

    [Fact]
    public async Task Attaching_live_twice_reloads_once_per_change()
    {
        var api = Api();
        var board = await LoadedBoard(api);
        board.LiveDebounce = TimeSpan.Zero;
        await board.AttachLiveAsync();
        await board.AttachLiveAsync();
        var loadsBefore = api.ColumnLoads;

        api.Live.RaiseChanged();
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal(loadsBefore + 1, api.ColumnLoads);
    }

    [Fact]
    public async Task Detaching_live_ignores_later_changes_and_leaves_the_connection_open()
    {
        var api = Api();
        var board = await LoadedBoard(api);
        board.LiveDebounce = TimeSpan.Zero;
        await board.AttachLiveAsync();
        var loadsBefore = api.ColumnLoads;

        board.DetachLive();
        api.Live.RaiseChanged();
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal(0, api.Live.Disposals);
        Assert.Equal(loadsBefore, api.ColumnLoads);
    }

    private static BoardPresence Presence(JobViewer[]? viewers = null, JobDrag[]? drags = null) => new(viewers ?? [], drags ?? []);

    private static async Task<(BoardViewModel Board, FakeApiClient Api)> AttachedBoard()
    {
        var api = Api();
        api.Jobs.Add(Job(1, 10, 0, "Första"));
        api.Jobs.Add(Job(2, 10, 1, "Andra"));
        var board = await LoadedBoard(api);
        await board.AttachLiveAsync();
        return (board, api);
    }

    private static Task SettleAsync() => Task.Delay(50, TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_card_shows_who_else_is_viewing_it()
    {
        var (board, api) = await AttachedBoard();

        api.Live.RaisePresence(Presence([new JobViewer(1, 7, "Anna"), new JobViewer(1, 8, "Bo")]));
        await SettleAsync();

        Assert.Equal("Visas av Anna, Bo", board.Columns[0].Cards[0].ViewersText);
        Assert.Null(board.Columns[0].Cards[1].ViewersText);
    }

    [Fact]
    public async Task The_current_user_is_not_shown_as_a_viewer_of_their_own_card()
    {
        var (board, api) = await AttachedBoard();

        api.Live.RaisePresence(Presence([new JobViewer(1, CurrentUserId, "Jag"), new JobViewer(1, 7, "Anna")]));
        await SettleAsync();

        Assert.Equal("Visas av Anna", board.Columns[0].Cards[0].ViewersText);
    }

    [Fact]
    public async Task A_card_being_moved_by_someone_else_names_them_and_the_target_column()
    {
        var (board, api) = await AttachedBoard();

        api.Live.RaisePresence(Presence(drags: [new JobDrag(2, 7, "Anna", 20)]));
        await SettleAsync();

        var card = board.Columns[0].Cards[1];
        Assert.Equal("Anna flyttar till Produktion", card.DragText);
        Assert.True(card.IsBeingMoved);
    }

    [Fact]
    public async Task Your_own_drag_is_not_shown_on_the_card()
    {
        var (board, api) = await AttachedBoard();

        api.Live.RaisePresence(Presence(drags: [new JobDrag(2, CurrentUserId, "Jag", 20)]));
        await SettleAsync();

        Assert.False(board.Columns[0].Cards[1].IsBeingMoved);
    }

    [Fact]
    public async Task Presence_is_cleared_when_nobody_is_viewing_or_moving()
    {
        var (board, api) = await AttachedBoard();
        api.Live.RaisePresence(Presence([new JobViewer(1, 7, "Anna")], [new JobDrag(2, 7, "Anna", 20)]));
        await SettleAsync();

        api.Live.RaisePresence(Presence());
        await SettleAsync();

        Assert.All(board.Columns[0].Cards, card =>
        {
            Assert.Null(card.ViewersText);
            Assert.False(card.IsBeingMoved);
        });
    }

    [Fact]
    public async Task Presence_survives_a_reload_of_the_board()
    {
        var (board, api) = await AttachedBoard();
        api.Live.RaisePresence(Presence([new JobViewer(1, 7, "Anna")]));
        await SettleAsync();

        api.Jobs[0] = Job(1, 10, 0, "Ändrad");
        await board.LoadAsync();

        Assert.Equal("Visas av Anna", board.Columns[0].Cards[0].ViewersText);
    }

    [Fact]
    public async Task Dragging_over_a_column_tells_the_server_once_per_column_change()
    {
        var (board, api) = await AttachedBoard();
        var card = board.Columns[0].Cards[0];

        await board.DragOverAsync(card, 20);
        await board.DragOverAsync(card, 20);
        await board.DragOverAsync(card, 30);

        Assert.Equal([(1, 20), (1, 30)], api.Live.Drags);
    }

    [Fact]
    public async Task Ending_a_drag_tells_the_server_and_allows_the_same_column_to_be_announced_again()
    {
        var (board, api) = await AttachedBoard();
        var card = board.Columns[0].Cards[0];
        await board.DragOverAsync(card, 20);

        await board.EndDragAsync();
        await board.DragOverAsync(card, 20);

        Assert.Equal(1, api.Live.DragEnds);
        Assert.Equal([(1, 20), (1, 20)], api.Live.Drags);
    }
}

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
}
