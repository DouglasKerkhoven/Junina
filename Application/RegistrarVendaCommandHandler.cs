using MediatR;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaCommandHandler : IRequestHandler<RegistrarVendaCommand, RegistrarVendaResult>
{
    private readonly RegistrarVendaService _service;

    public RegistrarVendaCommandHandler(RegistrarVendaService service)
    {
        _service = service;
    }

    public Task<RegistrarVendaResult> Handle(RegistrarVendaCommand request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid key)
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "O cabeçalho Idempotency-Key é obrigatório.");
        }

        return _service.RegistrarIdempotenteAsync(request, key, cancellationToken);
    }
}
