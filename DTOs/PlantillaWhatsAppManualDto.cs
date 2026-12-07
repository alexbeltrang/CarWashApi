namespace Carwash.API.DTOs;

public sealed class PlantillaWhatsAppManualDto
{
    public string Tipo { get; init; } = string.Empty;
    public string Contenido { get; init; } = string.Empty;
    public bool Activa { get; init; }
}

public sealed class GuardarPlantillaWhatsAppManualDto
{
    public string Contenido { get; set; } = string.Empty;
    public bool Activa { get; set; }
}
