using MediQueue.Domain.Scheduling;

namespace MediQueue.UnitTests.Scheduling;

public sealed class TimeSlotAvailabilityTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);
    private static TimeSlotAvailabilityResult Check(
        int capacity = 3, int booked = 2, int minutesUntilStart = 30,
        bool slot = true, bool schedule = true, bool doctor = true,
        bool account = true, bool department = true, bool room = true, bool assignment = true) =>
        TimeSlotAvailability.Evaluate(Now.AddMinutes(minutesUntilStart), Now, capacity, booked,
            slot, schedule, doctor, account, department, room, assignment);

    [Fact]
    public void One_place_remains_when_two_of_three_are_booked()
    {
        TimeSlotAvailabilityResult result = Check();
        Assert.True(result.IsAvailable);
        Assert.Equal(1, result.RemainingCapacity);
        Assert.False(result.HasCapacityInvariantViolation);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(3, 4)]
    [InlineData(0, 0)]
    public void Full_or_corrupt_capacity_is_unavailable(int capacity, int booked)
    {
        TimeSlotAvailabilityResult result = Check(capacity, booked);
        Assert.False(result.IsAvailable);
        Assert.Equal(0, result.RemainingCapacity);
        Assert.Equal(booked > capacity || capacity <= 0, result.HasCapacityInvariantViolation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Slot_at_or_before_current_time_is_unavailable(int minutes) =>
        Assert.False(Check(minutesUntilStart: minutes).IsAvailable);

    [Fact]
    public void Inactive_dependencies_or_mismatched_assignment_are_unavailable()
    {
        Assert.False(Check(slot: false).IsAvailable);
        Assert.False(Check(schedule: false).IsAvailable);
        Assert.False(Check(doctor: false).IsAvailable);
        Assert.False(Check(account: false).IsAvailable);
        Assert.False(Check(department: false).IsAvailable);
        Assert.False(Check(room: false).IsAvailable);
        Assert.False(Check(assignment: false).IsAvailable);
    }
}
