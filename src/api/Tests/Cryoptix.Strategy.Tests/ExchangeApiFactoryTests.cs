using Cryoptix.Exchange.Api;
using Cryoptix.Market.Data;
using Moq;
using MarketExchange = global::Cryoptix.Market.Data.Exchange;

namespace Cryoptix.Strategy.Tests;

[TestClass]
public sealed class ExchangeApiFactoryTests
{
    [DataTestMethod]
    [DataRow(MarketExchange.Binance)]
    [DataRow(MarketExchange.KuCoin)]
    public void GetApiCreatesRestApiUsingSelectedCredentialProfile(MarketExchange exchange)
    {
        Credentials credentials = new()
        {
            Profile = "selected",
            Exchange = exchange,
            SubscribeToAccountUpdates = true,
            AccountName = "account",
            ApiKey = "key",
            ApiSecret = "secret",
            ApiPassPhrase = "passphrase"
        };
        Mock<IExchangeRestApi> binanceRest = new();
        Mock<IExchangeRestApi> kuCoinRest = new();
        Mock<IExchangeSubscriptionApi> binanceSubscriptions = new();
        binanceSubscriptions.SetupGet(api => api.Exchange).Returns(MarketExchange.Binance);
        Mock<IExchangeSubscriptionApi> kuCoinSubscriptions = new();
        kuCoinSubscriptions.SetupGet(api => api.Exchange).Returns(MarketExchange.KuCoin);

        ExchangeApiFactory factory = new(
            new Dictionary<MarketExchange, Func<Credentials, IExchangeRestApi>>
            {
                [MarketExchange.Binance] = selectedCredentials =>
                {
                    Assert.AreSame(credentials, selectedCredentials);
                    return binanceRest.Object;
                },
                [MarketExchange.KuCoin] = selectedCredentials =>
                {
                    Assert.AreSame(credentials, selectedCredentials);
                    return kuCoinRest.Object;
                }
            },
            [binanceSubscriptions.Object, kuCoinSubscriptions.Object]);

        ExchangeApi api = factory.GetApi(credentials);

        Assert.AreSame(exchange == MarketExchange.Binance ? binanceRest.Object : kuCoinRest.Object, api.RestApi);
        Assert.AreSame(exchange == MarketExchange.Binance ? binanceSubscriptions.Object : kuCoinSubscriptions.Object, api.SubscriptionsApi);
        Assert.IsTrue(factory.IsSupported(exchange));
    }
}
