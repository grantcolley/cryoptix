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
            Exchange = MarketExchange.Binance
        };
        Func<IStrategyProcessor> factory = () => Mock.Of<IStrategyProcessor>();

        catalog.SetupGet(c => c.Keys).Returns([StrategyProcessorType.MarketEvent]);
        catalog.Setup(c => c.TryCreate(StrategyProcessorType.MarketEvent, out factory)).Returns(true);
        exchangeApiFactory.Setup(f => f.GetApi(MarketExchange.Binance)).Returns(CreateExchangeApi());
        queue.Setup(q => q.EnqueueAsync(It.Is<StrategyCommand>(c => c.StrategyCommandType == StrategyCommandType.Start && c.Strategy == strategy), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        var controller = CreateController(stateStore, queue.Object, catalog.Object, exchangeApiFactory.Object);

        StrategyCommandResult result = await controller.StartAsync(strategy, CancellationToken.None);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status202Accepted, result.StatusCode);
        Assert.AreSequenceEqual([StrategyProcessorType.MarketEvent], [.. controller.GetAvailableStrategies()]);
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
            Exchange = MarketExchange.KuCoin
        };
        Func<IStrategyProcessor> factory = () => Mock.Of<IStrategyProcessor>();

        catalog.Setup(c => c.TryCreate(StrategyProcessorType.MarketEvent, out factory)).Returns(true);
        exchangeApiFactory.Setup(f => f.GetApi(MarketExchange.KuCoin)).Returns(CreateExchangeApi());
        queue.Setup(q => q.EnqueueAsync(It.Is<StrategyCommand>(c => c.StrategyCommandType == StrategyCommandType.Start && c.Strategy == strategy), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        StrategyCommandResult result = await CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object)
            .StartAsync(strategy, CancellationToken.None);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status202Accepted, result.StatusCode);
        exchangeApiFactory.VerifyAll();
        queue.VerifyAll();
    }

    [TestMethod]
    public async Task StartRejectsOmittedExchangeBeforeEnqueueing()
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
        StringAssert.Contains(result.Message!, "not supported");
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        exchangeApiFactory.Verify(f => f.GetApi(It.IsAny<MarketExchange>()), Times.Never);
    }

    [TestMethod]
    public async Task StartRejectsUndefinedExchangeBeforeEnqueueing()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var strategy = new Strategy.Strategies.Strategy { Exchange = (MarketExchange)99 };

        StrategyCommandResult result = await CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object)
            .StartAsync(strategy, CancellationToken.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status400BadRequest, result.StatusCode);
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        exchangeApiFactory.Verify(f => f.GetApi(It.IsAny<MarketExchange>()), Times.Never);
    }

    [TestMethod]
    public async Task StartRejectsKuCoinWithoutPassphrase()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        exchangeApiFactory.Setup(f => f.GetApi(MarketExchange.KuCoin)).Returns(CreateExchangeApi());
        var controller = new StrategyController(
            new StrategyStateStore(NullLogger<StrategyStateStore>.Instance),
            queue.Object,
            catalog.Object,
            exchangeApiFactory.Object,
            new Credentials { AccountName = "account", ApiKey = "key", ApiSecret = "secret" });

        StrategyCommandResult result = await controller.StartAsync(
            new Strategy.Strategies.Strategy { Exchange = MarketExchange.KuCoin },
            CancellationToken.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status400BadRequest, result.StatusCode);
        StringAssert.Contains(result.Message!, nameof(Credentials.ApiPassPhrase));
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task StartReturnsNotFoundWhenProcessorMissing()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Strict);
        var exchangeApiFactory = new Mock<IExchangeApiFactory>(MockBehavior.Strict);
        var strategy = new Strategy.Strategies.Strategy { Name = "Demo", StrategyProcessorType = StrategyProcessorType.MarketEvent, Exchange = MarketExchange.Binance };
        Func<IStrategyProcessor> factory = null!;
        exchangeApiFactory.Setup(f => f.GetApi(MarketExchange.Binance)).Returns(CreateExchangeApi());
        catalog.Setup(c => c.TryCreate(StrategyProcessorType.MarketEvent, out factory)).Returns(false);
        var controller = CreateController(new StrategyStateStore(NullLogger<StrategyStateStore>.Instance), queue.Object, catalog.Object, exchangeApiFactory.Object);

        StrategyCommandResult result = await controller.StartAsync(strategy, CancellationToken.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status404NotFound, result.StatusCode);
        queue.Verify(q => q.EnqueueAsync(It.IsAny<StrategyCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task UpdateRejectsExchangeChangeAndStopEnqueues()
    {
        var queue = new Mock<IStrategyCommandQueue>(MockBehavior.Strict);
        var catalog = new Mock<IStrategyProcessorCatalog>(MockBehavior.Loose);
        var stateStore = new StrategyStateStore(NullLogger<StrategyStateStore>.Instance);
        stateStore.Set(new StrategyStatus { Strategy = new Strategy.Strategies.Strategy { Name = "Demo", Exchange = MarketExchange.Binance } });
        var controller = CreateController(stateStore, queue.Object, catalog.Object, Mock.Of<IExchangeApiFactory>());
        var strategy = new Strategy.Strategies.Strategy { Name = "Demo", Exchange = MarketExchange.KuCoin };

        queue.Setup(q => q.EnqueueAsync(It.Is<StrategyCommand>(c => c.StrategyCommandType == StrategyCommandType.Stop && c.Strategy == null), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        StrategyCommandResult update = await controller.UpdateAsync(strategy, CancellationToken.None);
        StrategyCommandResult stop = await controller.StopAsync(CancellationToken.None);

        Assert.IsFalse(update.Success);
        Assert.AreEqual(StrategyControllerStatusCodes.Status400BadRequest, update.StatusCode);
        StringAssert.Contains(update.Message!, "Stop the strategy");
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
            new Credentials { AccountName = "account", ApiKey = "key", ApiSecret = "secret", ApiPassPhrase = "passphrase" });

    private static ExchangeApi CreateExchangeApi() => new()
    {
        RestApi = Mock.Of<IExchangeRestApi>(),
        SubscriptionsApi = Mock.Of<IExchangeSubscriptionApi>()
    };
}
