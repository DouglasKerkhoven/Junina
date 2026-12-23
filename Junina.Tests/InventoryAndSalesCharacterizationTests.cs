using curitibano.microservico.junina.Application;
using curitibano.microservico.junina.Domain.Entity;
using curitibano.microservico.junina.Infra;
using curitibano.microservico.junina.Infra.Repository;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

        var stored = await _items.ObterTodos();

        var item = Assert.Single(stored);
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
            Id = item.Id,
            Descricao = "Pamonha doce",
            Valor = 11m,
            Quantidade = 5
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
        var handler = new BaixarItemCommandHandler(_items, _sales);

        await handler.Handle(new BaixarItemCommand
        {
            ItemId = item.Id,
            QtdVendida = 3,
            FormaId = 1
        }, CancellationToken.None);

        var stored = await _items.ObterPorId(item.Id);
        Assert.NotNull(stored);
        Assert.Equal(5, stored.Quantidade);
    }

    [Fact]
    public async Task RegistroVenda_GravaVendaEFormaDePagamento()
    {
        var item = await CriarItem("Milho cozido", 4m, 6);
        var handler = new BaixarItemCommandHandler(_items, _sales);

        await handler.Handle(new BaixarItemCommand
        {
            ItemId = item.Id,
            QtdVendida = 2,
            FormaId = 2
        }, CancellationToken.None);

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
        await _sales.Adicionar(new Venda
        {
            ItemId = item.Id,
            DataVenda = new DateTime(2025, 6, 10, 12, 0, 0),
            Quantidade = 2,
            ValorTotal = 4m,
            FormaId = 1
        });
        await _sales.Adicionar(new Venda
        {
            ItemId = item.Id,
            DataVenda = new DateTime(2025, 6, 20, 12, 0, 0),
            Quantidade = 1,
            ValorTotal = 2m,
            FormaId = 2
        });

        var report = await _sales.ObterTodosPorData(
            new DateTime(2025, 6, 1),
            new DateTime(2025, 6, 15));

        var sale = Assert.Single(report);
        Assert.Equal(4m, sale.ValorTotal);
    }

    private async Task<Item> CriarItem(string description, decimal price, int quantity)
    {
        var item = new Item { Descricao = description, Valor = price, Quantidade = quantity };
        await _items.Adicionar(item);
        return item;
    }
}
