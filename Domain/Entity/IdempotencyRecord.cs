namespace curitibano.microservico.junina.Domain.Entity;

public sealed class IdempotencyRecord
{
    public int Id { get; set; }
    public Guid IdempotencyKey { get; set; }
    public string RequestHash { get; set; } = string.Empty;
    public string ResponseBody { get; set; } = string.Empty;
    public int ResponseStatusCode { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
