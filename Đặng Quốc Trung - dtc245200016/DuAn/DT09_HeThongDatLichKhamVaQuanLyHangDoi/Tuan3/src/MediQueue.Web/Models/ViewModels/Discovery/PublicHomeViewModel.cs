using MediQueue.Contracts.Discovery;

namespace MediQueue.Web.Models.ViewModels.Discovery;

public sealed record PublicHomeViewModel(DoctorDiscoveryPage? Discovery, bool DiscoveryUnavailable);
