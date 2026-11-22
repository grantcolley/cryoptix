namespace Cryoptix.Strategy.Strategies
{
    internal static class StrategyExtensions
    {
        /// <summary>
        /// Executes the can update operation.
        /// </summary>
        /// <param name="activeStrategy">The active strategy value.</param>
        /// <param name="strategy">The strategy value.</param>
        /// <param name="message">The message value.</param>
        /// <returns>The can update result.</returns>
        public static bool CanUpdate(this Strategy activeStrategy, Strategy? strategy, out string? message)
        {
            message = null;

            if (strategy == null)
            {
                message = "Strategy cannot be null.";
            }
            else if (activeStrategy.StrategyProcessorType != strategy.StrategyProcessorType)
            {
                message = $"StrategyType change from {activeStrategy.StrategyProcessorType} to {strategy.StrategyProcessorType} requires stop/start.";
            }
            else if (activeStrategy.StrategyId != strategy.StrategyId)
            {
                message = $"StrategyId change from StrategyId {activeStrategy.StrategyId} to {strategy.StrategyId} requires stop/start.";
            }
            else if (activeStrategy.Exchange != strategy.Exchange)
            {
                message = $"Exchange change from {activeStrategy.Exchange} to {strategy.Exchange} requires stop/start.";
            }
            else if (!string.Equals(activeStrategy.Symbol, strategy.Symbol, StringComparison.OrdinalIgnoreCase))
            {
                message = $"Strategy Name change from {activeStrategy.Name} to {strategy.Name} requires stop/start.";
            }
            else if (!string.Equals(activeStrategy.Symbol, strategy.Symbol, StringComparison.OrdinalIgnoreCase))
            {
                message = $"Strategy Symbol change from {activeStrategy.Symbol} to {strategy.Symbol} requires stop/start.";
            }

            return string.IsNullOrWhiteSpace(message);
        }
    }
}
