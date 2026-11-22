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
    public void GetApiReturnsBothImplementationsForSelectedExchange(MarketExchange exchange)
    {
        Mock<IExchangeRestApi> binanceRest = new();
        binanceRest.SetupGet(api => api.Exchange).Returns(MarketExchange.Binance);
        Mock<IExchangeRestApi> kuCoinRest = new();
        kuCoinRest.SetupGet(api => api.Exchange).Returns(MarketExchange.KuCoin);
        Mock<IExchangeSubscriptionApi> binanceSubscriptions = new();
        binanceSubscriptions.SetupGet(api => api.Exchange).Returns(MarketExchange.Binance);
        Mock<IExchangeSubscriptionApi> kuCoinSubscriptions = new();
        kuCoinSubscriptions.SetupGet(api => api.Exchange).Returns(MarketExchange.KuCoin);

        ExchangeApiFactory factory = new(
            [binanceRest.Object, kuCoinRest.Object],
            [binanceSubscriptions.Object, kuCoinSubscriptions.Object]);

        ExchangeApi api = factory.GetApi(exchange);

        Assert.AreSame(exchange == MarketExchange.Binance ? binanceRest.Object : kuCoinRest.Object, api.RestApi);
        Assert.AreSame(exchange == MarketExchange.Binance ? binanceSubscriptions.Object : kuCoinSubscriptions.Object, api.SubscriptionsApi);
    }
}
