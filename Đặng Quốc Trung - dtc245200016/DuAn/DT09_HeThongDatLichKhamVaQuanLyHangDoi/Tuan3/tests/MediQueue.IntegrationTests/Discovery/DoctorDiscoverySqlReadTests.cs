using MediQueue.Appointment.Api.Services.Discovery;
using MediQueue.Contracts.Discovery;
using MediQueue.Infrastructure.Persistence;
using MediQueue.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediQueue.IntegrationTests.Discovery;

public sealed class DoctorDiscoverySqlReadTests
{
    [SqlServerFact]
    public async Task Public_discovery_executes_read_only_against_sql_server()
    {
        string connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__MediQueue")!;
        var options = new DbContextOptionsBuilder<MediQueueDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new MediQueueDbContext(options);
        var service = new DoctorDiscoveryService(db, TimeProvider.System);

        var doctors = await service.SearchAsync(new DoctorDiscoveryQuery(), CancellationToken.None);
        Assert.True(doctors.Succeeded, doctors.Error?.Detail);
        Assert.NotNull(doctors.Value);
        Assert.All(doctors.Value.Items, doctor => Assert.False(string.IsNullOrWhiteSpace(doctor.DisplayName)));

        if (doctors.Value.Items.FirstOrDefault() is { } firstDoctor)
        {
            var slots = await service.SlotsAsync(firstDoctor.DoctorId, new AvailableSlotsQuery(), CancellationToken.None);
            Assert.True(slots.Succeeded, slots.Error?.Detail);
            Assert.NotNull(slots.Value);
            Assert.All(slots.Value.Items, slot => Assert.True(slot.IsAvailable));
        }
    }
}
