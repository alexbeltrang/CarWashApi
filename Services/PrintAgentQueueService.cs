using System.Data;
using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Modelos;
using Carwash.Printing.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

public sealed class PrintAgentQueueService(AppDbContext context, TimeProvider clock)
{
    public async Task StartSessionAsync(Guid agentId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty) throw new PrintAgentQueueException(400, "INVALID_SESSION");
        var agentKey = agentId.ToString("D");
        var sessionKey = sessionId.ToString("D");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var agent = await context.AgentesImpresion.SingleOrDefaultAsync(item => item.Id == agentKey, cancellationToken)
            ?? throw new PrintAgentQueueException(401, "PRINT_AGENT_REQUIRED");
        if (agent.RevocadoEn is not null) throw new PrintAgentQueueException(401, "PRINT_AGENT_REQUIRED");

        if (!string.Equals(agent.SesionActualId, sessionKey, StringComparison.Ordinal))
        {
            var previousSession = agent.SesionActualId;
            if (previousSession is not null)
            {
                await context.ImpresionesComprobante
                    .Where(job => job.AgenteId == agentKey && job.SesionAgenteId == previousSession && job.Estado == "PROCESSING")
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(job => job.Estado, "UNKNOWN")
                        .SetProperty(job => job.ErrorCodigo, "AGENT_RESTARTED")
                        .SetProperty(job => job.ActualizadoEn, clock.GetUtcNow().UtcDateTime), cancellationToken);
            }
            agent.SesionActualId = sessionKey;
        }
        agent.UltimaConexionEn = clock.GetUtcNow().UtcDateTime;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<ClaimedPrintJobDto?> ClaimAsync(Guid agentId, ClaimPrintJobRequest request, CancellationToken cancellationToken)
    {
        if (request.SessionId == Guid.Empty || request.ClaimRequestId == Guid.Empty)
            throw new PrintAgentQueueException(400, "INVALID_CLAIM");
        var agentKey = agentId.ToString("D");
        var sessionKey = request.SessionId.ToString("D");
        var claimKey = request.ClaimRequestId.ToString("D");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var agent = await context.AgentesImpresion.SingleOrDefaultAsync(item => item.Id == agentKey, cancellationToken);
        if (agent is null || agent.RevocadoEn is not null)
            throw new PrintAgentQueueException(401, "PRINT_AGENT_REQUIRED");
        if (!string.Equals(agent.SesionActualId, sessionKey, StringComparison.Ordinal))
            throw new PrintAgentQueueException(409, "PRINT_AGENT_SESSION_CHANGED");

        var existing = await context.ImpresionesComprobante.AsNoTracking().SingleOrDefaultAsync(job =>
            job.AgenteId == agentKey && job.SesionAgenteId == sessionKey && job.ClaimRequestId == claimKey, cancellationToken);
        if (existing is not null)
        {
            agent.UltimaConexionEn = clock.GetUtcNow().UtcDateTime;
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ToClaim(existing);
        }

        var pendingId = await context.ImpresionesComprobante.AsNoTracking()
            .Where(job => job.Estado == "PENDING")
            .OrderBy(job => job.CreadoEn).ThenBy(job => job.SolicitudId)
            .Select(job => job.SolicitudId).FirstOrDefaultAsync(cancellationToken);
        if (pendingId is null)
        {
            agent.UltimaConexionEn = clock.GetUtcNow().UtcDateTime;
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var claimed = await context.ImpresionesComprobante
            .Where(job => job.SolicitudId == pendingId && job.Estado == "PENDING")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Estado, "PROCESSING")
                .SetProperty(job => job.AgenteId, agentKey)
                .SetProperty(job => job.SesionAgenteId, sessionKey)
                .SetProperty(job => job.ClaimRequestId, claimKey)
                .SetProperty(job => job.ClaimedAt, now)
                .SetProperty(job => job.ActualizadoEn, now), cancellationToken);
        if (claimed == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        agent.UltimaConexionEn = now;
        await context.SaveChangesAsync(cancellationToken);
        var job = await context.ImpresionesComprobante.AsNoTracking()
            .SingleAsync(item => item.SolicitudId == pendingId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToClaim(job);
    }

    public async Task<ImpresionComprobanteDto> ReportAsync(Guid agentId, Guid solicitudId,
        ReportPrintResultRequest request, CancellationToken cancellationToken)
    {
        if (request.SessionId == Guid.Empty || request.ClaimRequestId == Guid.Empty
            || request.Estado is not ("SUBMITTED" or "FAILED" or "UNKNOWN")
            || request.ErrorCodigo is { Length: > 64 } || request.ErrorCodigo?.Any(character =>
                !(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) == true)
            throw new PrintAgentQueueException(400, "INVALID_PRINT_RESULT");

        var agentKey = agentId.ToString("D");
        var sessionKey = request.SessionId.ToString("D");
        var claimKey = request.ClaimRequestId.ToString("D");
        var agent = await context.AgentesImpresion.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == agentKey && item.RevocadoEn == null && item.SesionActualId == sessionKey, cancellationToken);
        if (agent is null) throw new PrintAgentQueueException(409, "PRINT_AGENT_SESSION_CHANGED");

        var job = await context.ImpresionesComprobante.SingleOrDefaultAsync(item =>
            item.SolicitudId == solicitudId.ToString("D") && item.AgenteId == agentKey
            && item.SesionAgenteId == sessionKey && item.ClaimRequestId == claimKey, cancellationToken);
        if (job is null) throw new PrintAgentQueueException(404, "PRINT_CLAIM_NOT_FOUND");
        if (job.Estado != "PROCESSING")
        {
            if (job.Estado == request.Estado && job.ErrorCodigo == request.ErrorCodigo) return Map(job);
            throw new PrintAgentQueueException(409, "PRINT_RESULT_CONFLICT");
        }

        var updated = await context.ImpresionesComprobante
            .Where(item => item.SolicitudId == solicitudId.ToString("D") && item.Estado == "PROCESSING"
                && item.AgenteId == agentKey && item.SesionAgenteId == sessionKey && item.ClaimRequestId == claimKey)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Estado, request.Estado)
                .SetProperty(item => item.ErrorCodigo, request.ErrorCodigo)
                .SetProperty(item => item.ActualizadoEn, clock.GetUtcNow().UtcDateTime), cancellationToken);
        if (updated != 1) throw new PrintAgentQueueException(409, "PRINT_RESULT_CONFLICT");
        job.Estado = request.Estado;
        job.ErrorCodigo = request.ErrorCodigo;
        job.ActualizadoEn = clock.GetUtcNow().UtcDateTime;
        await context.AgentesImpresion.Where(item => item.Id == agentKey)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.UltimaConexionEn, clock.GetUtcNow().UtcDateTime),
                cancellationToken);
        return Map(job);
    }

    private static ClaimedPrintJobDto ToClaim(ImpresionComprobante job) =>
        new(Guid.Parse(job.SolicitudId), Guid.Parse(job.ClaimRequestId!), Guid.Parse(job.SesionAgenteId!),
            job.Estado, job.AnchoMm, job.Texto);

    private static ImpresionComprobanteDto Map(ImpresionComprobante job) => new(Guid.Parse(job.SolicitudId),
        job.IdTurno, job.AnchoMm, job.Impresora, job.Estado,
        new DateTimeOffset(DateTime.SpecifyKind(job.CreadoEn, DateTimeKind.Utc)),
        new DateTimeOffset(DateTime.SpecifyKind(job.ActualizadoEn, DateTimeKind.Utc)), job.ErrorCodigo);
}

public sealed class PrintAgentQueueException(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}
