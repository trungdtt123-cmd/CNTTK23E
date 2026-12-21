namespace MediQueue.Contracts.Queues;

public sealed record CheckInResponse(Guid AppointmentId, Guid QueueTicketId,
    DateTimeOffset CheckedInAtUtc, bool AlreadyCheckedIn, long QueueVersion);

public sealed record QueueCommandResponse(string Outcome, Guid? QueueTicketId,
    Guid? AppointmentId, int? QueueNumber, long QueueVersion,
    DateTimeOffset? ChangedAtUtc, bool Replayed = false);
