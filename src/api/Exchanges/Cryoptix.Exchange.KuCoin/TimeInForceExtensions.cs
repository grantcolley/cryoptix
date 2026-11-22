using Cryoptix.Market.Data;

namespace Cryoptix.Exchange.KuCoin
{
    public static class TimeInForceExtensions
    {
        public static Kucoin.Net.Enums.TimeInForce? ToKucoinTimeInForce(this TimeInForce timeInForce) => timeInForce switch
        {
            TimeInForce.GTC => Kucoin.Net.Enums.TimeInForce.GoodTillCanceled,
            TimeInForce.IOC => Kucoin.Net.Enums.TimeInForce.ImmediateOrCancel,
            TimeInForce.FOK => Kucoin.Net.Enums.TimeInForce.FillOrKill,
            _ => throw new NotSupportedException($"KuCoin does not support time-in-force '{timeInForce}'.")
        };

        public static TimeInForce FromKucoinTimeInForce(this Kucoin.Net.Enums.TimeInForce? timeInForce) => timeInForce switch
        {
            Kucoin.Net.Enums.TimeInForce.ImmediateOrCancel => TimeInForce.IOC,
            Kucoin.Net.Enums.TimeInForce.FillOrKill => TimeInForce.FOK,
            _ => TimeInForce.GTC
        };
    }
}