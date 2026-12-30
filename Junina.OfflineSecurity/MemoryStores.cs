using System.Security.Cryptography;
using System.Text.Json;

namespace Junina.OfflineSecurity;

public sealed class MemoryOfflineStore : ITrustedStateStore, IOfflineSessionStore, IOfflineGrantStore
{
    private readonly object gate = new();
    private TrustedState? state;
    private string? fingerprint;
    private readonly Dictionary<string, LocalSession> sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> grants = new();
    public TrustedState? Read() { lock (gate) return state; }

    public void Apply(TrustedState incoming)
    {
        if (incoming.Version < 1 || incoming.EdgeId == Guid.Empty || incoming.Keys.Length == 0 ||
            incoming.Keys.Select(k => k.Kid).Distinct(StringComparer.Ordinal).Count() != incoming.Keys.Length ||
            incoming.Operators.Select(o => o.Identity).Distinct().Count() != incoming.Operators.Length ||
            incoming.Operators.Any(o => o.AuthorizationVersion < 1 || o.Permissions.Any(p => !OfflineFormat.Known(p))))
            throw new OfflineDenied("invalid-trust-state");
        // CloudUtc changes on each authenticated refresh and is excluded from the state fingerprint.
        var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            incoming with { CloudUtc = DateTimeOffset.UnixEpoch })));
        lock (gate)
        {
            if (state is not null && (incoming.Version < state.Version ||
                (incoming.Version == state.Version && digest != fingerprint) || incoming.CloudUtc < state.CloudUtc))
                throw new OfflineDenied("state-rollback");
            if (state is not null && incoming.Version > state.Version)
            {
                sessions.Clear();
                grants.Clear();
            }
            state = incoming;
            fingerprint = digest;
        }
    }
    public void Put(LocalSession session) { lock (gate) sessions.Add(session.Id, session); }
    public LocalSession? Find(string id) { lock (gate) return sessions.GetValueOrDefault(id); }
    public bool Touch(string id, DateTimeOffset now, TimeSpan idle, out LocalSession? session)
    {
        lock (gate)
        {
            if (!sessions.TryGetValue(id, out session) || now >= session.ExpiresAt ||
                now - session.LastActivity >= idle || now < session.LastActivity)
            {
                sessions.Remove(id);
                session = null;
                return false;
            }
            session = session with { LastActivity = now };
            sessions[id] = session;
            return true;
        }
    }
    public void Remove(string id) { lock (gate) sessions.Remove(id); }
    public void Clear() { lock (gate) { sessions.Clear(); grants.Clear(); } }
    public void Put(string token, OfflineGrant grant) { lock (gate) grants[grant.GrantId] = token; }
    string? IOfflineGrantStore.Find(Guid id) { lock (gate) return grants.GetValueOrDefault(id); }
}
