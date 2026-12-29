using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class TokenNetworkTests
{
    private static readonly MovementOrigin Origin = new("trader", DateTimeOffset.UnixEpoch);

    private readonly NetworkForTests network = new();
    private readonly LedgerForTheNetwork ledger = new();

    [Fact]
    public async Task What_waits_is_recorded_in_order_by_groups_and_marked_with_its_transaction()
    {
        ledger.Issue(RecordOnTheNetwork.MovementsPerTransaction + 3);

        (await RecordAsync()).ShouldBe(RecordOnTheNetwork.MovementsPerTransaction + 3);

        network.Transactions.Select(transaction => transaction.Count).ShouldBe([RecordOnTheNetwork.MovementsPerTransaction, 3]);
        network.Transactions.SelectMany(transaction => transaction).ShouldBe(ledger.Movements);
        ledger.TransactionOf(ledger.Movements[0]).ShouldBe("transaction-1");
        ledger.TransactionOf(ledger.Movements[^1]).ShouldBe("transaction-2");
        (await RecordAsync()).ShouldBe(0);
        network.Transactions.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Movements_the_network_did_not_take_wait_for_the_next_round()
    {
        ledger.Issue(1);
        network.IsAway = true;
        await Should.ThrowAsync<TokenNetworkUnavailableException>(RecordAsync);

        network.IsAway = false;

        (await RecordAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task A_network_started_again_from_nothing_receives_the_whole_ledger()
    {
        ledger.Issue(2);
        await RecordAsync();

        network.Genesis = "another-genesis";

        (await RecordAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task The_copy_is_audited_against_the_ledger()
    {
        ledger.Issue(2);
        await RecordAsync();

        var audited = await AuditAsync(network);

        audited!.Network.ShouldBe(network.Identity);
        (audited.Audit.Agreement, audited.Audit.TokensOfTheLedger, audited.Audit.TokensOnTheNetwork).ShouldBe((NetworkAgreement.Agrees, 2m, 2m));
    }

    [Fact]
    public async Task An_audit_never_creates_the_token_and_never_fails_on_an_absent_network()
    {
        (await AuditAsync(null)).ShouldBeNull();
        (await AuditAsync(network))!.Audit.ShouldBe(NetworkAudit.NothingRecordedYet);
        network.IsOpen.ShouldBeFalse();

        network.IsAway = true;
        var audited = await AuditAsync(network);

        audited.ShouldBe(new AuditedNetwork(null, NetworkAudit.Unreachable));
        audited!.Audit.Agreement.ShouldBe(NetworkAgreement.Unreachable);
        NetworkAudit.NothingRecordedYet.Agreement.ShouldBe(NetworkAgreement.CatchingUp);
    }

    private Task<int> RecordAsync() => new RecordOnTheNetwork(network, ledger).RecordWhatWaitsAsync(TestContext.Current.CancellationToken);

    private Task<AuditedNetwork?> AuditAsync(ITokenNetwork? audited) => new AuditTheNetwork(ledger, audited).AuditAsync(TestContext.Current.CancellationToken);

    private sealed class NetworkForTests : ITokenNetwork
    {
        public List<IReadOnlyList<TokenMovement>> Transactions { get; } = [];

        public bool IsAway { get; set; }

        public bool IsOpen { get; private set; }

        public string Genesis { get; set; } = "genesis";

        public TokenNetwork Identity => new("Anvil", 31337, "contract", Genesis);

        public Task<TokenNetwork?> FindAsync(CancellationToken cancellationToken) =>
            IsAway ? throw new TokenNetworkUnavailableException("away") : Task.FromResult(IsOpen ? Identity : null);

        public Task<TokenNetwork> OpenAsync(CancellationToken cancellationToken)
        {
            IsOpen = true;
            return Task.FromResult(Identity);
        }

        public Task<string> RecordAsync(TokenNetwork network, IReadOnlyList<TokenMovement> movements, CancellationToken cancellationToken)
        {
            if (IsAway)
            {
                throw new TokenNetworkUnavailableException("away");
            }

            Transactions.Add(movements);
            return Task.FromResult($"transaction-{Transactions.Count}");
        }

        public Task<NetworkHoldings> ReadHoldingsAsync(TokenNetwork network, IReadOnlyList<string> accountIds, CancellationToken cancellationToken)
        {
            var issued = Transactions.SelectMany(transaction => transaction).Sum(movement => movement.Amount);
            return Task.FromResult(new NetworkHoldings(issued, [.. accountIds.Select(accountId => new AccountHolding(accountId, issued, 0m))]));
        }
    }

    private sealed class LedgerForTheNetwork : IMovementsForTheNetwork
    {
        private readonly Dictionary<Guid, (string Network, string Transaction)> recorded = [];

        public List<TokenMovement> Movements { get; } = [];

        public void Issue(int count) => Movements.AddRange(Enumerable.Range(0, count).Select(_ => TokenMovement.Issuance(Guid.NewGuid(), "client-1", 1m, Origin)));

        public string TransactionOf(TokenMovement movement) => recorded[movement.MovementId].Transaction;

        public Task<IReadOnlyList<TokenMovement>> ListWaitingAsync(TokenNetwork network, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TokenMovement>>([.. WaitingFor(network).Take(count)]);

        public Task MarkRecordedAsync(TokenNetwork network, IReadOnlyList<TokenMovement> movements, string transaction, CancellationToken cancellationToken)
        {
            foreach (var movement in movements)
            {
                recorded[movement.MovementId] = (network.Key, transaction);
            }

            return Task.CompletedTask;
        }

        public Task<LedgerBook> ReadBookAsync(TokenNetwork network, CancellationToken cancellationToken) =>
            Task.FromResult(new LedgerBook(Movements.Count, [new AccountHolding("client-1", Movements.Count, 0m)], WaitingFor(network).Count(), Movements.Count));

        private IEnumerable<TokenMovement> WaitingFor(TokenNetwork network) =>
            Movements.Where(movement => !recorded.TryGetValue(movement.MovementId, out var kept) || kept.Network != network.Key);
    }
}
