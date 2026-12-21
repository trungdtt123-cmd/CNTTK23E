using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Appointments;
using MediQueue.Contracts.Queues;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Queues;
using MediQueue.Domain.Security;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using BookingEntity = MediQueue.Domain.Appointments.Appointment;

namespace MediQueue.Appointment.Api.Services.Queues;

public sealed class QueueCommandService(MediQueueDbContext db, TimeProvider clock) : IQueueCommandService
{
    public async Task<AccountServiceResult<CheckInResponse>> CheckInAsync(ClaimsPrincipal user,
        Guid appointmentId, CancellationToken ct)
    {
        if (appointmentId == Guid.Empty) return Fail<CheckInResponse>(400, "Lịch khám không hợp lệ", "Cần mã lịch khám hợp lệ.", "invalid-appointment");
        var actor = await ActorAsync(user, SystemRoles.Receptionist, ct);
        if (!actor.Succeeded) return Fail<CheckInResponse>(actor.Error!);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            BookingEntity? appointment = await db.Appointments
                .Include(a => a.TimeSlot).Include(a => a.QueueTicket).ThenInclude(t => t!.DailyQueue)
                .SingleOrDefaultAsync(a => a.Id == appointmentId, ct);
            if (appointment is null) return Fail<CheckInResponse>(404, "Không tìm thấy lịch khám", "Lịch khám không tồn tại.", "appointment-not-found");
            QueueTicket? ticket = appointment.QueueTicket;
            if (appointment.Status != AppointmentStatus.Waiting || ticket?.Status != QueueTicketStatus.Waiting ||
                ticket.DoctorId != appointment.TimeSlot.DoctorId ||
                ticket.ServiceDate != BusinessTime.GetVietnamServiceDate(appointment.TimeSlot.StartAtUtc) ||
                ticket.DailyQueue.DoctorId != ticket.DoctorId || ticket.DailyQueue.ServiceDate != ticket.ServiceDate)
                return Fail<CheckInResponse>(409, "Chưa thể tiếp nhận", "Lịch cần ở trạng thái chờ khám và đã có số hợp lệ.", "check-in-state-conflict");
            DateTimeOffset now = clock.GetUtcNow();
            if (ticket.ServiceDate != BusinessTime.GetVietnamServiceDate(now))
                return Fail<CheckInResponse>(409, "Sai ngày khám", "Chỉ tiếp nhận trong đúng ngày khám tại Việt Nam.", "check-in-date-conflict");
            if (appointment.CheckedInAtUtc.HasValue)
                return AccountServiceResult<CheckInResponse>.Success(new(appointment.Id, ticket.Id,
                    appointment.CheckedInAtUtc.Value, true, ticket.DailyQueue.Version));
            appointment.CheckIn(actor.Value, now);
            ticket.DailyQueue.IncrementVersion();
            db.AuditLogs.Add(new AuditLog(Guid.NewGuid(), actor.Value, "AppointmentCheckedIn",
                "Appointment", appointment.Id.ToString("D"), now));
            AddQueueChanged(ticket, now, appointment.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult<CheckInResponse>.Success(new(appointment.Id, ticket.Id,
                now, false, ticket.DailyQueue.Version));
        }
        catch (DbUpdateConcurrencyException) { return Conflict<CheckInResponse>(); }
        catch (DbUpdateException ex) when (IsConflict(ex.InnerException)) { return Conflict<CheckInResponse>(); }
        catch (SqlException ex) when (IsConflict(ex)) { return Conflict<CheckInResponse>(); }
    }

    public async Task<AccountServiceResult<QueueCommandResponse>> CallNextAsync(ClaimsPrincipal user,
        Guid doctorId, Guid idempotencyKey, CancellationToken ct)
    {
        if (doctorId == Guid.Empty || idempotencyKey == Guid.Empty)
            return Fail<QueueCommandResponse>(400, "Yêu cầu không hợp lệ", "Cần bác sĩ và mã xác nhận hợp lệ.", "invalid-queue-command");
        var actor = await DoctorAsync(user, doctorId, ct);
        if (!actor.Succeeded) return Fail<QueueCommandResponse>(actor.Error!);
        DateTimeOffset now = clock.GetUtcNow();
        DateOnly date = BusinessTime.GetVietnamServiceDate(now);
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"CallNext:v1:{doctorId:D}:{date:yyyy-MM-dd}")));
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            IdempotencyRequest? previous = await db.IdempotencyRequests.AsNoTracking()
                .SingleOrDefaultAsync(x => x.UserId == actor.Value && x.IdempotencyKey == idempotencyKey, ct);
            if (previous is not null)
            {
                if (previous.RequestHash != hash || previous.ResponseStatusCode != 200)
                    return Fail<QueueCommandResponse>(409, "Mã xác nhận đã dùng", "Mã này thuộc thao tác khác.", "idempotency-conflict");
                if (previous.ResourceId is null)
                    return AccountServiceResult<QueueCommandResponse>.Success(new("NoEligible", null,
                        null, null, 0, null, true));
                QueueTicket? replay = await db.QueueTickets.AsNoTracking()
                    .Include(t => t.DailyQueue)
                    .SingleOrDefaultAsync(t => t.Id == previous.ResourceId && t.DoctorId == doctorId, ct);
                return replay is null ? Conflict<QueueCommandResponse>() :
                    AccountServiceResult<QueueCommandResponse>.Success(new("AlreadyCalled", replay.Id,
                        replay.AppointmentId, replay.QueueNumber, replay.DailyQueue.Version,
                        replay.ServingAtUtc, true));
            }
            DailyQueue? queue = await db.DailyQueues.SingleOrDefaultAsync(q =>
                q.DoctorId == doctorId && q.ServiceDate == date, ct);
            if (queue is null)
            {
                db.IdempotencyRequests.Add(new IdempotencyRequest(actor.Value, idempotencyKey,
                    hash, 200, null, now));
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return AccountServiceResult<QueueCommandResponse>.Success(new("NoEligible", null, null, null, 0, null));
            }
            if (queue.CurrentTicketId.HasValue ||
                await db.QueueTickets.AnyAsync(t => t.DoctorId == doctorId && t.Status == QueueTicketStatus.Serving, ct))
                return Fail<QueueCommandResponse>(409, "Đang có lượt khám", "Hãy hoàn thành lượt hiện tại trước khi gọi tiếp.", "doctor-already-serving");
            QueueTicket? ticket = await db.QueueTickets
                .Include(t => t.DailyQueue)
                .Include(t => t.Appointment).ThenInclude(a => a.TimeSlot)
                .Where(t => t.DailyQueueId == queue.Id && t.Status == QueueTicketStatus.Waiting &&
                    t.Appointment.Status == AppointmentStatus.Waiting &&
                    t.Appointment.CheckedInAtUtc != null &&
                    t.Appointment.TimeSlot.StartAtUtc <= now)
                .OrderBy(t => t.Appointment.TimeSlot.StartAtUtc).ThenBy(t => t.QueueNumber).ThenBy(t => t.Id)
                .FirstOrDefaultAsync(ct);
            if (ticket is null)
            {
                db.IdempotencyRequests.Add(new IdempotencyRequest(actor.Value, idempotencyKey,
                    hash, 200, null, now));
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return AccountServiceResult<QueueCommandResponse>.Success(new("NoEligible", null, null, null, queue.Version, null));
            }
            if (!ValidRelation(ticket, queue)) return Conflict<QueueCommandResponse>();
            ticket.StartServing(now);
            ticket.Appointment.StartServing(now);
            queue.SetCurrentTicket(ticket.Id);
            db.QueueTransitions.Add(new QueueTransition(Guid.NewGuid(), ticket.Id,
                QueueTicketStatus.Waiting, QueueTicketStatus.Serving, actor.Value, now));
            db.IdempotencyRequests.Add(new IdempotencyRequest(actor.Value, idempotencyKey, hash,
                200, ticket.Id, now));
            db.AuditLogs.Add(new AuditLog(Guid.NewGuid(), actor.Value, "QueueTicketServing",
                "QueueTicket", ticket.Id.ToString("D"), now));
            AddQueueChanged(ticket, now, idempotencyKey);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult<QueueCommandResponse>.Success(new("Serving", ticket.Id,
                ticket.AppointmentId, ticket.QueueNumber, queue.Version, now));
        }
        catch (DbUpdateConcurrencyException) { return Conflict<QueueCommandResponse>(); }
        catch (DbUpdateException ex) when (IsConflict(ex.InnerException)) { return Conflict<QueueCommandResponse>(); }
        catch (SqlException ex) when (IsConflict(ex)) { return Conflict<QueueCommandResponse>(); }
    }

    public Task<AccountServiceResult<QueueCommandResponse>> CompleteAsync(ClaimsPrincipal user,
        Guid ticketId, CancellationToken ct) =>
        TransitionAsync(user, ticketId, QueueTicketStatus.Completed, ct);

    public Task<AccountServiceResult<QueueCommandResponse>> NoShowAsync(ClaimsPrincipal user,
        Guid ticketId, CancellationToken ct) =>
        TransitionAsync(user, ticketId, QueueTicketStatus.NoShow, ct);

    private async Task<AccountServiceResult<QueueCommandResponse>> TransitionAsync(ClaimsPrincipal user,
        Guid ticketId, QueueTicketStatus next, CancellationToken ct)
    {
        if (ticketId == Guid.Empty)
            return Fail<QueueCommandResponse>(400, "Yêu cầu không hợp lệ", "Cần mã lượt khám hợp lệ.", "invalid-queue-command");
        var actor = await ActorAsync(user, SystemRoles.Doctor, ct);
        if (!actor.Succeeded) return Fail<QueueCommandResponse>(actor.Error!);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            QueueTicket? ticket = await db.QueueTickets
                .Include(t => t.DailyQueue)
                .Include(t => t.Appointment).ThenInclude(a => a.TimeSlot)
                .SingleOrDefaultAsync(t => t.Id == ticketId, ct);
            if (ticket is null)
                return Fail<QueueCommandResponse>(404, "Không tìm thấy lượt khám", "Lượt khám không thuộc bác sĩ này.", "ticket-not-found");
            Guid doctorId = ticket.DoctorId;
            if (!await db.Doctors.AsNoTracking().AnyAsync(d => d.Id == doctorId &&
                    d.UserId == actor.Value && d.IsActive, ct))
                return Fail<QueueCommandResponse>(404, "Không tìm thấy lượt khám", "Lượt khám không thuộc bác sĩ này.", "ticket-not-found");
            if (!ValidRelation(ticket, ticket.DailyQueue)) return Conflict<QueueCommandResponse>();
            if (ticket.Status == next && ticket.Appointment.Status.ToString() == next.ToString())
                return AccountServiceResult<QueueCommandResponse>.Success(new("Already" + next, ticket.Id,
                    ticket.AppointmentId, ticket.QueueNumber, ticket.DailyQueue.Version,
                    next == QueueTicketStatus.Completed ? ticket.CompletedAtUtc : ticket.NoShowAtUtc, true));
            DateTimeOffset now = clock.GetUtcNow();
            if (next == QueueTicketStatus.Completed)
            {
                if (ticket.Status != QueueTicketStatus.Serving || ticket.Appointment.Status != AppointmentStatus.Serving ||
                    ticket.DailyQueue.CurrentTicketId != ticket.Id)
                    return Conflict<QueueCommandResponse>();
                ticket.Complete(now);
                ticket.Appointment.Complete(now);
                ticket.DailyQueue.SetCurrentTicket(null);
                db.QueueTransitions.Add(new QueueTransition(Guid.NewGuid(), ticket.Id,
                    QueueTicketStatus.Serving, QueueTicketStatus.Completed, actor.Value, now));
            }
            else
            {
                if (ticket.Status != QueueTicketStatus.Waiting || ticket.Appointment.Status != AppointmentStatus.Waiting ||
                    ticket.Appointment.CheckedInAtUtc.HasValue ||
                    ticket.ServiceDate != BusinessTime.GetVietnamServiceDate(now) ||
                    ticket.Appointment.TimeSlot.StartAtUtc > now ||
                    await db.QueueTickets.AnyAsync(t => t.DoctorId == doctorId && t.Status == QueueTicketStatus.Serving, ct))
                    return Conflict<QueueCommandResponse>();
                Guid? firstWaiting = await db.QueueTickets
                    .Where(t => t.DailyQueueId == ticket.DailyQueueId && t.Status == QueueTicketStatus.Waiting &&
                        t.Appointment.Status == AppointmentStatus.Waiting && t.Appointment.TimeSlot.StartAtUtc <= now)
                    .OrderBy(t => t.Appointment.TimeSlot.StartAtUtc).ThenBy(t => t.QueueNumber).ThenBy(t => t.Id)
                    .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
                if (firstWaiting != ticket.Id) return Conflict<QueueCommandResponse>();
                ticket.MarkNoShow(now);
                ticket.Appointment.MarkNoShow(now);
                ticket.DailyQueue.IncrementVersion();
                db.QueueTransitions.Add(new QueueTransition(Guid.NewGuid(), ticket.Id,
                    QueueTicketStatus.Waiting, QueueTicketStatus.NoShow, actor.Value, now));
            }
            db.AuditLogs.Add(new AuditLog(Guid.NewGuid(), actor.Value,
                next == QueueTicketStatus.Completed ? "QueueTicketCompleted" : "QueueTicketNoShow",
                "QueueTicket", ticket.Id.ToString("D"), now));
            AddQueueChanged(ticket, now, ticket.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult<QueueCommandResponse>.Success(new(next.ToString(), ticket.Id,
                ticket.AppointmentId, ticket.QueueNumber, ticket.DailyQueue.Version, now));
        }
        catch (DbUpdateConcurrencyException) { return Conflict<QueueCommandResponse>(); }
        catch (DbUpdateException ex) when (IsConflict(ex.InnerException)) { return Conflict<QueueCommandResponse>(); }
        catch (SqlException ex) when (IsConflict(ex)) { return Conflict<QueueCommandResponse>(); }
    }

    private void AddQueueChanged(QueueTicket ticket, DateTimeOffset now, Guid correlationId)
    {
        Guid eventId = Guid.NewGuid();
        db.OutboxMessages.Add(new OutboxMessage(eventId, "QueueChanged",
            JsonSerializer.Serialize(new QueueChangedEvent(eventId, ticket.AppointmentId,
                ticket.DoctorId, ticket.ServiceDate, ticket.QueueNumber,
                ticket.DailyQueue.Version, now, correlationId)), now, correlationId));
    }

    private static bool ValidRelation(QueueTicket ticket, DailyQueue queue) =>
        ticket.DoctorId == queue.DoctorId && ticket.ServiceDate == queue.ServiceDate &&
        ticket.DailyQueueId == queue.Id && ticket.Appointment.TimeSlot.DoctorId == queue.DoctorId &&
        BusinessTime.GetVietnamServiceDate(ticket.Appointment.TimeSlot.StartAtUtc) == queue.ServiceDate;

    private async Task<AccountServiceResult<Guid>> DoctorAsync(ClaimsPrincipal user, Guid doctorId, CancellationToken ct)
    {
        var actor = await ActorAsync(user, SystemRoles.Doctor, ct);
        if (!actor.Succeeded) return actor;
        if (!await db.Doctors.AsNoTracking().AnyAsync(d => d.Id == doctorId && d.UserId == actor.Value && d.IsActive, ct))
            return Fail<Guid>(403, "Không có quyền", "Bạn chỉ được điều phối hàng đợi của mình.", "doctor-scope-forbidden");
        return actor;
    }

    private async Task<AccountServiceResult<Guid>> ActorAsync(ClaimsPrincipal user, string role, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid userId) ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct))
            return Fail<Guid>(401, "Phiên không hợp lệ", "Vui lòng đăng nhập lại.", "invalid-session");
        return user.IsInRole(role) ? AccountServiceResult<Guid>.Success(userId) :
            Fail<Guid>(403, "Không có quyền", "Tài khoản không được phép thực hiện thao tác.", "role-forbidden");
    }

    private static bool IsConflict(Exception? error) => error is SqlException sql &&
        sql.Number is 2601 or 2627 or 547 or 1205 or 3960 or 1222;
    private static AccountServiceResult<T> Conflict<T>() =>
        Fail<T>(409, "Hàng đợi vừa thay đổi", "Vui lòng làm mới trước khi thao tác lại.", "queue-state-conflict");
    private static AccountServiceResult<T> Fail<T>(int status, string title, string detail, string code) =>
        AccountServiceResult<T>.Failure(new(status, title, detail, Code: code));
    private static AccountServiceResult<T> Fail<T>(AccountServiceError error) =>
        AccountServiceResult<T>.Failure(error);
}
