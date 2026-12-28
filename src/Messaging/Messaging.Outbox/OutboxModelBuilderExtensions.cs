using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Messaging.Outbox;

public static class OutboxModelBuilderExtensions
{
    public const string OutboxTableName = "outbox_messages";

    private static readonly JsonSerializerOptions HeadersSerializerOptions = new(JsonSerializerDefaults.Web);

    public static ModelBuilder MapOutboxMessages(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable(OutboxTableName);
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Id).HasColumnName("id");
            entity.Property(message => message.TopicName).HasColumnName("topic_name").HasMaxLength(200);
            entity.Property(message => message.Guarantee).HasColumnName("guarantee").HasConversion<string>().HasMaxLength(32);
            entity.Property(message => message.MessageKey).HasColumnName("message_key").HasMaxLength(200);
            entity.Property(message => message.Payload).HasColumnName("payload");
            entity.Property(message => message.Headers)
                .HasColumnName("headers")
                .HasColumnType("jsonb")
                .HasConversion(
                    headers => JsonSerializer.Serialize(headers, HeadersSerializerOptions),
                    json => JsonSerializer.Deserialize<Dictionary<string, string>>(json, HeadersSerializerOptions) ?? new Dictionary<string, string>(),
                    new ValueComparer<Dictionary<string, string>>(
                        (left, right) => left!.Count == right!.Count && left.All(header => right.ContainsKey(header.Key) && right[header.Key] == header.Value),
                        headers => headers.Aggregate(0, (hash, header) => HashCode.Combine(hash, header.Key, header.Value)),
                        headers => new Dictionary<string, string>(headers)));
            entity.Property(message => message.OccurredAt).HasColumnName("occurred_at");
            entity.Property(message => message.DispatchedAt).HasColumnName("dispatched_at");
            entity.Property(message => message.FailedAttempts).HasColumnName("failed_attempts").HasDefaultValue(0);
            entity.Property(message => message.NextAttemptAt).HasColumnName("next_attempt_at");
            entity.HasIndex(message => message.OccurredAt).HasFilter("dispatched_at IS NULL");
        });
        return modelBuilder;
    }
}
