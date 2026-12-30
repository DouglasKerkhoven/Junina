namespace curitibano.microservico.junina.Application;

public sealed class VendaException : Exception
{
    public VendaException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}
