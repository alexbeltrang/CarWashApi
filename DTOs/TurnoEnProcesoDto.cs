using System.Text.Json.Serialization;

namespace Carwash.API.DTOs;

public sealed class TurnoEnProcesoDto
{
    public int IdTurno { get; set; }
    public int IdCaja { get; set; }
    public long RevisionCaja { get; set; }
    public string VersionTurno { get; set; } = "";
    public string? NumeroTurno { get; set; }
    public string? NombreCliente { get; set; }
    public string? NumeroCelular { get; set; }
    public string? CorreoElectronico { get; set; }
    public string Placa { get; set; } = "";
    public string? Marca { get; set; }
    public string? Observaciones { get; set; }
    public int IdTipoVehiculo { get; set; }
    public decimal Valor { get; set; }
    public decimal ValorBaseComision { get; set; }
    public List<int> IdServicios { get; set; } = [];
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ActualizarTurnoEnProcesoCajaRequest(
    Guid IdOperacion,
    bool Confirmar,
    int IdCaja,
    long RevisionEsperada,
    string VersionTurnoEsperada,
    string? NombreCliente,
    string? NumeroCelular,
    string? CorreoElectronico,
    string? Marca,
    string? Observaciones,
    int IdTipoVehiculo,
    decimal Valor,
    decimal ValorBaseComision,
    IReadOnlyList<int> IdServicios);

public sealed class ActualizarTurnoEnProcesoRequest
{
    public string? NombreCliente { get; set; }
    public string? NumeroCelular { get; set; }
    public string? CorreoElectronico { get; set; }
    public string? Marca { get; set; }
    public string? Observaciones { get; set; }
    public int IdTipoVehiculo { get; set; }
    public decimal Valor { get; set; }
    public decimal ValorBaseComision { get; set; }
    public List<int> IdServicios { get; set; } = [];
}
