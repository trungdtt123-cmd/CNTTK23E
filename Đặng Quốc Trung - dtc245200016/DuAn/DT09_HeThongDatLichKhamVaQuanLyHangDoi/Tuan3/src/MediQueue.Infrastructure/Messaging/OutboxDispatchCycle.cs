using System.Data;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediQueue.Infrastructure.Messaging;

public sealed class OutboxDispatchCycle(
    MediQueueDbContext db,
    OutboxDeliveryProcessor processor,
    IOptions<RabbitMqOptions> options,
    TimeProvider clock,
    ILogger<OutboxDispatchCycle> logger)
{
    private const string LockResource = "MediQueue.OutboxDispatcher.v1";

    public async Task<int> RunAsync(CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        var connection = (SqlConnection)db.Database.GetDbConnection();
        bool locked = false;
        try
        {
            locked = await TryLockAsync(connection, ct);
            if (!locked) return 0;
            DateTimeOffset now = clock.GetUtcNow();
            List<OutboxMessage> batch = await db.OutboxMessages
                .Where(m => m.PublishedAtUtc == null &&
                    (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= now))
                .OrderBy(m => m.OccurredAtUtc).ThenBy(m => m.Id)
                .Take(options.Value.BatchSize).ToListAsync(ct);
            foreach (OutboxMessage message in batch)
            {
                ct.ThrowIfCancellationRequested();
                await processor.ProcessAsync(message, token => db.SaveChangesAsync(token), ct);
            }
            return batch.Count;
        }
        finally
        {
            if (locked)
            {
                try { await ReleaseLockAsync(connection, CancellationToken.None); }
                catch (Exception ex) when (ex is SqlException or InvalidOperationException)
                { logger.LogWarning("Could not explicitly release outbox SQL application lock; closing its session"); }
            }
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<bool> TryLockAsync(SqlConnection connection, CancellationToken ct)
    {
        await using var command = new SqlCommand("sp_getapplock", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@Resource", SqlDbType.NVarChar, 255).Value = LockResource;
        command.Parameters.Add("@LockMode", SqlDbType.VarChar, 32).Value = "Exclusive";
        command.Parameters.Add("@LockOwner", SqlDbType.VarChar, 32).Value = "Session";
        command.Parameters.Add("@LockTimeout", SqlDbType.Int).Value = 0;
        SqlParameter result = command.Parameters.Add("@RETURN_VALUE", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(ct);
        int code = (int)result.Value;
        if (code >= 0) return true;
        if (code == -1) return false;
        throw new InvalidOperationException("Could not acquire the outbox dispatcher SQL application lock.");
    }

    private static async Task ReleaseLockAsync(SqlConnection connection, CancellationToken ct)
    {
        if (connection.State != ConnectionState.Open) return;
        await using var command = new SqlCommand("sp_releaseapplock", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@Resource", SqlDbType.NVarChar, 255).Value = LockResource;
        command.Parameters.Add("@LockOwner", SqlDbType.VarChar, 32).Value = "Session";
        await command.ExecuteNonQueryAsync(ct);
    }
}
