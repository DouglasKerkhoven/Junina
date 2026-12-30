using System.Text.Json;
using System.Text.Json.Serialization;

namespace curitibano.microservico.junina.Security.Tenancy;

// Read from a server-owned, read-only lab mount on every operation. No production persistence.
public sealed class HomologationTenantStore(string path) : ITenantMembershipStore
{
    private sealed record TenantRow(Guid Id, string Name, TenantStatus Status);
    private sealed record MembershipRow(Guid Id, Guid TenantId, string Issuer, string Subject,
        MembershipStatus Status, int AuthorizationVersion);
    private sealed record Document(TenantRow[] Tenants, MembershipRow[] Memberships);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async ValueTask<IReadOnlyList<TenantLink>> ListAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (file.Length > 1_048_576) throw new InvalidDataException("Lab fixture too large.");
        var doc = await JsonSerializer.DeserializeAsync<Document>(file, Options, cancellationToken)
            ?? throw new InvalidDataException("Invalid lab fixture.");
        if (doc.Tenants is null || doc.Memberships is null ||
            doc.Tenants.Any(t => t.Id == Guid.Empty || string.IsNullOrWhiteSpace(t.Name) || t.Name.Length > 100 || !Enum.IsDefined(t.Status)) ||
            doc.Memberships.Any(m => m.Id == Guid.Empty || m.TenantId == Guid.Empty || m.AuthorizationVersion < 1 ||
                string.IsNullOrWhiteSpace(m.Issuer) || string.IsNullOrWhiteSpace(m.Subject) || !Enum.IsDefined(m.Status)) ||
            doc.Tenants.Select(t => t.Id).Distinct().Count() != doc.Tenants.Length ||
            doc.Memberships.Select(m => m.Id).Distinct().Count() != doc.Memberships.Length ||
            doc.Memberships.Select(m => (m.Issuer, m.Subject, m.TenantId)).Distinct().Count() != doc.Memberships.Length)
            throw new InvalidDataException("Invalid lab fixture.");
        var tenants = doc.Tenants.ToDictionary(t => t.Id);
        if (doc.Memberships.Any(m => !tenants.ContainsKey(m.TenantId))) throw new InvalidDataException("Invalid lab fixture.");
        return doc.Memberships.Where(m => m.Issuer == identity.Issuer && m.Subject == identity.Subject)
            .Select(m => new TenantLink(new(new TenantId(m.TenantId), tenants[m.TenantId].Name, tenants[m.TenantId].Status),
                new(m.Id, new(m.TenantId), identity, m.Status, m.AuthorizationVersion))).ToArray();
    }
}

internal sealed class UnavailableTenantStore : ITenantMembershipStore
{
    public ValueTask<IReadOnlyList<TenantLink>> ListAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken) =>
        ValueTask.FromException<IReadOnlyList<TenantLink>>(new InvalidOperationException("Tenant lab disabled."));
}

