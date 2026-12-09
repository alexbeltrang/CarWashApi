using System.Data;
using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

public interface IFormaPagoAdministracionService
{
    Task<IReadOnlyList<FormaPagoResponse>> GetAllAsync(CancellationToken cancellationToken);
    Task<FormaPagoResponse?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<FormaPagoResponse?> CreateIfMissingAsync(string nombre, CancellationToken cancellationToken);
}

public sealed class FormaPagoAdministracionService(AppDbContext database) : IFormaPagoAdministracionService
{
    public async Task<IReadOnlyList<FormaPagoResponse>> GetAllAsync(CancellationToken cancellationToken) =>
        await database.FormaPagos.AsNoTracking()
            .OrderBy(formaPago => formaPago.IdFormaPago)
            .Select(formaPago => new FormaPagoResponse(formaPago.IdFormaPago, formaPago.Nombre))
            .ToListAsync(cancellationToken);

    public async Task<FormaPagoResponse?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var formaPago = await database.FormaPagos.AsNoTracking()
            .SingleOrDefaultAsync(row => row.IdFormaPago == id, cancellationToken);
        return formaPago is null ? null : ToResponse(formaPago);
    }

    public async Task<FormaPagoResponse?> CreateIfMissingAsync(
        string nombre,
        CancellationToken cancellationToken)
    {
        var canonicalName = FormaPagoCategorias.Canonicalizar(nombre)
            ?? throw new ArgumentException("La categoría de pago no está permitida.", nameof(nombre));

        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var existingNames = await database.FormaPagos.AsNoTracking()
            .Select(formaPago => formaPago.Nombre)
            .ToListAsync(cancellationToken);
        if (existingNames.Any(existingName =>
            string.Equals(FormaPagoCategorias.Canonicalizar(existingName), canonicalName, StringComparison.Ordinal)))
            return null;

        var formaPago = new FormaPago { Nombre = canonicalName };
        database.FormaPagos.Add(formaPago);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(formaPago);
    }

    private static FormaPagoResponse ToResponse(FormaPago formaPago) =>
        new(formaPago.IdFormaPago, formaPago.Nombre);
}
