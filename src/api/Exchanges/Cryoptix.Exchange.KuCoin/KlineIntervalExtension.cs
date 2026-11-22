using Cryoptix.Market.Data;

namespace Cryoptix.Exchange.KuCoin
{
    internal static class KlineIntervalExtension
    {
        public static DateTime AdvanceIntervals(this KlineInterval klineInterval, DateTime value, int count)
        {
            return klineInterval switch
            {
                KlineInterval.Minute => value.AddMinutes(count),
                KlineInterval.Minutes3 => value.AddMinutes(3 * count),
                KlineInterval.Minutes5 => value.AddMinutes(5 * count),
                KlineInterval.Minutes15 => value.AddMinutes(15 * count),
                KlineInterval.Minutes30 => value.AddMinutes(30 * count),
                KlineInterval.Hour => value.AddHours(count),
                KlineInterval.Hours2 => value.AddHours(2 * count),
                KlineInterval.Hours4 => value.AddHours(4 * count),
                KlineInterval.Hours6 => value.AddHours(6 * count),
                KlineInterval.Hours8 => value.AddHours(8 * count),
                KlineInterval.Hours12 => value.AddHours(12 * count),
                KlineInterval.Day => value.AddDays(count),
                KlineInterval.Week => value.AddDays(7 * count),
                KlineInterval.Month => value.AddMonths(count),
                _ => throw new NotSupportedException($"KuCoin does not support the kline interval '{klineInterval}'.")
            };
        }

        public static DateTime AdvanceInterval(this KlineInterval interval, DateTime value) => interval switch
        {
            KlineInterval.Minute => value.AddMinutes(1),
            KlineInterval.Minutes3 => value.AddMinutes(3),
            KlineInterval.Minutes5 => value.AddMinutes(5),
            KlineInterval.Minutes15 => value.AddMinutes(15),
            KlineInterval.Minutes30 => value.AddMinutes(30),
            KlineInterval.Hour => value.AddHours(1),
            KlineInterval.Hours2 => value.AddHours(2),
            KlineInterval.Hours4 => value.AddHours(4),
            KlineInterval.Hours6 => value.AddHours(6),
            KlineInterval.Hours8 => value.AddHours(8),
            KlineInterval.Hours12 => value.AddHours(12),
            KlineInterval.Day => value.AddDays(1),
            KlineInterval.Week => value.AddDays(7),
            KlineInterval.Month => value.AddMonths(1),
            _ => throw new NotSupportedException($"KuCoin does not support the kline interval '{interval}'.")
        };

        public static Kucoin.Net.Enums.KlineInterval ToKucoinKlineInterval(this KlineInterval interval) => interval switch
        {
            KlineInterval.Minute => Kucoin.Net.Enums.KlineInterval.OneMinute,
            KlineInterval.Minutes3 => Kucoin.Net.Enums.KlineInterval.ThreeMinutes,
            KlineInterval.Minutes5 => Kucoin.Net.Enums.KlineInterval.FiveMinutes,
            KlineInterval.Minutes15 => Kucoin.Net.Enums.KlineInterval.FifteenMinutes,
            KlineInterval.Minutes30 => Kucoin.Net.Enums.KlineInterval.ThirtyMinutes,
            KlineInterval.Hour => Kucoin.Net.Enums.KlineInterval.OneHour,
            KlineInterval.Hours2 => Kucoin.Net.Enums.KlineInterval.TwoHours,
            KlineInterval.Hours4 => Kucoin.Net.Enums.KlineInterval.FourHours,
            KlineInterval.Hours6 => Kucoin.Net.Enums.KlineInterval.SixHours,
            KlineInterval.Hours8 => Kucoin.Net.Enums.KlineInterval.EightHours,
            KlineInterval.Hours12 => Kucoin.Net.Enums.KlineInterval.TwelveHours,
            KlineInterval.Day => Kucoin.Net.Enums.KlineInterval.OneDay,
            KlineInterval.Week => Kucoin.Net.Enums.KlineInterval.OneWeek,
            KlineInterval.Month => Kucoin.Net.Enums.KlineInterval.OneMonth,
            _ => throw new NotSupportedException($"KuCoin does not support the kline interval '{interval}'.")
        };

        public static KlineInterval ToCryoptixKlineInterval(this global::Kucoin.Net.Enums.KlineInterval klineInterval)
        {
            return klineInterval switch
            {
                Kucoin.Net.Enums.KlineInterval.OneMinute => KlineInterval.Minute,
                Kucoin.Net.Enums.KlineInterval.ThreeMinutes => KlineInterval.Minutes3,
                Kucoin.Net.Enums.KlineInterval.FiveMinutes => KlineInterval.Minutes5,
                Kucoin.Net.Enums.KlineInterval.FifteenMinutes => KlineInterval.Minutes15,
                Kucoin.Net.Enums.KlineInterval.ThirtyMinutes => KlineInterval.Minutes30,
                Kucoin.Net.Enums.KlineInterval.OneHour => KlineInterval.Hour,
                Kucoin.Net.Enums.KlineInterval.TwoHours => KlineInterval.Hours2,
                Kucoin.Net.Enums.KlineInterval.FourHours => KlineInterval.Hours4,
                Kucoin.Net.Enums.KlineInterval.SixHours => KlineInterval.Hours6,
                Kucoin.Net.Enums.KlineInterval.EightHours => KlineInterval.Hours8,
                Kucoin.Net.Enums.KlineInterval.TwelveHours => KlineInterval.Hours12,
                Kucoin.Net.Enums.KlineInterval.OneDay => KlineInterval.Day,
                Kucoin.Net.Enums.KlineInterval.OneWeek => KlineInterval.Week,
                Kucoin.Net.Enums.KlineInterval.OneMonth => KlineInterval.Month,
                _ => throw new NotSupportedException($"Cryoptix does not support the kline interval '{klineInterval}'.")
            };
        }
    }
}
