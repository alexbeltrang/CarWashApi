using Carwash.API.Context;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

public sealed class PrintAgentSchemaInitializer(AppDbContext context, TimeProvider clock)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await EnsureColumnAsync("AgenteId", "TEXT NULL", cancellationToken);
        await EnsureColumnAsync("SesionAgenteId", "TEXT NULL", cancellationToken);
        await EnsureColumnAsync("ClaimRequestId", "TEXT NULL", cancellationToken);
        await EnsureColumnAsync("ClaimedAt", "TEXT NULL", cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff",
            System.Globalization.CultureInfo.InvariantCulture);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ImpresionesComprobante
            SET Estado = 'UNKNOWN', ErrorCodigo = 'API_PRINT_WORKER_RETIRED', ActualizadoEn = {now}
            WHERE Estado = 'SUBMITTING'
            """, cancellationToken);
        await context.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS IX_ImpresionesComprobante_AgentSessionClaim
                ON ImpresionesComprobante (AgenteId, SesionAgenteId, ClaimRequestId)
            """, cancellationToken);
    }

    private async Task EnsureColumnAsync(string name, string definition, CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info(ImpresionesComprobante)";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (string.Equals(reader.GetString(1), name, StringComparison.OrdinalIgnoreCase)) return;
            }
            await reader.DisposeAsync();
            await context.Database.ExecuteSqlRawAsync(
                $"ALTER TABLE ImpresionesComprobante ADD COLUMN {name} {definition}", cancellationToken);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}
