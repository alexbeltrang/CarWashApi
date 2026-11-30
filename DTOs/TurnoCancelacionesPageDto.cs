namespace Carwash.API.DTOs;

public sealed class TurnoCancelacionesPageDto
{
    public long Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<TurnoCancelacionDto> Items { get; set; } = [];
}

public sealed class TurnoCancelacionDto
{
    public long Id { get; set; }
    public int IdTurno { get; set; }
    public string? NumeroTurno { get; set; }
    public string Observacion { get; set; } = string.Empty;
    public List<TurnoCancelacionServicioDto> Servicios { get; set; } = [];
    public decimal SaldoPendienteAnulado { get; set; }
    public DateTime FechaHoraCancelacionUtc { get; set; }
}

public sealed class TurnoCancelacionRequest
{
    public string? Observacion { get; set; }
}

public sealed class TurnoCancelacionServicioDto
{
    public long IdTurnoServicio { get; set; }
    public int IdServicio { get; set; }
    public string NombreServicio { get; set; } = string.Empty;
}
