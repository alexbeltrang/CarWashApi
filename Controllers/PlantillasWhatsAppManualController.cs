using System.Text.RegularExpressions;
using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Modelos;
using Carwash.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(AuthenticationSchemes = SessionAuthenticationHandler.SchemeName)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
public sealed class PlantillasWhatsAppManualController(AppDbContext database) : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, string[]> AllowedMarkers =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["INGRESO"] =
            [
                "NombreCliente", "NombreAutolavado", "Placa", "Marca",
                "Servicios", "Total", "CodigoRetiro"
            ],
            ["VEHICULO_LISTO"] = ["NombreCliente", "NombreAutolavado", "Placa"],
            ["RECORDATORIO_FIN_JORNADA"] = ["NombreCliente", "NombreAutolavado", "Placa"]
        };

    private static readonly IReadOnlyDictionary<string, string[]> RequiredMarkers =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["INGRESO"] = ["Placa", "Servicios", "Total"],
            ["VEHICULO_LISTO"] = ["Placa"],
            ["RECORDATORIO_FIN_JORNADA"] = ["NombreCliente", "Placa"]
        };

    [HttpGet]
    [ProducesResponseType(typeof(List<PlantillaWhatsAppManualDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<PlantillaWhatsAppManualDto>>> GetActive(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var templates = await database.PlantillasWhatsAppManual.AsNoTracking()
            .Where(template => template.Activa)
            .OrderBy(template => template.Tipo)
            .Select(template => new PlantillaWhatsAppManualDto
            {
                Tipo = template.Tipo,
                Contenido = template.Contenido,
                Activa = template.Activa
            })
            .ToListAsync(cancellationToken);
        return Ok(templates);
    }

    [HttpGet("administracion")]
    [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
    [ProducesResponseType(typeof(List<PlantillaWhatsAppManualDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<List<PlantillaWhatsAppManualDto>>> GetAdministration(
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var templates = await database.PlantillasWhatsAppManual.AsNoTracking()
            .OrderBy(template => template.Tipo)
            .Select(template => new PlantillaWhatsAppManualDto
            {
                Tipo = template.Tipo,
                Contenido = template.Contenido,
                Activa = template.Activa
            })
            .ToListAsync(cancellationToken);
        return Ok(templates);
    }

    [HttpPut("{tipo}")]
    [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
    [ProducesResponseType(typeof(PlantillaWhatsAppManualDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlantillaWhatsAppManualDto>> Update(
        string tipo,
        GuardarPlantillaWhatsAppManualDto request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var normalizedType = tipo.Trim().ToUpperInvariant();
        if (!AllowedMarkers.ContainsKey(normalizedType))
            return NotFound(new ProblemDetails { Title = "El tipo de plantilla no existe." });

        var validationError = Validate(normalizedType, request.Contenido);
        if (validationError is not null)
            return BadRequest(new ProblemDetails { Title = validationError });

        var template = await database.PlantillasWhatsAppManual
            .SingleOrDefaultAsync(row => row.Tipo == normalizedType, cancellationToken);
        if (template is null)
            return NotFound(new ProblemDetails { Title = "El tipo de plantilla no existe." });

        template.Contenido = request.Contenido;
        template.Activa = request.Activa;
        await database.SaveChangesAsync(cancellationToken);
        return Ok(ToDto(template));
    }

    private static PlantillaWhatsAppManualDto ToDto(PlantillaWhatsAppManual template) => new()
    {
        Tipo = template.Tipo,
        Contenido = template.Contenido,
        Activa = template.Activa
    };

    private static string? Validate(string tipo, string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return "El contenido de la plantilla no puede estar vacío.";

        var tokens = Regex.Matches(content, @"\{([^{}]+)\}")
            .Select(match => match.Groups[1].Value)
            .ToArray();
        var unparsed = Regex.Replace(content, @"\{[^{}]*\}", string.Empty);
        if (unparsed.Contains('{') || unparsed.Contains('}'))
            return "La plantilla contiene marcadores incompletos.";
        if (tokens.Any(token => !AllowedMarkers[tipo].Contains(token, StringComparer.Ordinal)))
            return "La plantilla contiene un marcador no permitido para este tipo.";
        if (RequiredMarkers[tipo].Any(required => !tokens.Contains(required, StringComparer.Ordinal)))
            return "La plantilla debe conservar sus marcadores obligatorios.";
        return null;
    }
}
