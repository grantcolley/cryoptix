namespace Cryoptix.Exchange.Api
{
    /// <summary>
    /// Represents the exchange api factory.
    /// </summary>
    public sealed class ExchangeApiFactory(
        IReadOnlyDictionary<Market.Data.Exchange, Func<Market.Data.Credentials, IExchangeRestApi>> restApiFactories,
        IEnumerable<IExchangeSubscriptionApi> subscriptionApis) : IExchangeApiFactory
    {
        private readonly IReadOnlyDictionary<Market.Data.Exchange, Func<Market.Data.Credentials, IExchangeRestApi>> _restApiFactories = restApiFactories;
        private readonly Dictionary<Market.Data.Exchange, IExchangeSubscriptionApi> _subscriptionApis = subscriptionApis.ToDictionary(x => x.Exchange);

        /// <summary>
        /// Determines whether the exchange has both REST and subscription APIs registered.
        /// </summary>
        public bool IsSupported(Market.Data.Exchange exchange) =>
            _restApiFactories.ContainsKey(exchange) && _subscriptionApis.ContainsKey(exchange);

        /// <summary>
        /// Creates APIs for the specified credential profile.
        /// </summary>
        public ExchangeApi GetApi(Market.Data.Credentials credentials)
        {
            ArgumentNullException.ThrowIfNull(credentials);

            Market.Data.Exchange exchange = credentials.Exchange;
            if (!IsSupported(exchange))
                throw new NotSupportedException($"No REST and subscription APIs registered for exchange '{exchange}'.");

            return new ExchangeApi
            {
                RestApi = _restApiFactories[exchange](credentials),
                SubscriptionsApi = GetSubscriptionApi(exchange)
            };
        }

        /// <summary>
        /// Executes the get subscription api operation.
        /// </summary>
        /// <param name="exchange">The exchange value.</param>
        /// <returns>The get subscription api result.</returns>
        public IExchangeSubscriptionApi GetSubscriptionApi(Market.Data.Exchange exchange)
        {
            if (_subscriptionApis.TryGetValue(exchange, out var api))
                return api;

            throw new NotSupportedException($"No subscription API registered for exchange '{exchange}'.");
        }
    }
}
