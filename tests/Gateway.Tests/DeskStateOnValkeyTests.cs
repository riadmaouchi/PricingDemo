using Gateway.Authentication;
using Gateway.DeskPreferences;
using NSubstitute;
using StackExchange.Redis;

namespace Gateway.Tests;

public sealed class DeskStateOnValkeyTests
{
    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly IConnectionMultiplexer valkey = Substitute.For<IConnectionMultiplexer>();

    public DeskStateOnValkeyTests() => valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);

    private (string Key, string Value, object? Expiry) SingleWrite()
    {
        var write = database.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IDatabase.StringSetAsync)).GetArguments();
        return (((RedisKey)write[0]!).ToString(), ((RedisValue)write[1]!).ToString(), write[2]);
    }

    private void Holds(string key, string? value) =>
        database.StringGetAsync((RedisKey)key, Arg.Any<CommandFlags>()).Returns(value is null ? RedisValue.Null : (RedisValue)value);

    [Fact]
    public async Task A_revoked_session_is_kept_under_its_subject_for_the_rest_of_its_lifetime_and_forgotten_at_the_next_sign_in()
    {
        var sessions = new ValkeyRevokedDeskSessions(valkey);
        database.KeyExistsAsync((RedisKey)"desk:revoked-sessions:ada", Arg.Any<CommandFlags>()).Returns(true);

        await sessions.RevokeAsync("ada", TimeSpan.FromHours(12), TestContext.Current.CancellationToken);
        var revoked = await sessions.IsRevokedAsync("ada", TestContext.Current.CancellationToken);
        var other = await sessions.IsRevokedAsync("grace", TestContext.Current.CancellationToken);
        await sessions.ForgetAsync("ada", TestContext.Current.CancellationToken);

        var (key, value, expiry) = SingleWrite();
        (key, value).ShouldBe(("desk:revoked-sessions:ada", "revoked"));
        expiry?.ToString().ShouldBe("EX 43200");
        (revoked, other).ShouldBe((true, false));
        await database.Received(1).KeyDeleteAsync((RedisKey)"desk:revoked-sessions:ada", Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task Favourite_chains_are_kept_per_trader_as_json_and_read_back()
    {
        var book = new ValkeyFavouriteChainBook(valkey);
        Holds("desk:favourite-chains:ada", """[{"underlyingSymbol":"BTC","expiryDate":"2026-12-25"}]""");
        Holds("desk:favourite-chains:grace", null);

        await book.SaveAsync("ada", [new FavouriteChain("ETH", "2027-03-26")]);

        var (key, value, _) = SingleWrite();
        (key, value).ShouldBe(("desk:favourite-chains:ada", """[{"underlyingSymbol":"ETH","expiryDate":"2027-03-26"}]"""));
        (await book.ReadAsync("ada")).ShouldBe([new FavouriteChain("BTC", "2026-12-25")]);
        (await book.ReadAsync("grace")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Pricing_sheets_are_kept_per_trader_as_json_and_read_back()
    {
        var book = new ValkeyPricingSheetBook(valkey);
        var sheet = new SavedPricingSheet("Morning", [new PricingSheetLine("r1", "BTC", "2026-12-25", "60000", "Call", "10", "Buy")]);
        Holds("desk:pricing-sheets:grace", null);

        await book.SaveAsync("ada", [sheet]);
        var (key, value, _) = SingleWrite();
        Holds("desk:pricing-sheets:ada", value);

        key.ShouldBe("desk:pricing-sheets:ada");
        value.ShouldContain("\"name\":\"Morning\"");
        var read = (await book.ReadAsync("ada")).ShouldHaveSingleItem();
        (read.Name, read.Rows!.ShouldHaveSingleItem()).ShouldBe(("Morning", sheet.Rows![0]));
        (await book.ReadAsync("grace")).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_desk_layout_is_kept_per_trader_as_json_and_read_back()
    {
        var book = new ValkeyDeskLayoutBook(valkey);
        Holds("desk:layout:grace", null);

        await book.SaveAsync("ada", new DeskLayout("sheets", 35));
        var (key, value, _) = SingleWrite();
        Holds("desk:layout:ada", value);

        key.ShouldBe("desk:layout:ada");
        value.ShouldBe("""{"sidePanel":"sheets","sidePanelPercent":35}""");
        (await book.ReadAsync("ada")).ShouldBe(new DeskLayout("sheets", 35));
        (await book.ReadAsync("grace")).ShouldBeNull();
    }

    [Fact]
    public async Task The_chain_layout_is_kept_per_user_as_json_and_read_back()
    {
        var book = new ValkeyChainLayoutBook(valkey);
        var layout = new ChainLayoutPreference(["delta"], true, false, new Dictionary<string, int> { ["call-Delta"] = 90 }, 2);
        Holds("desk:chain-layout:grace", null);

        await book.SaveAsync("ada", layout);
        var (key, value, _) = SingleWrite();
        Holds("desk:chain-layout:ada", value);

        key.ShouldBe("desk:chain-layout:ada");
        var read = (await book.ReadAsync("ada")).ShouldNotBeNull();
        (read.ShownColumnSets!.ShouldHaveSingleItem(), read.ColumnWidths!["call-Delta"], read.SignalThresholdInTicks).ShouldBe(("delta", 90, 2));
        (await book.ReadAsync("grace")).ShouldBeNull();
    }

    [Fact]
    public async Task The_guides_a_user_has_seen_are_kept_as_a_set_and_read_back_in_order()
    {
        var book = new ValkeySeenGuideBook(valkey);
        database.SetMembersAsync((RedisKey)"desk:seen-guides:ada", Arg.Any<CommandFlags>()).Returns([(RedisValue)"z-guide", (RedisValue)"client-first-visit"]);
        database.SetMembersAsync((RedisKey)"desk:seen-guides:grace", Arg.Any<CommandFlags>()).Returns([]);

        await book.MarkSeenAsync("ada", "client-first-visit");

        await database.Received(1).SetAddAsync((RedisKey)"desk:seen-guides:ada", (RedisValue)"client-first-visit", Arg.Any<CommandFlags>());
        (await book.ReadAsync("ada")).ShouldBe(["client-first-visit", "z-guide"]);
        (await book.ReadAsync("grace")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Workspaces_are_kept_per_user_as_json_and_read_back()
    {
        var book = new ValkeyWorkspaceBook(valkey);
        Holds("desk:workspaces:ada", """{"activeWorkspaceId":"morning","workspaces":[{"id":"morning","name":"Morning","widgets":[{"id":"chain","kind":"chain","x":0,"y":0,"width":12,"height":16}]}]}""");
        Holds("desk:workspaces:grace", null);

        await book.SaveAsync("ada", new UserWorkspaces("expiry", [new Workspace("expiry", "Expiry", [])]));

        var (key, value, _) = SingleWrite();
        (key, value).ShouldBe(("desk:workspaces:ada", """{"activeWorkspaceId":"expiry","workspaces":[{"id":"expiry","name":"Expiry","widgets":[]}]}"""));
        var read = (await book.ReadAsync("ada"))!;
        read.ActiveWorkspaceId.ShouldBe("morning");
        read.Workspaces!.Single()!.Widgets!.Single().ShouldBe(new WorkspaceWidget("chain", "chain", 0, 0, 12, 16));
        (await book.ReadAsync("grace")).ShouldBeNull();
    }
}

