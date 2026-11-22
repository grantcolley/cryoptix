import { z } from "zod";

export const Exchange = {
  None: 0,
  Demo: 1,
  Binance: 2,
  KuCoin: 3,
} as const;

export const ExchangeSchema = z.enum(Exchange);

export type Exchange = z.infer<typeof ExchangeSchema>;

export const ExchangeLabels: Record<Exchange, string> = {
  [Exchange.None]: "None",
  [Exchange.Demo]: "Demo",
  [Exchange.Binance]: "Binance",
  [Exchange.KuCoin]: "KuCoin",
};
