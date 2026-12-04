namespace Carwash.API.DTOs;

public sealed class ServicioAdministracionCatalogoDto
{
    public List<ServicioAdministracionDto> Servicios { get; init; } = new();
    public List<TipoVehiculoServicioDto> TiposVehiculo { get; init; } = new();
}

public sealed class ServicioAdministracionDto
{
    public int IdServicio { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public bool IsDelete { get; init; }
    public List<PrecioServicioVehiculoDto> Precios { get; init; } = new();
}

public sealed class TipoVehiculoServicioDto
{
    public int IdTipoVehiculo { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public bool IsDelete { get; init; }
}

public sealed class PrecioServicioVehiculoDto
{
    public int IdTipoVehiculo { get; init; }
    public string NombreTipoVehiculo { get; init; } = string.Empty;
    public decimal Precio { get; init; }
    public decimal PrecioBaseComision { get; init; }
}

public sealed class GuardarServicioAdministracionDto
{
    public string Nombre { get; init; } = string.Empty;
    public bool IsDelete { get; init; }
    public List<PrecioServicioVehiculoRequestDto> Precios { get; init; } = new();
}

public sealed class PrecioServicioVehiculoRequestDto
{
    public int IdTipoVehiculo { get; init; }
    public decimal Precio { get; init; }
    public decimal PrecioBaseComision { get; init; }
}
