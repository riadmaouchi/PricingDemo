using System.Numerics;
using TokenLedger.Adapters.Network;
using TokenLedger.Entities;

namespace TokenLedger.Api.IntegrationTests;

public sealed class DeskTokenContractTests
{
    private const string Nobody = "0x0000000000000000000000000000000000000000";

    private static readonly MovementOrigin Origin = new("trader", DateTimeOffset.UnixEpoch);
    private static readonly Guid MovementId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");

    private readonly NetworkAccounts accounts = new("the secret of the ledger shared by its pods");

    [Fact]
    public void Each_movement_of_tokens_goes_from_one_address_to_another()
    {
        var client = accounts.AddressOf("client-1");
        var pledge = accounts.PledgeAddressOf("client-1");

        Copied(TokenMovement.Issuance(MovementId, "client-1", 1.5m, Origin)).ShouldBe((Nobody, client, 1_500_000));
        Copied(TokenMovement.Redemption(MovementId, "client-1", 0.000001m, Origin)).ShouldBe((client, Nobody, 1));
        Copied(TokenMovement.Transfer(MovementId, "client-1", "desk", 2m, Origin)).ShouldBe((client, accounts.AddressOf("desk"), 2_000_000));
        Copied(TokenMovement.Pledge(MovementId, "client-1", 3m, Origin)).ShouldBe((client, pledge, 3_000_000));
        Copied(TokenMovement.PledgeRelease(MovementId, "client-1", 3m, Origin)).ShouldBe((pledge, client, 3_000_000));
        Should.Throw<ArgumentOutOfRangeException>(() => Copied(TokenMovement.Deposit(MovementId, "client-1", 1m, Origin)));
    }

    [Fact]
    public void The_network_reads_the_identifier_of_the_ledger() =>
        Convert.ToHexString(DeskTokenContract.ToTheNetwork(TokenMovement.Issuance(MovementId, "client-1", 1m, Origin), accounts).Id)
            .ShouldBe("0000000000000000000000000000000000112233445566778899AABBCCDDEEFF");

    [Fact]
    public void A_group_keeps_the_order_of_the_ledger_and_balances_are_asked_with_their_pledges()
    {
        TokenMovement[] group = [TokenMovement.Issuance(MovementId, "client-1", 2m, Origin), TokenMovement.Pledge(Guid.NewGuid(), "client-1", 1m, Origin)];

        var recording = DeskTokenContract.RecordingOf(group, accounts, 7);

        recording.Movements.Select(movement => movement.Amount).ShouldBe([2_000_000, 1_000_000]);
        recording.Nonce.ShouldBe(7);
        DeskTokenContract.BalancesAndPledgesOf(["client-1", "desk"], accounts).Accounts
            .ShouldBe([accounts.AddressOf("client-1"), accounts.PledgeAddressOf("client-1"), accounts.AddressOf("desk"), accounts.PledgeAddressOf("desk")]);
    }

    [Fact]
    public void Addresses_depend_on_the_secret_and_tell_accounts_and_pledges_apart()
    {
        var others = new NetworkAccounts("the secret of another ledger, another copy");

        new[] { accounts.AddressOf("client-1"), accounts.PledgeAddressOf("client-1"), accounts.AddressOf("client-2"), others.AddressOf("client-1") }.ShouldBeUnique();
        accounts.SignerOn(31337).Address.ShouldBe(accounts.SignerAddress, StringCompareShould.IgnoreCase);
        others.SignerAddress.ShouldNotBe(accounts.SignerAddress);
    }

    private (string From, string To, BigInteger Amount) Copied(TokenMovement movement)
    {
        var copy = DeskTokenContract.ToTheNetwork(movement, accounts);
        return (copy.From, copy.To, copy.Amount);
    }
}
