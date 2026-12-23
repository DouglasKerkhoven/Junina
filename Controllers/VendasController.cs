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
    public async Task<ActionResult> PostRegistrarVenda(RegistrarVendaCommand command, CancellationToken cancellationToken)
    {
        try
        {
            var vendas = await _mediator.Send(command, cancellationToken);
            return Ok(vendas);
        }
        catch (VendaException exception)
        {
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpGet("")]
    public async Task<ActionResult> GetItens()
    {
        var resultado = await _vendaRepository.ObterTodos();
        return Ok(resultado);
    }

    [HttpGet("inicio/{inicio}/fim/{fim}")]
    public async Task<ActionResult> GetItens(DateTime inicio, DateTime fim)
    {
        var resultado = await _vendaRepository.ObterTodosPorData(inicio, fim);
        return Ok(resultado);
    }
}
