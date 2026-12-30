using System.Text.Json.Serialization;
using curitibano.microservico.junina.Domain.Entity;
using MediatR;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaCommand : IRequest<RegistrarVendaResult>
{
    public int FormaId { get; set; }
    public List<RegistrarVendaItemCommand>? Itens { get; set; }

    [JsonIgnore]
    public Guid? IdempotencyKey { get; set; }
}

public sealed class RegistrarVendaItemCommand
{
    public int ItemId { get; set; }
    public int Quantidade { get; set; }
}

public sealed record RegistrarVendaResult(
    string ResponseBody,
    int ResponseStatusCode,
    IReadOnlyList<Venda> Vendas,
    bool Replayed);
