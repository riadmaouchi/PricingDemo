using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using MarketHistory.Contracts.Grpc;
using MarketHistory.UseCases;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MarketHistory.Adapters.IntegrationTests;

[Collection(MarketHistoryDatabaseCollection.Name)]
public sealed class MarketHistoryGrpcTests(MarketHistoryDatabase database)
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private sealed class RecorderServingReadings(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:market-history-db", connectionString);
            builder.UseSetting("ConnectionStrings:messaging", "nats://localhost:4222");
            builder.UseSetting("Authentication:Authority", TestAccessTokens.Issuer);
            builder.UseSetting("Authentication:Audience", TestAccessTokens.Audience);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var configuration = new OpenIdConnectConfiguration { Issuer = TestAccessTokens.Issuer };
                    configuration.SigningKeys.Add(TestAccessTokens.SigningKey);
                    options.Configuration = configuration;
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                    options.TokenValidationParameters.ValidIssuer = TestAccessTokens.Issuer;
                    options.TokenValidationParameters.IssuerSigningKey = TestAccessTokens.SigningKey;
                });
            });
        }
    }

    private static MarketHistoryService.MarketHistoryServiceClient HistoryFor(WebApplicationFactory<Program> recorder, params string[] scopes)
    {
        var channel = GrpcChannel.ForAddress(recorder.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = recorder.Server.CreateHandler() });
        var token = TestAccessTokens.IssueFor(scopes);
        return new MarketHistoryService.MarketHistoryServiceClient(channel.Intercept(metadata =>
        {
            metadata.Add("Authorization", $"Bearer {token}");
            return metadata;
        }));
    }

    [Fact]
    public async Task The_engine_reads_the_ticks_of_a_period_in_time_order_and_their_time_weighted_price()
    {
        await using var recorder = new RecorderServingReadings(database.ConnectionString);
        await using (var scope = recorder.Services.CreateAsyncScope())
        {
            var record = scope.ServiceProvider.GetRequiredService<RecordMarket>();
            await record.RecordSpotTickAsync("READCOIN", "kraken", 101.25, Morning.AddSeconds(5), TestContext.Current.CancellationToken);
            await record.RecordSpotTickAsync("READCOIN", "coinbase", 100.75, Morning, TestContext.Current.CancellationToken);
            await record.RecordSpotTickAsync("READCOIN", "kraken", 150, Morning.AddHours(1), TestContext.Current.CancellationToken);
        }

        var history = HistoryFor(recorder, "market-history.read");
        var call = history.StreamSpotTicks(
            new StreamSpotTicksRequest { UnderlyingSymbol = "readcoin", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(1)) },
            cancellationToken: TestContext.Current.CancellationToken);
        var ticks = new List<RecordedSpotTick>();
        await foreach (var response in call.ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken))
        {
            ticks.Add(response.Tick);
        }

        var benchmark = await history.GetPeriodBenchmarkAsync(
            new GetPeriodBenchmarkRequest { UnderlyingSymbol = "READCOIN", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(1)) },
            cancellationToken: TestContext.Current.CancellationToken);

        ticks.Select(tick => (tick.Venue, tick.Price.ToDecimal(), tick.QuotedAt.ToDateTimeOffset())).ShouldBe([("coinbase", 100.75m, Morning), ("kraken", 101.25m, Morning.AddSeconds(5))]);
        (benchmark.TimeWeightedPrice.ToDecimal(), benchmark.Ticks).ShouldBe((101m, 2));
    }

    [Fact]
    public async Task A_long_replay_reads_only_the_last_tick_of_each_second_whichever_venue_sent_it()
    {
        await using var recorder = new RecorderServingReadings(database.ConnectionString);
        await using (var scope = recorder.Services.CreateAsyncScope())
        {
            var record = scope.ServiceProvider.GetRequiredService<RecordMarket>();
            await record.RecordSpotTickAsync("SECONDCOIN", "kraken", 100, Morning.AddMilliseconds(100), TestContext.Current.CancellationToken);
            await record.RecordSpotTickAsync("SECONDCOIN", "coinbase", 101, Morning.AddMilliseconds(999), TestContext.Current.CancellationToken);
            await record.RecordSpotTickAsync("SECONDCOIN", "kraken", 102, Morning.AddSeconds(3), TestContext.Current.CancellationToken);
            await record.RecordSpotTickAsync("SECONDCOIN", "kraken", 150, Morning.AddMinutes(1), TestContext.Current.CancellationToken);
            await record.RecordSpotTickAsync("OTHERSECONDCOIN", "kraken", 9, Morning.AddMilliseconds(999.5), TestContext.Current.CancellationToken);
        }

        var call = HistoryFor(recorder, "market-history.read").StreamSpotTicks(
            new StreamSpotTicksRequest { UnderlyingSymbol = "secondcoin", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(1)), OnlyLastOfEachSecond = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var ticks = await call.ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken).Select(response => response.Tick).ToArrayAsync(TestContext.Current.CancellationToken);

        ticks.Select(tick => (tick.UnderlyingSymbol, tick.Venue, tick.Price.ToDecimal(), tick.QuotedAt.ToDateTimeOffset())).ShouldBe(
        [
            ("SECONDCOIN", "coinbase", 101m, Morning.AddMilliseconds(999)),
            ("SECONDCOIN", "kraken", 102m, Morning.AddSeconds(3)),
        ]);
        (await HistoryFor(recorder, "market-history.read").GetPeriodBenchmarkAsync(
            new GetPeriodBenchmarkRequest { UnderlyingSymbol = "UNRECORDEDCOIN", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(1)) },
            cancellationToken: TestContext.Current.CancellationToken)).ShouldBe(new GetPeriodBenchmarkResponse());
    }

    [Fact]
    public async Task The_engine_reads_the_traded_seconds_of_a_period_in_time_order()
    {
        await using var recorder = new RecorderServingReadings(database.ConnectionString);
        await using (var scope = recorder.Services.CreateAsyncScope())
        {
            var record = scope.ServiceProvider.GetRequiredService<RecordMarket>();
            await record.RecordTradedSecondAsync("VOLUMECOIN", "coinbase", Morning.AddSeconds(5), 0.25, 101, 103, 102.5, 3, TestContext.Current.CancellationToken);
            await record.RecordTradedSecondAsync("VOLUMECOIN", "binance", Morning, 1.5, 99, 101, 100.25, 7, TestContext.Current.CancellationToken);
            await record.RecordTradedSecondAsync("VOLUMECOIN", "binance", Morning.AddMinutes(1), 9, 99, 101, 100, 1, TestContext.Current.CancellationToken);
        }

        var call = HistoryFor(recorder, "market-history.read").StreamTradedSeconds(
            new StreamTradedSecondsRequest { UnderlyingSymbol = "volumecoin", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(1)) },
            cancellationToken: TestContext.Current.CancellationToken);
        var seconds = new List<RecordedVenueSecond>();
        await foreach (var response in call.ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken))
        {
            seconds.Add(response.Second);
        }

        seconds.Select(second => (second.Venue, second.StartsAt.ToDateTimeOffset(), second.Volume.ToDecimal(), second.Low.ToDecimal(), second.High.ToDecimal(), second.VolumeWeightedPrice.ToDecimal(), second.TradeCount)).ShouldBe(
        [
            ("binance", Morning, 1.5m, 99m, 101m, 100.25m, 7),
            ("coinbase", Morning.AddSeconds(5), 0.25m, 101m, 103m, 102.5m, 3),
        ]);

        var profile = new GetVolumeProfileRequest { UnderlyingSymbol = "volumecoin", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(2)), Buckets = 2 };
        var volumes = await HistoryFor(recorder, "market-history.read").GetVolumeProfileAsync(profile, cancellationToken: TestContext.Current.CancellationToken);
        volumes.Volumes.Select(volume => volume.ToDecimal()).ShouldBe([1.75m, 9m]);
        profile.Buckets = 0;
        (await Should.ThrowAsync<RpcException>(() => HistoryFor(recorder, "market-history.read").GetVolumeProfileAsync(profile, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync))
            .StatusCode.ShouldBe(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task The_mid_of_each_option_at_an_instant_is_the_median_of_the_latest_quote_of_each_venue()
    {
        var expiry = new DateOnly(2027, 1, 29);
        await using var recorder = new RecorderServingReadings(database.ConnectionString);
        await using (var scope = recorder.Services.CreateAsyncScope())
        {
            var record = scope.ServiceProvider.GetRequiredService<RecordMarket>();
            OptionQuoteLine quoted = new("MIDCOIN-A", 100.5m, "Call", 10m, 12m, null, null, Morning);
            await record.RecordOptionChainAsync("MIDCOIN", expiry, "deribit", Morning, [quoted, quoted with { BidPrice = 20m, AskPrice = 22m, QuotedAt = Morning.AddMinutes(1) }, quoted with { BidPrice = 90m, AskPrice = 92m, QuotedAt = Morning.AddMinutes(3) }], null, TestContext.Current.CancellationToken);
            await record.RecordOptionChainAsync("MIDCOIN", expiry, "okx", Morning, [quoted with { BidPrice = 22m, AskPrice = 24m }, quoted with { VenueSymbol = "MIDCOIN-B", Right = "Put", AskPrice = null }], null, TestContext.Current.CancellationToken);
            await record.RecordOptionChainAsync("MIDCOIN", expiry.AddDays(7), "okx", Morning, [quoted with { BidPrice = 500m, AskPrice = 500m }], null, TestContext.Current.CancellationToken);
        }

        var history = HistoryFor(recorder, "market-history.read");
        var request = new ListOptionMidsRequest { UnderlyingSymbol = "midcoin", ExpiryDate = "2027-01-29", At = Timestamp.FromDateTimeOffset(Morning.AddMinutes(2)) };
        var answer = await history.ListOptionMidsAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        answer.Mids.Select(mid => (mid.Strike.ToDecimal(), mid.Right, mid.Price.ToDecimal(), mid.Venues)).ShouldBe([(100.5m, "Call", 22m, 2)]);
        request.At = null;
        (await Should.ThrowAsync<RpcException>(() => history.ListOptionMidsAsync(request, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync))
            .StatusCode.ShouldBe(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task A_replay_reads_the_quotes_of_one_option_chain_in_time_venue_and_symbol_order_with_what_was_missing_left_out()
    {
        var expiry = new DateOnly(2027, 1, 29);
        await using var recorder = new RecorderServingReadings(database.ConnectionString);
        await using (var scope = recorder.Services.CreateAsyncScope())
        {
            var record = scope.ServiceProvider.GetRequiredService<RecordMarket>();
            OptionQuoteLine full = new("CHAINCOIN-A", 100.5m, "Call", 0.05m, 0.06m, 0.055m, 0.6, Morning, 12.5m, 3m);
            OptionQuoteLine bidOnly = new("CHAINCOIN-B", 100.5m, "Put", 0.04m, null, null, null, Morning);
            await record.RecordOptionChainAsync("CHAINCOIN", expiry, "okx", Morning, [bidOnly, bidOnly with { VenueSymbol = "CHAINCOIN-C" }], null, TestContext.Current.CancellationToken);
            await record.RecordOptionChainAsync("CHAINCOIN", expiry, "deribit", Morning, [full, full with { QuotedAt = Morning.AddSeconds(1) }, full with { QuotedAt = Morning.AddMinutes(1) }], new Entities.RecordedForward(101.75m, 101.5m, true), TestContext.Current.CancellationToken);
            await record.RecordOptionChainAsync("CHAINCOIN", expiry.AddDays(7), "deribit", Morning, [full with { VenueSymbol = "CHAINCOIN-LATER" }], null, TestContext.Current.CancellationToken);
        }

        var history = HistoryFor(recorder, "market-history.read");
        var chain = new StreamOptionChainQuotesRequest { UnderlyingSymbol = "chaincoin", ExpiryDate = "2027-01-29", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddMinutes(1)) };
        var samples = await history.StreamOptionChainQuotes(chain, cancellationToken: TestContext.Current.CancellationToken)
            .ResponseStream.ReadAllAsync(TestContext.Current.CancellationToken).Select(response => response.Sample).ToArrayAsync(TestContext.Current.CancellationToken);

        samples.Select(sample => (sample.Venue, sample.VenueSymbol, sample.SampledAt.ToDateTimeOffset())).ShouldBe(
        [
            ("deribit", "CHAINCOIN-A", Morning),
            ("okx", "CHAINCOIN-B", Morning),
            ("okx", "CHAINCOIN-C", Morning),
            ("deribit", "CHAINCOIN-A", Morning.AddSeconds(1)),
        ]);
        samples[0].ShouldBe(new RecordedOptionSample
        {
            Venue = "deribit",
            VenueSymbol = "CHAINCOIN-A",
            Strike = 100.5m.ToDecimalValue(),
            Right = "Call",
            BidPrice = 0.05m.ToDecimalValue(),
            AskPrice = 0.06m.ToDecimalValue(),
            MarkPrice = 0.055m.ToDecimalValue(),
            MarkImpliedVolatility = 0.6,
            SampledAt = Timestamp.FromDateTimeOffset(Morning),
            BidAmount = 12.5m.ToDecimalValue(),
            AskAmount = 3m.ToDecimalValue(),
            Forward = new RecordedForwardPrice { Price = 101.75m.ToDecimalValue(), IndexPrice = 101.5m.ToDecimalValue(), IsFuturesPrice = true },
        });
        samples[1].ShouldBe(new RecordedOptionSample
        {
            Venue = "okx",
            VenueSymbol = "CHAINCOIN-B",
            Strike = 100.5m.ToDecimalValue(),
            Right = "Put",
            BidPrice = 0.04m.ToDecimalValue(),
            SampledAt = Timestamp.FromDateTimeOffset(Morning),
        });

        chain.ExpiryDate = "29/01/2027";
        (await Should.ThrowAsync<RpcException>(async () => await history.StreamOptionChainQuotes(chain, cancellationToken: TestContext.Current.CancellationToken).ResponseStream.MoveNext(TestContext.Current.CancellationToken)))
            .StatusCode.ShouldBe(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task A_reading_needs_its_scope_and_a_period_of_at_most_a_month()
    {
        await using var recorder = new RecorderServingReadings(database.ConnectionString);
        var period = new GetPeriodBenchmarkRequest { UnderlyingSymbol = "READCOIN", From = Timestamp.FromDateTimeOffset(Morning), Before = Timestamp.FromDateTimeOffset(Morning.AddDays(32)) };

        (await Should.ThrowAsync<RpcException>(() => HistoryFor(recorder, "positions.read").GetPeriodBenchmarkAsync(period, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync))
            .StatusCode.ShouldBe(StatusCode.PermissionDenied);
        (await Should.ThrowAsync<RpcException>(() => HistoryFor(recorder, "market-history.read").GetPeriodBenchmarkAsync(period, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync))
            .StatusCode.ShouldBe(StatusCode.InvalidArgument);
        (await Should.ThrowAsync<RpcException>(() => HistoryFor(recorder, "market-history.read").GetPeriodBenchmarkAsync(new GetPeriodBenchmarkRequest { UnderlyingSymbol = "READCOIN" }, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync))
            .StatusCode.ShouldBe(StatusCode.InvalidArgument);
    }
}
