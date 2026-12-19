using MediQueue.Domain.Common;
using MediQueue.Domain.Scheduling;
using MediQueue.Contracts.Scheduling;
using System.ComponentModel.DataAnnotations;

namespace MediQueue.UnitTests.Scheduling;

public sealed class DoctorScheduleTests
{
    private static DoctorSchedule Schedule(DayOfWeek day, int start = 8, int end = 10) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), day, new(start, 0), new(end, 0));

    [Fact]
    public void Valid_schedule_can_be_updated_and_toggled()
    {
        DoctorSchedule item = Schedule(DayOfWeek.Monday);
        Guid doctor = Guid.NewGuid(), room = Guid.NewGuid();
        item.Update(doctor, room, DayOfWeek.Tuesday, new(9, 0), new(11, 0));
        Assert.Equal(doctor, item.DoctorId);
        Assert.Equal(room, item.RoomId);
        Assert.Equal(DayOfWeek.Tuesday, item.DayOfWeek);
        item.Deactivate(); Assert.False(item.IsActive);
        item.Activate(); Assert.True(item.IsActive);
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(10, 8)]
    public void Invalid_time_is_rejected(int start, int end) =>
        Assert.Throws<DomainRuleException>(() => Schedule(DayOfWeek.Monday, start, end));

    [Fact]
    public void Half_open_overlap_handles_adjacent_contained_and_other_days()
    {
        DoctorSchedule item = Schedule(DayOfWeek.Monday);
        Assert.True(item.Overlaps(DayOfWeek.Monday, new(9, 0), new(11, 0)));
        Assert.True(item.Overlaps(DayOfWeek.Monday, new(7, 0), new(11, 0)));
        Assert.False(item.Overlaps(DayOfWeek.Monday, new(10, 0), new(11, 0)));
        Assert.False(item.Overlaps(DayOfWeek.Tuesday, new(9, 0), new(11, 0)));
        item.Deactivate();
        Assert.False(item.Overlaps(DayOfWeek.Monday, new(9, 0), new(11, 0)));
    }

    [Fact]
    public void Invalid_day_or_identifier_is_rejected()
    {
        Assert.Throws<DomainRuleException>(() => Schedule((DayOfWeek)7));
        Assert.Throws<DomainRuleException>(() => new DoctorSchedule(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(),
            DayOfWeek.Monday, new(8, 0), new(9, 0)));
    }

    [Fact]
    public void Request_validation_rejects_empty_ids_and_fractional_seconds()
    {
        var request = new SaveDoctorScheduleRequest(Guid.Empty, Guid.NewGuid(), DayOfWeek.Monday,
            new TimeOnly(8, 0).Add(TimeSpan.FromTicks(1)), new(9, 0));
        var errors = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), errors, true));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(request.DoctorId)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(request.StartTime)));
    }
}
