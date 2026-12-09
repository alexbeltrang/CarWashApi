using System.ComponentModel.DataAnnotations;

namespace Carwash.API.Modelos;

public sealed class AgenteImpresion
{
    [Key] public string Id { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime CreadoEn { get; set; }
    public DateTime? RevocadoEn { get; set; }
    public DateTime? UltimaConexionEn { get; set; }
    public string? SesionActualId { get; set; }
}
