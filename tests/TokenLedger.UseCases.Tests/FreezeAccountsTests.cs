using Microsoft.Extensions.Time.Testing;
using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class FreezeAccountsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 19, 0, 0, TimeSpan.Zero);
    private static readonly LedgerPerson Alice = new("subject-1", "alice");

    private readonly FreezesForTests freezes = new();
    private readonly FreezeAccounts freeze;

    public FreezeAccountsTests() => freeze = new FreezeAccounts(freezes, new FakeTimeProvider(Now));

    [Fact]
    public async Task A_freeze_and_its_lift_are_kept_with_their_person_their_instant_and_their_reason()
    {
        var frozen = new FrozenAccount("client-1", new AccountFreeze("suspicious orders", Alice, Now));

        (await freeze.FreezeAsync("client-1", "suspicious orders", Alice, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await freeze.LiftAsync("client-1", "orders checked", Alice, TestContext.Current.CancellationToken)).ShouldBe(FreezeRefusal.SameTrader);

        (await freeze.ListAsync(TestContext.Current.CancellationToken)).ShouldBe([frozen]);
        freezes.Lifts.ShouldBe([("client-1", Alice, Now, "orders checked")]);
    }

    private sealed class FreezesForTests : IAccountFreezes
    {
        private readonly List<FrozenAccount> kept = [];

        public List<(string AccountId, LedgerPerson LiftedBy, DateTimeOffset LiftedAt, string Reason)> Lifts { get; } = [];

        public Task<FreezeRefusal?> FreezeAsync(FrozenAccount frozen, CancellationToken cancellationToken)
        {
            kept.Add(frozen);
            return Task.FromResult<FreezeRefusal?>(null);
        }

        public Task<FreezeRefusal?> LiftAsync(string accountId, LedgerPerson liftedBy, DateTimeOffset liftedAt, string reason, CancellationToken cancellationToken)
        {
            Lifts.Add((accountId, liftedBy, liftedAt, reason));
            return Task.FromResult<FreezeRefusal?>(FreezeRefusal.SameTrader);
        }

        public Task<IReadOnlyList<FrozenAccount>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FrozenAccount>>(kept);
    }
}
