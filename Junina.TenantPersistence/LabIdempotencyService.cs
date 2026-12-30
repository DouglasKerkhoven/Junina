using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Junina.TenantPersistence;

public sealed record LabOperation(Guid CompanyId, Guid EstablishmentId, Guid OwnerId, Guid DeviceScope, string Operation, Guid Key);
public sealed record LabReplay(bool Replayed, string Result);
public sealed class LabPayloadConflictException() : Exception("Idempotency payload differs.");

// The unique index arbitrates concurrent inserts. The losing request reads the committed result.
public sealed class LabIdempotencyService(TenantLabDbContext db)
{
    public async Task<LabReplay> ExecuteAsync(LabOperation operation, string payload, string result, CancellationToken ct = default)
    {
        if (operation.Key == Guid.Empty || operation.OwnerId == Guid.Empty || operation.EstablishmentId == Guid.Empty ||
            string.IsNullOrWhiteSpace(operation.Operation) || operation.Operation.Length > 64 || result.Length > 2048)
            throw new ArgumentException("Invalid lab operation.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        Task<LabIdempotency?> Find() => db.ReadAsync(() => db.Idempotency.AsNoTracking().SingleOrDefaultAsync(x =>
            x.EstablishmentId == operation.EstablishmentId && x.OwnerId == operation.OwnerId &&
            x.DeviceScope == operation.DeviceScope && x.Operation == operation.Operation && x.Key == operation.Key, ct));
        LabReplay Replay(LabIdempotency row) => row.PayloadHash == hash
            ? new(true, row.Result) : throw new LabPayloadConflictException();
        if (await Find() is { } existing) return Replay(existing);
        var record = new LabIdempotency { Id = LabIds.New(), TenantId = db.TenantId, CompanyId = operation.CompanyId,
            EstablishmentId = operation.EstablishmentId, OwnerId = operation.OwnerId, DeviceScope = operation.DeviceScope,
            Operation = operation.Operation, Key = operation.Key, PayloadHash = hash, Result = result };
        db.Idempotency.Add(record);
        try { await db.SaveChangesAsync(ct); return new(false, result); }
        catch (DbUpdateException)
        {
            db.Entry(record).State = EntityState.Detached;
            // Only a matching committed row can turn a failed insert into a replay.
            if (await Find() is { } winner) return Replay(winner);
            throw;
        }
    }
}
