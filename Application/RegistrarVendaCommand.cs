using curitibano.microservico.junina.Domain.Entity;
using MediatR;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaCommand : IRequest<IReadOnlyList<Venda>>
{
    public int FormaId { get; set; }
    public List<RegistrarVendaItemCommand>? Itens { get; set; }
}

public sealed class RegistrarVendaItemCommand
{
    public int ItemId { get; set; }
    public int Quantidade { get; set; }
}
