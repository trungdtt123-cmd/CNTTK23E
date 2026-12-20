using MediQueue.Contracts.Appointments;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Scheduling;

namespace MediQueue.UnitTests.Appointments;

public sealed class AppointmentBookingRulesTests
{
    [Theory]
    [InlineData(8, 0, 8, 30, 8, 15, 8, 45, true)]
    [InlineData(8, 0, 8, 30, 8, 30, 9, 0, false)]
    [InlineData(8, 0, 8, 30, 7, 30, 8, 0, false)]
    public void Overlap_uses_half_open_intervals(int sh, int sm, int eh, int em,
        int rh, int rm, int rEndH, int rEndM, bool expected)
    {
        DateTimeOffset at = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(expected, AppointmentBookingRules.Overlaps(
            at.AddHours(sh).AddMinutes(sm), at.AddHours(eh).AddMinutes(em),
            at.AddHours(rh).AddMinutes(rm), at.AddHours(rEndH).AddMinutes(rEndM)));
    }

    [Fact]
    public void Only_active_booking_states_occupy_patient_time()
    {
        Assert.All([AppointmentStatus.PendingNumber, AppointmentStatus.Waiting, AppointmentStatus.Serving],
            status => Assert.True(AppointmentBookingRules.OccupiesTime(status)));
        Assert.All([AppointmentStatus.Completed, AppointmentStatus.Cancelled, AppointmentStatus.NoShow],
            status => Assert.False(AppointmentBookingRules.OccupiesTime(status)));
    }

    [Fact]
    public void New_booking_has_pending_number_and_event_has_no_patient_details()
    {
        var appointment = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        Assert.Equal(AppointmentStatus.PendingNumber, appointment.Status);
        var payload = new TicketIssuanceRequested(Guid.NewGuid(), appointment.Id, Guid.NewGuid(),
            new DateOnly(2027, 1, 4), DateTimeOffset.UtcNow, appointment.Id);
        string json = System.Text.Json.JsonSerializer.Serialize(payload);
        Assert.Contains(nameof(TicketIssuanceRequested.AppointmentId), json);
        Assert.DoesNotContain("Patient", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Reason", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Token", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Schedule_must_match_slot_doctor_room_day_and_time()
    {
        Guid doctor = Guid.NewGuid(), room = Guid.NewGuid(), scheduleId = Guid.NewGuid();
        var schedule = new DoctorSchedule(scheduleId, doctor, room, DayOfWeek.Monday, new(8, 0), new(12, 0));
        var slot = new TimeSlot(Guid.NewGuid(), scheduleId, doctor, room,
            new DateTimeOffset(2027, 1, 4, 1, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 1, 4, 1, 30, 0, TimeSpan.Zero), 1);
        Assert.True(AppointmentBookingRules.IsScheduleMatch(slot, schedule, new(2027, 1, 4), new(8, 0), new(8, 30)));
        Assert.False(AppointmentBookingRules.IsScheduleMatch(slot, schedule, new(2027, 1, 5), new(8, 0), new(8, 30)));
        Assert.False(AppointmentBookingRules.IsScheduleMatch(slot, schedule, new(2027, 1, 4), new(11, 45), new(12, 15)));
    }
}
