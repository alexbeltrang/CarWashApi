using Carwash.API.Services;
using Carwash.Printing.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carwash.API.Controllers;

[ApiController]
[Route("api/ImpresionAgentes")]
[Authorize(AuthenticationSchemes = SessionAuthenticationHandler.SchemeName)]
[Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
public sealed class PrintAgentsController(PrintAgentCredentialService credentials) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PrintAgentDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await credentials.ListAsync(cancellationToken));
    }

    [HttpPost]
    [ProducesResponseType(typeof(PrintAgentEnrollmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreatePrintAgentRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (string.IsNullOrWhiteSpace(request.Nombre) || request.Nombre.Trim().Length > 100)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Nombre de agente no valido.");
        var (agent, token) = await credentials.CreateAsync(request.Nombre, cancellationToken);
        var created = new PrintAgentEnrollmentDto(Guid.Parse(agent.Id), agent.Nombre, token,
            new DateTimeOffset(DateTime.SpecifyKind(agent.CreadoEn, DateTimeKind.Utc)));
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!await credentials.RevokeAsync(id, cancellationToken))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Agente de impresion no encontrado.");
        return NoContent();
    }
}
