using MediQueue.Contracts.Dashboard;
using MediQueue.Contracts.Appointments;
using MediQueue.Contracts.Queues;

namespace MediQueue.Web.Models.ViewModels.Dashboard;

public abstract record DashboardPageViewModel(DashboardResponse Dashboard);

public sealed record AdminDashboardViewModel(DashboardResponse Dashboard,
    DateOnly ServiceDate, int? TodayAppointments = null, int? WaitingToday = null,
    int? ServingToday = null, int? CompletedToday = null, bool AppointmentsUnavailable = false,
    OperationalSummary? Operations = null, DoctorDailyActivityPage? DoctorActivity = null,
    bool ActivityUnavailable = false)
    : DashboardPageViewModel(Dashboard);

public sealed record DoctorDashboardViewModel(DashboardResponse Dashboard,
    DateOnly ServiceDate, QueueSummaryDto? Queue = null, int? TodayAppointments = null,
    bool QueueUnavailable = false, bool AppointmentsUnavailable = false)
    : DashboardPageViewModel(Dashboard);

public sealed record ReceptionistDashboardViewModel(DashboardResponse Dashboard,
    DateOnly ServiceDate, int? TodayAppointments = null, int? WaitingToday = null,
    int? ServingToday = null, int? CompletedToday = null, bool AppointmentsUnavailable = false,
    OperationalSummary? Operations = null, AppointmentPage? NeedsCheckIn = null,
    AppointmentPage? DailyAppointments = null, string AppointmentFilter = "all",
    DoctorDailyActivityPage? DoctorActivity = null, bool ActivityUnavailable = false,
    bool ListUnavailable = false)
    : DashboardPageViewModel(Dashboard);

public sealed record PatientDashboardViewModel(DashboardResponse Dashboard,
    AppointmentPage? Attention = null, int? UpcomingCount = null,
    int? WaitingCount = null, int? CompletedCount = null, bool AppointmentsUnavailable = false)
    : DashboardPageViewModel(Dashboard);

public sealed record StatisticCardViewModel(
    string Label,
    string Value,
    string Description,
    string Icon,
    string Tone = "primary");

public sealed record QuickActionViewModel(
    string Label,
    string Description,
    string Icon,
    string Controller,
    string Action);

public sealed record DashboardStateViewModel(
    string Title,
    string Description,
    string Icon,
    string Tone = "neutral",
    bool CanRetry = false);
