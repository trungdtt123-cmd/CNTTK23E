using MediQueue.Appointment.Api.Services.Queues;
using MediQueue.Domain.Queues;

namespace MediQueue.IntegrationTests.Queues;

public sealed class QueueQueryRulesTests
{
    [Fact]
    public void People_ahead_counts_only_waiting_in_service_order()
    {
        DateTimeOffset firstSlot = DateTimeOffset.Parse("2027-01-04T01:00:00Z");
        DateTimeOffset secondSlot = firstSlot.AddMinutes(30);
        (int, DateTimeOffset, QueueTicketStatus)[] tickets =
        [
            (5, firstSlot, QueueTicketStatus.Serving),
            (6, firstSlot, QueueTicketStatus.Waiting),
            (7, firstSlot, QueueTicketStatus.Cancelled),
            (8, firstSlot, QueueTicketStatus.Waiting),
            (9, firstSlot, QueueTicketStatus.NoShow),
            (10, firstSlot, QueueTicketStatus.Completed),
            (2, secondSlot, QueueTicketStatus.Waiting)
        ];
        Assert.Equal(1, QueueQueryRules.CountPeopleAhead(tickets, 8, firstSlot));
        Assert.Equal(2, QueueQueryRules.CountPeopleAhead(tickets, 2, secondSlot));
        Assert.Equal("001", QueueQueryRules.DisplayNumber(1));
        Assert.Equal("1000", QueueQueryRules.DisplayNumber(1000));
    }
}
