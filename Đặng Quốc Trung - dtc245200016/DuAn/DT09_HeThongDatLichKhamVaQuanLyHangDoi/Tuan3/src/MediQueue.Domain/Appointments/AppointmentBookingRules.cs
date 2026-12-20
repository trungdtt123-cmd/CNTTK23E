using MediQueue.Domain.Scheduling;

namespace MediQueue.Domain.Appointments;

public static class AppointmentBookingRules
{
    public static bool OccupiesTime(AppointmentStatus status) =>
        status is AppointmentStatus.PendingNumber or AppointmentStatus.Waiting or AppointmentStatus.Serving;

    public static bool Overlaps(DateTimeOffset existingStart, DateTimeOffset existingEnd,
        DateTimeOffset requestedStart, DateTimeOffset requestedEnd) =>
        existingStart < requestedEnd && requestedStart < existingEnd;

    public static bool IsScheduleMatch(TimeSlot slot, DoctorSchedule schedule,
        DateOnly localDate, TimeOnly localStart, TimeOnly localEnd) =>
        schedule.Id == slot.DoctorScheduleId && schedule.DoctorId == slot.DoctorId &&
        schedule.RoomId == slot.RoomId && schedule.DayOfWeek == localDate.DayOfWeek &&
        localStart >= schedule.StartTime && localEnd <= schedule.EndTime;
}
