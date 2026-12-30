using curitibano.microservico.junina.Security;
using Junina.SecurityAudit;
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
    private readonly RequestAudit? _audit;

    public ItemController(ItemRepository itemRepository, IMediator mediator, RequestAudit? audit = null)
    {
        _itemRepository = itemRepository;
        _mediator = mediator;
        _audit = audit;
    }

    [HttpPost("")]
    [Authorize(Policy = PermissionCatalog.ItemsCreate)]
    public async Task<ActionResult> PostAdicionarItem(AdicionarItemCommand command)
    {
        try
        {
            var resultado = await _mediator.Send(command);
            _audit?.Write(SecurityAuditEventType.ItemCreated, resultado.Id);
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
        var result = await _itemRepository.DesativarComResultado(id);
        if (result == ItemDeactivationResult.Deactivated) _audit?.Write(SecurityAuditEventType.ItemDeactivated, id);
        return result != ItemDeactivationResult.Missing ? Ok("Item desativado com sucesso") : NotFound(new { error = $"Item {id} não foi encontrado." });
    }

    [HttpPatch("id/{id}")]
    [Authorize(Policy = PermissionCatalog.ItemsUpdate)]
    public async Task<ActionResult> PatchItemPorId(int id, AtualizarItemCommand command, CancellationToken cancellationToken)
    {
        if (id <= 0 || (command.Id != 0 && command.Id != id))
            return BadRequest(new { error = "O identificador da rota deve corresponder ao item." });
        command.Id = id;
        try
        {
            var resultado = await _mediator.Send(command, cancellationToken);
            _audit?.Write(SecurityAuditEventType.ItemUpdated, resultado.Id);
            return Ok("Item atualizado");
        }
        catch (KeyNotFoundException)
        {
            return NotFound(new { error = "Item não encontrado ou desativado." });
        }
    }

    [HttpPatch("baixa")]
    [Authorize(Policy = PermissionCatalog.SalesCreate)]
    public async Task<ActionResult> PatchBaixarItemPorId(BaixarItemCommand command)
    {
        try
        {
            var resultado = await _mediator.Send(command);
            _audit?.Write(SecurityAuditEventType.StockDebited, command.ItemId);
            _audit?.Write(SecurityAuditEventType.SaleCreated);
            return Ok(resultado);
        }
        catch (VendaException exception)
        {
            if (exception.StatusCode is >= 400 and < 500)
                _audit?.Write(SecurityAuditEventType.SaleRejected, reason: exception.StatusCode switch
                { 404 => AuditReason.NotFound, 409 => AuditReason.Conflict, _ => AuditReason.InvalidRequest });
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }
}
