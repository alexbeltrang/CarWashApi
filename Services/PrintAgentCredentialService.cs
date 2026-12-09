using System.Security.Cryptography;
using System.Text;
using Carwash.API.Context;
using Carwash.API.Modelos;
using Carwash.Printing.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

public sealed class PrintAgentCredentialService(AppDbContext context, TimeProvider clock)
{
    public async Task<(AgenteImpresion Agent, string Token)> CreateAsync(string name, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid().ToString("D");
        var secret = RandomNumberGenerator.GetBytes(32);
        var token = id + "." + Convert.ToBase64String(secret);
        var agent = new AgenteImpresion
        {
            Id = id,
            Nombre = name.Trim(),
            TokenHash = Convert.ToHexString(SHA256.HashData(secret)),
            CreadoEn = clock.GetUtcNow().UtcDateTime
        };
        context.AgentesImpresion.Add(agent);
        await context.SaveChangesAsync(cancellationToken);
        return (agent, token);
    }

    public async Task<IReadOnlyList<PrintAgentDto>> ListAsync(CancellationToken cancellationToken)
    {
        var agents = await context.AgentesImpresion.AsNoTracking().OrderBy(agent => agent.CreadoEn)
            .ThenBy(agent => agent.Id).ToListAsync(cancellationToken);
        return agents.Select(agent => new PrintAgentDto(Guid.Parse(agent.Id), agent.Nombre,
            AsUtc(agent.CreadoEn), agent.UltimaConexionEn is null ? null : AsUtc(agent.UltimaConexionEn.Value),
            agent.RevocadoEn is null ? null : AsUtc(agent.RevocadoEn.Value))).ToArray();
    }

    public async Task<string?> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        var separator = token.IndexOf('.');
        if (separator <= 0 || separator == token.Length - 1
            || !Guid.TryParse(token[..separator], out var agentGuid))
            return null;
        byte[] secret;
        try { secret = Convert.FromBase64String(token[(separator + 1)..]); }
        catch (FormatException) { return null; }
        if (secret.Length != 32) return null;

        var id = agentGuid.ToString("D");
        var agent = await context.AgentesImpresion.AsNoTracking()
            .Where(item => item.Id == id && item.RevocadoEn == null)
            .Select(item => new { item.Id, item.TokenHash })
            .SingleOrDefaultAsync(cancellationToken);
        if (agent is null) return null;
        byte[] expected;
        try { expected = Convert.FromHexString(agent.TokenHash); }
        catch (FormatException) { return null; }
        var actual = SHA256.HashData(secret);
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual)
            ? agent.Id
            : null;
    }

    public async Task<bool> RevokeAsync(Guid id, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        var revoked = await context.AgentesImpresion.Where(agent => agent.Id == key && agent.RevocadoEn == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(agent => agent.RevocadoEn, clock.GetUtcNow().UtcDateTime),
                cancellationToken);
        if (revoked != 0) return true;
        return await context.AgentesImpresion.AsNoTracking().AnyAsync(agent => agent.Id == key, cancellationToken);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        context.AgentesImpresion.AsNoTracking().AnyAsync(agent => agent.Id == id.ToString("D"), cancellationToken);

    public Task TouchAsync(string id, CancellationToken cancellationToken) =>
        context.AgentesImpresion.Where(agent => agent.Id == id && agent.RevocadoEn == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(agent => agent.UltimaConexionEn, clock.GetUtcNow().UtcDateTime),
                cancellationToken);

    private static DateTimeOffset AsUtc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
