using System.ComponentModel.DataAnnotations;

namespace Carwash.API.DTOs;

/// <summary>Payload used to create a vehicle type.</summary>
public sealed record CreateTipoVehiculoRequest
{
    [Required, StringLength(50)]
    public required string Nombre { get; init; }
}

/// <summary>Payload used to rename or change the active state of a vehicle type.</summary>
public sealed record UpdateTipoVehiculoRequest
{
    [Required, StringLength(50)]
    public required string Nombre { get; init; }

    public required bool IsDelete { get; init; }
}

/// <summary>Vehicle type returned by the administration API.</summary>
public sealed record TipoVehiculoResponse(int IdTipoVehiculo, string Nombre, bool IsDelete);
