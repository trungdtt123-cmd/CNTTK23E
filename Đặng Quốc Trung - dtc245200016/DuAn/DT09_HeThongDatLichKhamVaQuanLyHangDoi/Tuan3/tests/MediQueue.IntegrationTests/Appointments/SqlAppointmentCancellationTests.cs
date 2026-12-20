namespace MediQueue.IntegrationTests.Appointments;

// Uses only the pre-existing, explicitly approved MediQueueBookingTests database.
public sealed class SqlAppointmentCancellationTests
{
    [BookingSqlFact]
    public async Task Waiting_ticket_is_cancelled_with_transition_and_queue_version()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Assert.True((await fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid())).Succeeded);
        Guid id = await fixture.AppointmentIdAsync(fixture.SlotOne);
        await fixture.IssueTicketAsync(id);
        Assert.True((await fixture.CancelAsync(fixture.PatientOne, id)).Succeeded);
        await fixture.AssertTicketCancelledAsync(id);
        await fixture.AssertCancellationAsync(id, true, 1);
    }

    [BookingSqlFact]
    public async Task Two_concurrent_deletes_release_capacity_and_emit_once()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Assert.True((await fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid())).Succeeded);
        Guid id = await fixture.AppointmentIdAsync(fixture.SlotOne);
        var results = await Task.WhenAll(fixture.CancelAsync(fixture.PatientOne, id), fixture.CancelAsync(fixture.PatientOne, id));
        Assert.Contains(results, r => r.Succeeded);
        Assert.All(results, r => Assert.True(r.Succeeded || r.Error?.StatusCode == 409));
        await fixture.AssertCancellationAsync(id, true, 1);
        Assert.True((await fixture.CancelAsync(fixture.PatientOne, id)).Succeeded);
        await fixture.AssertCancellationAsync(id, true, 1);
    }

    [BookingSqlFact]
    public async Task Cancellation_and_new_booking_keep_capacity_consistent()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Assert.True((await fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid())).Succeeded);
        Guid id = await fixture.AppointmentIdAsync(fixture.SlotOne);
        await Task.WhenAll(fixture.CancelAsync(fixture.PatientOne, id),
            fixture.BookAsync(fixture.PatientTwo, fixture.SlotOne, Guid.NewGuid()));
        await fixture.AssertCancellationAsync(id, true, 1);
        await fixture.AssertCapacityInvariantAsync();
    }

    [BookingSqlFact]
    public async Task Failure_after_save_rolls_back_cancellation_and_audit()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Assert.True((await fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid())).Succeeded);
        Guid id = await fixture.AppointmentIdAsync(fixture.SlotOne);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.CancelAsync(fixture.PatientOne, id, new FailAfterSaveInterceptor()));
        await fixture.AssertCancellationAsync(id, false, 0);
    }

    [BookingSqlFact]
    public async Task Capacity_change_and_cancellation_preserve_bounds()
    {
        await using BookingSqlFixture fixture = await BookingSqlFixture.CreateAsync();
        Assert.True((await fixture.BookAsync(fixture.PatientOne, fixture.SlotOne, Guid.NewGuid())).Succeeded);
        Guid id = await fixture.AppointmentIdAsync(fixture.SlotOne);
        await Task.WhenAll(fixture.CancelAsync(fixture.PatientOne, id), fixture.SetCapacityAsync(2));
        await fixture.AssertCancellationAsync(id, true, 1);
        await fixture.AssertCapacityInvariantAsync();
    }
}
