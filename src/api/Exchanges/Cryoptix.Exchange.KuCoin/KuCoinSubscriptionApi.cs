using Cryoptix.Exchange.Api;
using Cryoptix.Exchange.Exceptions;
using Cryoptix.Market.Args;
using Cryoptix.Market.Data;
using CryptoExchange.Net.Interfaces;
using CryptoExchange.Net.Objects;
using CryptoExchange.Net.Objects.Sockets;
using Kucoin.Net;
using Kucoin.Net.Clients;
using Kucoin.Net.Objects.Models.Spot;
using Kucoin.Net.Objects.Models.Spot.Socket;
using Kucoin.Net.SymbolOrderBooks;
using KlineInterval = Cryoptix.Market.Data.KlineInterval;

namespace Cryoptix.Exchange.KuCoin
{
    public sealed class KuCoinSubscriptionApi : IExchangeSubscriptionApi
    {
        public Market.Data.Exchange Exchange => Market.Data.Exchange.KuCoin;

        public async Task<IAsyncDisposable> SubscribeToAccountUpdatesAsync(Credentials user, Action<AccountEventArgs> onCallback, Action<Exception> onError, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(user);
            ArgumentException.ThrowIfNullOrWhiteSpace(user.AccountName);
            ArgumentException.ThrowIfNullOrWhiteSpace(user.ApiKey);
            ArgumentException.ThrowIfNullOrWhiteSpace(user.ApiSecret);
            ArgumentException.ThrowIfNullOrWhiteSpace(user.ApiPassPhrase);
            ArgumentNullException.ThrowIfNull(onCallback);
            ArgumentNullException.ThrowIfNull(onError);
            cancellationToken.ThrowIfCancellationRequested();

            CancellationTokenRegistration cancellationTokenRegistration = default;
            UpdateSubscription? updateSubscription = null;

            KucoinCredentials apiCredentials = new(user.ApiKey, user.ApiSecret, user.ApiPassPhrase);
            KucoinRestClient restClient = new(options => options.ApiCredentials = apiCredentials);
            KucoinSocketClient socketClient = new(options => options.ApiCredentials = apiCredentials);

            object sync = new();
            Dictionary<(string AccountId, string Asset), Balance> balances = [];
            Queue<KucoinBalanceUpdate> pendingUpdates = [];
            bool initialized = false;
            bool disposed = false;

            Account BuildAccount(DateTime time)
            {
                Account account = new() { Name = user.AccountName, Exchange = Exchange, Time = time };

                foreach (IGrouping<string?, Balance> group in balances.Values.GroupBy(x => x.Asset, StringComparer.OrdinalIgnoreCase))
                {
                    account.Balances.Add(new Balance
                    {
                        Asset = group.Key,
                        Free = group.Sum(x => x.Free),
                        Locked = group.Sum(x => x.Locked)
                    });
                }

                return account;
            }

            void PublishBalance(KucoinBalanceUpdate update)
            {
                Exception? callbackException = null;

                lock (sync)
                {
                    if (disposed)
                    {
                        return;
                    }

                    if (!initialized)
                    {
                        pendingUpdates.Enqueue(update);
                        return;
                    }

                    balances[(update.AccountId, update.Asset)] = new Balance
                    {
                        Asset = update.Asset,
                        Free = update.Available,
                        Locked = update.Hold
                    };

                    try
                    {
                        onCallback(new AccountEventArgs { Account = BuildAccount(update.Timestamp) });
                    }
                    catch (Exception ex)
                    {
                        callbackException = ex;
                    }
                }

                if (callbackException != null)
                {
                    SafeOnError(callbackException, onError);
                }
            }

            AsyncSubscription handle = new(async () =>
            {
                cancellationTokenRegistration.Dispose();

                lock (sync)
                {
                    disposed = true;
                }

                if (updateSubscription != null)
                {
                    try { await updateSubscription.CloseAsync().ConfigureAwait(false); }
                    catch (Exception ex) { SafeOnError(ex, onError); }
                }

                try { socketClient.Dispose(); }
                catch (Exception ex) { SafeOnError(ex, onError); }

                restClient.Dispose();
            });

            try
            {
                WebSocketResult<UpdateSubscription> subscriptionResult = await socketClient.SpotApi.SubscribeToBalanceUpdatesAsync(
                    data => PublishBalance(data.Data),
                    cancellationToken).ConfigureAwait(false);

                if (!subscriptionResult.Success)
                {
                    throw new ExchangeApiException(
                        $"SubscribeToAccountUpdatesAsync({user.AccountName}) failed: {subscriptionResult.Error?.Message ?? "unknown KuCoin error"}",
                        Exchange.ToString(),
                        subscriptionResult.Error?.Exception);
                }

                updateSubscription = subscriptionResult.Data;

                cancellationToken.ThrowIfCancellationRequested();

                var accountResult = await restClient.SpotApi.Account.GetAccountsAsync(ct: cancellationToken).ConfigureAwait(false);
                KucoinAccount[] accounts = EnsureSuccess(accountResult, "GetAccountInfoAsync");

                Exception? callbackException = null;

                lock (sync)
                {
                    foreach (KucoinAccount account in accounts)
                    {
                        balances[(account.Id, account.Asset)] = new Balance
                        {
                            Asset = account.Asset,
                            Free = account.Available,
                            Locked = account.Holds
                        };
                    }

                    while (pendingUpdates.TryDequeue(out KucoinBalanceUpdate? pending))
                    {
                        balances[(pending.AccountId, pending.Asset)] = new Balance
                        {
                            Asset = pending.Asset,
                            Free = pending.Available,
                            Locked = pending.Hold
                        };
                    }

                    initialized = true;

                    try
                    {
                        onCallback(new AccountEventArgs { Account = BuildAccount(DateTime.UtcNow) });
                    }
                    catch (Exception ex)
                    {
                        callbackException = ex;
                    }
                }

                if (callbackException != null)
                {
                    SafeOnError(callbackException, onError);
                }

                RegisterCancellation(handle, cancellationToken, onError, ref cancellationTokenRegistration);

                return handle;
            }
            catch (Exception ex)
            {
                await handle.DisposeAsync().ConfigureAwait(false);

                if (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    SafeOnError(ex, onError);
                }

                throw;
            }
        }

        public Task<IAsyncDisposable> SubscribeToKlineUpdatesAsync(string symbol, KlineInterval interval, Action<KlineEventArgs> onCallback, Action<Exception> onError, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
            ArgumentNullException.ThrowIfNull(onCallback);
            ArgumentNullException.ThrowIfNull(onError);

            Kucoin.Net.Enums.KlineInterval kucoinInterval = interval.ToKucoinKlineInterval();

            string exchangeSymbol = symbol.ToExchangeSymbol();

            KucoinSocketClient socketClient = new();

            return SubscribeAsync<KucoinStreamCandle>(
                socketClient,
                (callback, ct) => socketClient.SpotApi.SubscribeToKlineUpdatesAsync(exchangeSymbol, kucoinInterval, callback, ct),
                data =>
                {
                    KucoinKline candle = data.Candles;
                    DateTime closeTime = interval.AdvanceInterval(candle.OpenTime).AddMilliseconds(-1);

                    Kline kline = new()
                    {
                        Symbol = symbol,
                        Interval = interval,
                        Exchange = Exchange,
                        OpenTime = candle.OpenTime,
                        CloseTime = closeTime,
                        Open = candle.OpenPrice,
                        Close = candle.ClosePrice,
                        High = candle.HighPrice,
                        Low = candle.LowPrice,
                        Volume = candle.Volume,
                        QuoteAssetVolume = candle.QuoteVolume,
                        Final = data.Timestamp >= closeTime
                    };

                    onCallback(new KlineEventArgs { Klines = [kline] });
                },
                onError,
                cancellationToken,
                $"SubscribeToKlineUpdatesAsync({exchangeSymbol}, {interval})");
        }

        public async Task<IAsyncDisposable> SubscribeToOrderBookAsync(string symbol, int? limit, Action<OrderBookEventArgs> onCallback, Action<Exception> onError, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
            ArgumentNullException.ThrowIfNull(onCallback);
            ArgumentNullException.ThrowIfNull(onError);

            if (limit is <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), limit, "The order book limit must be greater than zero.");
            }

            KucoinSpotSymbolOrderBook book = new(symbol.ToExchangeSymbol(), options => options.Limit = limit);
            object sync = new();
            bool disposed = false;
            CancellationTokenRegistration cancellationTokenRegistration = default;

            void Publish()
            {
                Exception? callbackException = null;
                lock (sync)
                {
                    if (disposed)
                    {
                        return;
                    }

                    try
                    {
                        (ISymbolOrderBookEntry[] bids, ISymbolOrderBookEntry[] asks) = book.Book;

                        OrderBook orderBook = new()
                        {
                            Symbol = symbol,
                            Exchange = Exchange,
                            LastUpdateId = book.LastSequenceNumber,
                            UpdateTime = book.UpdateTime,
                            BestAsk = new OrderBookPrice { Price = book.BestAsk.Price, Quantity = book.BestAsk.Quantity },
                            BestBid = new OrderBookPrice { Price = book.BestBid.Price, Quantity = book.BestBid.Quantity },
                            Asks = [.. asks.Select(x => new OrderBookPrice { Price = x.Price, Quantity = x.Quantity })],
                            Bids = [.. bids.Select(x => new OrderBookPrice { Price = x.Price, Quantity = x.Quantity })]
                        };

                        onCallback(new OrderBookEventArgs { OrderBook = orderBook });
                    }
                    catch (Exception ex)
                    {
                        callbackException = ex;
                    }
                }

                if (callbackException != null)
                {
                    SafeOnError(callbackException, onError);
                }
            }

            void OnBookUpdate((ISymbolOrderBookEntry[] Bids, ISymbolOrderBookEntry[] Asks) _) => Publish();

            book.OnOrderBookUpdate += OnBookUpdate;

            AsyncSubscription handle = new(async () =>
            {
                cancellationTokenRegistration.Dispose();

                lock (sync)
                {
                    disposed = true;
                }

                book.OnOrderBookUpdate -= OnBookUpdate;

                try { await book.StopAsync().ConfigureAwait(false); }
                catch (Exception ex) { SafeOnError(ex, onError); }

                book.Dispose();
            });

            try
            {
                CallResult result = await book.StartAsync(cancellationToken).ConfigureAwait(false);

                if (!result.Success)
                {
                    throw new ExchangeApiException(
                        $"SubscribeToOrderBookAsync({symbol}, {limit}) failed: {result.Error?.Message ?? "unknown KuCoin error"}",
                        Exchange.ToString(),
                        result.Error?.Exception);
                }

                cancellationToken.ThrowIfCancellationRequested();
                
                Publish();
                
                RegisterCancellation(handle, cancellationToken, onError, ref cancellationTokenRegistration);

                return handle;
            }
            catch (Exception ex)
            {
                await handle.DisposeAsync().ConfigureAwait(false);
                if (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    SafeOnError(ex, onError);
                }

                throw;
            }
        }

        public async Task<IAsyncDisposable> SubscribeToSymbolStatisticsAsync(IEnumerable<string> symbols, Action<StatisticsEventArgs> onCallback, Action<Exception> onError, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(symbols);
            ArgumentNullException.ThrowIfNull(onCallback);
            ArgumentNullException.ThrowIfNull(onError);

            List<string> exchangeSymbols = [.. symbols
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.ToExchangeSymbol())
                .Distinct(StringComparer.OrdinalIgnoreCase)];

            if (exchangeSymbols.Count == 0)
            {
                throw new ArgumentException("No symbols provided.", nameof(symbols));
            }

            KucoinSocketClient socketClient = new();
            List<IAsyncDisposable> subscriptions = [];
            CancellationTokenRegistration cancellationTokenRegistration = default;
            bool disposed = false;
            object sync = new();

            AsyncSubscription handle = new(async () =>
            {
                cancellationTokenRegistration.Dispose();

                lock (sync)
                {
                    disposed = true;
                }

                foreach (IAsyncDisposable subscription in subscriptions)
                {
                    try { await subscription.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception ex) { SafeOnError(ex, onError); }
                }

                socketClient.Dispose();
            });

            try
            {
                foreach (string exchangeSymbol in exchangeSymbols)
                {
                    WebSocketResult<UpdateSubscription> result = await socketClient.SpotApi.SubscribeToSnapshotUpdatesAsync(
                        exchangeSymbol,
                        data =>
                        {
                            Exception? callbackException = null;
                            lock (sync)
                            {
                                if (disposed)
                                {
                                    return;
                                }

                                KucoinStreamSnapshot snapshot = data.Data;
                                SymbolStats statistics = new()
                                {
                                    Symbol = snapshot.Symbol.ToApplicationSymbol(),
                                    Exchange = Exchange,
                                    OpenTime = snapshot.Timestamp.AddHours(-24),
                                    CloseTime = snapshot.Timestamp,
                                    QuoteVolume = snapshot.VolumeValue,
                                    Volume = snapshot.Volume,
                                    LowPrice = snapshot.LowPrice ?? 0m,
                                    HighPrice = snapshot.HighPrice ?? 0m,
                                    OpenPrice = snapshot.OpenPrice ?? 0m,
                                    BestAskQuantity = snapshot.BestAskQuantity ?? 0m,
                                    BestAskPrice = snapshot.BestAskPrice ?? 0m,
                                    BestBidQuantity = snapshot.BestBidQuantity ?? 0m,
                                    BestBidPrice = snapshot.BestBidPrice ?? 0m,
                                    LastPrice = snapshot.LastPrice ?? 0m,
                                    PreviousDayClosePrice = snapshot.ClosePrice ?? 0m,
                                    WeightedAveragePrice = snapshot.AveragePrice ?? 0m,
                                    PriceChangePercent = snapshot.ChangePercentage ?? 0m,
                                    PriceChange = snapshot.ChangePrice ?? 0m,
                                    Period = TimeSpan.FromHours(24)
                                };

                                try
                                {
                                    onCallback(new StatisticsEventArgs { Statistics = [statistics] });
                                }
                                catch (Exception ex)
                                {
                                    callbackException = ex;
                                }
                            }

                            if (callbackException != null)
                            {
                                SafeOnError(callbackException, onError);
                            }
                        },
                        cancellationToken).ConfigureAwait(false);

                    if (!result.Success)
                    {
                        throw new ExchangeApiException(
                            $"SubscribeToSymbolStatisticsAsync({exchangeSymbol}) failed: {result.Error?.Message ?? "unknown KuCoin error"}",
                            Exchange.ToString(),
                            result.Error?.Exception);
                    }

                    UpdateSubscription subscription = result.Data;

                    subscriptions.Add(new AsyncSubscription(async () => await subscription.CloseAsync().ConfigureAwait(false)));
                }

                RegisterCancellation(handle, cancellationToken, onError, ref cancellationTokenRegistration);

                return handle;
            }
            catch (Exception ex)
            {
                await handle.DisposeAsync().ConfigureAwait(false);
                if (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    SafeOnError(ex, onError);
                }

                throw;
            }
        }

        public Task<IAsyncDisposable> SubscribeToTradesAsync(string symbol, Action<TradeEventArgs> onCallback, Action<Exception> onError, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
            ArgumentNullException.ThrowIfNull(onCallback);
            ArgumentNullException.ThrowIfNull(onError);

            string exchangeSymbol = symbol.ToExchangeSymbol();
            
            KucoinSocketClient socketClient = new();

            return SubscribeAsync<KucoinStreamMatch>(
                socketClient,
                (callback, ct) => socketClient.SpotApi.SubscribeToTradeUpdatesAsync(exchangeSymbol, callback, ct),
                data =>
                {
                    KucoinStreamMatch tradeData = data;
                    Trade trade = new()
                    {
                        Symbol = symbol,
                        Exchange = Exchange,
                        Time = tradeData.Timestamp,
                        Id = tradeData.Sequence,
                        Price = tradeData.Price,
                        BaseQuantity = tradeData.Quantity,
                        QuoteQuantity = tradeData.Price * tradeData.Quantity
                    };
                    onCallback(new TradeEventArgs { Trades = [trade] });
                },
                onError,
                cancellationToken,
                $"SubscribeToTradesAsync({exchangeSymbol})");
        }

        private async Task<IAsyncDisposable> SubscribeAsync<T>(
            KucoinSocketClient socketClient,
            Func<Action<DataEvent<T>>, CancellationToken, Task<WebSocketResult<UpdateSubscription>>> subscribe,
            Action<T> process,
            Action<Exception> onError,
            CancellationToken cancellationToken,
            string operation)
        {
            cancellationToken.ThrowIfCancellationRequested();

            object sync = new();
            bool disposed = false;
            UpdateSubscription? updateSubscription = null;
            CancellationTokenRegistration cancellationTokenRegistration = default;

            void Dispatch(DataEvent<T> data)
            {
                Exception? callbackException = null;

                lock (sync)
                {
                    if (disposed)
                    {
                        return;
                    }

                    try
                    {
                        process(data.Data);
                    }
                    catch (Exception ex)
                    {
                        callbackException = ex;
                    }
                }

                if (callbackException != null)
                {
                    SafeOnError(callbackException, onError);
                }
            }

            AsyncSubscription handle = new(async () =>
            {
                cancellationTokenRegistration.Dispose();

                lock (sync)
                {
                    disposed = true;
                }

                if (updateSubscription != null)
                {
                    try { await updateSubscription.CloseAsync().ConfigureAwait(false); }
                    catch (Exception ex) { SafeOnError(ex, onError); }
                }

                socketClient.Dispose();
            });

            try
            {
                WebSocketResult<UpdateSubscription> result = await subscribe(Dispatch, cancellationToken).ConfigureAwait(false);
                if (!result.Success)
                {
                    throw new ExchangeApiException(
                        $"{operation} failed: {result.Error?.Message ?? "unknown KuCoin error"}",
                        Exchange.ToString(),
                        result.Error?.Exception);
                }

                updateSubscription = result.Data;
                
                cancellationToken.ThrowIfCancellationRequested();

                RegisterCancellation(handle, cancellationToken, onError, ref cancellationTokenRegistration);

                return handle;
            }
            catch (Exception ex)
            {
                await handle.DisposeAsync().ConfigureAwait(false);

                if (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    SafeOnError(ex, onError);
                }

                throw;
            }
        }

        private static void RegisterCancellation(IAsyncDisposable handle, CancellationToken cancellationToken, Action<Exception> onError, ref CancellationTokenRegistration registration)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (cancellationToken.CanBeCanceled)
            {
                registration = cancellationToken.Register(() =>
                {
                    _ = Task.Run(async () =>
                    {
                        try { await handle.DisposeAsync().ConfigureAwait(false); }
                        catch (Exception ex) { SafeOnError(ex, onError); }
                    });
                });
            }
        }

        private static KucoinAccount[] EnsureSuccess<T>(HttpResult<T> result, string operation) where T : IEnumerable<KucoinAccount>
        {
            if (!result.Success)
            {
                throw new ExchangeApiException(
                    $"{operation} failed: {result.Error?.Message ?? "unknown KuCoin error"}",
                    global::Cryoptix.Market.Data.Exchange.KuCoin.ToString(),
                    result.Error?.Exception);
            }

            return result.Data?.ToArray() ?? throw new ExchangeApiException(
                $"{operation} succeeded without returning data.",
                global::Cryoptix.Market.Data.Exchange.KuCoin.ToString());
        }

        private static void SafeOnError(Exception exception, Action<Exception> onError)
        {
            try { onError(exception); }
            catch { }
        }
    }
}
