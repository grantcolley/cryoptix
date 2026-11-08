using Cryoptix.Exchange.Api;

namespace Cryoptix.Strategy.Tests;

[TestClass]
public sealed class AsyncSubscriptionTests
{
    [TestMethod]
    public async Task DisposeAsync_ConcurrentCallsDisposeOnlyOnce()
    {
        int disposeCount = 0;
        AsyncSubscription subscription = new(() =>
        {
            Interlocked.Increment(ref disposeCount);
            return ValueTask.CompletedTask;
        });

        await Task.WhenAll(
            subscription.DisposeAsync().AsTask(),
            subscription.DisposeAsync().AsTask());

        Assert.AreEqual(1, disposeCount);
    }

    [TestMethod]
    public async Task DisposeAsync_PropagatesDisposalFailureToEveryCaller()
    {
        InvalidOperationException expected = new("Disposal failed.");
        AsyncSubscription subscription = new(() => ValueTask.FromException(expected));

        Exception? first = await CaptureDisposalExceptionAsync(subscription);
        Exception? second = await CaptureDisposalExceptionAsync(subscription);

        Assert.AreSame(expected, first);
        Assert.AreSame(expected, second);
    }

    private static async Task<Exception?> CaptureDisposalExceptionAsync(AsyncSubscription subscription)
    {
        try
        {
            await subscription.DisposeAsync();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
