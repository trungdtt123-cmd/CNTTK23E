using MediQueue.Domain.Queues;

namespace MediQueue.Appointment.Api.Services.Queues;

public static class QueueQueryRules
{
    public static int CountPeopleAhead(IEnumerable<(int Number, DateTimeOffset SlotStartUtc, QueueTicketStatus Status)> tickets,
        int ownNumber, DateTimeOffset ownSlotStartUtc) =>
        tickets.Count(t => t.Status == QueueTicketStatus.Waiting &&
            (t.SlotStartUtc < ownSlotStartUtc ||
             t.SlotStartUtc == ownSlotStartUtc && t.Number < ownNumber));

    public static string DisplayNumber(int number) => number.ToString("D3");
}
