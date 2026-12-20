using MediQueue.Infrastructure;
using MediQueue.Infrastructure.Messaging;
using MediQueue.Queue.Worker;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDataProtection();
builder.Services.AddMediQueueInfrastructure(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IValidateOptions<QueueWorkerOptions>, QueueWorkerOptionsValidator>();
builder.Services.AddOptions<QueueWorkerOptions>()
    .Bind(builder.Configuration.GetSection(QueueWorkerOptions.SectionName)).ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<RabbitMqOptions>, RabbitMqOptionsValidator>();
builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName)).ValidateOnStart();
builder.Services.AddScoped<ITicketIssuanceProcessor, TicketIssuanceProcessor>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
