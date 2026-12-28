export const containerizedServices = [
  { project: "src/Instruments/Instruments.Api", image: "instruments-api" },
  { project: "src/PricingParameters/PricingParameters.Api", image: "pricing-parameters-api" },
  { project: "src/Positions/Positions.Api", image: "positions-api" },
  { project: "src/RequestHistory/RequestHistory.Api", image: "request-history-api" },
  { project: "src/MarketHistory/MarketHistory.Recorder", image: "market-history-recorder" },
  { project: "src/MarketData/MarketData.Feeder", image: "market-data-feeder", nativeAot: true },
  { project: "src/Pricing/Pricing.Silo", image: "pricing-silo" },
  { project: "src/TraderAgent/TraderAgent.Api", image: "trader-agent-api" },
  { project: "src/MarketNews/MarketNews.Api", image: "market-news-api" },
  { project: "src/TokenLedger/TokenLedger.Api", image: "token-ledger-api" },
  { project: "src/Quoting/Quoting.Backtester", image: "quoting-backtester" },
  { project: "src/Gateway/Gateway", image: "gateway" },
];
