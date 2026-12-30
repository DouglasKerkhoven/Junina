using curitibano.microservico.junina.Domain.Entity;
using curitibano.microservico.junina.Infra.Repository;
using MediatR;

namespace curitibano.microservico.junina.Application;

public class BaixarItemCommand : IRequest<Item>
{
    public int ItemId { get; set; }
    public int QtdVendida { get; set; }
    public int FormaId { get; set; }
}

public class BaixarItemCommandHandler : IRequestHandler<BaixarItemCommand, Item>
{
    private readonly RegistrarVendaService _registrarVenda;
    private readonly ItemRepository _itemRepository;

    public BaixarItemCommandHandler(RegistrarVendaService registrarVenda, ItemRepository itemRepository)
    {
        _registrarVenda = registrarVenda;
        _itemRepository = itemRepository;
    }

    public async Task<Item> Handle(BaixarItemCommand request, CancellationToken cancellationToken)
    {
        await _registrarVenda.RegistrarAsync(new RegistrarVendaCommand
        {
            FormaId = request.FormaId,
            Itens = new List<RegistrarVendaItemCommand>
            {
                new() { ItemId = request.ItemId, Quantidade = request.QtdVendida }
            }
        }, cancellationToken);

        return await _itemRepository.ObterPorId(request.ItemId)
            ?? throw new VendaException(StatusCodes.Status404NotFound, $"Item {request.ItemId} não foi encontrado.");
    }
}
