using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using TokenLedger.Adapters.Persistence;

#nullable disable

namespace TokenLedger.Adapters.Persistence.Migrations;

[DbContext(typeof(TokenLedgerDbContext))]
[Migration("20261229175349_WaitingMovementsByNetwork")]
partial class _20261229175349_WaitingMovementsByNetwork
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("token_ledger")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Messaging.Outbox.OutboxMessage", b =>
            {
                b.Property<Guid>("Id")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("uuid")
                    .HasColumnName("id");

                b.Property<DateTimeOffset?>("DispatchedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("dispatched_at");

                b.Property<int>("FailedAttempts")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("integer")
                    .HasDefaultValue(0)
                    .HasColumnName("failed_attempts");

                b.Property<string>("Guarantee")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("guarantee");

                b.Property<string>("Headers")
                    .IsRequired()
                    .HasColumnType("jsonb")
                    .HasColumnName("headers");

                b.Property<string>("MessageKey")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("message_key");

                b.Property<DateTimeOffset?>("NextAttemptAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("next_attempt_at");

                b.Property<DateTimeOffset>("OccurredAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("occurred_at");

                b.Property<byte[]>("Payload")
                    .IsRequired()
                    .HasColumnType("bytea")
                    .HasColumnName("payload");

                b.Property<string>("TopicName")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("topic_name");

                b.HasKey("Id");

                b.HasIndex("OccurredAt")
                    .HasFilter("dispatched_at IS NULL");

                b.ToTable("outbox_messages", "token_ledger");
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.DeliveryPriceRecord", b =>
            {
                b.Property<string>("UnderlyingSymbol")
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.Property<DateOnly>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<decimal>("Price")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("price");

                b.HasKey("UnderlyingSymbol", "ExpiryDate");

                b.ToTable("delivery_prices", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_delivery_prices_price", "price > 0");
                    });
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.IssuanceRequestRecord", b =>
            {
                b.Property<Guid>("MovementId")
                    .HasColumnType("uuid")
                    .HasColumnName("movement_id");

                b.Property<string>("AccountId")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("account_id");

                b.Property<decimal>("Amount")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("amount");

                b.Property<DateTimeOffset>("RequestedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("requested_at");

                b.Property<string>("RequestedBy")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("requested_by");

                b.Property<string>("RequestedBySubject")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("requested_by_subject");

                b.HasKey("MovementId");

                b.ToTable("issuance_requests", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_issuance_requests_amount", "amount > 0");
                    });
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.MarginCallRecord", b =>
            {
                var callId = b.Property<long>("CallId")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("bigint")
                    .HasColumnName("call_id");

                NpgsqlPropertyBuilderExtensions.UseIdentityAlwaysColumn(callId);

                b.Property<string>("AccountId")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("account_id");

                b.Property<DateTimeOffset>("CalledAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("called_at");

                b.Property<DateTimeOffset?>("MetAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("met_at");

                b.Property<decimal>("TokensMissing")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("tokens_missing");

                b.HasKey("CallId");

                b.HasIndex("AccountId")
                    .IsUnique()
                    .HasDatabaseName("ix_margin_calls_open")
                    .HasFilter("met_at IS NULL");

                b.HasIndex("AccountId", "CalledAt");

                b.ToTable("margin_calls", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_margin_calls_tokens_missing", "tokens_missing > 0");
                    });
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.OptionHoldingRecord", b =>
            {
                b.Property<string>("AccountId")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("account_id");

                b.Property<Guid>("OptionId")
                    .HasColumnType("uuid")
                    .HasColumnName("option_id");

                b.Property<DateOnly>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<string>("OptionRight")
                    .IsRequired()
                    .HasMaxLength(8)
                    .HasColumnType("character varying(8)")
                    .HasColumnName("option_right");

                b.Property<decimal>("Quantity")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("quantity");

                b.Property<decimal>("Strike")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("strike");

                b.Property<string>("UnderlyingSymbol")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.HasKey("AccountId", "OptionId");

                b.HasIndex("ExpiryDate")
                    .HasDatabaseName("ix_option_holdings_open")
                    .HasFilter("quantity <> 0");

                b.ToTable("option_holdings", "token_ledger");
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.TokenAccountRecord", b =>
            {
                b.Property<string>("AccountId")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("account_id");

                b.Property<decimal>("Balance")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("balance");

                b.Property<decimal>("DollarsAwaitingIssuance")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("dollars_awaiting_issuance");

                b.Property<string>("FreezeReason")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("freeze_reason");

                b.Property<DateTimeOffset?>("FrozenAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("frozen_at");

                b.Property<string>("FrozenBy")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("frozen_by");

                b.Property<string>("FrozenBySubject")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("frozen_by_subject");

                b.Property<decimal>("Pledged")
                    .ValueGeneratedOnAdd()
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasDefaultValue(0m)
                    .HasColumnName("pledged");

                b.HasKey("AccountId");

                b.ToTable("token_accounts", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_token_accounts_balance", "balance >= 0");

                        t.HasCheckConstraint("ck_token_accounts_dollars_awaiting_issuance", "dollars_awaiting_issuance >= 0");

                        t.HasCheckConstraint("ck_token_accounts_pledged", "pledged >= 0");
                    });
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.TokenMovementRecord", b =>
            {
                b.Property<Guid>("MovementId")
                    .HasColumnType("uuid")
                    .HasColumnName("movement_id");

                b.Property<decimal>("Amount")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("amount");

                b.Property<string>("ApprovedBy")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("approved_by");

                b.Property<string>("FromAccount")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("from_account");

                b.Property<string>("Kind")
                    .IsRequired()
                    .HasMaxLength(16)
                    .HasColumnType("character varying(16)")
                    .HasColumnName("kind");

                b.Property<string>("Network")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("network");

                b.Property<string>("NetworkTransaction")
                    .HasMaxLength(66)
                    .HasColumnType("character varying(66)")
                    .HasColumnName("network_transaction");

                b.Property<string>("Reference")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("reference");

                b.Property<DateTimeOffset>("RequestedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("requested_at");

                b.Property<string>("RequestedBy")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("requested_by");

                var sequence = b.Property<long>("Sequence")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("bigint")
                    .HasColumnName("sequence");

                NpgsqlPropertyBuilderExtensions.UseIdentityAlwaysColumn(sequence);

                b.Property<string>("ToAccount")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("to_account");

                b.HasKey("MovementId");

                b.HasIndex("FromAccount", "Sequence");

                b.HasIndex("Network", "Sequence")
                    .HasDatabaseName("ix_token_movements_by_network")
                    .HasFilter("kind <> 'Deposit'");

                b.HasIndex("ToAccount", "Sequence");

                b.ToTable("token_movements", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_token_movements_amount", "amount > 0");
                    });
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.TokenReserveRecord", b =>
            {
                b.Property<int>("ReserveId")
                    .HasColumnType("integer")
                    .HasColumnName("reserve_id");

                b.Property<decimal>("Dollars")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("dollars");

                b.Property<decimal>("TokensInCirculation")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("tokens_in_circulation");

                b.HasKey("ReserveId");

                b.ToTable("token_reserve", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_token_reserve_backed", "tokens_in_circulation <= dollars");

                        t.HasCheckConstraint("ck_token_reserve_only_one", "reserve_id = 1");
                    });
            });

        modelBuilder.Entity("TokenLedger.Adapters.Persistence.TradeSettlementRecord", b =>
            {
                b.Property<Guid>("TradeId")
                    .HasColumnType("uuid")
                    .HasColumnName("trade_id");

                b.Property<string>("Buyer")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("buyer");

                b.Property<DateOnly>("ExpiryDate")
                    .HasColumnType("date")
                    .HasColumnName("expiry_date");

                b.Property<Guid>("OptionId")
                    .HasColumnType("uuid")
                    .HasColumnName("option_id");

                b.Property<string>("OptionRight")
                    .IsRequired()
                    .HasMaxLength(8)
                    .HasColumnType("character varying(8)")
                    .HasColumnName("option_right");

                b.Property<decimal>("Premium")
                    .HasPrecision(28, 6)
                    .HasColumnType("numeric(28,6)")
                    .HasColumnName("premium");

                b.Property<decimal>("Quantity")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("quantity");

                b.Property<string>("Seller")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("seller");

                b.Property<DateTimeOffset?>("SettledAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("settled_at");

                b.Property<decimal>("Strike")
                    .HasPrecision(28, 10)
                    .HasColumnType("numeric(28,10)")
                    .HasColumnName("strike");

                b.Property<DateTimeOffset>("TradedAt")
                    .HasColumnType("timestamp with time zone")
                    .HasColumnName("traded_at");

                b.Property<string>("UnderlyingSymbol")
                    .IsRequired()
                    .HasMaxLength(32)
                    .HasColumnType("character varying(32)")
                    .HasColumnName("underlying_symbol");

                b.HasKey("TradeId");

                b.HasIndex("TradedAt")
                    .HasDatabaseName("ix_trade_settlements_awaiting")
                    .HasFilter("settled_at IS NULL");

                b.HasIndex("Buyer", "TradedAt");

                b.HasIndex("Seller", "TradedAt");

                b.ToTable("trade_settlements", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_trade_settlements_premium", "premium >= 0");

                        t.HasCheckConstraint("ck_trade_settlements_quantity", "quantity > 0");
                    });
            });
#pragma warning restore 612, 618
    }
}
