using System.Security.Claims;
using Carwash.API.DTOs;
using Carwash.API.Services;
using Carwash.Printing.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carwash.API.Controllers;

[ApiController]
[Route("api/print-agent")]
[Authorize(Policy = PrintAgentAuthenticationHandler.PolicyName)]
public sealed class PrintAgentController(PrintAgentQueueService queue) : ControllerBase
{
    [HttpPost("session")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> StartSession(AgentSessionRequest request, CancellationToken cancellationToken) =>
        Execute(async agentId =>
        {
            await queue.StartSessionAsync(agentId, request.SessionId, cancellationToken);
            return NoContent();
        });

    [HttpPost("jobs/claim")]
    [ProducesResponseType(typeof(ClaimedPrintJobDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Claim(ClaimPrintJobRequest request, CancellationToken cancellationToken) =>
        Execute(async agentId =>
        {
            var job = await queue.ClaimAsync(agentId, request, cancellationToken);
            return job is null ? NoContent() : Ok(job);
        });

    [HttpPost("jobs/{solicitudId:guid}/result")]
    [ProducesResponseType(typeof(ImpresionComprobanteDto), StatusCodes.Status200OK)]
    public Task<IActionResult> Report(Guid solicitudId, ReportPrintResultRequest request, CancellationToken cancellationToken) =>
        Execute(async agentId => Ok(await queue.ReportAsync(agentId, solicitudId, request, cancellationToken)));

    private async Task<IActionResult> Execute(Func<Guid, Task<IActionResult>> action)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(User.FindFirstValue(PrintAgentAuthenticationHandler.AgentIdClaim), out var agentId))
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Agente de impresion no autorizado.");
        try { return await action(agentId); }
        catch (PrintAgentQueueException error)
        {
            var problem = new ProblemDetails { Status = error.Status, Title = "No se pudo procesar el trabajo de impresion." };
            problem.Extensions["code"] = error.Code;
            return new ObjectResult(problem) { StatusCode = error.Status, ContentTypes = { "application/problem+json" } };
        }
    }
}
