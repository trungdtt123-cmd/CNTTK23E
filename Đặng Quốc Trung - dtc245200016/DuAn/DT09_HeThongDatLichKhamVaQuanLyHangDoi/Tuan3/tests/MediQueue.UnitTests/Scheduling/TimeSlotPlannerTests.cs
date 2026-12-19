using MediQueue.Domain.Common;
using MediQueue.Domain.Scheduling;
using MediQueue.Domain.Time;

namespace MediQueue.UnitTests.Scheduling;

public sealed class TimeSlotPlannerTests
{
    private static DoctorSchedule Schedule(TimeOnly? end = null)
        => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DayOfWeek.Monday,
            new(7, 30), end ?? new(11, 30));
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateTimeOffset Before = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Four_hour_schedule_creates_eight_half_hour_slots()
    {
        TimeSlotPlan plan = TimeSlotPlanner.Plan(Schedule(), Monday, Monday, 30, Before);
        Assert.Equal(8, plan.Slots.Count);
        Assert.Equal(new TimeOnly(7, 30), plan.Slots[0].Start);
        Assert.Equal(new TimeOnly(11, 30), plan.Slots[^1].End);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 0, 30, 0, TimeSpan.Zero), plan.Slots[0].StartUtc);
        Assert.Equal(0, plan.RemainderMinutes);
    }

    [Fact]
    public void Other_weekday_creates_no_slots_and_remainder_is_reported()
    {
        Assert.Empty(TimeSlotPlanner.Plan(Schedule(), Monday.AddDays(1), Monday.AddDays(1), 30, Before).Slots);
        TimeSlotPlan plan = TimeSlotPlanner.Plan(Schedule(new(11, 40)), Monday, Monday, 30, Before);
        Assert.Equal(8, plan.Slots.Count);
        Assert.Equal(10, plan.RemainderMinutes);
        Assert.All(plan.Slots, slot => Assert.True(slot.End <= new TimeOnly(11, 40)));
    }

    [Fact]
    public void Past_slots_are_not_generated()
    {
        DateTimeOffset now = BusinessTime.ToUtc(Monday, new(8, 15));
        TimeSlotPlan plan = TimeSlotPlanner.Plan(Schedule(), Monday, Monday, 30, now);
        Assert.Equal(2, plan.SkippedPast);
        Assert.Equal(6, plan.Slots.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(61)]
    public void Unsupported_duration_is_rejected(int duration) =>
        Assert.Throws<DomainRuleException>(() => TimeSlotPlanner.Plan(Schedule(), Monday, Monday, duration, Before));

    [Fact]
    public void Invalid_range_and_inactive_schedule_are_rejected()
    {
        Assert.Throws<DomainRuleException>(() => TimeSlotPlanner.Plan(Schedule(), Monday.AddDays(1), Monday, 30, Before));
        Assert.Throws<DomainRuleException>(() => TimeSlotPlanner.Plan(Schedule(), Monday, Monday.AddDays(30), 30, Before));
        DoctorSchedule schedule = Schedule(); schedule.Deactivate();
        Assert.Throws<DomainRuleException>(() => TimeSlotPlanner.Plan(schedule, Monday, Monday, 30, Before));
    }

    [Fact]
    public void Capacity_and_remaining_count_follow_bookings()
    {
        var slot = new TimeSlot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            BusinessTime.ToUtc(Monday, new(7, 30)), BusinessTime.ToUtc(Monday, new(8, 0)), 3);
        slot.ReservePlace(); slot.ReservePlace();
        Assert.Equal(1, slot.RemainingCapacity);
        Assert.Throws<DomainRuleException>(() => slot.SetCapacity(1));
        slot.SetCapacity(2); Assert.Equal(0, slot.RemainingCapacity);
        slot.Close(); Assert.False(slot.IsActive);
        slot.Open(); Assert.True(slot.IsActive);
        slot.ReleasePlace(); Assert.Equal(1, slot.RemainingCapacity);
    }
}
