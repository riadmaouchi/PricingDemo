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
[Migration("20261228180154_InitialTokenLedger")]
partial class _20261228180154_InitialTokenLedger
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasDefaultSchema("token_ledger")
            .HasAnnotation("ProductVersion", "11.0.1")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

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

                b.HasKey("AccountId");

                b.ToTable("token_accounts", "token_ledger", t =>
                    {
                        t.HasCheckConstraint("ck_token_accounts_balance", "balance >= 0");

                        t.HasCheckConstraint("ck_token_accounts_dollars_awaiting_issuance", "dollars_awaiting_issuance >= 0");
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

                b.Property<string>("FromAccount")
                    .HasMaxLength(200)
                    .HasColumnType("character varying(200)")
                    .HasColumnName("from_account");

                b.Property<string>("Kind")
                    .IsRequired()
                    .HasMaxLength(16)
                    .HasColumnType("character varying(16)")
                    .HasColumnName("kind");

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
#pragma warning restore 612, 618
    }
}
