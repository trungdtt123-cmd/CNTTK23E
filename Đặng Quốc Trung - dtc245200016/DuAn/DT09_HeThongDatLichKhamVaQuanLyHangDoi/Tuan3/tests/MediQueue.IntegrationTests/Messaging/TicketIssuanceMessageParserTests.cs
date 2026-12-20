using System.Text;
using System.Text.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Infrastructure.Messaging;

namespace MediQueue.IntegrationTests.Messaging;

public sealed class TicketIssuanceMessageParserTests
{
    [Fact]
    public void Accepts_producer_contract_with_matching_properties()
    {
        var message = Request();
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(message);

        TicketIssuanceRequested parsed = TicketIssuanceMessageParser.Parse(body,
            nameof(TicketIssuanceRequested), message.MessageId.ToString("D"),
            message.CorrelationId.ToString("D"), "application/json", "utf-8");

        Assert.Equal(message, parsed);
    }

    [Theory]
    [InlineData("not-json", "TicketIssuanceRequested")]
    [InlineData("{}", "TicketIssuanceRequested")]
    [InlineData("{}", "UnsupportedType")]
    public void Rejects_malformed_or_unsupported_message(string body, string type)
    {
        Assert.Throws<TicketIssuancePermanentException>(() =>
            TicketIssuanceMessageParser.Parse(Encoding.UTF8.GetBytes(body), type,
                Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                "application/json", "utf-8"));
    }

    [Fact]
    public void Rejects_message_id_and_version_mismatch()
    {
        var message = Request();
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(message);
        Assert.Throws<TicketIssuancePermanentException>(() => TicketIssuanceMessageParser.Parse(body,
            nameof(TicketIssuanceRequested), Guid.NewGuid().ToString("D"),
            message.CorrelationId.ToString("D"), "application/json", "utf-8"));
        var unsupported = message with { Version = 2 };
        Assert.Throws<TicketIssuancePermanentException>(() => TicketIssuanceMessageParser.Parse(
            JsonSerializer.SerializeToUtf8Bytes(unsupported), nameof(TicketIssuanceRequested),
            unsupported.MessageId.ToString("D"), unsupported.CorrelationId.ToString("D"),
            "application/json", "utf-8"));
    }

    private static TicketIssuanceRequested Request() => new(Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), new DateOnly(2026, 12, 21), DateTimeOffset.UtcNow, Guid.NewGuid());
}
