using curitibano.microservico.junina.Security;
using Junina.SecurityAudit;
using Microsoft.AspNetCore.Authorization;
using curitibano.microservico.junina.Application;
using curitibano.microservico.junina.Infra.Repository;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace curitibano.microservico.junina.Controllers;

[Route("api/vendas")]
[ApiController]
public class VendasController : ControllerBase
{
    private readonly VendaRepository _vendaRepository;
    private readonly IMediator _mediator;
    private readonly RequestAudit? _audit;

    public VendasController(VendaRepository vendaRepository, IMediator mediator, RequestAudit? audit = null)
    {
        _vendaRepository = vendaRepository;
        _mediator = mediator;
        _audit = audit;
    }

    [HttpPost("")]
    [Authorize(Policy = PermissionCatalog.SalesCreate)]
    public async Task<ActionResult> PostRegistrarVenda(
        [FromBody] RegistrarVendaCommand command,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!IdempotencyKeyParser.TryParse(idempotencyKey, out var parsedKey))
        {
            _audit?.Write(SecurityAuditEventType.SaleRejected, reason: AuditReason.InvalidRequest);
            return BadRequest(new { error = "O cabeçalho Idempotency-Key deve conter um UUID não vazio." });
        }

        command.IdempotencyKey = parsedKey;
        try
        {
            var result = await _mediator.Send(command, cancellationToken);
            _audit?.Write(result.Replayed ? SecurityAuditEventType.SaleReplay : SecurityAuditEventType.SaleCreated,
                result.Vendas.FirstOrDefault()?.Id, result.Replayed ? AuditReason.IdempotentReplay : AuditReason.None);
            return new ContentResult
            {
                Content = result.ResponseBody,
                ContentType = "application/json; charset=utf-8",
                StatusCode = result.ResponseStatusCode
            };
        }
        catch (VendaException exception)
        {
            if (exception.StatusCode is >= 400 and < 500)
                _audit?.Write(SecurityAuditEventType.SaleRejected, reason: exception.StatusCode switch
                { 404 => AuditReason.NotFound, 409 => AuditReason.Conflict, _ => AuditReason.InvalidRequest });
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpGet("")]
    [Authorize(Policy = PermissionCatalog.ReportsRead)]
    public async Task<ActionResult> GetItens()
    {
        var resultado = await _vendaRepository.ObterTodos();
        return Ok(resultado);
    }

    [HttpGet("inicio/{inicio}/fim/{fim}")]
    [Authorize(Policy = PermissionCatalog.ReportsRead)]
    public async Task<ActionResult> GetItens(DateTime inicio, DateTime fim)
    {
        var resultado = await _vendaRepository.ObterTodosPorData(inicio, fim);
        return Ok(resultado);
    }
}
