import { z } from "zod";
import { KlineInterval } from "./kline-interval";
import { Exchange } from "./exchange";
import { StrategyProcessorType } from "./strategy-processor-type";
import { StrategyEngineType } from "./strategy-engine-type";
import { BoundedChannelFullMode } from "./bounded-channel-full-mode";
import { IndicatorSchema } from "./indicator-schema";

export const StrategySchema = z.object({
  // Strategy fields
  strategyId: z.number().int(),
  name: z.string().nullable(),
  description: z.string().nullable(),
  symbol: z.string().nullable(),
  profile: z.string().nullable(),
  exchange: z.enum(Exchange),
  strategyProcessorType: z.enum(StrategyProcessorType),
  strategyEngineType: z.enum(StrategyEngineType),

  // Parameters for strategy logic
  indicators: z.array(IndicatorSchema),

  // Subscription and caching fields
  klineInterval: z.enum(KlineInterval),
  klineSeedSize: z.number().int(),
  klineSeedLimit: z.number().int(),
  orderBookLimit: z.number().int().nullable(),
  maxOrderBookAgeSeconds: z.number().int(),
  maxAccountAgeSeconds: z.number().int(),
  cacheMaxKlinesPerSeries: z.number().int(),
  cacheMaxTradesPerSymbol: z.number().int(),
  cacheMaxIndicatorsPerSeries: z.number().int(),
  cacheMaxSignalsPerSeries: z.number().int(),
  subscriptionChannelKlineCapacity: z.number().int(),
  subscriptionChannelKlineFullMode: z.enum(BoundedChannelFullMode),
  subscriptionChannelTradeCapacity: z.number().int(),
  subscriptionChannelTradeFullMode: z.enum(BoundedChannelFullMode),
  // Processing fields
  marketEventDispatcherCapacity: z.number().int(),
  marketEventDispatcherFullMode: z.enum(BoundedChannelFullMode),
  // Broadcast fields
  klineBroadcastCapacity: z.number().int(),
  klineBroadcastFullMode: z.enum(BoundedChannelFullMode),
  tradeBroadcastCapacity: z.number().int(),
  tradeBroadcastFullMode: z.enum(BoundedChannelFullMode),
  orderBookBroadcastCapacity: z.number().int(),
  orderBookBroadcastFullMode: z.enum(BoundedChannelFullMode),
  indicatorsBroadcastCapacity: z.number().int(),
  indicatorsBroadcastFullMode: z.enum(BoundedChannelFullMode),
  signalBroadcastCapacity: z.number().int(),
  signalBroadcastFullMode: z.enum(BoundedChannelFullMode),
  broadcastQueueCapacity: z.number().int(),
  broadcastQueueFullMode: z.enum(BoundedChannelFullMode),
});

export type Strategy = z.infer<typeof StrategySchema>;
export type StrategyFormValues = z.input<typeof StrategySchema>;
