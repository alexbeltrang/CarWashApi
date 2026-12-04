namespace Carwash.API.DTOs;

public sealed class OperarioAdministracionCatalogoDto
{
    public List<OperarioAdministracionDto> Operarios { get; set; } = [];
}

public sealed class OperarioAdministracionDto
{
    public int IdOperario { get; set; }
    public string? Nombres { get; set; }
    public string? Apellidos { get; set; }
    public string? Email { get; set; }
    public string? Celular { get; set; }
    public bool IsDelete { get; set; }
    public List<OperarioComisionAdministracionDto> Comisiones { get; set; } = [];
}

public sealed class GuardarOperarioAdministracionDto
{
    public string? Nombres { get; set; }
    public string? Apellidos { get; set; }
    public string? Email { get; set; }
    public string? Celular { get; set; }
    public bool IsDelete { get; set; }
    public List<OperarioComisionAdministracionDto> Comisiones { get; set; } = new();
}

public sealed class OperarioComisionAdministracionDto
{
    public int? IdOperarioComision { get; set; }
    public int DiaSemana { get; set; }
    public decimal Porcentaje { get; set; }
}
