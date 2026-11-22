namespace Cryoptix.Exchange.KuCoin
{
    internal static class SymbolExtensions
    {
        public static string ToExchangeSymbol(this string symbol) => symbol.Trim().Replace('/', '-').ToUpperInvariant();

        public static string ToApplicationSymbol(this string symbol) => symbol.Replace('-', '/');
    }
}
