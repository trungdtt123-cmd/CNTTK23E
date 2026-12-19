using MediQueue.Domain.Common;
using MediQueue.Domain.Doctors;
using MediQueue.Domain.Rooms;

namespace MediQueue.Domain.Scheduling;

public sealed class DoctorSchedule
{
    private DoctorSchedule()
    {
    }

    public DoctorSchedule(
        Guid id,
        Guid doctorId,
        Guid roomId,
        DayOfWeek dayOfWeek,
        TimeOnly startTime,
        TimeOnly endTime)
    {
        if (id == Guid.Empty || doctorId == Guid.Empty || roomId == Guid.Empty)
        {
            throw new DomainRuleException("Schedule id, doctor id and room id are required.");
        }

        if (!Enum.IsDefined(dayOfWeek) || endTime <= startTime)
        {
            throw new DomainRuleException("Schedule end time must be after start time.");
        }

        Id = id;
        DoctorId = doctorId;
        RoomId = roomId;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        EndTime = endTime;
        IsActive = true;
    }

    public Guid Id { get; private set; }

    public Guid DoctorId { get; private set; }

    public Guid RoomId { get; private set; }

    public DayOfWeek DayOfWeek { get; private set; }

    public TimeOnly StartTime { get; private set; }

    public TimeOnly EndTime { get; private set; }

    public bool IsActive { get; private set; }

    public Doctor Doctor { get; private set; } = null!;

    public Room Room { get; private set; } = null!;

    public ICollection<TimeSlot> TimeSlots { get; } = new List<TimeSlot>();

    public void Update(Guid doctorId, Guid roomId, DayOfWeek dayOfWeek, TimeOnly startTime, TimeOnly endTime)
    {
        if (doctorId == Guid.Empty || roomId == Guid.Empty || !Enum.IsDefined(dayOfWeek) || endTime <= startTime)
            throw new DomainRuleException("Thông tin lịch làm việc không hợp lệ.");
        DoctorId = doctorId;
        RoomId = roomId;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        EndTime = endTime;
    }

    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;

    public bool Overlaps(DayOfWeek day, TimeOnly start, TimeOnly end) =>
        IsActive && DayOfWeek == day && StartTime < end && start < EndTime;
}
