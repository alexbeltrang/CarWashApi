using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Carwash.API.DTOs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Carwash.API.Services;

public sealed class PrintAgentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    PrintAgentCredentialService credentials) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "PrintAgent";
    public const string PolicyName = "PrintAgentOnly";
    public const string AgentIdClaim = "print_agent_id";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers.Authorization.Count != 1
            || !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization[0], out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(header.Parameter))
            return AuthenticateResult.NoResult();

        var id = await credentials.ValidateAsync(header.Parameter, Context.RequestAborted);
        if (id is null) return AuthenticateResult.Fail("Agente de impresion no autorizado.");
        Response.Headers.CacheControl = "no-store";
        var identity = new ClaimsIdentity([new Claim(AgentIdClaim, id)], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status401Unauthorized, "PRINT_AGENT_REQUIRED");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status403Forbidden, "PRINT_AGENT_FORBIDDEN");

    private Task WriteProblemAsync(int status, string code)
    {
        Response.StatusCode = status;
        Response.Headers.CacheControl = "no-store";
        Response.Headers.WWWAuthenticate = "Bearer";
        var problem = new ProblemDetails { Status = status, Title = "El agente de impresion no esta autorizado.", Instance = Request.Path };
        problem.Extensions["code"] = code;
        return Response.WriteAsJsonAsync(problem, (JsonSerializerOptions?)null, "application/problem+json", Context.RequestAborted);
    }
}
