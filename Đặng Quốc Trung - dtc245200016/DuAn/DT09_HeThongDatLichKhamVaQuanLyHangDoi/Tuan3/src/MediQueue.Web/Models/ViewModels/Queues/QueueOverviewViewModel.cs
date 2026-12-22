using MediQueue.Contracts.Queues;

namespace MediQueue.Web.Models.ViewModels.Queues;

public sealed record QueueOverviewViewModel(IReadOnlyList<QueueDoctorOptionDto> Doctors,
    Guid? SelectedDoctorId, DateOnly? SelectedDate, QueueSummaryDto? Summary, string? Error,
    Guid? CallNextRetryKey = null);
