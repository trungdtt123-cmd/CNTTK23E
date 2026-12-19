using MediQueue.Contracts.Discovery;

namespace MediQueue.Web.Models.ViewModels.Discovery;

public sealed record DoctorSearchViewModel(DoctorDiscoveryQuery Query, DoctorDiscoveryPage Results);
public sealed record DoctorSlotsViewModel(AvailableSlotsQuery Query, DoctorAvailableSlotsPage Results);
