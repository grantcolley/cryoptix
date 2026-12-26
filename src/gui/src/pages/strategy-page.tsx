import * as React from "react";
import { useAuth0 } from "@auth0/auth0-react";
import { Config } from "@/config/config";
import type { Strategy } from "@/features/api/schema/strategy-schema";
import { StrategyToolbar } from "@/features/strategy/strategy-toolbar";
import { StrategySelect } from "@/features/strategy/strategy-select";
import { IndicatorSnapshot } from "@/features/strategy/indicator-snapshot";
import { MacdSnapshot } from "@/features/strategy/macd-snapshot";
import { OrderBook } from "@/features/strategy/order-book";
import type { OrderBook as OrderBookData } from "@/features/api/schema/order-book-schema";
import { createSignalRConnection } from "@/signalr/signalRConnection";
import type { MarketDataSnapshot } from "@/features/api/messages/market-data-snapshot-schema";
import type { Indicators } from "@/features/api/schema/indicators-schema";
import type { Kline } from "@/features/api/schema/kline-schema";
import type { Signal } from "@/features/api/schema/signal-schema";
import type { Trade } from "@/features/api/schema/trade-schema";
import type { NotificationEnvelope } from "@/features/api/messages/notification-envelope-schema";
import { NotificationEnvelopeSchema } from "@/features/api/messages/notification-envelope-schema";
import { MessageType } from "@/features/api/messages/message-type";
import {
  StrategyStatusSchema,
  type StrategyStatus,
} from "@/features/api/schema/strategy-status";
import { StrategyState } from "@/features/api/schema/strategy-state";
import { Item } from "@/components/ui/item";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { useSidebar } from "@/components/ui/sidebar";
import type { Symbol as ApiSymbol } from "@/features/api/schema/symbol-schema";

import {
  KlineChart,
  MacdChart,
  RsiChart,
  OrderBookChart,
  createKlineChartController,
  type KlineChartController,
} from "@/features/charts";

type PriceDirection = "up" | "down" | "flat";

export function StrategyPage() {
  const { getAccessTokenSilently } = useAuth0();
  const { isMobile, open, openMobile, setOpen, setOpenMobile } = useSidebar();

  const [isStrategyConfigOpen, setIsStrategyConfigOpen] = React.useState(false);
  const [showParametersOnly, setShowParametersOnly] = React.useState(false);
  const [showDisconnectButton, setShowDisconnectButton] = React.useState(false);
  const [selectedStrategyId, setSelectedStrategyId] = React.useState("");
  const [strategyFormVersion, setStrategyFormVersion] = React.useState(0);
  const [showStartButton, setShowStartButton] = React.useState(false);
  const [showChart, setShowChart] = React.useState(false);
  const [showOrderBook, setShowOrderBook] = React.useState(false);
  const [selectedIndicatorTab, setSelectedIndicatorTab] =
    React.useState("macd");
  const [chartController] = React.useState<KlineChartController>(
    createKlineChartController
  );
  const [macdIndicators, setMacdIndicators] = React.useState<Indicators[]>([]);
  const macdIndicatorsRef = React.useRef<Map<number, Indicators>>(new Map());
  const [rsiIndicators, setRsiIndicators] = React.useState<Indicators[]>([]);
  const rsiIndicatorsRef = React.useRef<Map<number, Indicators>>(new Map());
  const [serverUrl, setServerUrl] = React.useState("");
  const [isConnecting, setIsConnecting] = React.useState(false);
  const [strategyStatus, setStrategyStatus] =
    React.useState<StrategyStatus | null>(null);
  const [editedStrategy, setEditedStrategy] = React.useState<Strategy | null>(
    null
  );
  const [errorMessage, setErrorMessage] = React.useState<string | null>(null);
  const [notificationMessage, setNotificationMessage] = React.useState<
    string | null
  >(null);
  const [price, setPrice] = React.useState<string | null>(null);
  const [orderBook, setOrderBook] = React.useState<OrderBookData | null>(null);
  const [priceDirection, setPriceDirection] =
    React.useState<PriceDirection>("flat");
  const [symbol, setSymbol] = React.useState<ApiSymbol | null>(null);
  const [symbolName, setSymbolName] = React.useState<string | null>(null);
  const [indicatorRsis, setIndicatorRsis] = React.useState<Indicators["rsis"]>(
    []
  );
  const indicatorRsisRef = React.useRef<Map<string, number>>(new Map());
  const [latestMacds, setLatestMacds] = React.useState<
    Array<{
      key: string;
      name: string;
      value: number;
      signal: number;
      histogram: number;
    }>
  >([]);
  const latestMacdsRef = React.useRef<
    Map<
      string,
      { name: string; value: number; signal: number; histogram: number }
    >
  >(new Map());

  const latestStrategyRef = React.useRef<Strategy | null>(null);
  const previousPriceRef = React.useRef<number | null>(null);
  const notificationConnectionRef = React.useRef<ReturnType<
    typeof createSignalRConnection
  > | null>(null);

  const availableStrategies = strategyStatus?.availableStrategies ?? [];
  const availableProfiles = strategyStatus?.availableProfiles ?? [];
  const sourceStrategy =
    strategyStatus?.strategyState === StrategyState.Idle
      ? null
      : strategyStatus?.strategy ?? null;
  const strategy = editedStrategy ?? sourceStrategy;

  const strategyState = strategyStatus?.strategyState;

  const showStrategyRunning = strategyState === StrategyState.Running;
  const showConnectButton =
    !showStartButton && !showStrategyRunning && !showDisconnectButton;
  const isStrategyConfigActive = isStrategyConfigOpen && !showParametersOnly;
  const isStrategyParametersActive = isStrategyConfigOpen && showParametersOnly;
  const hasSymbol = symbol !== null;
  const valuePrecision = Math.min(
    100,
    Math.max(0, symbol?.baseAssetPrecision ?? 0)
  );
  const priceClassName =
    priceDirection === "down"
      ? "text-destructive"
      : priceDirection === "up"
        ? "text-green-600 dark:text-green-400"
        : "text-blue-600 dark:text-blue-400";
  const valueWidthCh = Math.max(14, valuePrecision + 10);

  const resetMarketData = () => {
    setOrderBook(null);
    setShowOrderBook(false);
    chartController.reset();
    macdIndicatorsRef.current.clear();
    setMacdIndicators([]);
    rsiIndicatorsRef.current.clear();
    setRsiIndicators([]);
    indicatorRsisRef.current = new Map();
    setIndicatorRsis([]);
    latestMacdsRef.current.clear();
    setLatestMacds([]);
    setShowChart(false);
  };
  const retainMacdIndicators = (indicators: Indicators[]) => {
    for (const indicator of indicators) {
      if (Object.keys(indicator.macds).length > 0) {
        macdIndicatorsRef.current.set(
          indicator.timestampUtc.getTime(),
          indicator
        );
      }
    }
    setMacdIndicators(
      [...macdIndicatorsRef.current.entries()]
        .sort(([a], [b]) => a - b)
        .map(([, indicator]) => indicator)
    );
  };
  const retainRsiIndicators = (indicators: Indicators[]) => {
    for (const indicator of indicators) {
      if (indicator.rsis.length > 0) {
        rsiIndicatorsRef.current.set(
          indicator.timestampUtc.getTime(),
          indicator
        );
      }
    }
    setRsiIndicators(
      [...rsiIndicatorsRef.current.entries()]
        .sort(([a], [b]) => a - b)
        .map(([, indicator]) => indicator)
    );
  };
  const applySymbol = (nextSymbol: ApiSymbol | null) => {
    setSymbol(nextSymbol);
    setSymbolName(nextSymbol?.name ?? nextSymbol?.exchangeSymbol ?? null);
  };

  const resetPriceComparison = () => {
    previousPriceRef.current = null;
    setPrice(null);
    setPriceDirection("flat");
  };

  const getApiUrl = (baseUrl: string, route: string) => {
    const normalizedBaseUrl = baseUrl.endsWith("/") ? baseUrl : `${baseUrl}/`;
    return new URL(route, normalizedBaseUrl).toString();
  };

  const getErrorMessage = (error: unknown): string => {
    if (error instanceof TypeError && error.message === "Failed to fetch") {
      return "Failed to connect to server";
    }

    if (error instanceof Error) {
      return error.message;
    }

    return "An unexpected error occurred";
  };

  const applyRunningStrategyStatus = (
    strategy: Strategy,
    message: string | null
  ) => {
    const nextStatus: StrategyStatus = {
      strategyState: StrategyState.Running,
      strategy: strategy,
      strategyProcessorType: strategy.strategyProcessorType,
      availableStrategies: strategyStatus?.availableStrategies ?? [],
      availableProfiles: strategyStatus?.availableProfiles ?? [],
      message: message,
    };

    applyStrategyStatus(nextStatus);
  };

  const applyStrategyStatus = (nextStatus: StrategyStatus) => {
    setStrategyStatus(nextStatus);
    setShowStartButton(nextStatus.strategyState === StrategyState.Idle);

    if (nextStatus.strategyState === StrategyState.Idle) {
      latestStrategyRef.current = null;
      setEditedStrategy(null);
      setSelectedStrategyId("");
      setStrategyFormVersion((version) => version + 1);
      setIsStrategyConfigOpen(false);
      setShowParametersOnly(false);
      return;
    }

    if (nextStatus.strategy) {
      latestStrategyRef.current = nextStatus.strategy;
      setEditedStrategy(nextStatus.strategy);
      setSelectedStrategyId(String(nextStatus.strategy.strategyId));
      setStrategyFormVersion((version) => version + 1);

      if (nextStatus?.strategyState === StrategyState.Running) {
        setIsStrategyConfigOpen(false);
        setShowParametersOnly(false);
      }
    }
  };

  const stopSignalRSubscription = React.useCallback(async () => {
    setShowDisconnectButton(false);

    const connection = notificationConnectionRef.current;

    if (!connection) {
      return;
    }

    notificationConnectionRef.current = null;

    try {
      await connection.stop();
    } catch (error) {
      console.warn("Failed to stop SignalR subscription", error);
    }
  }, []);

  const retainIndicatorRsis = (indicators: Indicators[]) => {
    for (const indicator of indicators) {
      for (const { key, value } of indicator.rsis) {
        indicatorRsisRef.current.set(key, value);
      }
    }
  };

  const applyIndicatorRsis = () => {
    setIndicatorRsis(
      [...indicatorRsisRef.current.entries()]
        .sort(([a], [b]) => a.localeCompare(b))
        .map(([key, value]) => ({ key, value }))
    );
  };

  const retainLatestMacds = (indicators: Indicators[]) => {
    for (const indicator of indicators) {
      for (const [key, macd] of Object.entries(indicator.macds)) {
        latestMacdsRef.current.set(key, {
          name: macd.name ?? key,
          value: macd.value,
          signal: macd.signal,
          histogram: macd.histogram,
        });
      }
    }
    setLatestMacds(
      [...latestMacdsRef.current.entries()]
        .sort(([a], [b]) => a.localeCompare(b))
        .map(([key, macd]) => ({ key, ...macd }))
    );
  };

  const handleNotification = (envelope: NotificationEnvelope) => {
    switch (envelope.messageType) {
      case MessageType.MarketDataSnapshot: {
        const payload = envelope.payload as MarketDataSnapshot | undefined;

        if (payload) {
          applyRunningStrategyStatus(payload.strategy, null);
          applySymbol(payload.symbol);
          chartController.replaceSnapshot(payload);
          macdIndicatorsRef.current.clear();
          rsiIndicatorsRef.current.clear();
          retainMacdIndicators(payload.indicators);
          retainRsiIndicators(payload.indicators);
          latestMacdsRef.current.clear();
          retainLatestMacds(
            [...payload.indicators].sort(
              (a, b) => a.timestampUtc.getTime() - b.timestampUtc.getTime()
            )
          );
          if (payload.klines.length > 0) {
            setShowChart(true);
          }
          retainIndicatorRsis(
            [...payload.indicators].sort(
              (a, b) => a.timestampUtc.getTime() - b.timestampUtc.getTime()
            )
          );
          applyIndicatorRsis();

          setNotificationMessage(null);
        }

        break;
      }
      case MessageType.Kline: {
        const payload = envelope.payload as Kline | undefined;

        if (payload) {
          chartController.applyKline(payload);
          applyIndicatorRsis();
          setShowChart(true);
        }

        setNotificationMessage(null);
        break;
      }
      case MessageType.OrderBook: {
        setOrderBook(envelope.payload);
        setShowOrderBook(true);
        break;
      }
      case MessageType.Indicators: {
        const payload = envelope.payload as Indicators | undefined;

        if (payload) {
          chartController.applyIndicator(payload);
          retainMacdIndicators([payload]);
          retainRsiIndicators([payload]);
          retainLatestMacds([payload]);
          retainIndicatorRsis([payload]);
        }

        setNotificationMessage(null);
        break;
      }
      case MessageType.Signal: {
        const payload = envelope.payload as Signal | undefined;

        if (payload) {
          chartController.applySignal(payload);
        }

        setNotificationMessage(null);
        break;
      }
      case MessageType.Trade: {
        const payload = envelope.payload as Trade | undefined;

        if (payload) {
          const nextPrice = payload.price;
          const previousPrice = previousPriceRef.current;

          setPrice(`${nextPrice}`);
          setPriceDirection(
            previousPrice === null || nextPrice === previousPrice
              ? "flat"
              : nextPrice > previousPrice
                ? "up"
                : "down"
          );
          previousPriceRef.current = nextPrice;
        }

        setNotificationMessage(null);
        break;
      }
      case MessageType.StrategyStarted: {
        const payload = envelope.payload as Strategy | undefined;

        if (payload) {
          const envelopeTime =
            envelope?.timestampUtc instanceof Date
              ? envelope.timestampUtc.toISOString()
              : undefined;

          const message = envelopeTime
            ? `Strategy started at ${envelopeTime}.`
            : "Strategy started.";

          applyRunningStrategyStatus(payload, message);
          setErrorMessage(null);

          setNotificationMessage(null);
        }

        break;
      }
      case MessageType.StrategyUpdated: {
        const payload = envelope.payload as Strategy | undefined;

        if (payload) {
          const envelopeTime =
            envelope?.timestampUtc instanceof Date
              ? envelope.timestampUtc.toISOString()
              : undefined;

          const message = envelopeTime
            ? `Strategy updated at ${envelopeTime}.`
            : "Strategy updated.";

          applyRunningStrategyStatus(payload, message);
          setErrorMessage(null);

          setNotificationMessage(message);
        }

        break;
      }
      case MessageType.StrategyErrored: {
        const payload = envelope.payload as
          | { strategy: Strategy; error: string }
          | undefined;

        if (payload) {
          applyStrategyStatus({
            strategyState: StrategyState.Faulted,
            strategy: payload.strategy,
            strategyProcessorType: payload.strategy.strategyProcessorType,
            availableStrategies: strategyStatus?.availableStrategies ?? [],
            availableProfiles: strategyStatus?.availableProfiles ?? [],
            message: payload.error,
          });
          setNotificationMessage(null);
          setErrorMessage(payload.error);
        }

        break;
      }
      case MessageType.None:
      default:
        setNotificationMessage(null);
        break;
    }
  };

  const startSignalRSubscription = async (accessToken: string) => {
    await stopSignalRSubscription();

    if (!serverUrl.trim()) {
      return;
    }

    const connection = createSignalRConnection(
      serverUrl,
      Config.API_ROUTE_SUBSCRIBE,
      () => accessToken
    );

    connection.on("ReceiveNotification", (message: unknown) => {
      const parsed = NotificationEnvelopeSchema.safeParse(message);
      if (!parsed.success) {
        console.warn("Invalid notification envelope", parsed.error);
        return;
      }

      handleNotification(parsed.data);
    });

    notificationConnectionRef.current = connection;

    try {
      await connection.start();
      setShowDisconnectButton(true);
    } catch (error) {
      notificationConnectionRef.current = null;
      const connectionError =
        error instanceof Error ? error.message : String(error);
      setNotificationMessage(null);
      setErrorMessage(`SignalR connection failed: ${connectionError}`);
    }
  };

  const fetchStrategyStatus = async (accessToken: string) => {
    const response = await fetch(
      getApiUrl(serverUrl, Config.API_ROUTE_STATUS),
      {
        method: "GET",
        headers: {
          Authorization: `Bearer ${accessToken}`,
        },
      }
    );

    if (!response.ok) {
      throw new Error(`Request failed with status ${response.status}`);
    }

    const json: unknown = await response.json();
    const parsedStatus = StrategyStatusSchema.parse(json);

    applyStrategyStatus(parsedStatus);

    if (parsedStatus.strategyState === StrategyState.Running) {
      if (!notificationConnectionRef.current) {
        await startSignalRSubscription(accessToken);
      }
      return parsedStatus;
    }

    await stopSignalRSubscription();
    setNotificationMessage(null);
    return parsedStatus;
  };

  const closeSidebar = () => {
    if (isMobile && openMobile) {
      setOpenMobile(false);
    } else if (!isMobile && open) {
      setOpen(false);
    }
  };

  const handleConnect = async () => {
    setIsConnecting(true);
    setErrorMessage(null);
    setNotificationMessage(null);
    setStrategyStatus(null);
    setShowStartButton(false);
    setEditedStrategy(null);
    setShowParametersOnly(false);
    resetMarketData();
    applySymbol(null);
    latestStrategyRef.current = null;
    resetPriceComparison();

    try {
      const accessToken = await getAccessTokenSilently();

      const status = await fetchStrategyStatus(accessToken);

      if (status.strategyState === StrategyState.Running) {
        closeSidebar();
      }
    } catch (error) {
      setNotificationMessage(null);
      setErrorMessage(getErrorMessage(error));
    } finally {
      setIsConnecting(false);
    }
  };

  const clearCurrentStrategy = () => {
    setErrorMessage(null);
    latestStrategyRef.current = null;
    setEditedStrategy(null);
    setStrategyStatus(null);
    setShowStartButton(false);
    setSelectedStrategyId("");
    setIsStrategyConfigOpen(false);
    setShowParametersOnly(false);
    resetPriceComparison();
    setNotificationMessage(null);
    applySymbol(null);
    resetMarketData();
    void stopSignalRSubscription();
  };

  React.useEffect(() => {
    return () => {
      void stopSignalRSubscription();
    };
  }, [stopSignalRSubscription]);

  const handleStrategyAction = async (
    route: string,
    strategyBody?: Strategy,
    isStart = false,
    isUpdate = false,
    isStop = false
  ) => {
    setIsConnecting(true);
    setErrorMessage(null);
    setNotificationMessage(null);

    try {
      const accessToken = await getAccessTokenSilently();

      if (isStart) {
        closeSidebar();
        setIsStrategyConfigOpen(false);
        setShowParametersOnly(false);
        setShowStartButton(false);
        resetMarketData();
        await startSignalRSubscription(accessToken);
      }

      const response = await fetch(getApiUrl(serverUrl, route), {
        method: "POST",
        headers: {
          Authorization: `Bearer ${accessToken}`,
          ...(strategyBody ? { "Content-Type": "application/json" } : {}),
        },
        body: strategyBody ? JSON.stringify(strategyBody) : undefined,
      });

      if (!response.ok) {
        throw new Error(`Request failed with status ${response.status}`);
      }

      if (isStop) {
        clearCurrentStrategy();
        return;
      }

      if (isUpdate) {
        await fetchStrategyStatus(accessToken);
      }
    } catch (error) {
      setNotificationMessage(null);
      setErrorMessage(getErrorMessage(error));
    } finally {
      setIsConnecting(false);
    }
  };

  const handleServerConnectSubmit = (
    event: React.SyntheticEvent<HTMLFormElement>
  ) => {
    event.preventDefault();

    if (!showConnectButton || isConnecting || !serverUrl.trim()) {
      return;
    }

    void handleConnect();
  };

  const handleStrategyChange = (value: string) => {
    const nextStrategyId = value === "__none__" ? "" : value;

    const preset = availableStrategies.find(
      (s) => String(s.strategyId) === nextStrategyId
    );
    const nextStrategy = preset ? structuredClone(preset) : null;

    latestStrategyRef.current = nextStrategy;
    setSelectedStrategyId(nextStrategy ? nextStrategyId : "");
    setEditedStrategy(nextStrategy);
    setStrategyFormVersion((version) => version + 1);
    setIsStrategyConfigOpen(nextStrategy !== null);
    setShowParametersOnly(false);
    resetMarketData();
    applySymbol(null);
    resetPriceComparison();
  };

  const handleStrategyConfigOpenChange = (open: boolean) => {
    setIsStrategyConfigOpen(open);

    if (!open) {
      setShowParametersOnly(false);
    }
  };

  const handleToggleStrategyConfig = () => {
    const shouldOpenConfig = !isStrategyConfigActive;

    setShowParametersOnly(false);
    setIsStrategyConfigOpen(shouldOpenConfig);
  };

  const handleToggleStrategyParameters = () => {
    const shouldOpenParameters = !isStrategyParametersActive;

    setShowParametersOnly(shouldOpenParameters);
    setIsStrategyConfigOpen(shouldOpenParameters);
  };

  const handleStrategyFormChange = React.useCallback(
    (nextStrategy: Strategy) => {
      latestStrategyRef.current = nextStrategy;
      setEditedStrategy(nextStrategy);
    },
    [setEditedStrategy]
  );

  return (
    <div className="flex h-[calc(100svh-var(--header-height))] min-h-0 flex-1 flex-col p-2 md:h-[calc(100svh-var(--header-height)-1rem)]">
      <div className="flex min-h-0 flex-1 flex-col overflow-hidden rounded-xl bg-muted/50">
        <StrategyToolbar
          errorMessage={errorMessage}
          notificationMessage={notificationMessage}
          onConnectSubmit={handleServerConnectSubmit}
          executionProps={{
            isConnecting,
            showConnectButton,
            showStartButton,
            showUpdateAndStopButtons: showStrategyRunning,
            showDisconnectButton,
            serverUrl,
            strategy,
            onServerUrlChange: setServerUrl,
            onStart: () => {
              const strategyToSend = latestStrategyRef.current ?? strategy;
              if (!strategyToSend) return;
              void handleStrategyAction(
                Config.API_ROUTE_START,
                strategyToSend,
                true,
                false,
                false
              );
            },
            onDisconnect: () => {
              clearCurrentStrategy();
            },
            onUpdate: () => {
              const strategyToSend = latestStrategyRef.current ?? strategy;
              if (!strategyToSend) return;
              void handleStrategyAction(
                Config.API_ROUTE_UPDATE,
                strategyToSend,
                false,
                true,
                false
              );
            },
            onStop: () => {
              void handleStrategyAction(
                Config.API_ROUTE_STOP,
                undefined,
                false,
                false,
                true
              );
            },
          }}
          headerProps={{
            showStrategyRunning,
            strategy,
            exchange: symbol?.exchange ?? null,
            isStrategyParametersActive,
            isStrategyConfigActive,
            onToggleStrategyParameters: handleToggleStrategyParameters,
            onToggleStrategyConfig: handleToggleStrategyConfig,
          }}
        />

        <StrategySelect
          availableStrategies={availableStrategies}
          availableProfiles={availableProfiles}
          canSelectStrategy={showStartButton}
          showParametersOnly={showParametersOnly}
          isOpen={isStrategyConfigOpen}
          selectedStrategyId={selectedStrategyId}
          strategy={strategy}
          strategyFormVersion={strategyFormVersion}
          onOpenChange={handleStrategyConfigOpenChange}
          onStrategyChange={handleStrategyChange}
          onStrategyFormChange={handleStrategyFormChange}
        />

        {showStrategyRunning ? (
          <div className="flex min-h-0 flex-1 flex-col gap-2 rounded-xl px-4 py-2 md:grid md:grid-cols-[18rem_minmax(0,1fr)] md:grid-rows-[auto_minmax(0,1fr)]">
            <Item className="min-h-0 flex-col flex-nowrap items-stretch rounded-xl border-0 bg-card p-4 text-card-foreground ring-1 ring-foreground/10 md:col-start-1 md:row-start-2 md:overflow-y-auto">
              {showOrderBook ? (
                <Tabs defaultValue="order-book" className="min-h-0 flex-1">
                  <TabsList aria-label="Order book views">
                    <TabsTrigger value="order-book">Order Book</TabsTrigger>
                  </TabsList>
                  <TabsContent
                    value="order-book"
                    className="flex min-h-0 flex-1 flex-col gap-2"
                  >
                    <div className="shrink-0">
                      <OrderBook
                        orderBook={orderBook}
                        symbol={symbol}
                        price={price}
                        priceClassName={priceClassName}
                      />
                    </div>
                    <OrderBookChart orderBook={orderBook} />
                  </TabsContent>
                </Tabs>
              ) : (
                <div
                  className="flex min-h-0 flex-1 items-center justify-center"
                  aria-label="Waiting for order book data"
                  role="status"
                >
                  <div className="h-6 w-6 animate-spin rounded-full border-2 border-muted-foreground border-t-transparent" />
                </div>
              )}
            </Item>
            <div className="flex min-h-0 min-w-0 flex-1 flex-col gap-2 md:contents">
              <Item className="min-h-5 flex-wrap items-baseline justify-start gap-1 rounded-xl bg-card px-4 text-left ring-1 ring-foreground/10 md:col-span-2 md:row-start-1">
                {hasSymbol ? (
                  <>
                    <h4 className="text-sm text-foreground-semimuted">
                      {symbolName}
                    </h4>
                  </>
                ) : null}
                {price ? (
                  <p
                    className={`px-4 text-left text-sm tabular-nums ${priceClassName}`}
                    style={{ width: `${valueWidthCh}ch` }}
                  >
                    {price}
                  </p>
                ) : (
                  <div
                    className="flex items-center px-4"
                    style={{ width: `${valueWidthCh}ch` }}
                    aria-label="Waiting for price"
                    role="status"
                  >
                    <div className="h-4 w-4 animate-spin rounded-full border-2 border-muted-foreground border-t-transparent" />
                  </div>
                )}
                <dl
                  className="ml-auto flex flex-wrap items-baseline justify-end gap-x-4 gap-y-1 text-left text-sm font-normal"
                  aria-label="Indicator RSIs"
                >
                  {latestMacds.map(({ key, ...props }) => (
                    <MacdSnapshot key={key} {...props} />
                  ))}
                  {indicatorRsis.map(({ key, value }) => (
                    <IndicatorSnapshot key={key} name={key} value={value} />
                  ))}
                </dl>
              </Item>
              <Item className="min-h-0 flex-1 flex-col flex-nowrap items-stretch gap-4 overflow-hidden rounded-xl border-0 bg-card px-0 py-4 text-card-foreground ring-1 ring-foreground/10 md:col-start-2 md:row-start-2">
                <div className="flex min-h-0 flex-1 flex-col px-4">
                  {showChart ? (
                    <>
                      <KlineChart
                        controller={chartController}
                        indicators={strategy?.indicators}
                        priceLabel={symbolName ?? "Price"}
                      />
                      <Tabs
                        value={selectedIndicatorTab}
                        onValueChange={setSelectedIndicatorTab}
                        className="flex min-h-0 flex-1 flex-col"
                      >
                        <TabsList aria-label="Indicator charts">
                          <TabsTrigger value="macd">MACD</TabsTrigger>
                          <TabsTrigger value="rsi">RSI</TabsTrigger>
                        </TabsList>
                        <TabsContent
                          value="macd"
                          className="flex min-h-0 flex-1 flex-col"
                        >
                          <MacdChart indicators={macdIndicators} />
                        </TabsContent>
                        <TabsContent
                          value="rsi"
                          className="flex min-h-0 flex-1 flex-col"
                        >
                          <RsiChart indicators={rsiIndicators} />
                        </TabsContent>
                      </Tabs>
                      <a
                        href="https://www.tradingview.com/"
                        target="_blank"
                        rel="noreferrer"
                        className="mt-1 text-right text-[10px] leading-none text-muted-foreground hover:text-foreground"
                      >
                        Charting by TradingView
                      </a>
                    </>
                  ) : (
                    <div
                      className="flex min-h-0 flex-1 items-center justify-center"
                      aria-label="Waiting for chart data"
                      role="status"
                    >
                      <div className="h-6 w-6 animate-spin rounded-full border-2 border-muted-foreground border-t-transparent" />
                    </div>
                  )}
                </div>
              </Item>
            </div>
          </div>
        ) : null}
      </div>
    </div>
  );
}

export default StrategyPage;
