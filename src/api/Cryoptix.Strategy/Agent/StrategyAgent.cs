using Cryoptix.Exchange.Api;
using Cryoptix.Market.Data;
using Cryoptix.Strategy.Catalog;
using Cryoptix.Strategy.Processor;
using Cryoptix.Strategy.State;
using Cryoptix.Strategy.Strategies;

namespace Cryoptix.Strategy.Agent
{
    /// <summary>
    /// Represents the strategy agent.
    /// </summary>
    public sealed class StrategyAgent(
        StrategyStateStore state,
        IStrategyProcessorCatalog strategyProcessorCatalog,
        IExchangeApiFactory exchangeApiFactory,
        IReadOnlyList<Credentials> credentials)
        : IStrategyAgent
    {
        private readonly StrategyStateStore _state = state;
        private readonly IStrategyProcessorCatalog _strategyProcessorCatalog = strategyProcessorCatalog;
        private readonly IExchangeApiFactory _exchangeApiFactory = exchangeApiFactory;
        private readonly IReadOnlyList<Credentials> _credentials = credentials;
        private readonly SemaphoreSlim _semaphoreSlim = new(1, 1);

        private Task? _activeTask;
        private Strategies.Strategy? _activeStrategy;
        private CancellationTokenSource? _activeCancellationTokenSource;
        private AsyncAutoResetEvent? _activeStrategyUpdatedSignal;

        private int _disposeStarted;

        // Only call while holding _semaphoreSlim.
        private bool HasRunningActiveTask() => _activeTask != null && !_activeTask.IsCompleted;

        /// <summary>
        /// Executes the start async operation.
        /// </summary>
        /// <param name="strategy">The strategy value.</param>
        /// <param name="cancellationToken">The cancellation token value.</param>
        /// <returns>The start async result.</returns>
        public async Task StartAsync(Strategies.Strategy strategy, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();

            await _semaphoreSlim.WaitAsync(cancellationToken);

            try
            {
                ThrowIfDisposed(); // double-check after acquiring semaphore

                if (HasRunningActiveTask())
                {
                    Strategies.Strategy? currentStrategy = Volatile.Read(ref _activeStrategy);

                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Faulted,
                        StrategyProcessorType = strategy.StrategyProcessorType,
                        Strategy = strategy,
                        Message = $"Start rejected: strategy processor {currentStrategy?.StrategyProcessorType} {currentStrategy?.Name} already running. Stop first."
                    });

                    return;
                }

                if (!_strategyProcessorCatalog.TryCreate(strategy.StrategyProcessorType, out Func<IStrategyProcessor> strategyProcessorFactory))
                {
                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Faulted,
                        StrategyProcessorType = strategy.StrategyProcessorType,
                        Strategy = strategy,
                        Message = $"Unknown strategy processor '{strategy.StrategyProcessorType}' {strategy.Name}"
                    });

                    return;
                }

                Credentials? credentials = _credentials.FirstOrDefault(candidate =>
                    string.Equals(candidate.Profile, strategy.Profile, StringComparison.OrdinalIgnoreCase));

                if (credentials == null)
                {
                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Faulted,
                        StrategyProcessorType = strategy.StrategyProcessorType,
                        Strategy = strategy,
                        Message = $"Credential profile '{strategy.Profile}' is not available."
                    });

                    return;
                }

                strategy.Exchange = credentials.Exchange;
                IStrategyProcessor strategyProcessor = strategyProcessorFactory();

                ExchangeApi exchangeApi;
                try
                {
                    exchangeApi = _exchangeApiFactory.GetApi(credentials);
                }
                catch (NotSupportedException ex)
                {
                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Faulted,
                        StrategyProcessorType = strategy.StrategyProcessorType,
                        Strategy = strategy,
                        Message = $"Exchange '{credentials.Exchange}' is not supported: {ex.Message}"
                    });

                    return;
                }

                _activeCancellationTokenSource?.Dispose();
                _activeCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

                AsyncAutoResetEvent activeStrategyUpdatedSignal = new();
                _activeStrategyUpdatedSignal = activeStrategyUpdatedSignal;

                Volatile.Write(ref _activeStrategy, strategy);

                StrategyAgentSession strategyAgentSession = new()
                {
                    GetStrategy = () => Volatile.Read(ref _activeStrategy),
                    WaitForStrategyUpdateAsync = ct => activeStrategyUpdatedSignal.WaitAsync(ct),
                    ExchangeApi = exchangeApi,
                    Credentials = credentials
                };

                _state.Set(new StrategyStatus
                {
                    StrategyState = StrategyState.Starting,
                    StrategyProcessorType = strategy.StrategyProcessorType,
                    Strategy = strategy
                });

                Task runTask = RunStrategyAsync(strategy, strategyProcessor, strategyAgentSession, _activeCancellationTokenSource.Token);

                _activeTask = runTask;

                _ = ObserveCompletionAsync(_activeTask);
            }
            finally
            {
                _semaphoreSlim.Release();
            }
        }

        /// <summary>
        /// Executes the update async operation.
        /// </summary>
        /// <param name="strategy">The strategy value.</param>
        /// <returns>The update async result.</returns>
        public async Task UpdateAsync(Strategies.Strategy strategy)
        {
            ThrowIfDisposed();

            AsyncAutoResetEvent? signalToSet = null;

            await _semaphoreSlim.WaitAsync();

            try
            {
                ThrowIfDisposed(); // double-check after acquiring semaphore

                // Only updates the currently running strategy config
                if (!HasRunningActiveTask())
                {
                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Idle,
                    });

                    return;
                }

                Strategies.Strategy? currentStrategy = Volatile.Read(ref _activeStrategy);

                if (currentStrategy != null && !currentStrategy.CanUpdate(strategy, out string? message))
                {
                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Faulted,
                        StrategyProcessorType = currentStrategy.StrategyProcessorType,
                        Strategy = currentStrategy,
                        Message = message
                    });

                    return;
                }

                Volatile.Write(ref _activeStrategy, strategy);

                signalToSet = _activeStrategyUpdatedSignal;

                // Your strategies must read config via a shared reference if you want truly "live"
                // updates; otherwise use "restart on update" semantics.

                _state.Set(new StrategyStatus
                {
                    StrategyState = StrategyState.Running,
                    StrategyProcessorType = strategy.StrategyProcessorType,
                    Strategy = strategy
                });
            }
            finally
            {
                _semaphoreSlim.Release();
            }

            signalToSet?.Set();
        }

        /// <summary>
        /// Executes the stop async operation.
        /// </summary>
        /// <returns>The stop async result.</returns>
        public Task StopAsync()
        {
            return StopInternalAsync(throwIfDisposed: true);
        }

        private async Task StopInternalAsync(bool throwIfDisposed)
        {
            if (throwIfDisposed)
            {
                ThrowIfDisposed();
            }

            Task? taskToAwait = null;
            CancellationTokenSource? cancellationTokenSourceToCancel = null;

            await _semaphoreSlim.WaitAsync();

            try
            {
                // double-check after acquiring semaphore
                if (throwIfDisposed)
                {
                    ThrowIfDisposed();
                }

                if (!HasRunningActiveTask())
                {
                    CleanupActiveExecution();

                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Idle,
                    });

                    return;
                }

                taskToAwait = _activeTask;
                cancellationTokenSourceToCancel = _activeCancellationTokenSource;
                Strategies.Strategy? strategyToReport = Volatile.Read(ref _activeStrategy);

                _state.Set(new StrategyStatus
                {
                    StrategyState = StrategyState.Stopping,
                    StrategyProcessorType = strategyToReport?.StrategyProcessorType ?? StrategyProcessorType.None,
                    Strategy = strategyToReport
                });
            }
            finally
            {
                _semaphoreSlim.Release();
            }

            cancellationTokenSourceToCancel?.Cancel();

            try
            {
                await taskToAwait!;
            }
            catch (OperationCanceledException)
            {
                // Normal
            }
            catch
            {
                // The background task already reports fault state.
                // Stop still proceeds with cleanup.
            }

            await _semaphoreSlim.WaitAsync();

            try
            {
                // Only clean up if this is still the same active task.
                if (ReferenceEquals(_activeTask, taskToAwait))
                {
                    CleanupActiveExecution();

                    _state.Set(new StrategyStatus
                    {
                        StrategyState = StrategyState.Idle
                    });
                }
            }
            finally
            {
                _semaphoreSlim.Release();
            }
        }

        /// <summary>
        /// Executes the dispose async operation.
        /// </summary>
        /// <returns>The dispose async result.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
                return;

            try
            {
                await StopInternalAsync(throwIfDisposed: false);
            }
            catch
            {
                // Never throw from DisposeAsync
            }

            _activeCancellationTokenSource?.Dispose();
            _activeCancellationTokenSource = null;
            _semaphoreSlim.Dispose();

            GC.SuppressFinalize(this);
        }

        private async Task ObserveCompletionAsync(Task runTask)
        {
            try
            {
                await runTask;
            }
            catch
            {
                // Fault state was already recorded in RunStrategyAsync.
            }

            await OnRunCompletedAsync(runTask);
        }

        private async Task OnRunCompletedAsync(Task completedTask)
        {
            try
            {
                await _semaphoreSlim.WaitAsync();
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            try
            {
                if (!ReferenceEquals(_activeTask, completedTask))
                    return;

                CleanupActiveExecution();

                if (completedTask.IsFaulted)
                    return;

                _state.Set(new StrategyStatus
                {
                    StrategyState = StrategyState.Idle
                });
            }
            finally
            {
                _semaphoreSlim.Release();
            }
        }

        private async Task RunStrategyAsync(
            Strategies.Strategy strategy,
            IStrategyProcessor strategyProcessor,
            StrategyAgentSession strategyAgentSession,
            CancellationToken cancellationToken)
        {
            try
            {
                _state.Set(new StrategyStatus
                {
                    StrategyState = StrategyState.Running,
                    StrategyProcessorType = strategy.StrategyProcessorType,
                    Strategy = strategy
                });

                await strategyProcessor.ExecuteAsync(strategyAgentSession, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Normal cancellation
            }
            catch (Exception ex)
            {
                _state.Set(new StrategyStatus
                {
                    StrategyState = StrategyState.Faulted,
                    StrategyProcessorType = strategy.StrategyProcessorType,
                    Strategy = strategy,
                    Message = ex.Message
                });

                throw;
            }
            finally
            {
                strategyAgentSession.ExchangeApi?.RestApi?.Dispose();
            }
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeStarted) != 0, this);
        }

        private void CleanupActiveExecution()
        {
            _activeTask = null;
            _activeCancellationTokenSource?.Dispose();
            _activeCancellationTokenSource = null;
            Volatile.Write(ref _activeStrategy, null);
            _activeStrategyUpdatedSignal = null;
        }
    }
}
