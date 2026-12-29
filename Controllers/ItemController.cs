using curitibano.microservico.junina.Security;
using Microsoft.AspNetCore.Authorization;
using curitibano.microservico.junina.Application;
using curitibano.microservico.junina.Infra.Repository;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace curitibano.microservico.junina.Controllers;

[Route("api/item")]
[ApiController]
public class ItemController : ControllerBase
{
    private readonly ItemRepository _itemRepository;
    private readonly IMediator _mediator;

    public ItemController(ItemRepository itemRepository, IMediator mediator)
    {
        _itemRepository = itemRepository;
        _mediator = mediator;
    }

    [HttpPost("")]
    [Authorize(Policy = PermissionCatalog.ItemsCreate)]
    public async Task<ActionResult> PostAdicionarItem(AdicionarItemCommand command)
    {
        try
        {
            var resultado = await _mediator.Send(command);
            return Ok(resultado);
        }
        catch (Exception)
        {
            return BadRequest("Erro ao Inserir item");
        }
    }

    [HttpGet("")]
    [Authorize(Policy = PermissionCatalog.ItemsRead)]
    public async Task<ActionResult> GetItens()
    {
        var resultado = await _itemRepository.ObterTodos();
        return Ok(resultado);
    }

    [HttpGet("id/{id}")]
    [Authorize(Policy = PermissionCatalog.ItemsRead)]
    public async Task<ActionResult> GetItemPorId(int id)
    {
        var resultado = await _itemRepository.ObterPorId(id);
        return resultado is null ? NotFound(new { error = $"Item {id} não foi encontrado." }) : Ok(resultado);
    }

    [HttpDelete("id/{id}")]
    [Authorize(Policy = PermissionCatalog.ItemsDeactivate)]
    public async Task<ActionResult> DeleteItemPorId(int id)
    {
        var desativado = await _itemRepository.Desativar(id);
        return desativado ? Ok("Item desativado com sucesso") : NotFound(new { error = $"Item {id} não foi encontrado." });
    }

    [HttpPatch("id/{id}")]
    [Authorize(Policy = PermissionCatalog.ItemsUpdate)]
    public async Task<ActionResult> PatchItemPorId(AtualizarItemCommand command)
    {
        var resultado = await _mediator.Send(command);
        return Ok("Item atualizado");
    }

    [HttpPatch("baixa")]
    [Authorize(Policy = PermissionCatalog.SalesCreate)]
    public async Task<ActionResult> PatchBaixarItemPorId(BaixarItemCommand command)
    {
        try
        {
            var resultado = await _mediator.Send(command);
            return Ok(resultado);
        }
        catch (VendaException exception)
        {
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }
}
