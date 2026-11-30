namespace Carwash.API.DTOs;

public sealed class ServicioCancelacionDto
{
    public long Id { get; set; }
    public long IdTurnoServicio { get; set; }
    public int IdTurno { get; set; }
    public string? NumeroTurno { get; set; }
    public int IdServicio { get; set; }
    public string NombreServicio { get; set; } = string.Empty;
    public DateTime FechaHoraCancelacionUtc { get; set; }
}

public sealed class ServicioCancelacionesPageDto
{
    public long Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<ServicioCancelacionDto> Items { get; set; } = [];
}
