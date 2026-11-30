using System.ComponentModel.DataAnnotations;

namespace Carwash.API.Modelos;

public sealed class ServicioCancelacion
{
    [Key]
    public long Id { get; set; }
    public long IdTurnoServicio { get; set; }
    public int IdTurno { get; set; }
    public int IdServicio { get; set; }
    public string NombreServicio { get; set; } = string.Empty;
    public string? NumeroTurno { get; set; }
    public DateTime FechaHoraCancelacionUtc { get; set; }
}
