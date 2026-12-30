namespace Junina.TenantPersistence;

// The host supplies this scope after authenticating and resolving membership.
public enum TenantPersistenceSignal { OwnershipDenied, IntegrityFailed, SessionFailed }
public interface ITenantPersistenceAudit { void Record(TenantPersistenceSignal signal); }
public interface ITenantOperationScope { Guid TenantId { get; } }
public interface ITenantRow { Guid TenantId { get; set; } }
public interface ILabRow : ITenantRow { Guid Id { get; set; } }

public sealed class LabTenant : ITenantRow { public Guid TenantId { get; set; } public string Name { get; set; } = ""; }
public sealed class Company : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public string Name { get; set; } = ""; }
public sealed class Establishment : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public string Name { get; set; } = ""; }
public sealed class Product : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public string Sku { get; set; } = ""; }
public sealed class Stock : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public Guid EstablishmentId { get; set; } public Guid ProductId { get; set; } public int Quantity { get; set; } }
public sealed class LabEvent : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public Guid EstablishmentId { get; set; } public string Name { get; set; } = ""; }
public sealed class Sale : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public Guid EstablishmentId { get; set; } public Guid? EventId { get; set; } }
public sealed class SaleItem : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public Guid SaleId { get; set; } public Guid ProductId { get; set; } public int Quantity { get; set; } }
public sealed class Payment : ILabRow { public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; } public Guid SaleId { get; set; } public decimal Amount { get; set; } }
public sealed class LabIdempotency : ILabRow
{
    public Guid TenantId { get; set; } public Guid Id { get; set; } public Guid CompanyId { get; set; }
    public Guid EstablishmentId { get; set; } public Guid OwnerId { get; set; } public Guid DeviceScope { get; set; }
    public Guid Key { get; set; } public string Operation { get; set; } = ""; public string PayloadHash { get; set; } = "";
    public string Result { get; set; } = "";
}
public static class LabIds { public static Guid New() => Guid.CreateVersion7(); }
