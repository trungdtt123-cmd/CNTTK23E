using System.Net;
using MediQueue.Contracts.Appointments;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeAppointmentBookingApiClient : IAppointmentBookingApiClient
{
    public static readonly Guid SlotId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid AppointmentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    public Guid? LastKey { get; private set; }
    public bool FailBooking { get; set; }
    public bool Unavailable { get; set; }
    public bool ListUnavailable { get; set; }
    public bool NoAppointments { get; set; }
    public bool Cancelled { get; private set; }
    public string? StatusOverride { get; set; }
    public int? QueueNumberOverride { get; set; }

    public Task<ApiClientResult<AppointmentBookingPreview>> PreviewAsync(string token, Guid slotId, CancellationToken ct) =>
        Task.FromResult(Unavailable
            ? ApiClientResult<AppointmentBookingPreview>.Failure(ApiProblem.Unavailable())
            : ApiClientResult<AppointmentBookingPreview>.Success(new(slotId, Guid.NewGuid(), "Bác sĩ An",
                "Nội khoa", "Phòng 101", new(2027, 1, 4), new(8, 0), new(8, 30), "Nguyễn An", "0900000000", 1)));

    public Task<ApiClientResult<AppointmentBookingResponse>> BookAsync(string token, Guid slotId, Guid key, CancellationToken ct)
    {
        LastKey = key;
        if (Unavailable) return Task.FromResult(ApiClientResult<AppointmentBookingResponse>.Failure(ApiProblem.Unavailable()));
        if (FailBooking) return Task.FromResult(ApiClientResult<AppointmentBookingResponse>.Failure(
            new ApiProblem(HttpStatusCode.Conflict, "Khung giờ không khả dụng", "Khung giờ vừa hết chỗ.", new Dictionary<string, string[]>())));
        return GetAsync(token, AppointmentId, ct);
    }

    public Task<ApiClientResult<AppointmentBookingResponse>> GetAsync(string token, Guid appointmentId, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<AppointmentBookingResponse>.Success(new(appointmentId, Guid.NewGuid(),
            "Bác sĩ An", "Nội khoa", "Phòng 101", SlotId, new(2027, 1, 4), new(8, 0), new(8, 30),
            StatusOverride ?? (Cancelled ? "Cancelled" : "PendingNumber"), QueueNumberOverride,
            CanCancel: !Cancelled && StatusOverride is null or "Waiting")));

    public async Task<ApiClientResult<AppointmentPage>> ListAsync(string token, AppointmentQuery query, CancellationToken ct)
    {
        if (ListUnavailable) return ApiClientResult<AppointmentPage>.Failure(ApiProblem.Unavailable());
        if (NoAppointments) return ApiClientResult<AppointmentPage>.Success(
            new AppointmentPage([], 0, query.Page, query.PageSize));
        AppointmentBookingResponse item = (await GetAsync(token, AppointmentId, ct)).Value!;
        bool matches = (query.Status is null || query.Status == item.Status) &&
            (query.Timeline is null || query.Timeline == "upcoming" &&
                item.AppointmentDate >= DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)) &&
                item.Status is "PendingNumber" or "Waiting" or "Serving" ||
                query.Timeline == "history" && item.Status is "Completed" or "Cancelled" or "NoShow");
        return ApiClientResult<AppointmentPage>.Success(new AppointmentPage(
            matches ? [item] : [], matches ? 1 : 0, query.Page, query.PageSize));
    }

    public Task<ApiClientResult> CancelAsync(string token, Guid appointmentId, CancellationToken ct)
    {
        if (Unavailable) return Task.FromResult(ApiClientResult.Failure(ApiProblem.Unavailable()));
        Cancelled = true;
        return Task.FromResult(ApiClientResult.Success());
    }
}
