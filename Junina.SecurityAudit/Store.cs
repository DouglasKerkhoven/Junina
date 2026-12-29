using System.Text.Json;

namespace Junina.SecurityAudit;

public interface ISecurityAuditStore
{
    SecurityAuditEvent Append(Func<AuditCheckpoint, SecurityAuditEvent> create);
    IReadOnlyList<SecurityAuditEvent> Snapshot();
    AuditCheckpoint Checkpoint();
}
public interface ISecurityAuditWriter
{
    SecurityAuditEvent Write(SecurityAuditEventType type, SecurityAuditContext context, AuditReason reason = AuditReason.None);
}
public interface ISecurityAuditVerifier
{
    bool Verify(IReadOnlyList<SecurityAuditEvent> events, AuditCheckpoint? expectedHead = null);
}
public sealed class SecurityAuditVerifier : ISecurityAuditVerifier
{
    public bool Verify(IReadOnlyList<SecurityAuditEvent> events, AuditCheckpoint? expectedHead = null) =>
        AuditIntegrity.Verify(events, expectedHead);
}

// A single lock covers head selection, validation, optional lab export and append.
public sealed class MemorySecurityAuditStore : ISecurityAuditStore
{
    private readonly object gate = new();
    private readonly SemaphoreSlim writers;
    private readonly AuditLimits limits;
    private readonly List<SecurityAuditEvent> events = [];
    private readonly Guid stream = Guid.NewGuid();
    private readonly Action<SecurityAuditEvent>? export;
    private long bytes;
    public MemorySecurityAuditStore(AuditLimits limits, Action<SecurityAuditEvent>? export = null)
    {
        limits.Validate();
        this.limits = limits;
        this.export = export;
        writers = new(limits.MaxConcurrentWriters);
    }
    public SecurityAuditEvent Append(Func<AuditCheckpoint, SecurityAuditEvent> create)
    {
        if (!writers.Wait(TimeSpan.Zero)) throw new AuditException(AuditReason.CapacityExceeded);
        bool entered = false;
        try
        {
            Monitor.TryEnter(gate, limits.MaxWait, ref entered);
            if (!entered) throw new AuditException(AuditReason.CapacityExceeded);
            var head = Head();
            var next = create(head);
            if (next.StreamId != stream || next.SequenceNumber != head.SequenceNumber + 1 ||
                next.PreviousHash != head.EventHash) throw new AuditException(AuditReason.IntegrityFailure);
            var size = JsonSerializer.SerializeToUtf8Bytes(next).LongLength;
            if (events.Count >= limits.MaxEvents || size > limits.MaxEventBytes || bytes + size > limits.MaxTotalBytes ||
                (events.Count > 0 && next.RecordedAtUtc - events[0].RecordedAtUtc >= limits.ExperimentalRetention))
                throw new AuditException(AuditReason.CapacityExceeded);
            export?.Invoke(next);
            events.Add(next);
            bytes += size;
            return next;
        }
        catch (AuditException) { throw; }
        catch (Exception) { throw new AuditException(AuditReason.StorageFailure); }
        finally { if (entered) Monitor.Exit(gate); writers.Release(); }
    }
    private AuditCheckpoint Head() => new(stream, events.Count, events.Count == 0 ? null : events[^1].EventHash);
    public AuditCheckpoint Checkpoint() { lock (gate) return Head(); }
    public IReadOnlyList<SecurityAuditEvent> Snapshot() { lock (gate) return events.ToArray(); }
}

public sealed class SecurityAuditWriter(ISecurityAuditStore store, TimeProvider time) : ISecurityAuditWriter
{
    private static DateTimeOffset Millisecond(DateTimeOffset t) => DateTimeOffset.FromUnixTimeMilliseconds(t.ToUnixTimeMilliseconds());
    public SecurityAuditEvent Write(SecurityAuditEventType type, SecurityAuditContext context, AuditReason reason = AuditReason.None)
    {
        var definition = SecurityAuditCatalog.Get(type);
        AuditValidation.Context(context);
        if (!Enum.IsDefined(reason)) throw new ArgumentException("Invalid audit reason.");
        var metadata = AuditValidation.Metadata(context.Metadata);
        var now = Millisecond(time.GetUtcNow());
        var occurred = Millisecond(context.OccurredAtUtc ?? now);
        if (occurred > now.AddMinutes(5)) throw new ArgumentException("Invalid occurrence time.");
        return store.Append(head =>
        {
            var actor = context.Actor;
            var e = new SecurityAuditEvent(Guid.NewGuid(), 1, definition.Name, definition.Severity, definition.Outcome,
                occurred, now, context.CorrelationId, context.TraceId, context.Source, actor.Type,
                actor.Issuer, actor.Subject, actor.EdgeId, definition.Resource, context.ResourceId,
                definition.Action, reason, metadata, head.StreamId, head.SequenceNumber + 1, head.EventHash, "", 1);
            return e with { EventHash = AuditIntegrity.Hash(e) };
        });
    }
}

// Best-effort instrumentation must never turn a committed sale into an HTTP failure.
// The callback is deliberately outside the audit writer and cannot recursively write audit events.
public sealed class SecurityAuditRecorder(ISecurityAuditWriter writer, Action<AuditReason>? reportFailure = null)
{
    private long failures;
    public long FailureCount => Interlocked.Read(ref failures);
    public bool TryWrite(SecurityAuditEventType type, SecurityAuditContext context, AuditReason reason = AuditReason.None)
    {
        try { writer.Write(type, context, reason); return true; }
        catch (Exception exception)
        {
            var failure = exception is AuditException audit ? audit.Reason : AuditReason.UnexpectedFailure;
            long n = Interlocked.Increment(ref failures);
            if ((n & (n - 1)) == 0)
                try { reportFailure?.Invoke(failure); } catch (Exception) { /* Never recurse. */ }
            return false;
        }
    }
}
