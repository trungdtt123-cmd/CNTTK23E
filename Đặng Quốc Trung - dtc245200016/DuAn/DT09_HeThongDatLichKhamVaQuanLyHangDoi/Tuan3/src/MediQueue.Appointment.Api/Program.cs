using MediQueue.Appointment.Api.Bootstrap;
using MediQueue.Appointment.Api.Security;
using MediQueue.Appointment.Api.Services.Dashboard;
using MediQueue.Appointment.Api.Services.Catalogs;
using MediQueue.Appointment.Api.Services.Users;
using MediQueue.Appointment.Api.Services.Profiles;
using MediQueue.Appointment.Api.Services.Scheduling;
using MediQueue.Appointment.Api.Services.Discovery;
using MediQueue.Appointment.Api.Services.Appointments;
using MediQueue.Appointment.Api.Services.Queues;
using MediQueue.Infrastructure;
using MediQueue.Infrastructure.Messaging;
using MediQueue.Appointment.Api.Messaging;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDataProtection();
builder.Services.AddMediQueueInfrastructure(builder.Configuration);

if (BootstrapCommandRunner.IsBootstrapCommand(args))
{
    using WebApplication bootstrapApplication = builder.Build();
    Environment.ExitCode = await BootstrapCommandRunner.RunAsync(
        bootstrapApplication.Services,
        args);
    return;
}

builder.Services.AddMediQueueAuthentication(builder.Configuration);
builder.Services.AddMediQueueMessaging(builder.Configuration);
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<OperationalSummaryService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<IDepartmentService, DepartmentService>();
builder.Services.AddScoped<IRoomService, RoomService>();
builder.Services.AddScoped<IDoctorManagementService, DoctorManagementService>();
builder.Services.AddScoped<IPatientManagementService, PatientManagementService>();
builder.Services.AddScoped<IDoctorScheduleService, DoctorScheduleService>();
builder.Services.AddScoped<ITimeSlotService, TimeSlotService>();
builder.Services.AddScoped<IDoctorDiscoveryService, DoctorDiscoveryService>();
builder.Services.AddScoped<IAppointmentBookingService, AppointmentBookingService>();
builder.Services.AddScoped<IAppointmentManagementService, AppointmentManagementService>();
builder.Services.AddScoped<IQueueQueryService, QueueQueryService>();
builder.Services.AddScoped<IQueueCommandService, QueueCommandService>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHttpsRedirection();
}

app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program
{
}
