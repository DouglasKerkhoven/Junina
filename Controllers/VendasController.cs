using curitibano.microservico.junina.Security;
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

    public VendasController(VendaRepository vendaRepository, IMediator mediator)
    {
        _vendaRepository = vendaRepository;
        _mediator = mediator;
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
            return BadRequest(new { error = "O cabeçalho Idempotency-Key deve conter um UUID não vazio." });
        }

        command.IdempotencyKey = parsedKey;
        try
        {
            var result = await _mediator.Send(command, cancellationToken);
            return new ContentResult
            {
                Content = result.ResponseBody,
                ContentType = "application/json; charset=utf-8",
                StatusCode = result.ResponseStatusCode
            };
        }
        catch (VendaException exception)
        {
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
