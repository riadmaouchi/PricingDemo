using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Messaging.Outbox;

public static class OutboxServiceCollectionExtensions
{
    public static IServiceCollection AddEntityFrameworkOutbox<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(MessagingServiceCollectionExtensions.MessageSerializersOf);
        services.AddScoped<IOutbox, EntityFrameworkOutbox<TDbContext>>();
        services.AddSingleton<OutboxDispatcher<TDbContext>>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxDispatcher<TDbContext>>());
        return services;
    }
}
