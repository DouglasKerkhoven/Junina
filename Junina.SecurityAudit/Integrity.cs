using System.Security.Cryptography;
using System.Text.Json;

namespace Junina.SecurityAudit;

public static class AuditIntegrity
{
    private static long Millis(DateTimeOffset value) => value.ToUnixTimeMilliseconds();

    // Version 1 uses ordered UTF-8 JSON, UTC milliseconds, numeric enums and ordinal metadata keys.
    public static byte[] Canonical(SecurityAuditEvent e) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        integrityVersion = e.IntegrityVersion,
        streamId = e.StreamId.ToString("D"), sequenceNumber = e.SequenceNumber, previousHash = e.PreviousHash,
        eventId = e.EventId.ToString("D"), schemaVersion = e.SchemaVersion, eventType = e.EventType,
        severity = (int)e.Severity, outcome = (int)e.Outcome,
        occurredAtUtc = Millis(e.OccurredAtUtc), recordedAtUtc = Millis(e.RecordedAtUtc),
        correlationId = e.CorrelationId.ToString("D"), traceId = e.TraceId,
        sourceComponent = (int)e.SourceComponent, actorType = (int)e.ActorType,
        actorIssuer = e.ActorIssuer, actorSubject = e.ActorSubject, edgeId = e.EdgeId?.ToString("D"),
        resourceType = (int)e.ResourceType, resourceId = e.ResourceId, action = e.Action,
        reasonCode = (int)e.ReasonCode,
        metadata = new SortedDictionary<string, int>(e.Metadata.ToDictionary(x => x.Key, x => x.Value), StringComparer.Ordinal)
    });
    public static string Hash(SecurityAuditEvent e) => Convert.ToHexString(SHA256.HashData(Canonical(e)));

    public static bool Verify(IReadOnlyList<SecurityAuditEvent> events, AuditCheckpoint? expectedHead = null)
    {
        try
        {
            string? previous = null;
            Guid stream = expectedHead?.StreamId ?? (events.Count > 0 ? events[0].StreamId : Guid.Empty);
            var ids = new HashSet<Guid>();
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                var definition = SecurityAuditCatalog.Find(e.EventType);
                if (stream == Guid.Empty || e.StreamId != stream || e.SequenceNumber != i + 1 ||
                    e.PreviousHash != previous || e.IntegrityVersion != 1 || e.SchemaVersion != 1 ||
                    e.EventId == Guid.Empty || !ids.Add(e.EventId) || e.CorrelationId == Guid.Empty ||
                    definition is null || definition.Severity != e.Severity || definition.Outcome != e.Outcome ||
                    definition.Resource != e.ResourceType || definition.Action != e.Action ||
                    e.OccurredAtUtc.Offset != TimeSpan.Zero || e.RecordedAtUtc.Offset != TimeSpan.Zero ||
                    e.OccurredAtUtc.Ticks % TimeSpan.TicksPerMillisecond != 0 ||
                    e.RecordedAtUtc.Ticks % TimeSpan.TicksPerMillisecond != 0 ||
                    !Enum.IsDefined(e.ReasonCode) || !Enum.IsDefined(e.SourceComponent) || !Enum.IsDefined(e.ActorType))
                    return false;
                AuditValidation.Context(new(e.CorrelationId, e.TraceId, e.SourceComponent,
                    AuditActor.Stored(e.ActorType, e.ActorIssuer, e.ActorSubject, e.EdgeId), e.OccurredAtUtc, e.ResourceId, e.Metadata));
                _ = AuditValidation.Metadata(e.Metadata);
                var computed = Hash(e);
                if (!AuditValidation.Hash(e.EventHash) || !CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(computed), Convert.FromHexString(e.EventHash))) return false;
                previous = e.EventHash;
            }
            return expectedHead is null || (expectedHead.SequenceNumber == events.Count && expectedHead.EventHash == previous);
        }
        catch (Exception) { return false; }
    }
}
