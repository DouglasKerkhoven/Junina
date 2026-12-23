using curitibano.microservico.junina.Domain.Entity;
using MediatR;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaCommandHandler : IRequestHandler<RegistrarVendaCommand, IReadOnlyList<Venda>>
{
    private readonly RegistrarVendaService _service;

    public RegistrarVendaCommandHandler(RegistrarVendaService service)
    {
        _service = service;
    }

    public Task<IReadOnlyList<Venda>> Handle(RegistrarVendaCommand request, CancellationToken cancellationToken)
        => _service.RegistrarAsync(request, cancellationToken);
}
