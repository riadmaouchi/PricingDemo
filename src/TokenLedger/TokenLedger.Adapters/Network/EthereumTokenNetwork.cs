using System.Numerics;
using Microsoft.Extensions.Options;
using Nethereum.ABI.FunctionEncoding;
using Nethereum.Contracts;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Util;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Network;

public sealed class EthereumTokenNetwork : ITokenNetwork
{
    private const string NoCode = "0x";

    private readonly NetworkAccounts accounts;
    private readonly RpcClient client;
    private readonly Web3 reader;

    public EthereumTokenNetwork(HttpClient httpClient, IOptions<TokenNetworkOptions> options)
    {
        accounts = new NetworkAccounts(options.Value.SignerSecret);
        client = new RpcClient(options.Value.Address, httpClient);
        reader = new Web3(client);
    }

    public Task<TokenNetwork?> FindAsync(CancellationToken cancellationToken) => ReachedAsync(async () =>
    {
        var network = await IdentifyAsync(cancellationToken);
        return await HoldsTheTokenAsync(network, cancellationToken) ? network : null;
    });

    public Task<TokenNetwork> OpenAsync(CancellationToken cancellationToken) => ReachedAsync(async () =>
    {
        var network = await IdentifyAsync(cancellationToken);
        if (!await HoldsTheTokenAsync(network, cancellationToken))
        {
            await DeployAsync(network, cancellationToken);
        }

        return network;
    });

    public Task<string> RecordAsync(TokenNetwork network, IReadOnlyList<TokenMovement> movements, CancellationToken cancellationToken) => ReachedAsync(async () =>
    {
        var signer = accounts.SignerOn(network.ChainId);
        var message = DeskTokenContract.RecordingOf(movements, accounts, await TransactionsSentByAsync(signer, cancellationToken));
        var receipt = await PayingTheGasPriceOfTheNetwork(signer).Eth.GetContractTransactionHandler<RecordMovements>().SendRequestAndWaitForReceiptAsync(network.Contract, message, cancellationToken);
        return Succeeded(receipt).TransactionHash;
    });

    public Task<NetworkHoldings> ReadHoldingsAsync(TokenNetwork network, IReadOnlyList<string> accountIds, CancellationToken cancellationToken) => ReachedAsync(async () =>
    {
        var contract = reader.Eth.GetContractHandler(network.Contract);
        var block = new BlockParameter(await reader.Eth.Blocks.GetBlockNumber.SendRequestAsync().WaitAsync(cancellationToken));
        var issued = await contract.QueryAsync<ReadTotalSupply, BigInteger>(new ReadTotalSupply(), block).WaitAsync(cancellationToken);
        var balances = await contract.QueryAsync<ReadBalances, List<BigInteger>>(DeskTokenContract.BalancesAndPledgesOf(accountIds, accounts), block).WaitAsync(cancellationToken);
        return new NetworkHoldings(
            DeskTokenContract.TokensOf(issued),
            [.. accountIds.Select((accountId, index) => new AccountHolding(accountId, DeskTokenContract.TokensOf(balances[2 * index]), DeskTokenContract.TokensOf(balances[2 * index + 1])))]);
    });

    private Web3 PayingTheGasPriceOfTheNetwork(Account signer)
    {
        var web3 = new Web3(signer, client);
        web3.TransactionManager.UseLegacyAsDefault = true;
        return web3;
    }

    private async Task<TokenNetwork> IdentifyAsync(CancellationToken cancellationToken)
    {
        var chainId = (long)(await reader.Eth.ChainId.SendRequestAsync().WaitAsync(cancellationToken)).Value;
        var name = TestNetworks.NameOf(chainId) ?? throw new TokenNetworkUnavailableException($"Network {chainId} is not a known test network: the simulated token never goes there.");
        var genesis = await reader.Eth.Blocks.GetBlockWithTransactionsHashesByNumber.SendRequestAsync(new BlockParameter(0)).WaitAsync(cancellationToken);
        return new TokenNetwork(name, chainId, ContractUtils.CalculateContractAddress(accounts.SignerOn(chainId).Address, BigInteger.Zero), genesis.BlockHash);
    }

    private async Task<bool> HoldsTheTokenAsync(TokenNetwork network, CancellationToken cancellationToken) =>
        await reader.Eth.GetCode.SendRequestAsync(network.Contract).WaitAsync(cancellationToken) is not (null or NoCode);

    private async Task DeployAsync(TokenNetwork network, CancellationToken cancellationToken)
    {
        var signer = accounts.SignerOn(network.ChainId);
        if (await TransactionsSentByAsync(signer, cancellationToken) > BigInteger.Zero)
        {
            throw new TokenNetworkUnavailableException($"The signer {signer.Address} already sent transactions on {network.Name} without holding the token: give the ledger a secret of its own.");
        }

        Succeeded(await PayingTheGasPriceOfTheNetwork(signer).Eth.GetContractDeploymentHandler<DeskTokenDeployment>()
            .SendRequestAndWaitForReceiptAsync(new DeskTokenDeployment { Nonce = BigInteger.Zero }, cancellationToken));
    }

    private async Task<BigInteger> TransactionsSentByAsync(Account signer, CancellationToken cancellationToken) =>
        (await reader.Eth.Transactions.GetTransactionCount.SendRequestAsync(signer.Address, BlockParameter.CreateLatest()).WaitAsync(cancellationToken)).Value;

    private static TransactionReceipt Succeeded(TransactionReceipt receipt) =>
        receipt.Succeeded() ? receipt : throw new TokenNetworkUnavailableException($"The network refused transaction {receipt.TransactionHash}.");

    private async Task<T> ReachedAsync<T>(Func<Task<T>> ask)
    {
        try
        {
            return await ask();
        }
        catch (Exception exception) when (exception is RpcResponseException or RpcClientUnknownException or RpcClientTimeoutException or HttpRequestException or SmartContractRevertException or SmartContractCustomErrorRevertException)
        {
            throw new TokenNetworkUnavailableException($"The test network did not take the call of the ledger, which signs as {accounts.SignerAddress}.", exception);
        }
    }
}
