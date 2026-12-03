using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddMessageContracts(this IServiceCollection services, System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver jsonMetadata)
    {
        services.AddSingleton(new MessageContracts(jsonMetadata));
        return services;
    }

    public static IServiceCollection AddMessagePackContracts(this IServiceCollection services, MessagePack.IFormatterResolver generatedFormatters)
    {
        services.AddSingleton(new MessagePackContracts(generatedFormatters));
        return services;
    }

    public static MessageSerializers MessageSerializersOf(IServiceProvider provider) =>
        MessageSerializers.Of(
            provider.GetServices<MessageContracts>().Select(contracts => contracts.JsonMetadata),
            provider.GetServices<MessagePackContracts>().Select(contracts => contracts.GeneratedFormatters));

    public static IServiceCollection AddMessagePublishing(this IServiceCollection services)
    {
        services.TryAddSingleton(MessageSerializersOf);
        services.TryAddSingleton<IMessagePublisher, MessagePublisher>();
        return services;
    }

    public static IServiceCollection AddMessageHandler<TMessage, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(this IServiceCollection services, Subscription subscription)
        where THandler : class, IMessageHandler<TMessage>
    {
        services.TryAddSingleton(MessageSerializersOf);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMessageHandler<TMessage>, THandler>();
        services.AddHostedService(provider => new MessageConsumerService<TMessage>(
            subscription,
            provider.GetRequiredService<IMessageTransport>(),
            provider.GetRequiredService<MessageSerializers>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<MessageConsumerService<TMessage>>>()));
        return services;
    }
}
