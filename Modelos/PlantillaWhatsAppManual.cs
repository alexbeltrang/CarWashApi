namespace Carwash.API.Modelos;

public sealed class PlantillaWhatsAppManual
{
    public int Id { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public string Contenido { get; set; } = string.Empty;
    public bool Activa { get; set; } = true;
}
