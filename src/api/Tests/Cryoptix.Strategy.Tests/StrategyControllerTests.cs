using Cryoptix.Exchange.Api;
using Cryoptix.Market.Data;
using Cryoptix.Strategy.Catalog;
using Cryoptix.Strategy.Command;
using Cryoptix.Strategy.Controller;
using Cryoptix.Strategy.Processor;
using Cryoptix.Strategy.State;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text.Json;
using MarketExchange = global::Cryoptix.Market.Data.Exchange;

namespace Cryoptix.Strategy.Tests;

[TestClass]
public sealed class StrategyControllerTests
{
    [TestMethod]
    public void ExchangeIsNotSerializedOrAcceptedFromClient()
    {
        string json = JsonSerializer.Serialize(new Strategy.Strategies.Strategy
        {
            Profile = "binance",
            Exchange = MarketExchange.Binance
        });
        Strategy.Strategies.Strategy strategy = JsonSerializer.Deserialize<Strategy.Strategies.Strategy>("{\"exchange\":2}")!;

        Assert.IsFalse(json.Contains("exchange", StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual(MarketExchange.Unknown, strategy.Exchange);
    }

    [TestMethod]
    public async Task StartEnqueuesWhenProcessorExists()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var stateStore = new StrategyStateStore(NullLogger<StrategyStateStore>.Instance);
        var strategy = new Strategy.Strategies.Strategy
        {
            Name = "Demo",
            StrategyProcessorType = StrategyProcessorType.MarketEvent,
            Profile = "binance",
            Exchange = MarketExchange.KuCoin
        };
        Func<IStrategyProcessor> factory = () => Mock.Of<IStrategyProcessor>();

        catalog.Setup(c => c.TryCreate(StrategyProcessorType.MarketEvent, out factory)).Returns(true);
        exchangeApiFactory.Setup(f => f.IsSupported(MarketExchange.Binance)).Returns(true);
        queue.Setup(q => q.EnqueueAsync(It.Is<StrategyCommand>(c => c.StrategyCommandType == StrategyCommandType.Start && c.Strategy == strategy && c.Strategy.Exchange == MarketExchange.Binance), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        var controller = CreateController(stateStore, queue.Object, catalog.Object, exchangeApiFactory.Object);

        StrategyCommandResult result = await controller.StartAsync(strategy, CancellationToken.None);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status202Accepted, result.StatusCode);
        Assert.AreEqual(MarketExchange.Binance, strategy.Exchange);
        exchangeApiFactory.VerifyAll();
        queue.VerifyAll();
    }

    [TestMethod]
    public async Task StartAcceptsKuCoinAndSelectsItsApis()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var strategy = new Strategy.Strategies.Strategy
        {
            Name = "Demo",
            StrategyProcessorType = StrategyProcessorType.MarketEvent,
            Profile = "kucoin",
            Exchange = MarketExchange.Binance
        };
        Func<IStrategyProcessor> factory = () => Mock.Of<IStrategyProcessor>();

        catalog.Setup(c => c.TryCreate(StrategyProcessorType.MarketEvent, out factory)).Returns(true);
        exchangeApiFactory.Setup(f => f.IsSupported(MarketExchange.KuCoin)).Returns(true);
        queue.Setup(q => q.EnqueueAsync(It.Is<StrategyCommand>(c => c.StrategyCommandType == StrategyCommandType.Start && c.Strategy == strategy && c.Strategy.Exchange == MarketExchange.KuCoin), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        StrategyCommandResult result = await CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object)
            .StartAsync(strategy, CancellationToken.None);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status202Accepted, result.StatusCode);
        Assert.AreEqual(MarketExchange.KuCoin, strategy.Exchange);
        exchangeApiFactory.VerifyAll();
        queue.VerifyAll();
    }

    [TestMethod]
    public async Task StartRejectsMissingProfileBeforeEnqueueing()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var strategy = JsonSerializer.Deserialize<Strategy.Strategies.Strategy>("{}")!;

        Assert.AreEqual(MarketExchange.Unknown, strategy.Exchange);
        StrategyCommandResult result = await CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object)
            .StartAsync(strategy, CancellationToken.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status400BadRequest, result.StatusCode);
        StringAssert.Contains(result.Message!, "profile");
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        exchangeApiFactory.Verify(f => f.IsSupported(It.IsAny<MarketExchange>()), Times.Never);
    }

    [TestMethod]
    public async Task StartRejectsUnknownProfileBeforeEnqueueing()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var strategy = new Strategy.Strategies.Strategy { Profile = "unknown" };

        StrategyCommandResult result = await CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object)
            .StartAsync(strategy, CancellationToken.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status400BadRequest, result.StatusCode);
        StringAssert.Contains(result.Message!, "profile");
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        exchangeApiFactory.Verify(f => f.IsSupported(It.IsAny<MarketExchange>()), Times.Never);
    }

    [TestMethod]
    public async Task StartReturnsNotFoundWhenProcessorMissing()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var strategy = new Strategy.Strategies.Strategy { Name = "Demo", StrategyProcessorType = StrategyProcessorType.MarketEvent, Profile = "binance" };
        Func<IStrategyProcessor> factory = null!;
        exchangeApiFactory.Setup(f => f.IsSupported(MarketExchange.Binance)).Returns(true);
        catalog.Setup(c => c.TryCreate(StrategyProcessorType.MarketEvent, out factory)).Returns(false);
        var controller = CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object);

        StrategyCommandResult result = await controller.StartAsync(strategy, CancellationToken.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status404NotFound, result.StatusCode);
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateRejectsProfileChangeAndStopEnqueues()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Loose);
        var stateStore = new StrategyStateStore(NullLogger<StrategyStateStore>.Instance);
        stateStore.Set(new StrategyStatus { Strategy = new Strategy.Strategies.Strategy { Name = "Demo", Profile = "binance", Exchange = MarketExchange.Binance } });
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        exchangeApiFactory.Setup(f => f.IsSupported(MarketExchange.KuCoin)).Returns(true);
        var controller = CreateController(stateStore, queue.Object, catalog.Object, exchangeApiFactory.Object);
        var strategy = new Strategy.Strategies.Strategy { Name = "Demo", Profile = "kucoin" };

        queue.Setup(q => q.EnqueueAsync(It.Is<StrategyCommand>(c => c.StrategyCommandType == StrategyCommandType.Stop && c.Strategy == null), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        StrategyCommandResult update = await controller.UpdateAsync(strategy, CancellationToken.None);
        StrategyCommandResult stop = await controller.StopAsync(CancellationToken.None);

        Assert.IsFalse(update.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status400BadRequest, update.StatusCode);
        StringAssert.Contains(update.Message!, "change profiles");
        Assert.IsTrue(stop.Success);
        queue.VerifyAll();
    }

    private static StrategyController CreateController(
        StrategyStateStore stateStore,
        IStrategyCommandQueue queue,
        IStrategyProcessorCatalog catalog,
        IExchangeApiFactory exchangeApiFactory) => new(
            stateStore,
            queue,
            catalog,
            exchangeApiFactory,
            [
                new Credentials { Profile = "binance", Exchange = MarketExchange.Binance, SubscribeToAccountUpdates = false, AccountName = "account", ApiKey = "key", ApiSecret = "secret" },
                new Credentials { Profile = "kucoin", Exchange = MarketExchange.KuCoin, SubscribeToAccountUpdates = false, AccountName = "account", ApiKey = "key", ApiSecret = "secret", ApiPassPhrase = "passphrase" }
            ]);
}
