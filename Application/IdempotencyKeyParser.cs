namespace curitibano.microservico.junina.Application;

public static class IdempotencyKeyParser
{
    public static bool TryParse(string? value, out Guid idempotencyKey)
    {
        if (Guid.TryParse(value, out idempotencyKey) && idempotencyKey != Guid.Empty)
        {
            return true;
        }

        idempotencyKey = Guid.Empty;
        return false;
    }
}
