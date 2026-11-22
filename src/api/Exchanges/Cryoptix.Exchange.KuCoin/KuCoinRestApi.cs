using Cryoptix.Exchange.Api;
using Cryoptix.Exchange.Exceptions;
using Cryoptix.Market.Data;
using CryptoExchange.Net.Objects;
using Kucoin.Net.Enums;
using Kucoin.Net.Interfaces.Clients;
using Kucoin.Net.Objects.Models;
using Kucoin.Net.Objects.Models.Spot;
using KlineInterval = Cryoptix.Market.Data.KlineInterval;
using OrderSide = Cryoptix.Market.Data.OrderSide;
using OrderStatus = Cryoptix.Market.Data.OrderStatus;
using OrderType = Cryoptix.Market.Data.OrderType;

namespace Cryoptix.Exchange.KuCoin
{
    public sealed class KuCoinRestApi(IKucoinRestClient kucoinRestClient) : IExchangeRestApi
    {
        private readonly IKucoinRestClient _kucoinRestClient = kucoinRestClient ?? throw new ArgumentNullException(nameof(kucoinRestClient));
        private int _disposed;

        public Market.Data.Exchange Exchange => Market.Data.Exchange.KuCoin;

        public required string AccountName { get; init; }

        public async Task<Account> GetAccountInfoAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            HttpResult<KucoinAccount[]> result = await _kucoinRestClient.SpotApi.Account.GetAccountsAsync(ct: cancellationToken).ConfigureAwait(false);
            
            KucoinAccount[] accounts = EnsureSuccess(result, "GetAccountInfoAsync");

            Account account = new()
            {
                Name = AccountName,
                Exchange = Exchange,
                Time = DateTime.UtcNow
            };

            foreach (IGrouping<string, KucoinAccount> group in accounts.GroupBy(x => x.Asset, StringComparer.OrdinalIgnoreCase))
            {
                account.Balances.Add(new Balance
                {
                    Asset = group.Key,
                    Free = group.Sum(x => x.Available),
                    Locked = group.Sum(x => x.Holds)
                });
            }

            return account;
        }

        public async Task<List<Kline>> GetKlinesAsync(string symbol, KlineInterval interval, DateTime startTime, DateTime endTime, int? limit, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);

            if (startTime > endTime)
            {
                throw new ArgumentException($"GetKlinesAsync startTime:{startTime} must be less than (or equal to) endTime:{endTime}", nameof(startTime));
            }

            Kucoin.Net.Enums.KlineInterval kucoinInterval = interval.ToKucoinKlineInterval();

            int pageSize = limit ?? 1500;

            if (pageSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), pageSize, "The page size must be greater than zero.");
            }

            if (pageSize > 1500)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), pageSize, "The page size must not exceed 1500.");
            }

            string exchangeSymbol = symbol.ToExchangeSymbol();

            List<KucoinKline> kucoinKlines = [];
            DateTime pageStart = startTime;

            while (pageStart <= endTime)
            {
                cancellationToken.ThrowIfCancellationRequested();

                DateTime nextPageStart = interval.AdvanceIntervals(pageStart, pageSize);

                DateTime pageEnd = nextPageStart > endTime ? endTime : nextPageStart.AddTicks(-1);

                var result = await _kucoinRestClient.SpotApi.ExchangeData.GetKlinesAsync(
                    exchangeSymbol,
                    kucoinInterval,
                    pageStart,
                    pageEnd,
                    cancellationToken).ConfigureAwait(false);

                KucoinKline[] page = EnsureSuccess(result, $"GetKlinesAsync({exchangeSymbol}, {interval}, {pageStart}, {pageEnd})");

                kucoinKlines.AddRange(page);

                if (pageEnd == endTime)
                {
                    break;
                }

                pageStart = nextPageStart;
            }

            return [.. kucoinKlines
                .DistinctBy(x => x.OpenTime)
                .OrderBy(x => x.OpenTime)
                .Select(x => new Kline
                {
                    Symbol = symbol,
                    Interval = interval,
                    Exchange = Exchange,
                    OpenTime = x.OpenTime,
                    CloseTime = interval.AdvanceIntervals(x.OpenTime, 1).AddMilliseconds(-1),
                    Open = x.OpenPrice,
                    High = x.HighPrice,
                    Low = x.LowPrice,
                    Close = x.ClosePrice,
                    Volume = x.Volume,
                    QuoteAssetVolume = x.QuoteVolume,
                    Final = interval.AdvanceIntervals(x.OpenTime, 1).AddMilliseconds(-1) < endTime
                })];
        }

        public async Task<List<Order>> GetOpenOrdersAsync(string? symbol, int? recWindow, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            string? exchangeSymbol = symbol?.ToExchangeSymbol();

            List<Order> orders = [];

            int page = 1;
            int totalPages;
            do
            {
                HttpResult<KucoinPaginated<KucoinOrder>> result = await _kucoinRestClient.SpotApi.Trading.GetOrdersAsync(
                    symbol: exchangeSymbol,
                    status: Kucoin.Net.Enums.OrderStatus.Active,
                    currentPage: page,
                    pageSize: 500,
                    ct: cancellationToken).ConfigureAwait(false);

                KucoinPaginated<KucoinOrder> kucoinPaginatedOrders = EnsureSuccess(result, $"GetOpenOrdersAsync({exchangeSymbol})");

                orders.AddRange(kucoinPaginatedOrders.Items.Select(x => MapOrder(x, x.QuantityFilled)));

                totalPages = kucoinPaginatedOrders.TotalPages;

                page++;
            }
            while (page <= totalPages);

            page = 1;
            do
            {
                HttpResult<KucoinPaginated<KucoinStopOrder>> result = await _kucoinRestClient.SpotApi.Trading.GetStopOrdersAsync(
                    activeOrders: true,
                    symbol: exchangeSymbol,
                    currentPage: page,
                    pageSize: 500,
                    ct: cancellationToken).ConfigureAwait(false);

                KucoinPaginated<KucoinStopOrder> kucoinPaginatedStopOrders = EnsureSuccess(result, $"GetOpenStopOrdersAsync({exchangeSymbol})");

                orders.AddRange(kucoinPaginatedStopOrders.Items.Select(x => MapOrder(x, 0m, isStopOrder: true)));

                totalPages = kucoinPaginatedStopOrders.TotalPages;

                page++;
            }
            while (page <= totalPages);

            return orders;
        }

        public async Task<OrderBook> GetOrderBookAsync(string symbol, int? limit, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);

            if (limit is <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), limit, "The order book limit must be greater than zero.");
            }

            string exchangeSymbol = symbol.ToExchangeSymbol();

            int? requestedLimit = limit;

            HttpResult<KucoinOrderBook> result = limit > 100
                ? await _kucoinRestClient.SpotApi.ExchangeData.GetAggregatedFullOrderBookAsync(exchangeSymbol, cancellationToken).ConfigureAwait(false)
                : await _kucoinRestClient.SpotApi.ExchangeData.GetAggregatedPartialOrderBookAsync(exchangeSymbol, limit is null or > 20 ? 100 : 20, cancellationToken).ConfigureAwait(false);

            KucoinOrderBook book = EnsureSuccess(result, $"GetOrderBookAsync({exchangeSymbol}, {limit})");

            IEnumerable<OrderBookPrice> asks = book.Asks.Select(x => new OrderBookPrice { Price = x.Price, Quantity = x.Quantity });
            IEnumerable<OrderBookPrice> bids = book.Bids.Select(x => new OrderBookPrice { Price = x.Price, Quantity = x.Quantity });

            if (requestedLimit.HasValue)
            {
                asks = asks.Take(requestedLimit.Value);
                bids = bids.Take(requestedLimit.Value);
            }

            return new OrderBook
            {
                Symbol = symbol,
                Exchange = Exchange,
                LastUpdateId = book.Sequence ?? throw new ExchangeApiException(
                    $"GetOrderBookAsync({exchangeSymbol}, {limit}) returned no sequence number.",
                    Exchange.ToString()),
                UpdateTime = book.Timestamp,
                Asks = asks.ToArray(),
                Bids = bids.ToArray()
            };
        }

        public async Task<List<Symbol>> GetSymbolsAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();

            HttpResult<KucoinSymbol[]> result = await _kucoinRestClient.SpotApi.ExchangeData.GetSymbolsAsync(ct: cancellationToken).ConfigureAwait(false);

            KucoinSymbol[] symbols = EnsureSuccess(result, "GetSymbolsAsync");

            return [.. symbols.Select(x => new Symbol
            {
                Name = $"{x.BaseAsset}/{x.QuoteAsset}",
                ExchangeSymbol = x.Symbol,
                Exchange = Exchange,
                BaseAsset = x.BaseAsset,
                BaseAssetPrecision = GetPrecision(x.BaseIncrement),
                QuoteAsset = x.QuoteAsset,
                QuoteAssetPrecision = GetPrecision(x.QuoteIncrement),
                NotionalMinimumValue = x.MinFunds ?? 0m,
                TickSize = x.PriceIncrement,
                LotSize = x.BaseIncrement
            })];
        }

        public async Task<List<Trade>> GetTradesAsync(string symbol, int? limit, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);

            if (limit is <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), limit, "The trade limit must be greater than zero.");
            }

            string exchangeSymbol = symbol.ToExchangeSymbol();

            HttpResult<KucoinTrade[]> result = await _kucoinRestClient.SpotApi.ExchangeData.GetTradeHistoryAsync(exchangeSymbol, cancellationToken).ConfigureAwait(false);

            KucoinTrade[] trades = EnsureSuccess(result, $"GetTradesAsync({exchangeSymbol})");

            IEnumerable<Trade> mapped = trades.Select(x => new Trade
            {
                Symbol = symbol,
                Exchange = Exchange,
                Time = x.Timestamp,
                Id = x.Sequence,
                Price = x.Price,
                BaseQuantity = x.Quantity,
                QuoteQuantity = x.Price * x.Quantity
            });

            return limit.HasValue ? mapped.Take(limit.Value).ToList() : mapped.ToList();
        }

        public async Task<Order> PlaceOrderAsync(ClientOrder clientOrder, int? recWindow, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            ArgumentNullException.ThrowIfNull(clientOrder);
            ArgumentException.ThrowIfNullOrWhiteSpace(clientOrder.Symbol);

            if (clientOrder.Quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(clientOrder), clientOrder.Quantity, "clientOrder.Quantity must be greater than 0.");
            }

            bool isLimit = clientOrder.Type is OrderType.Limit or OrderType.LimitMaker or OrderType.StopLossLimit;
            bool isStop = clientOrder.Type is OrderType.StopLoss or OrderType.StopLossLimit;

            if (isLimit && (!clientOrder.Price.HasValue || clientOrder.Price <= 0))
            {
                throw new ArgumentOutOfRangeException(nameof(clientOrder), clientOrder.Price, "clientOrder.Price must be greater than 0 for limit orders.");
            }

            if (isStop && (!clientOrder.StopPrice.HasValue || clientOrder.StopPrice <= 0))
            {
                throw new ArgumentOutOfRangeException(nameof(clientOrder), clientOrder.StopPrice, "clientOrder.StopPrice must be greater than 0 for stop orders.");
            }

            if (clientOrder.Type is OrderType.TakeProfit or OrderType.TakeProfitLimit)
            {
                throw new NotSupportedException("KuCoin spot stop orders do not provide the shared TakeProfit order semantics.");
            }

            string symbol = clientOrder.Symbol.ToExchangeSymbol();

            KucoinOrderId orderId;

            if (isStop)
            {
                HttpResult<KucoinOrderId> result = await _kucoinRestClient.SpotApi.Trading.PlaceStopOrderAsync(
                    symbol,
                    clientOrder.Side == OrderSide.Buy ? Kucoin.Net.Enums.OrderSide.Buy : Kucoin.Net.Enums.OrderSide.Sell,
                    isLimit ? NewOrderType.Limit : NewOrderType.Market,
                    StopCondition.Loss,
                    stopPrice: clientOrder.StopPrice!.Value,
                    timeInForce: clientOrder.TimeInForce.ToKucoinTimeInForce(),
                    price: clientOrder.Price,
                    quantity: clientOrder.Quantity,
                    ct: cancellationToken).ConfigureAwait(false);

                orderId = EnsureSuccess(result, $"PlaceStopOrderAsync({symbol})");
            }
            else
            {
                HttpResult<KucoinOrderId> result = await _kucoinRestClient.SpotApi.Trading.PlaceOrderAsync(
                    symbol,
                    clientOrder.Side == OrderSide.Buy ? Kucoin.Net.Enums.OrderSide.Buy : Kucoin.Net.Enums.OrderSide.Sell,
                    clientOrder.Type == OrderType.Market ? NewOrderType.Market : NewOrderType.Limit,
                    clientOrder.Quantity,
                    price: clientOrder.Price,
                    timeInForce: clientOrder.TimeInForce.ToKucoinTimeInForce(),
                    postOnly: clientOrder.Type == OrderType.LimitMaker,
                    ct: cancellationToken).ConfigureAwait(false);

                orderId = EnsureSuccess(result, $"PlaceOrderAsync({symbol})");
            }

            return new Order
            {
                AccountName = AccountName,
                Exchange = Exchange,
                Symbol = clientOrder.Symbol,
                CreatedTime = DateTime.UtcNow,
                Id = orderId.Id,
                ClientOrderId = orderId.ClientOrderId,
                Price = clientOrder.Price ?? 0m,
                StopPrice = clientOrder.StopPrice,
                OriginalQuantity = clientOrder.Quantity,
                QuantityRemaining = clientOrder.Quantity,
                TimeInForce = clientOrder.TimeInForce,
                Type = clientOrder.Type,
                Side = clientOrder.Side,
                Status = OrderStatus.New,
                IsWorking = true
            };
        }

        public async Task<string> CancelOrderAsync(string symbol, string orderId, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
            ArgumentException.ThrowIfNullOrWhiteSpace(orderId);

            HttpResult<KucoinCanceledOrders> result = await _kucoinRestClient.SpotApi.Trading.CancelOrderAsync(orderId, cancellationToken).ConfigureAwait(false);

            if (result.Success)
            {
                return orderId;
            }

            HttpResult<KucoinCanceledOrders> stopResult = await _kucoinRestClient.SpotApi.Trading.CancelStopOrderAsync(orderId, cancellationToken).ConfigureAwait(false);

            if (stopResult.Success)
            {
                return orderId;
            }

            throw new ExchangeApiException(
                $"CancelOrderAsync({symbol.ToExchangeSymbol()}, {orderId}) failed: {result.Error?.Message ?? "unknown order cancellation error"}; stop order cancellation failed: {stopResult.Error?.Message ?? "unknown stop-order cancellation error"}",
                Exchange.ToString(),
                result.Error?.Exception ?? stopResult.Error?.Exception);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _kucoinRestClient.Dispose();
            }

            GC.SuppressFinalize(this);
        }

        private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed != 0, nameof(KuCoinRestApi));

        private Order MapOrder(KucoinOrderBase order, decimal quantityFilled, bool? isStopOrder = null)
        {
            OrderType type = order.Type.ToString() switch
            {
                "Market" => OrderType.Market,
                "MarketStop" => OrderType.StopLoss,
                "LimitStop" => OrderType.StopLossLimit,
                _ => OrderType.Limit
            };

            bool isActive = isStopOrder ?? order.IsActive == true;

            decimal averageFillPrice = quantityFilled > 0m && order is KucoinOrder spotOrder
                ? (spotOrder.QuoteQuantityFilled ?? 0m) / quantityFilled
                : 0m;

            decimal quantity = order.Quantity ?? 0m;

            return new Order
            {
                AccountName = AccountName,
                Exchange = Exchange,
                Symbol = order.Symbol.ToApplicationSymbol(),
                CreatedTime = order.CreateTime,
                Id = order.Id,
                ClientOrderId = order.ClientOrderId,
                Price = order.Price ?? 0m,
                AverageFillPrice = averageFillPrice > 0m ? averageFillPrice : null,
                StopPrice = order.StopPrice,
                OriginalQuantity = quantity,
                QuantityFilled = quantityFilled,
                QuantityRemaining = Math.Max(0m, quantity - quantityFilled),
                TimeInForce = order.TimeInForce.FromKucoinTimeInForce(),
                Type = type,
                Side = order.Side == Kucoin.Net.Enums.OrderSide.Buy ? OrderSide.Buy : OrderSide.Sell,
                Status = GetOrderStatus(isActive, quantityFilled, quantity),
                IsWorking = isActive
            };
        }

        private static OrderStatus GetOrderStatus(bool isActive, decimal quantityFilled, decimal quantity)
        {
            if (isActive)
            {
                return quantityFilled > 0m ? OrderStatus.PartiallyFilled : OrderStatus.New;
            }

            return quantity > 0m && quantityFilled >= quantity ? OrderStatus.Filled : OrderStatus.Canceled;
        }

        private static int GetPrecision(decimal increment) => decimal.GetBits(increment)[3] >> 16 & 0x7F;

        private static T EnsureSuccess<T>(HttpResult<T> result, string operation)
        {
            if (!result.Success)
            {
                throw new ExchangeApiException(
                    $"{operation} failed: {result.Error?.Message ?? "unknown KuCoin error"}",
                    global::Cryoptix.Market.Data.Exchange.KuCoin.ToString(),
                    result.Error?.Exception);
            }

            return result.Data ?? throw new ExchangeApiException(
                $"{operation} succeeded without returning data.",
                global::Cryoptix.Market.Data.Exchange.KuCoin.ToString());
        }
    }
}
