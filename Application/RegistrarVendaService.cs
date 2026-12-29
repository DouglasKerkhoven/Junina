using curitibano.microservico.junina.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using curitibano.microservico.junina.Domain.Entity;
using curitibano.microservico.junina.Infra;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace curitibano.microservico.junina.Application;

public sealed class RegistrarVendaService
{
    private const int MaxTentativasRecuperacao = 4;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly JuninaDbContext _context;

    public RegistrarVendaService(JuninaDbContext context)
    {
        _context = context;
    }

    // Preserva o fluxo do endpoint legado, que ainda não recebe chave idempotente.
    public async Task<IReadOnlyList<Venda>> RegistrarAsync(
        RegistrarVendaCommand request,
        CancellationToken cancellationToken = default)
    {
        ValidarEntrada(request);
        var resultado = await RegistrarNaTransacaoAsync(request, null, null, cancellationToken);
        return resultado.Vendas;
    }

    public async Task<RegistrarVendaResult> RegistrarIdempotenteAsync(
        RegistrarVendaCommand request,
        Guid idempotencyKey,
        AuthenticatedIdentity identity,
        CancellationToken cancellationToken = default)
    {
        ValidarEntrada(request);
        if (idempotencyKey == Guid.Empty)
        {
            throw new VendaException(StatusCodes.Status400BadRequest, "O cabeçalho Idempotency-Key deve conter um UUID não vazio.");
        }

        var requestHash = CalcularHash(request, identity);
        for (var tentativa = 0; tentativa < MaxTentativasRecuperacao; tentativa++)
        {
            try
            {
                return await RegistrarNaTransacaoAsync(request, idempotencyKey, requestHash, cancellationToken);
            }
            catch (SqliteException exception) when (IsBusyOrUniqueKey(exception))
            {
                _context.ChangeTracker.Clear();

                var registro = await _context.IdempotencyRecords
                    .AsNoTracking()
                    .SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

                if (registro is not null)
                {
                    return ReproduzirResposta(registro, requestHash);
                }

                if (tentativa + 1 == MaxTentativasRecuperacao)
                {
                    throw new VendaException(
                        StatusCodes.Status503ServiceUnavailable,
                        "A operação ainda está ocupada e seu resultado é incerto. Reenvie a mesma venda com a mesma Idempotency-Key.");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(40 * (tentativa + 1)), cancellationToken);
            }
        }

        throw new VendaException(StatusCodes.Status503ServiceUnavailable, "Não foi possível concluir a venda. Reenvie a mesma chave.");
    }

    private async Task<RegistrarVendaResult> RegistrarNaTransacaoAsync(
        RegistrarVendaCommand request,
        Guid? idempotencyKey,
        string? requestHash,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            IdempotencyRecord? idempotencyRecord = null;
            if (idempotencyKey is Guid key)
            {
                idempotencyRecord = await _context.IdempotencyRecords
                    .AsNoTracking()
                    .SingleOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);

                if (idempotencyRecord is not null)
                {
                    return ReproduzirResposta(idempotencyRecord, requestHash!);
                }

                idempotencyRecord = new IdempotencyRecord
                {
                    IdempotencyKey = key,
                    RequestHash = requestHash!,
                    ResponseBody = string.Empty,
                    ResponseStatusCode = 0,
                    CreatedAtUtc = DateTime.UtcNow
                };
                _context.IdempotencyRecords.Add(idempotencyRecord);

                // Reserva a chave sob o índice UNIQUE. A row permanece invisível até o commit
                // e será revertida junto com estoque/vendas caso qualquer etapa falhe.
                await _context.SaveChangesAsync(cancellationToken);
            }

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
                if (!item.Ativo)
                {
                    throw new VendaException(StatusCodes.Status409Conflict, $"O item {item.Id} está desativado e não pode ser vendido.");
                }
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
                    .Where(x => x.Id == linha.ItemId && x.Ativo && x.Quantidade >= linha.Quantidade)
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

            var responseBody = JsonSerializer.Serialize(vendas, JsonOptions);
            const int responseStatusCode = StatusCodes.Status200OK;
            if (idempotencyRecord is not null)
            {
                idempotencyRecord.ResponseBody = responseBody;
                idempotencyRecord.ResponseStatusCode = responseStatusCode;
                await _context.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            _context.ChangeTracker.Clear();

            return new RegistrarVendaResult(responseBody, responseStatusCode, vendas, false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private static RegistrarVendaResult ReproduzirResposta(IdempotencyRecord record, string requestHash)
    {
        var savedHash = Encoding.ASCII.GetBytes(record.RequestHash);
        var currentHash = Encoding.ASCII.GetBytes(requestHash);
        if (savedHash.Length != currentHash.Length || !CryptographicOperations.FixedTimeEquals(savedHash, currentHash))
        {
            throw new VendaException(StatusCodes.Status409Conflict,
                "Esta Idempotency-Key já foi utilizada com outra venda.");
        }

        if (record.ResponseStatusCode == 0 || string.IsNullOrEmpty(record.ResponseBody))
        {
            throw new VendaException(StatusCodes.Status503ServiceUnavailable,
                "A operação idempotente ainda não possui uma resposta concluída. Reenvie a mesma chave.");
        }

        return new RegistrarVendaResult(record.ResponseBody, record.ResponseStatusCode, Array.Empty<Venda>(), true);
    }

    private static bool IsBusyOrUniqueKey(SqliteException exception)
        => exception.SqliteErrorCode is 5 or 6
            || exception.SqliteExtendedErrorCode is 1555 or 2067;

    private static string CalcularHash(RegistrarVendaCommand request, AuthenticatedIdentity identity)
    {
        var canonical = new CanonicalVendaRequest(
            request.FormaId,
            request.Itens!
                .OrderBy(x => x.ItemId)
                .Select(x => new CanonicalVendaItem(x.ItemId, x.Quantidade))
                .ToArray());
        // Existing unbound hashes cannot match this version and require manual reconciliation.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { version = 2, identity.Issuer, identity.Subject, sale = canonical }, JsonOptions);
        return Convert.ToHexString(SHA256.HashData(bytes));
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

    private sealed record CanonicalVendaRequest(int FormaId, IReadOnlyList<CanonicalVendaItem> Itens);
    private sealed record CanonicalVendaItem(int ItemId, int Quantidade);
}
