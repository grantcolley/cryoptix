namespace Cryoptix.Exchange.Api
{
    /// <summary>
    /// Represents an idempotently disposable asynchronous subscription.
    /// </summary>
    public sealed class AsyncSubscription(Func<ValueTask> dispose) : IAsyncDisposable
    {
        private Task? _disposeTask;

        /// <summary>
        /// Disposes the subscription once, sharing the completion with concurrent callers.
        /// </summary>
        public ValueTask DisposeAsync()
        {
            var existing = Volatile.Read(ref _disposeTask);
            if (existing != null) return new ValueTask(existing);

            var tcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var prior = Interlocked.CompareExchange(ref _disposeTask, tcs.Task, null);
            if (prior != null) return new ValueTask(prior);

            _ = RunDisposeAsync(tcs);

            return new ValueTask(tcs.Task);
        }

        private async Task RunDisposeAsync(TaskCompletionSource<object?> tcs)
        {
            try
            {
                await dispose().ConfigureAwait(false);
                tcs.TrySetResult(null);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        }
    }
}
