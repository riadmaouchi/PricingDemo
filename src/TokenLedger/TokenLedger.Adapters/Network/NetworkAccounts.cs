using System.Security.Cryptography;
using System.Text;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Signer;
using Nethereum.Util;
using Nethereum.Web3.Accounts;

namespace TokenLedger.Adapters.Network;

public sealed class NetworkAccounts(string signerSecret)
{
    private const int AddressLength = 20;

    private readonly byte[] secret = Encoding.UTF8.GetBytes(signerSecret);

    public string SignerAddress => new EthECKey(Derived("signer"), isPrivate: true).GetPublicAddress();

    public Account SignerOn(long chainId) => new(Derived("signer"), chainId);

    public string AddressOf(string accountId) => AddressDerivedFrom($"account:{accountId}");

    public string PledgeAddressOf(string accountId) => AddressDerivedFrom($"pledge:{accountId}");

    private string AddressDerivedFrom(string name) => AddressUtil.Current.ConvertToChecksumAddress(Derived(name)[^AddressLength..].ToHex(prefix: true));

    private byte[] Derived(string name) => HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(name));
}
