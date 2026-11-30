using System.ComponentModel.DataAnnotations;

namespace Carwash.API.Modelos;

public sealed class TurnoCancelacion
{
    [Key]
    public long Id { get; set; }
    public int IdTurno { get; set; }
    public string? NumeroTurno { get; set; }
    public string Observacion { get; set; } = string.Empty;
    public string ServiciosJson { get; set; } = "[]";
    public decimal SaldoPendienteAnulado { get; set; }
    public DateTime FechaHoraCancelacionUtc { get; set; }
}
