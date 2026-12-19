namespace MediQueue.Domain.Scheduling;

public sealed record TimeSlotAvailabilityResult(bool IsAvailable, int RemainingCapacity, bool HasCapacityInvariantViolation);

public static class TimeSlotAvailability
{
    public static TimeSlotAvailabilityResult Evaluate(
        DateTimeOffset startAtUtc, DateTimeOffset nowUtc, int capacity, int bookedCount,
        bool slotActive, bool scheduleActive, bool doctorActive, bool accountActive,
        bool departmentActive, bool roomActive, bool assignmentValid)
    {
        bool broken = capacity <= 0 || bookedCount < 0 || bookedCount > capacity;
        int remaining = Math.Max(0, capacity - bookedCount);
        bool available = !broken && startAtUtc > nowUtc && slotActive && scheduleActive &&
            doctorActive && accountActive && departmentActive && roomActive &&
            assignmentValid && remaining > 0;
        return new(available, remaining, broken);
    }
}
