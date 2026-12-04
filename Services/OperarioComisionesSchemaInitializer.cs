using System.Data;
using Carwash.API.Context;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

public sealed class OperarioComisionesSchemaInitializer(AppDbContext database)
{
    private const string TableName = "OperarioComisiones";
    private const string UniqueIndexName = "UX_OperarioComisiones_Operario_DiaSemana";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await database.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var transaction = ((SqliteConnection)database.Database.GetDbConnection())
                .BeginTransaction(IsolationLevel.Serializable, deferred: false);
            await using var registration = await database.Database.UseTransactionAsync(transaction, cancellationToken);
            var columns = await ColumnsAsync(transaction, cancellationToken);
            if (columns.Count == 0)
                throw new InvalidOperationException("OPERARIO_COMISION_SCHEMA_MISSING");
            foreach (var required in new[] { "IdOperarioComision", "idOperario", "DiaSemana", "Porcentaje" })
                if (!columns.Contains(required))
                    throw new InvalidOperationException("OPERARIO_COMISION_SCHEMA_AMBIGUO");

            await database.Database.ExecuteSqlRawAsync("""
                DELETE FROM OperarioComisiones
                WHERE IdOperarioComision NOT IN (
                    SELECT MAX(IdOperarioComision)
                    FROM OperarioComisiones
                    GROUP BY idOperario, DiaSemana
                )
                """, cancellationToken);

            if (columns.Contains("FechaInicio"))
                await database.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE OperarioComisiones DROP COLUMN FechaInicio", cancellationToken);
            if (columns.Contains("FechaFin"))
                await database.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE OperarioComisiones DROP COLUMN FechaFin", cancellationToken);

            await database.Database.ExecuteSqlRawAsync(
                $"CREATE UNIQUE INDEX IF NOT EXISTS \"{UniqueIndexName}\" ON \"{TableName}\" (\"idOperario\", \"DiaSemana\")",
                cancellationToken);
            await ValidateUniqueIndexAsync(transaction, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }
    }

    private async Task<HashSet<string>> ColumnsAsync(
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = database.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA table_info(\"{TableName}\")";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken))
            columns.Add(reader.GetString(1));
        return columns;
    }

    private async Task ValidateUniqueIndexAsync(
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = database.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA index_info(\"{UniqueIndexName}\")";
        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
                columns.Add(reader.GetString(2));
        if (!columns.SequenceEqual(new[] { "idOperario", "DiaSemana" }, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("OPERARIO_COMISION_SCHEMA_AMBIGUO");

        command.CommandText = $"PRAGMA index_list(\"{TableName}\")";
        await using var indexes = await command.ExecuteReaderAsync(cancellationToken);
        while (await indexes.ReadAsync(cancellationToken))
            if (string.Equals(indexes.GetString(1), UniqueIndexName, StringComparison.OrdinalIgnoreCase)
                && indexes.GetInt32(2) != 1)
                throw new InvalidOperationException("OPERARIO_COMISION_SCHEMA_AMBIGUO");
    }
}
