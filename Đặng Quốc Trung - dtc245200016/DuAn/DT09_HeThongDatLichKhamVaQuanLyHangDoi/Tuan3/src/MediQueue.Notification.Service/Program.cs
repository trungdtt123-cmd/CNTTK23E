using MediQueue.Contracts.Health;
using MediQueue.Notification.Service;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOptions<NotificationOptions>().BindConfiguration(NotificationOptions.SectionName)
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<NotificationOptions>, NotificationOptionsValidator>();
builder.Services.AddHttpClient<BackendAuthorizationClient>((services, client) =>
{
    client.BaseAddress = services.GetRequiredService<IOptions<NotificationOptions>>().Value.ApiBaseAddress;
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddAuthentication("ApiIntrospection")
    .AddScheme<AuthenticationSchemeOptions, NotificationAuthenticationHandler>("ApiIntrospection", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 8192;
    options.EnableDetailedErrors = false;
});
builder.Services.AddSingleton<RealtimeSubscriptions>();
builder.Services.AddSingleton<RealtimeDispatcher>();
builder.Services.AddSingleton<NotificationConsumerState>();
builder.Services.AddHostedService<NotificationConsumer>();
var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", (NotificationConsumerState state) =>
    Results.Ok(new { service = "MediQueue.Notification.Service", host = "Healthy", consumer = state.Status }));
app.MapHub<QueueHub>("/hubs/queues").RequireAuthorization();

app.Run();

public partial class Program;
