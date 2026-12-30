using curitibano.microservico.junina.Security;
using MediatR;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaCommandHandler : IRequestHandler<RegistrarVendaCommand, RegistrarVendaResult>
{
    private readonly RegistrarVendaService _service;

    private readonly IHttpContextAccessor _http;

    public RegistrarVendaCommandHandler(RegistrarVendaService service, IHttpContextAccessor http)
    {
        _service = service;
        _http = http;
    }

    public Task<RegistrarVendaResult> Handle(RegistrarVendaCommand request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid key)
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "O cabeçalho Idempotency-Key é obrigatório.");
        }

        var identity = _http.HttpContext is { } context ? AuthenticatedIdentity.From(context.User) : null;
        if (identity is null) throw new VendaException(StatusCodes.Status403Forbidden, "Identidade de venda inválida.");
        return _service.RegistrarIdempotenteAsync(request, key, identity, cancellationToken);
    }
}
