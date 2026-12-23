using curitibano.microservico.junina.Application;
using curitibano.microservico.junina.Domain.Entity;
using curitibano.microservico.junina.Infra;
using curitibano.microservico.junina.Infra.Repository;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace curitibano.microservico.junina.Tests;

public sealed class InventoryAndSalesCharacterizationTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private JuninaDbContext _context = null!;
    private ItemRepository _items = null!;
    private VendaRepository _sales = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<JuninaDbContext>()
            .UseSqlite(_connection)
            .Options;
        _context = new JuninaDbContext(options);
        await _context.Database.EnsureCreatedAsync();
        _items = new ItemRepository(_context);
        _sales = new VendaRepository(_context);
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task CadastroItem_PersisteDescricaoPrecoEQuantidade()
    {
        await _items.Adicionar(new Item { Descricao = "Milho", Valor = 8.50m, Quantidade = 12 });
        var item = Assert.Single(await _items.ObterTodos());
        Assert.Equal("Milho", item.Descricao);
        Assert.Equal(8.50m, item.Valor);
        Assert.Equal(12, item.Quantidade);
    }

    [Fact]
    public async Task EdicaoItem_PersisteAlteracoes()
    {
        var item = await CriarItem("Pamonha", 10m, 4);
        var handler = new AtualizarItemCommandHandler(_items);
        await handler.Handle(new AtualizarItemCommand
        {
            Id = item.Id, Descricao = "Pamonha doce", Valor = 11m, Quantidade = 5
        }, CancellationToken.None);
        var stored = await _items.ObterPorId(item.Id);
        Assert.NotNull(stored);
        Assert.Equal("Pamonha doce", stored.Descricao);
        Assert.Equal(11m, stored.Valor);
        Assert.Equal(5, stored.Quantidade);
    }

    [Fact]
    public async Task ConsultaEstoque_RetornaItensPersistidos()
    {
        await CriarItem("Quentão", 7m, 9);
        await CriarItem("Canjica", 6m, 3);
        var stock = await _items.ObterTodos();
        Assert.Equal(2, stock.Count);
        Assert.Contains(stock, item => item.Descricao == "Quentão" && item.Quantidade == 9);
        Assert.Contains(stock, item => item.Descricao == "Canjica" && item.Quantidade == 3);
    }

    [Fact]
    public async Task BaixaEstoque_ReduzQuantidadeSolicitada()
    {
        var item = await CriarItem("Cuscuz", 5m, 8);
        var handler = new BaixarItemCommandHandler(new RegistrarVendaService(_context), _items);
        await handler.Handle(new BaixarItemCommand { ItemId = item.Id, QtdVendida = 3, FormaId = 1 }, CancellationToken.None);
        Assert.Equal(5, (await _items.ObterPorId(item.Id))!.Quantidade);
    }

    [Fact]
    public async Task RegistroVenda_GravaVendaEFormaDePagamento()
    {
        var item = await CriarItem("Milho cozido", 4m, 6);
        var handler = new BaixarItemCommandHandler(new RegistrarVendaService(_context), _items);
        await handler.Handle(new BaixarItemCommand { ItemId = item.Id, QtdVendida = 2, FormaId = 2 }, CancellationToken.None);
        var sale = Assert.Single(await _sales.ObterTodos());
        Assert.Equal(item.Id, sale.ItemId);
        Assert.Equal(2, sale.Quantidade);
        Assert.Equal(8m, sale.ValorTotal);
        Assert.Equal(2, sale.FormaId);
    }

    [Fact]
    public async Task RelatorioVendas_FiltraPeloIntervaloDeDatas()
    {
        var item = await CriarItem("Paçoca", 2m, 20);
        await _sales.Adicionar(new Venda { ItemId = item.Id, DataVenda = new DateTime(2025, 6, 10, 12, 0, 0), Quantidade = 2, ValorTotal = 4m, FormaId = 1 });
        await _sales.Adicionar(new Venda { ItemId = item.Id, DataVenda = new DateTime(2025, 6, 20, 12, 0, 0), Quantidade = 1, ValorTotal = 2m, FormaId = 2 });
        var report = await _sales.ObterTodosPorData(new DateTime(2025, 6, 1), new DateTime(2025, 6, 15));
        var sale = Assert.Single(report);
        Assert.Equal(4m, sale.ValorTotal);
    }

    [Fact]
    public async Task RegistrarVenda_IndividualCalculaValorNoBackendEPersistePagamento()
    {
        var item = await CriarItem("Milho", 4.25m, 5);
        var sales = new RegistrarVendaService(_context);
        var result = await sales.RegistrarAsync(Command(3, (item.Id, 2)));
        var sale = Assert.Single(result);
        Assert.Equal(8.5m, sale.ValorTotal);
        Assert.Equal(3, sale.FormaId);
        Assert.Equal(3, (await _items.ObterPorId(item.Id))!.Quantidade);
        Assert.Equal(3, Assert.Single(await _sales.ObterTodos()).FormaId);
    }

    [Fact]
    public async Task RegistrarVenda_MultiplosItensPersisteTudoNaMesmaOperacao()
    {
        var first = await CriarItem("Milho", 4m, 5);
        var second = await CriarItem("Pamonha", 7m, 4);
        var result = await new RegistrarVendaService(_context).RegistrarAsync(Command(1, (first.Id, 2), (second.Id, 1)));
        Assert.Equal(2, result.Count);
        Assert.Equal(3, (await _items.ObterPorId(first.Id))!.Quantidade);
        Assert.Equal(3, (await _items.ObterPorId(second.Id))!.Quantidade);
        Assert.Equal(new[] { 8m, 7m }, result.OrderBy(x => x.ItemId).Select(x => x.ValorTotal).ToArray());
        Assert.All(result, x => Assert.Equal(1, x.FormaId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(5)]
    public async Task RegistrarVenda_RejeitaFormaPagamentoInvalida(int payment)
    {
        var item = await CriarItem("Milho", 4m, 5);
        await Assert.ThrowsAsync<VendaException>(() => new RegistrarVendaService(_context).RegistrarAsync(Command(payment, (item.Id, 1))));
        Assert.Equal(5, (await _items.ObterPorId(item.Id))!.Quantidade);
        Assert.Empty(await _sales.ObterTodos());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public async Task RegistrarVenda_RejeitaQuantidadeNaoPositiva(int quantity)
    {
        var item = await CriarItem("Milho", 4m, 5);
        await Assert.ThrowsAsync<VendaException>(() => new RegistrarVendaService(_context).RegistrarAsync(Command(1, (item.Id, quantity))));
        Assert.Equal(5, (await _items.ObterPorId(item.Id))!.Quantidade);
        Assert.Empty(await _sales.ObterTodos());
    }

    [Fact]
    public async Task RegistrarVenda_RejeitaEstoqueInsuficiente()
    {
        var item = await CriarItem("Milho", 4m, 1);
        var error = await Assert.ThrowsAsync<VendaException>(() =>
            new RegistrarVendaService(_context).RegistrarAsync(Command(1, (item.Id, 2))));
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(1, (await _items.ObterPorId(item.Id))!.Quantidade);
        Assert.Empty(await _sales.ObterTodos());
    }

    [Fact]
    public async Task RegistrarVenda_RejeitaItemInexistente()
    {
        var error = await Assert.ThrowsAsync<VendaException>(() =>
            new RegistrarVendaService(_context).RegistrarAsync(Command(1, (987654, 1))));
        Assert.Equal(404, error.StatusCode);
        Assert.Empty(await _sales.ObterTodos());
    }

    [Fact]
    public async Task RegistrarVenda_RejeitaItemDuplicadoNaCesta()
    {
        var item = await CriarItem("Milho", 4m, 5);
        var error = await Assert.ThrowsAsync<VendaException>(() =>
            new RegistrarVendaService(_context).RegistrarAsync(Command(1, (item.Id, 1), (item.Id, 2))));
        Assert.Equal(400, error.StatusCode);
        Assert.Equal(5, (await _items.ObterPorId(item.Id))!.Quantidade);
    }

    [Fact]
    public async Task RegistrarVenda_RollbackNaoDeixaEstoqueParcialSeUmaAtualizacaoFalhar()
    {
        var first = await CriarItem("Milho", 4m, 5);
        var second = await CriarItem("Pamonha", 7m, 5);
        await _context.Database.ExecuteSqlRawAsync($"""
            CREATE TRIGGER FailSecondInventoryUpdate
            BEFORE UPDATE OF Quantidade ON Itens
            WHEN OLD.Id = {second.Id}
            BEGIN
                SELECT RAISE(ABORT, 'forced test failure');
            END;
            """);

        await Assert.ThrowsAsync<SqliteException>(() =>
            new RegistrarVendaService(_context).RegistrarAsync(Command(1, (first.Id, 2), (second.Id, 1))));

        Assert.Equal(5, (await _items.ObterPorId(first.Id))!.Quantidade);
        Assert.Equal(5, (await _items.ObterPorId(second.Id))!.Quantidade);
        Assert.Empty(await _sales.ObterTodos());
    }

    [Fact]
    public async Task RegistrarVenda_FalhaNaCestaNaoGravaVendasParciais()
    {
        var first = await CriarItem("Milho", 4m, 5);
        var second = await CriarItem("Pamonha", 7m, 1);
        await Assert.ThrowsAsync<VendaException>(() =>
            new RegistrarVendaService(_context).RegistrarAsync(Command(1, (first.Id, 2), (second.Id, 2))));
        Assert.Empty(await _sales.ObterTodos());
    }

    [Fact]
    public async Task RegistrarVenda_FalhaNaCestaNaoReduzEstoqueParcialmente()
    {
        var first = await CriarItem("Milho", 4m, 5);
        var second = await CriarItem("Pamonha", 7m, 1);
        await Assert.ThrowsAsync<VendaException>(() =>
            new RegistrarVendaService(_context).RegistrarAsync(Command(1, (first.Id, 2), (second.Id, 2))));
        Assert.Equal(5, (await _items.ObterPorId(first.Id))!.Quantidade);
        Assert.Equal(1, (await _items.ObterPorId(second.Id))!.Quantidade);
    }

    [Fact]
    public async Task RegistrarVenda_AtualizacaoCondicionalProtegeContraConcorrenciaSQLite()
    {
        var path = Path.Combine(Path.GetTempPath(), $"junina-sales-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<JuninaDbContext>()
                .UseSqlite($"Data Source={path};Default Timeout=10")
                .Options;
            int itemId;
            await using (var seed = new JuninaDbContext(options))
            {
                await seed.Database.EnsureCreatedAsync();
                var item = new Item { Descricao = "Milho", Valor = 4m, Quantidade = 5 };
                seed.Itens.Add(item);
                await seed.SaveChangesAsync();
                itemId = item.Id;
            }

            async Task<bool> TrySell()
            {
                await using var context = new JuninaDbContext(options);
                try
                {
                    await new RegistrarVendaService(context).RegistrarAsync(Command(1, (itemId, 3)));
                    return true;
                }
                catch (VendaException exception) when (exception.StatusCode == 409)
                {
                    return false;
                }
            }

            var outcomes = await Task.WhenAll(Task.Run(TrySell), Task.Run(TrySell));
            Assert.Single(outcomes.Where(x => x));
            await using var verify = new JuninaDbContext(options);
            Assert.Equal(2, (await verify.Itens.SingleAsync(x => x.Id == itemId)).Quantidade);
            Assert.Single(await verify.Venda.ToListAsync());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + "-wal")) File.Delete(path + "-wal");
            if (File.Exists(path + "-shm")) File.Delete(path + "-shm");
        }
    }

    private static RegistrarVendaCommand Command(int payment, params (int ItemId, int Quantity)[] lines)
        => new()
        {
            FormaId = payment,
            Itens = lines.Select(x => new RegistrarVendaItemCommand { ItemId = x.ItemId, Quantidade = x.Quantity }).ToList()
        };

    private async Task<Item> CriarItem(string description, decimal price, int quantity)
    {
        var item = new Item { Descricao = description, Valor = price, Quantidade = quantity };
        await _items.Adicionar(item);
        return item;
    }
}
