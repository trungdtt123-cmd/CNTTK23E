using System.Text.Json;
using MediQueue.Infrastructure.Messaging;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediQueue.IntegrationTests.Messaging;

public sealed class OutboxMessagingTests
{
    [Fact]
    public void Valid_options_allow_disabled_dispatcher_without_credentials()
    {
        Assert.Same(ValidateOptionsResult.Success, new RabbitMqOptionsValidator().Validate(null, new RabbitMqOptions()));
    }

    [Fact]
    public void Enabled_dispatcher_requires_credentials_and_tls_for_remote_broker()
    {
        var options = new RabbitMqOptions { DispatcherEnabled = true, HostName = "broker.example.test" };
        ValidateOptionsResult result = new RabbitMqOptionsValidator().Validate(null, options);
        Assert.True(result.Failed);
        Assert.Contains(result.Failures, x => x.Contains("credentials", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Failures, x => x.Contains("UseTls", StringComparison.Ordinal));
        options.UserName = "mediqueue";
        options.Password = "synthetic-test-only";
        options.UseTls = true;
        Assert.Same(ValidateOptionsResult.Success, new RabbitMqOptionsValidator().Validate(null, options));
    }

    [Theory]
    [InlineData("TicketIssuanceRequested", "mediqueue.commands", "ticket.issue.requested.v1")]
    [InlineData("QueueChanged", "mediqueue.events", "queue.changed.v1")]
    [InlineData("AppointmentCancelled", "mediqueue.events", "appointment.cancelled.v1")]
    public void Message_type_has_one_stable_route(string type, string exchange, string key)
    {
        OutboxMessage message = Message(type);
        OutboxRoute route = OutboxRouting.ValidateAndResolve(message);
        Assert.Equal(exchange, route.Exchange);
        Assert.Equal(key, route.RoutingKey);
    }

    [Fact]
    public void Unsupported_or_corrupt_message_is_rejected_before_publish()
    {
        Assert.Throws<NotSupportedException>(() => OutboxRouting.ValidateAndResolve(Message("Unknown")));
        Guid id = Guid.NewGuid();
        var corrupt = new OutboxMessage(id, "QueueChanged", "{}", DateTimeOffset.UtcNow, id);
        Assert.Throws<InvalidDataException>(() => OutboxRouting.ValidateAndResolve(corrupt));
    }

    [Theory]
    [InlineData("{\"MessageId\":12,\"CorrelationId\":null,\"Version\":1}")]
    [InlineData("{\"MessageId\":{},\"CorrelationId\":{},\"Version\":\"1\"}")]
    public void Invalid_metadata_types_are_rejected_as_invalid_data(string payload)
    {
        Guid id = Guid.NewGuid();
        var message = new OutboxMessage(id, "QueueChanged", payload, DateTimeOffset.UtcNow, id);
        Assert.Throws<InvalidDataException>(() => OutboxRouting.ValidateAndResolve(message));
    }

    [Fact]
    public async Task Confirmed_publish_is_saved_as_published_using_original_message_id()
    {
        OutboxMessage message = Message("TicketIssuanceRequested");
        var fake = new FakePublisher();
        int saves = 0;
        await Processor(fake).ProcessAsync(message, _ => { saves++; return Task.CompletedTask; }, CancellationToken.None);
        Assert.Equal(message.Id, Assert.Single(fake.PublishedIds));
        Assert.NotNull(message.PublishedAtUtc);
        Assert.Equal(1, saves);
        Assert.Equal(0, message.RetryCount);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("nack")]
    [InlineData("unroutable")]
    public async Task Failed_publish_stays_pending_with_backoff(string failure)
    {
        OutboxMessage message = Message("QueueChanged");
        var fake = new FakePublisher { Failure = failure };
        int saves = 0;
        await Processor(fake).ProcessAsync(message, _ => { saves++; return Task.CompletedTask; }, CancellationToken.None);
        Assert.Null(message.PublishedAtUtc);
        Assert.Equal(1, message.RetryCount);
        Assert.True(message.NextAttemptAtUtc > DateTimeOffset.UtcNow);
        Assert.Equal(1, saves);
        Assert.Equal(message.Id, Assert.Single(fake.PublishedIds));
    }

    [Fact]
    public async Task Invalid_message_uses_long_backoff_and_does_not_block_later_message()
    {
        var fake = new FakePublisher { Failure = "invalid" };
        OutboxMessage bad = Message("Unknown");
        await Processor(fake).ProcessAsync(bad, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Null(bad.PublishedAtUtc);
        Assert.True(bad.NextAttemptAtUtc > DateTimeOffset.UtcNow.AddMinutes(50));
        fake.Failure = null;
        OutboxMessage next = Message("QueueChanged");
        await Processor(fake).ProcessAsync(next, _ => Task.CompletedTask, CancellationToken.None);
        Assert.NotNull(next.PublishedAtUtc);
    }

    [Fact]
    public async Task Cancellation_stops_without_marking_published()
    {
        OutboxMessage message = Message("QueueChanged");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var fake = new FakePublisher { Failure = "cancel" };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Processor(fake).ProcessAsync(message, _ => Task.CompletedTask, cancelled.Token));
        Assert.Null(message.PublishedAtUtc);
    }

    [Fact]
    public async Task Database_save_failure_after_confirm_is_not_recorded_as_publish_failure()
    {
        OutboxMessage message = Message("QueueChanged");
        var fake = new FakePublisher();
        await Assert.ThrowsAsync<IOException>(() => Processor(fake).ProcessAsync(message,
            _ => throw new IOException("synthetic SQL failure"), CancellationToken.None));
        Assert.Equal(0, message.RetryCount);
        Assert.Equal(message.Id, Assert.Single(fake.PublishedIds));
    }

    [Fact]
    public void Retry_delay_is_exponential_and_capped()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Assert.Equal(now.AddSeconds(10), OutboxRetryPolicy.NextAttempt(now, 0, TimeSpan.FromSeconds(10)));
        Assert.Equal(now.AddSeconds(20), OutboxRetryPolicy.NextAttempt(now, 1, TimeSpan.FromSeconds(10)));
        Assert.Equal(now.AddHours(1), OutboxRetryPolicy.NextAttempt(now, 100, TimeSpan.FromSeconds(60)));
    }

    private static OutboxMessage Message(string type)
    {
        Guid id = Guid.NewGuid(), correlation = Guid.NewGuid();
        string json = JsonSerializer.Serialize(new { MessageId = id, CorrelationId = correlation, Version = 1 });
        return new OutboxMessage(id, type, json, DateTimeOffset.UtcNow, correlation);
    }

    private static OutboxDeliveryProcessor Processor(FakePublisher publisher) => new(publisher,
        Options.Create(new RabbitMqOptions()), TimeProvider.System, NullLogger<OutboxDeliveryProcessor>.Instance);

    private sealed class FakePublisher : IOutboxMessagePublisher
    {
        public string? Failure { get; set; }
        public List<Guid> PublishedIds { get; } = [];
        public Task PublishAsync(OutboxMessage message, CancellationToken ct)
        {
            PublishedIds.Add(message.Id);
            return Failure switch
            {
                "timeout" => Task.FromException(new TimeoutException()),
                "nack" => Task.FromException(new IOException("synthetic nack")),
                "unroutable" => Task.FromException(new InvalidOperationException("synthetic return")),
                "invalid" => Task.FromException(new NotSupportedException()),
                "cancel" => Task.FromCanceled(ct),
                _ => Task.CompletedTask
            };
        }
    }
}
