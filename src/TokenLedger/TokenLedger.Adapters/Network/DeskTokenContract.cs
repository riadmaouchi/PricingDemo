using System.Numerics;
using System.Text.Json;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Util;
using TokenLedger.Entities;

namespace TokenLedger.Adapters.Network;

public static class DeskTokenContract
{
    private const string CompiledContract = "DeskToken.json";

    public static string Bytecode { get; } = ReadBytecode();

    public static MovementOnTheNetwork ToTheNetwork(TokenMovement movement, NetworkAccounts accounts)
    {
        var (from, to) = movement.Kind switch
        {
            MovementKind.Issuance => (AddressUtil.ZERO_ADDRESS, accounts.AddressOf(movement.ToAccount!)),
            MovementKind.Transfer => (accounts.AddressOf(movement.FromAccount!), accounts.AddressOf(movement.ToAccount!)),
            MovementKind.Redemption => (accounts.AddressOf(movement.FromAccount!), AddressUtil.ZERO_ADDRESS),
            MovementKind.Pledge => (accounts.AddressOf(movement.FromAccount!), accounts.PledgeAddressOf(movement.FromAccount!)),
            MovementKind.PledgeRelease => (accounts.PledgeAddressOf(movement.ToAccount!), accounts.AddressOf(movement.ToAccount!)),
            _ => throw new ArgumentOutOfRangeException(nameof(movement), movement.Kind, "This movement moves no token."),
        };
        var id = new byte[32];
        movement.MovementId.TryWriteBytes(id.AsSpan(16), bigEndian: true, out _);
        return new MovementOnTheNetwork { Id = id, From = from, To = to, Amount = UnitConversion.Convert.ToWei(movement.Amount, TokenMovement.Decimals) };
    }

    public static RecordMovements RecordingOf(IEnumerable<TokenMovement> movements, NetworkAccounts accounts, BigInteger nonce) =>
        new() { Movements = [.. movements.Select(movement => ToTheNetwork(movement, accounts))], Nonce = nonce };

    public static ReadBalances BalancesAndPledgesOf(IEnumerable<string> accountIds, NetworkAccounts accounts) =>
        new() { Accounts = [.. accountIds.SelectMany(accountId => new[] { accounts.AddressOf(accountId), accounts.PledgeAddressOf(accountId) })] };

    public static decimal TokensOf(BigInteger units) => UnitConversion.Convert.FromWei(units, TokenMovement.Decimals);

    private static string ReadBytecode()
    {
        using var stream = typeof(DeskTokenContract).Assembly.GetManifestResourceStream(CompiledContract)
            ?? throw new InvalidOperationException($"{CompiledContract} is not embedded.");
        using var compiled = JsonDocument.Parse(stream);
        return compiled.RootElement.GetProperty("bytecode").GetString()!;
    }
}

[Struct("Movement")]
public sealed class MovementOnTheNetwork
{
    [Parameter("bytes32", "id")]
    public byte[] Id { get; set; } = [];

    [Parameter("address", "from", 2)]
    public string From { get; set; } = string.Empty;

    [Parameter("address", "to", 3)]
    public string To { get; set; } = string.Empty;

    [Parameter("uint256", "amount", 4)]
    public BigInteger Amount { get; set; }
}

public sealed class DeskTokenDeployment() : ContractDeploymentMessage(DeskTokenContract.Bytecode);

[Function("record")]
public sealed class RecordMovements : FunctionMessage
{
    [Parameter("tuple[]", "movements", 1, "Movement[]")]
    public List<MovementOnTheNetwork> Movements { get; init; } = [];
}

[Function("totalSupply", "uint256")]
public sealed class ReadTotalSupply : FunctionMessage;

[Function("balancesOf", "uint256[]")]
public sealed class ReadBalances : FunctionMessage
{
    [Parameter("address[]", "accounts")]
    public List<string> Accounts { get; init; } = [];
}
