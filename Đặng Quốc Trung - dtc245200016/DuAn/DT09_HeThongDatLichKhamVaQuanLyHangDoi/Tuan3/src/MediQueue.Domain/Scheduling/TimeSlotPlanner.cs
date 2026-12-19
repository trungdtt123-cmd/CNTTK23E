using MediQueue.Domain.Common;
using MediQueue.Domain.Time;

namespace MediQueue.Domain.Scheduling;

public sealed record PlannedTimeSlot(DateOnly Date, TimeOnly Start, TimeOnly End, DateTimeOffset StartUtc, DateTimeOffset EndUtc);
public sealed record TimeSlotPlan(IReadOnlyList<PlannedTimeSlot> Slots, int SkippedPast, int RemainderMinutes);

public static class TimeSlotPlanner
{
    public static readonly int[] AllowedDurations = [15, 20, 30, 45, 60];
    public const int MaximumDays = 30;

    public static TimeSlotPlan Plan(DoctorSchedule schedule, DateOnly from, DateOnly to, int durationMinutes, DateTimeOffset nowUtc)
    {
        if (from.Year < 2000 || to == DateOnly.MaxValue || to < from ||
            to.DayNumber - from.DayNumber >= MaximumDays)
            throw new DomainRuleException("Date range must contain at most 30 days.");
        if (!AllowedDurations.Contains(durationMinutes))
            throw new DomainRuleException("Unsupported time slot duration.");
        if (!schedule.IsActive)
            throw new DomainRuleException("Doctor schedule is inactive.");
        var slots = new List<PlannedTimeSlot>();
        int skippedPast = 0, remainder = 0;
        for (DateOnly date = from; date <= to; date = date.AddDays(1))
        {
            if (date.DayOfWeek != schedule.DayOfWeek) continue;
            TimeOnly start = schedule.StartTime;
            while (start.AddMinutes(durationMinutes) > start && start.AddMinutes(durationMinutes) <= schedule.EndTime)
            {
                TimeOnly end = start.AddMinutes(durationMinutes);
                DateTimeOffset startUtc = BusinessTime.ToUtc(date, start);
                if (startUtc <= nowUtc.ToUniversalTime()) skippedPast++;
                else slots.Add(new(date, start, end, startUtc, BusinessTime.ToUtc(date, end)));
                start = end;
            }
            remainder += (int)(schedule.EndTime - start).TotalMinutes;
        }
        return new(slots, skippedPast, remainder);
    }
}
