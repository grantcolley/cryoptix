namespace Cryoptix.Market.Data
{
    /// <summary>
    /// Represents the credentials.
    /// </summary>
    public class Credentials
    {
        /// <summary>
        /// Gets or sets the credential profile name.
        /// </summary>
        public string? Profile { get; set; }
        /// <summary>
        /// Gets or sets the exchange.
        /// </summary>
        public Exchange Exchange { get; set; }
        /// <summary>
        /// Gets or sets whether account updates should be subscribed to.
        /// </summary>
        public bool SubscribeToAccountUpdates { get; set; }
        /// <summary>
        /// Gets or sets the account name.
        /// </summary>
        public string? AccountName { get; set; }
        /// <summary>
        /// Gets or sets the api key.
        /// </summary>
        public string? ApiKey { get; set; }
        /// <summary>
        /// Gets or sets the api secret.
        /// </summary>
        public string? ApiSecret { get; set; }
        /// <summary>
        /// Gets or sets the api pass phrase.
        /// </summary>
        public string? ApiPassPhrase { get; set; }
    }
}