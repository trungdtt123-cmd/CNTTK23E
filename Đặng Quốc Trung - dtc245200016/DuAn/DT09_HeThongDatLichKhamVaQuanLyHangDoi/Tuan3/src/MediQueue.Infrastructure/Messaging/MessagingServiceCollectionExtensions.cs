using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MediQueue.Infrastructure.Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddMediQueueMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<RabbitMqOptions>, RabbitMqOptionsValidator>();
        services.AddOptions<RabbitMqOptions>()
            .Bind(configuration.GetSection(RabbitMqOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<RabbitMqConnectionManager>();
        services.AddSingleton<IOutboxMessagePublisher, RabbitMqMessagePublisher>();
        services.AddScoped<OutboxDeliveryProcessor>();
        services.AddScoped<OutboxDispatchCycle>();
        return services;
    }
}
