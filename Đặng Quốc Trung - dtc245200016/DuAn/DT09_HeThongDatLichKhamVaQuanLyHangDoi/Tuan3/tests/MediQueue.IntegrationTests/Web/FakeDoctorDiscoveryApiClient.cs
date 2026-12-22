using MediQueue.Contracts.Discovery;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeDoctorDiscoveryApiClient : IDoctorDiscoveryApiClient
{
    private static readonly Guid Id = Guid.Parse("55555555-5555-5555-5555-555555555555");
    public static readonly Guid SlotId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    public Task<ApiClientResult<DoctorDiscoveryPage>> SearchAsync(string token, DoctorDiscoveryQuery query, CancellationToken ct)
    {
        DiscoverableDoctor[] items = query.Keyword == "none" ? [] :
            [new(Id, "Bác sĩ An", Guid.NewGuid(), "Nội khoa", true,
                new DateTimeOffset(2027, 1, 4, 1, 0, 0, TimeSpan.Zero), "Phòng 101")];
        return Task.FromResult(ApiClientResult<DoctorDiscoveryPage>.Success(
            new(items, query.Page, query.PageSize, items.Length, items.Length == 0 ? 0 : 1, [], [])));
    }
    public Task<ApiClientResult<DoctorAvailableSlotsPage>> SlotsAsync(string token, Guid doctorId, AvailableSlotsQuery query, CancellationToken ct)
    {
        DateOnly date = query.Date ?? new(2027, 1, 4);
        DiscoverableTimeSlot[] items = date == new DateOnly(2027, 1, 4)
            ? [new(SlotId, Id, "Bác sĩ An", "Nội khoa", Guid.NewGuid(), "Phòng 101",
                date, new(8, 0), new(8, 30), 3, 2, 1, true, false)] : [];
        return Task.FromResult(ApiClientResult<DoctorAvailableSlotsPage>.Success(
            new(Id, "Bác sĩ An", "Nội khoa", date, date, items, query.Page, query.PageSize,
                items.Length, items.Length == 0 ? 0 : 1)));
    }
}
