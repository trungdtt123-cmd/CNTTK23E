using System.Security.Claims;
using MediQueue.Appointment.Api.Services.Appointments;
using MediQueue.Appointment.Api.Services.Scheduling;
using MediQueue.Contracts.Scheduling;
using MediQueue.Domain.Departments;
using MediQueue.Domain.Doctors;
using MediQueue.Domain.Patients;
using MediQueue.Domain.Rooms;
using MediQueue.Domain.Scheduling;
using MediQueue.Domain.Time;
using MediQueue.Domain.Queues;
using MediQueue.Infrastructure.Identity;
using MediQueue.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MediQueue.IntegrationTests.Appointments;

// This suite never creates a database. It requires an existing, isolated, migrated test database.
public sealed class SqlBookingConcurrencyTests
{
    [BookingSqlFact]
    public async Task Last_place_has_one_winner_and_one_outbox_record()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        var results = await Task.WhenAll(
            fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid()),
            fixture.BookAsync(fixture.PatientTwo, fixture.SlotOne, Guid.NewGuid()));
        Assert.Single(results, x => x.Succeeded);
        Assert.Single(results, x => x.Error?.StatusCode == 409);
        await fixture.AssertCountsAsync(1, 1, 1);
    }

    [BookingSqlFact]
    public async Task Duplicate_key_and_payload_replay_without_extra_booking()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Guid key = Guid.NewGuid();
        var results = await Task.WhenAll(
            fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, key),
            fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, key));
        Assert.Single(results, x => x.Succeeded);
        var replay = await fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, key);
        Assert.True(replay.Succeeded, replay.Error?.Detail);
        Assert.Equal(results.Single(x => x.Succeeded).Value!.AppointmentId, replay.Value!.AppointmentId);
        await fixture.AssertCountsAsync(1, 1, 1);
    }

    [BookingSqlFact]
    public async Task Overlapping_doctors_cannot_both_book_same_patient()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        var results = await Task.WhenAll(
            fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid()),
            fixture.BookAsync(fixture.PatientOne, fixture.SlotTwo, Guid.NewGuid()));
        Assert.Single(results, x => x.Succeeded);
        Assert.Single(results, x => x.Error?.StatusCode == 409);
        await fixture.AssertCountsAsync(1, 1, 1);
    }

    [BookingSqlFact]
    public async Task Save_failure_after_ef_writes_rolls_back_everything()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.BookAsync(
            fixture.PatientOne, fixture.SlotOne, Guid.NewGuid(), new FailAfterSaveInterceptor()));
        await fixture.AssertCountsAsync(0, 0, 0);
    }

    [BookingSqlFact]
    public async Task Booking_and_slot_close_have_consistent_final_state()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Task<MediQueue.Appointment.Api.Services.AccountServiceResult<MediQueue.Contracts.Appointments.AppointmentBookingResponse>> booking =
            fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid());
        Task<MediQueue.Appointment.Api.Services.AccountServiceResult> closing = fixture.CloseAsync();
        await Task.WhenAll(booking, closing);
        Assert.NotEqual(booking.Result.Succeeded, closing.Result.Succeeded);
        await fixture.AssertSlotStateAsync(booking.Result.Succeeded ? 1 : 0, booking.Result.Succeeded);
    }

    [BookingSqlFact]
    public async Task Capacity_reduction_race_never_leaves_overbooked_slot()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Assert.True((await fixture.SetCapacityAsync(2)).Succeeded);
        Task<MediQueue.Appointment.Api.Services.AccountServiceResult<MediQueue.Contracts.Appointments.AppointmentBookingResponse>> first =
            fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid());
        Task<MediQueue.Appointment.Api.Services.AccountServiceResult<MediQueue.Contracts.Appointments.AppointmentBookingResponse>> second =
            fixture.BookAsync(fixture.PatientTwo, fixture.SlotOne, Guid.NewGuid());
        Task<MediQueue.Appointment.Api.Services.AccountServiceResult<TimeSlotItem>> reduction = fixture.SetCapacityAsync(1);
        await Task.WhenAll(first, second, reduction);
        await fixture.AssertCapacityInvariantAsync();
    }
}

public sealed class BookingSqlFactAttribute : FactAttribute
{
    public BookingSqlFactAttribute()
    {
        string? raw = Environment.GetEnvironmentVariable("MEDIQUEUE_BOOKING_SQL_TEST_CONNECTION");
        if (Environment.GetEnvironmentVariable("MEDIQUEUE_BOOKING_SQL_TEST_APPROVED") != "1" ||
            string.IsNullOrWhiteSpace(raw))
        {
            Skip = "Requires explicit approval and a pre-existing MediQueueBookingTests database.";
            return;
        }
        try
        {
            var connection = new SqlConnectionStringBuilder(raw);
            if (!string.Equals(connection.InitialCatalog, "MediQueueBookingTests", StringComparison.OrdinalIgnoreCase))
                Skip = "Only the isolated MediQueueBookingTests database is permitted.";
        }
        catch (ArgumentException) { Skip = "Invalid isolated SQL test connection string."; }
    }
}

internal sealed class BookingSqlFixture : IAsyncDisposable
{
    private readonly string connectionString;
    private readonly Guid departmentId = Guid.NewGuid();
    private readonly Guid[] roomIds = [Guid.NewGuid(), Guid.NewGuid()];
    private readonly Guid[] doctorIds = [Guid.NewGuid(), Guid.NewGuid()];
    private readonly Guid[] scheduleIds = [Guid.NewGuid(), Guid.NewGuid()];
    private readonly Guid[] userIds = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
    private readonly Guid[] patientIds = [Guid.NewGuid(), Guid.NewGuid()];
    private readonly Guid[] slotIds = [Guid.NewGuid(), Guid.NewGuid()];
    private BookingSqlFixture(string connectionString) => this.connectionString = connectionString;
    public Guid PatientOne => userIds[2];
    public Guid PatientTwo => userIds[3];
    public Guid SlotOne => slotIds[0];
    public Guid SlotTwo => slotIds[1];

    public async Task<Guid> AppointmentIdAsync(Guid slotId)
    {
        await using MediQueueDbContext db = Context();
        return await db.Appointments.Where(a => a.TimeSlotId == slotId).Select(a => a.Id).SingleAsync();
    }

    public async Task<MediQueue.Appointment.Api.Services.AccountServiceResult<MediQueue.Contracts.Appointments.AppointmentCancelled>>
        CancelAsync(Guid userId, Guid appointmentId, IInterceptor? interceptor = null)
    {
        await using MediQueueDbContext db = Context(interceptor);
        return await new AppointmentManagementService(db, TimeProvider.System)
            .CancelAsync(Principal(userId), appointmentId, CancellationToken.None);
    }

    public async Task AssertCancellationAsync(Guid appointmentId, bool cancelled, int cancellationEvents)
    {
        await using MediQueueDbContext db = Context();
        var appointment = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == appointmentId);
        Assert.Equal(cancelled ? MediQueue.Domain.Appointments.AppointmentStatus.Cancelled :
            MediQueue.Domain.Appointments.AppointmentStatus.PendingNumber, appointment.Status);
        int booked = await db.TimeSlots.Where(s => s.Id == appointment.TimeSlotId).Select(s => s.BookedCount).SingleAsync();
        int active = await db.Appointments.CountAsync(a => a.TimeSlotId == appointment.TimeSlotId &&
            a.Status != MediQueue.Domain.Appointments.AppointmentStatus.Cancelled);
        Assert.Equal(active, booked);
        Assert.Equal(cancellationEvents, await db.OutboxMessages.CountAsync(o => o.CorrelationId == appointmentId &&
            o.Type == "AppointmentCancelled"));
        Assert.Equal(cancellationEvents, await db.AuditLogs.CountAsync(a => a.ResourceType == "Appointment" &&
            a.ResourceId == appointmentId.ToString("D") && a.Action == "AppointmentCancelled"));
    }

    public async Task IssueTicketAsync(Guid appointmentId)
    {
        await using MediQueueDbContext db = Context();
        var appointment = await db.Appointments.Include(a => a.TimeSlot).SingleAsync(a => a.Id == appointmentId);
        DateOnly date = BusinessTime.GetVietnamServiceDate(appointment.TimeSlot.StartAtUtc);
        var queue = new DailyQueue(Guid.NewGuid(), appointment.TimeSlot.DoctorId, date);
        int number = queue.IssueNextNumber();
        db.DailyQueues.Add(queue);
        db.QueueTickets.Add(new QueueTicket(Guid.NewGuid(), queue.Id, queue.DoctorId, date,
            appointmentId, number, DateTimeOffset.UtcNow));
        appointment.MarkWaiting(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
    }

    public async Task AssertTicketCancelledAsync(Guid appointmentId)
    {
        await using MediQueueDbContext db = Context();
        var ticket = await db.QueueTickets.Include(t => t.DailyQueue)
            .SingleAsync(t => t.AppointmentId == appointmentId);
        Assert.Equal(QueueTicketStatus.Cancelled, ticket.Status);
        Assert.Equal(1, ticket.QueueNumber);
        Assert.Equal(1, ticket.DailyQueue.LastIssuedNumber);
        Assert.Equal(2, ticket.DailyQueue.Version);
        Assert.Single(await db.QueueTransitions.Where(t => t.QueueTicketId == ticket.Id).ToListAsync());
        Assert.Single(await db.OutboxMessages.Where(o => o.CorrelationId == appointmentId && o.Type == "QueueChanged").ToListAsync());
    }

    public static async Task<BookingSqlFixture> CreateAsync()
    {
        string raw = Environment.GetEnvironmentVariable("MEDIQUEUE_BOOKING_SQL_TEST_CONNECTION")!;
        var parsed = new SqlConnectionStringBuilder(raw);
        if (Environment.GetEnvironmentVariable("MEDIQUEUE_BOOKING_SQL_TEST_APPROVED") != "1" ||
            !string.Equals(parsed.InitialCatalog, "MediQueueBookingTests", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Booking SQL tests require the approved isolated database.");
        var fixture = new BookingSqlFixture(raw);
        await fixture.SeedAsync();
        return fixture;
    }

    private MediQueueDbContext Context(IInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<MediQueueDbContext>().UseSqlServer(connectionString);
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return new MediQueueDbContext(builder.Options);
    }

    private async Task SeedAsync()
    {
        await using MediQueueDbContext db = Context();
        Assert.True(await db.Database.CanConnectAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        DateOnly date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
        while (date.DayOfWeek != DayOfWeek.Monday) date = date.AddDays(1);
        for (int i = 0; i < userIds.Length; i++)
        {
            string email = $"booking-{userIds[i]:N}@mediqueue.test";
            db.Users.Add(new ApplicationUser
            {
                Id = userIds[i],
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                IsActive = true
            });
        }
        db.Departments.Add(new Department(departmentId, $"BK{departmentId:N}"[..10], "Test department"));
        for (int i = 0; i < 2; i++)
        {
            db.Rooms.Add(new Room(roomIds[i], $"BK{roomIds[i]:N}"[..10], "Test room"));
            db.Doctors.Add(new Doctor(doctorIds[i], userIds[i], departmentId, "Test doctor"));
            db.DoctorSchedules.Add(new DoctorSchedule(scheduleIds[i], doctorIds[i], roomIds[i],
                DayOfWeek.Monday, new(8, 0), new(12, 0)));
            db.Patients.Add(new Patient(patientIds[i], userIds[i + 2], "Test patient"));
            TimeOnly start = i == 0 ? new(8, 0) : new(8, 15);
            db.TimeSlots.Add(new TimeSlot(slotIds[i], scheduleIds[i], doctorIds[i], roomIds[i],
                BusinessTime.ToUtc(date, start), BusinessTime.ToUtc(date, start.AddMinutes(30)), 1));
        }
        await db.SaveChangesAsync();
    }

    public async Task<MediQueue.Appointment.Api.Services.AccountServiceResult<MediQueue.Contracts.Appointments.AppointmentBookingResponse>>
        BookAsync(Guid userId, Guid slotId, Guid key, IInterceptor? interceptor = null)
    {
        await using MediQueueDbContext db = Context(interceptor);
        var service = new AppointmentBookingService(db, TimeProvider.System);
        ClaimsPrincipal principal = Principal(userId);
        return await service.BookAsync(principal, new(slotId), key, CancellationToken.None);
    }

    public async Task AssertCountsAsync(int appointments, int outbox, int booked)
    {
        await using MediQueueDbContext db = Context();
        Assert.Equal(appointments, await db.Appointments.CountAsync(a => slotIds.Contains(a.TimeSlotId)));
        Guid[] appointmentIds = await db.Appointments.Where(a => slotIds.Contains(a.TimeSlotId))
            .Select(a => a.Id).ToArrayAsync();
        Assert.Equal(outbox, await db.OutboxMessages.CountAsync(o => appointmentIds.Contains(o.CorrelationId)));
        Assert.Equal(booked, await db.TimeSlots.Where(s => slotIds.Contains(s.Id)).SumAsync(s => s.BookedCount));
    }

    public async Task<MediQueue.Appointment.Api.Services.AccountServiceResult> CloseAsync()
    {
        await using MediQueueDbContext db = Context();
        return await new TimeSlotService(db, TimeProvider.System).SetOpenAsync(
            Principal(PatientOne), SlotOne, false, CancellationToken.None);
    }

    public async Task<MediQueue.Appointment.Api.Services.AccountServiceResult<TimeSlotItem>> SetCapacityAsync(int capacity)
    {
        await using MediQueueDbContext db = Context();
        byte[] version = await db.TimeSlots.Where(s => s.Id == SlotOne).Select(s => s.RowVersion).SingleAsync();
        return await new TimeSlotService(db, TimeProvider.System).UpdateCapacityAsync(
            Principal(PatientOne), SlotOne, new UpdateTimeSlotCapacityRequest(capacity, Convert.ToBase64String(version)),
            CancellationToken.None);
    }

    public async Task AssertSlotStateAsync(int booked, bool open)
    {
        await using MediQueueDbContext db = Context();
        TimeSlot slot = await db.TimeSlots.SingleAsync(s => s.Id == SlotOne);
        Assert.Equal(booked, slot.BookedCount);
        Assert.Equal(open, slot.IsActive);
        await AssertCountsAsync(booked, booked, booked);
    }

    public async Task AssertCapacityInvariantAsync()
    {
        await using MediQueueDbContext db = Context();
        TimeSlot slot = await db.TimeSlots.SingleAsync(s => s.Id == SlotOne);
        Assert.InRange(slot.BookedCount, 0, slot.Capacity);
        Assert.Equal(slot.BookedCount, await db.Appointments.CountAsync(a => a.TimeSlotId == SlotOne &&
            a.Status != MediQueue.Domain.Appointments.AppointmentStatus.Cancelled));
        Guid[] appointmentIds = await db.Appointments.Where(a => a.TimeSlotId == SlotOne &&
            a.Status != MediQueue.Domain.Appointments.AppointmentStatus.Cancelled)
            .Select(a => a.Id).ToArrayAsync();
        Assert.Equal(slot.BookedCount, await db.OutboxMessages.CountAsync(o => appointmentIds.Contains(o.CorrelationId) &&
            o.Type == nameof(MediQueue.Contracts.Appointments.TicketIssuanceRequested)));
    }

    private static ClaimsPrincipal Principal(Guid userId) =>
        new(new ClaimsIdentity([new Claim("sub", userId.ToString("D")), new Claim("role", "Patient")],
            "Test", "sub", "role"));

    public async ValueTask DisposeAsync()
    {
        await using MediQueueDbContext db = Context();
        Guid[] appointmentIds = await db.Appointments.Where(a => slotIds.Contains(a.TimeSlotId))
            .Select(a => a.Id).ToArrayAsync();
        string[] appointmentIdText = appointmentIds.Select(id => id.ToString("D")).ToArray();
        string[] slotIdText = slotIds.Select(id => id.ToString("D")).ToArray();
        db.OutboxMessages.RemoveRange(db.OutboxMessages.Where(o => appointmentIds.Contains(o.CorrelationId)));
        Guid[] ticketIds = await db.QueueTickets.Where(t => appointmentIds.Contains(t.AppointmentId))
            .Select(t => t.Id).ToArrayAsync();
        Guid[] dailyIds = await db.QueueTickets.Where(t => appointmentIds.Contains(t.AppointmentId))
            .Select(t => t.DailyQueueId).ToArrayAsync();
        db.QueueTransitions.RemoveRange(db.QueueTransitions.Where(t => ticketIds.Contains(t.QueueTicketId)));
        db.IdempotencyRequests.RemoveRange(db.IdempotencyRequests.Where(x => userIds.Contains(x.UserId)));
        db.AuditLogs.RemoveRange(db.AuditLogs.Where(x =>
            (x.ResourceType == "Appointment" && appointmentIdText.Contains(x.ResourceId)) ||
            (x.ResourceType == "TimeSlot" && slotIdText.Contains(x.ResourceId))));
        db.QueueTickets.RemoveRange(db.QueueTickets.Where(t => ticketIds.Contains(t.Id)));
        await db.SaveChangesAsync();
        db.DailyQueues.RemoveRange(db.DailyQueues.Where(q => dailyIds.Contains(q.Id)));
        db.Appointments.RemoveRange(db.Appointments.Where(a => slotIds.Contains(a.TimeSlotId)));
        await db.SaveChangesAsync();
        db.TimeSlots.RemoveRange(db.TimeSlots.Where(s => slotIds.Contains(s.Id)));
        db.DoctorSchedules.RemoveRange(db.DoctorSchedules.Where(s => scheduleIds.Contains(s.Id)));
        db.Doctors.RemoveRange(db.Doctors.Where(d => doctorIds.Contains(d.Id)));
        db.Patients.RemoveRange(db.Patients.Where(p => patientIds.Contains(p.Id)));
        db.Rooms.RemoveRange(db.Rooms.Where(r => roomIds.Contains(r.Id)));
        db.Departments.RemoveRange(db.Departments.Where(d => d.Id == departmentId));
        db.Users.RemoveRange(db.Users.Where(u => userIds.Contains(u.Id)));
        await db.SaveChangesAsync();
    }
}

internal sealed class FailAfterSaveInterceptor : SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Deliberate failure before transaction commit.");
}
