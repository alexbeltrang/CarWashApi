using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

public interface ITipoVehiculoAdministracionService
{
    Task<IReadOnlyList<TipoVehiculoResponse>> GetAllAsync(CancellationToken cancellationToken);
    Task<TipoVehiculoResponse?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<TipoVehiculoResponse> CreateAsync(string nombre, CancellationToken cancellationToken);
    Task<TipoVehiculoResponse?> UpdateAsync(int id, string nombre, bool isDelete, CancellationToken cancellationToken);
    Task<bool> DeactivateAsync(int id, CancellationToken cancellationToken);
}

public sealed class TipoVehiculoAdministracionService(AppDbContext database) : ITipoVehiculoAdministracionService
{
    public async Task<IReadOnlyList<TipoVehiculoResponse>> GetAllAsync(CancellationToken cancellationToken) =>
        await database.TipoVehiculo.AsNoTracking()
            .OrderBy(tipo => tipo.IsDelete)
            .ThenBy(tipo => tipo.Nombre)
            .ThenBy(tipo => tipo.IdTipoVehiculo)
            .Select(tipo => new TipoVehiculoResponse(
                tipo.IdTipoVehiculo, tipo.Nombre, tipo.IsDelete))
            .ToListAsync(cancellationToken);

    public async Task<TipoVehiculoResponse?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var tipo = await database.TipoVehiculo.AsNoTracking()
            .SingleOrDefaultAsync(row => row.IdTipoVehiculo == id, cancellationToken);
        return tipo == null ? null : ToResponse(tipo);
    }

    public async Task<TipoVehiculoResponse> CreateAsync(string nombre, CancellationToken cancellationToken)
    {
        var tipo = new TipoVehiculo { Nombre = nombre.Trim() };
        database.TipoVehiculo.Add(tipo);
        await database.SaveChangesAsync(cancellationToken);
        return ToResponse(tipo);
    }

    public async Task<TipoVehiculoResponse?> UpdateAsync(
        int id,
        string nombre,
        bool isDelete,
        CancellationToken cancellationToken)
    {
        var tipo = await database.TipoVehiculo
            .SingleOrDefaultAsync(row => row.IdTipoVehiculo == id, cancellationToken);
        if (tipo == null) return null;

        tipo.Nombre = nombre.Trim();
        tipo.IsDelete = isDelete;
        await database.SaveChangesAsync(cancellationToken);
        return ToResponse(tipo);
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken cancellationToken)
    {
        var tipo = await database.TipoVehiculo
            .SingleOrDefaultAsync(row => row.IdTipoVehiculo == id, cancellationToken);
        if (tipo == null) return false;
        if (tipo.IsDelete) return true;

        tipo.IsDelete = true;
        await database.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static TipoVehiculoResponse ToResponse(TipoVehiculo tipo) =>
        new(tipo.IdTipoVehiculo, tipo.Nombre, tipo.IsDelete);
}
