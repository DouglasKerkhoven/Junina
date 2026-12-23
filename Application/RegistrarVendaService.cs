using curitibano.microservico.junina.Domain.Entity;
using curitibano.microservico.junina.Infra;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaService
{
    private readonly JuninaDbContext _context;

    public RegistrarVendaService(JuninaDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<Venda>> RegistrarAsync(
        RegistrarVendaCommand request,
        CancellationToken cancellationToken = default)
    {
        ValidarEntrada(request);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var linhas = request.Itens!;
            var ids = linhas.Select(x => x.ItemId).ToArray();
            var itens = await _context.Itens
                .AsNoTracking()
                .Where(x => ids.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, cancellationToken);

            if (itens.Count != ids.Length)
            {
                var idAusente = ids.First(id => !itens.ContainsKey(id));
                throw new VendaException(StatusCodes.Status404NotFound, $"Item {idAusente} não foi encontrado.");
            }

            foreach (var linha in linhas)
            {
                var item = itens[linha.ItemId];
                if (item.Valor < 0)
                {
                    throw new VendaException(StatusCodes.Status400BadRequest,
                        $"O item {item.Id} possui preço inválido.");
                }

                if (item.Quantidade < linha.Quantidade)
                {
                    throw new VendaException(StatusCodes.Status409Conflict,
                        $"Estoque insuficiente para o item {item.Id}.");
                }
            }

            foreach (var linha in linhas.OrderBy(x => x.ItemId))
            {
                var afetadas = await _context.Itens
                    .Where(x => x.Id == linha.ItemId && x.Quantidade >= linha.Quantidade)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(x => x.Quantidade, x => x.Quantidade - linha.Quantidade),
                        cancellationToken);

                if (afetadas != 1)
                {
                    throw new VendaException(StatusCodes.Status409Conflict,
                        $"O estoque do item {linha.ItemId} foi alterado ou é insuficiente.");
                }
            }

            var agora = DateTime.UtcNow;
            var vendas = linhas.Select(linha => new Venda
            {
                ItemId = linha.ItemId,
                DataVenda = agora,
                Quantidade = linha.Quantidade,
                ValorTotal = itens[linha.ItemId].Valor * linha.Quantidade,
                FormaId = request.FormaId
            }).ToList();

            await _context.Venda.AddRangeAsync(vendas, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _context.ChangeTracker.Clear();

            return vendas;
        }
        catch (VendaException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is 5 or 6)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new VendaException(StatusCodes.Status409Conflict,
                "A venda conflitou com outra operação de estoque. Tente novamente.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static void ValidarEntrada(RegistrarVendaCommand request)
    {
        if (!Enum.IsDefined(typeof(FormaPagamento), request.FormaId))
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "A forma de pagamento é inválida.");
        }

        if (request.Itens is null || request.Itens.Count == 0)
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "A venda deve conter ao menos um item.");
        }

        if (request.Itens.Any(x => x.ItemId <= 0))
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "Todos os ItemId devem ser positivos.");
        }

        if (request.Itens.Any(x => x.Quantidade <= 0))
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "A quantidade de cada item deve ser maior que zero.");
        }

        if (request.Itens.Select(x => x.ItemId).Distinct().Count() != request.Itens.Count)
        {
            throw new VendaException(StatusCodes.Status400BadRequest,
                "A lista contém ItemId duplicado. Consolide a quantidade em uma única linha.");
        }
    }
}
