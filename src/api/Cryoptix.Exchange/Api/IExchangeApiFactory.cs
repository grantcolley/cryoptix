namespace Cryoptix.Exchange.Api
{
    /// <summary>
    /// Defines the exchange api factory contract.
    /// </summary>
    public interface IExchangeApiFactory
    {
        /// <summary>
        /// Determines whether the exchange has both REST and subscription APIs registered.
        /// </summary>
        bool IsSupported(Market.Data.Exchange exchange);

        /// <summary>
        /// Creates APIs for the specified credential profile.
        /// </summary>
        ExchangeApi GetApi(Market.Data.Credentials credentials);

        /// <summary>
        /// Gets the subscription API.
        /// </summary>
        /// <param name="exchange">The exchange.</param>
        /// <returns>The get subscription API result.</returns>
        IExchangeSubscriptionApi GetSubscriptionApi(Market.Data.Exchange exchange);
    }
}
