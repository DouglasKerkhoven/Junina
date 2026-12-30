using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Junina.SecurityAudit;

public sealed record AuditActor
{
    public AuditActorType Type { get; }
    public string? Issuer { get; }
    public string? Subject { get; }
    public Guid? EdgeId { get; }
    private AuditActor(AuditActorType type, string? issuer = null, string? subject = null, Guid? edgeId = null)
        => (Type, Issuer, Subject, EdgeId) = (type, issuer, subject, edgeId);
    private static string Pseudonym(string issuer, string subject) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(issuer + "\0" + subject)));
    public static AuditActor Human(string issuer, string subject, Guid? edgeId = null) => new(AuditActorType.Human, issuer, Pseudonym(issuer, subject), edgeId);
    public static AuditActor Edge(string issuer, string subject, Guid? edgeId = null) =>
        new(AuditActorType.Edge, issuer, Pseudonym(issuer, subject), edgeId);
    public static AuditActor Offline(string issuer, string subject, Guid edgeId) =>
        new(AuditActorType.OfflineOperator, issuer, Pseudonym(issuer, subject), edgeId);
    internal static AuditActor Stored(AuditActorType type, string? issuer, string? subject, Guid? edgeId) =>
        new(type, issuer, subject, edgeId);
    public static AuditActor System(Guid? edgeId = null) => new(AuditActorType.System, edgeId: edgeId);
    public static AuditActor Anonymous() => new(AuditActorType.Anonymous);
    public static AuditActor Unknown() => new(AuditActorType.Unknown);
}

public sealed record SecurityAuditContext(Guid CorrelationId, string? TraceId, AuditSource Source,
    AuditActor Actor, DateTimeOffset? OccurredAtUtc = null, string? ResourceId = null,
    IReadOnlyDictionary<string, int>? Metadata = null)
{
    public static SecurityAuditContext Create(AuditSource source, AuditActor actor) =>
        new(Guid.NewGuid(), Activity.Current is { IdFormat: ActivityIdFormat.W3C } a ? a.TraceId.ToHexString() : null, source, actor);
}

public sealed record SecurityAuditEvent(Guid EventId, int SchemaVersion, string EventType,
    AuditSeverity Severity, AuditOutcome Outcome, DateTimeOffset OccurredAtUtc, DateTimeOffset RecordedAtUtc,
    Guid CorrelationId, string? TraceId, AuditSource SourceComponent, AuditActorType ActorType,
    string? ActorIssuer, string? ActorSubject, Guid? EdgeId, AuditResource ResourceType, string? ResourceId,
    string Action, AuditReason ReasonCode, IReadOnlyDictionary<string, int> Metadata,
    Guid StreamId, long SequenceNumber, string? PreviousHash, string EventHash, int IntegrityVersion);

public sealed record AuditCheckpoint(Guid StreamId, long SequenceNumber, string? EventHash);
public sealed record AuditLimits
{
    public int MaxEvents { get; init; } = 10000;
    public int MaxEventBytes { get; init; } = 4096;
    public long MaxTotalBytes { get; init; } = 16 * 1024 * 1024;
    public int MaxConcurrentWriters { get; init; } = 32;
    public TimeSpan MaxWait { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan ExperimentalRetention { get; init; } = TimeSpan.FromHours(24);
    public void Validate()
    {
        if (MaxEvents < 1 || MaxEventBytes < 512 || MaxTotalBytes < MaxEventBytes ||
            MaxConcurrentWriters < 1 || MaxWait <= TimeSpan.Zero || ExperimentalRetention <= TimeSpan.Zero)
            throw new ArgumentException("Invalid audit limits.");
    }
}

public sealed class AuditException(AuditReason reason) : Exception("Security audit unavailable.")
{
    public AuditReason Reason { get; } = reason;
}

public static class AuditValidation
{
    public static IReadOnlyDictionary<string, int> Metadata(IReadOnlyDictionary<string, int>? input)
    {
        var copy = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (input is not null)
            foreach (var (key, value) in input)
            {
                var valid = key switch
                {
                    "count" => value is >= 0 and <= 1000000,
                    "version" => value is >= 1 and <= 1000000,
                    "status" => value is >= 100 and <= 599,
                    _ => false
                };
                if (!valid || !copy.TryAdd(key, value)) throw new ArgumentException("Invalid audit metadata.");
            }
        return new ReadOnlyDictionary<string, int>(copy);
    }
    private static bool Hex(string? s, int length) => s is not null && s.Length == length &&
        s.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f');
    public static void Context(SecurityAuditContext c)
    {
        if (c.CorrelationId == Guid.Empty || !Enum.IsDefined(c.Source) || !Enum.IsDefined(c.Actor.Type) ||
            (c.TraceId is not null && (!Hex(c.TraceId, 32) || c.TraceId.All(x => x == '0'))) ||
            (c.ResourceId is not null && !(Guid.TryParseExact(c.ResourceId, "D", out _) ||
              (c.ResourceId.Length <= 10 && int.TryParse(c.ResourceId, out var n) && n > 0 &&
               c.ResourceId.All(char.IsAsciiDigit)))))
            throw new ArgumentException("Invalid audit context.");
        var actor = c.Actor;
        if (actor.EdgeId == Guid.Empty) throw new ArgumentException("Invalid audit Edge.");
        if (actor.Type is AuditActorType.Human or AuditActorType.Edge or AuditActorType.OfflineOperator)
        {
            if (actor.Issuer is null || actor.Issuer.Length > 200 ||
                !Uri.TryCreate(actor.Issuer, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                actor.Issuer.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ":/.-_".Contains(ch))) ||
                !Hex(actor.Subject, 64) || (actor.Type == AuditActorType.OfflineOperator && actor.EdgeId is null))
                throw new ArgumentException("Invalid audit actor.");
        }
        else if (actor.Issuer is not null || actor.Subject is not null || (actor.EdgeId is not null && actor.Type != AuditActorType.System))
            throw new ArgumentException("Invalid anonymous audit actor.");
    }
    public static bool Hash(string? value) => Hex(value, 64);
}
