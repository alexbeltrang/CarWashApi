using System.Data;
using System.Data.Common;
using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Modelos;
using Carwash.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Controllers;

[ApiController]
[Route("api/[controller]/Administracion")]
[Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
public sealed class UsuariosController(AppDbContext context) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(UsuarioAdministracionCatalogoDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UsuarioAdministracionCatalogoDto>> GetAdministracion(
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var perfiles = await LeerPerfilesAsync(cancellationToken);
        var perfilesPorId = perfiles.ToDictionary(perfil => perfil.PerfilId);
        var usuarios = await context.Usuarios.AsNoTracking()
            .OrderBy(usuario => usuario.IsDelete)
            .ThenBy(usuario => usuario.DisplayName)
            .ThenBy(usuario => usuario.IdUser)
            .ToListAsync(cancellationToken);

        return Ok(new UsuarioAdministracionCatalogoDto
        {
            Usuarios = usuarios.Select(usuario => ToDto(
                usuario,
                perfilesPorId.TryGetValue(usuario.PerfilId, out var perfil) ? perfil.NombrePerfil : string.Empty))
                .ToList(),
            Perfiles = perfiles.Where(perfil => !perfil.IsDelete)
                .Select(perfil => new PerfilAdministracionDto
                {
                    PerfilId = perfil.PerfilId,
                    NombrePerfil = perfil.NombrePerfil
                }).ToList()
        });
    }

    [HttpPost]
    [ProducesResponseType(typeof(UsuarioAdministracionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UsuarioAdministracionDto>> CrearAdministracion(
        [FromBody] GuardarUsuarioAdministracionDto request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (request is null)
            return BadRequest("Los datos del usuario son obligatorios.");

        Normalizar(request);
        var error = Validar(request, requierePassword: true);
        if (error != null)
            return BadRequest(error);

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var perfiles = await LeerPerfilesAsync(cancellationToken);
        var perfil = perfiles.SingleOrDefault(item =>
            item.PerfilId == request.PerfilId && !item.IsDelete);
        if (perfil is null)
            return BadRequest("Seleccione un perfil vigente.");

        if (await context.Usuarios.AnyAsync(
            usuario => usuario.UserName == request.UserName, cancellationToken))
            return Conflict("El nombre de usuario ya está registrado.");

        var usuario = new Usuario
        {
            UserName = request.UserName,
            Password = request.Password!,
            Nombres = request.Nombres,
            Apellidos = request.Apellidos,
            DisplayName = request.DisplayName,
            Email = request.Email,
            PerfilId = request.PerfilId,
            IsDelete = false
        };
        context.Usuarios.Add(usuario);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(ToDto(usuario, perfil.NombrePerfil));
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(UsuarioAdministracionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UsuarioAdministracionDto>> ActualizarAdministracion(
        int id,
        [FromBody] GuardarUsuarioAdministracionDto request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (request is null)
            return BadRequest("Los datos del usuario son obligatorios.");

        Normalizar(request);
        var error = Validar(request, requierePassword: false);
        if (error != null)
            return BadRequest(error);

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var usuario = await context.Usuarios.SingleOrDefaultAsync(
            item => item.IdUser == id, cancellationToken);
        if (usuario is null)
            return NotFound("No se encontró el usuario.");

        var perfiles = await LeerPerfilesAsync(cancellationToken);
        var perfil = perfiles.SingleOrDefault(item =>
            item.PerfilId == request.PerfilId && !item.IsDelete);
        if (perfil is null)
            return BadRequest("Seleccione un perfil vigente.");

        if (await context.Usuarios.AnyAsync(
            item => item.IdUser != id && item.UserName == request.UserName, cancellationToken))
            return Conflict("El nombre de usuario ya está registrado.");

        var eraAdministrador = await PerfilAdministrador.EsAdministradorAsync(context, usuario.PerfilId);
        var seraAdministrador = await PerfilAdministrador.EsAdministradorAsync(context, request.PerfilId);
        if (!usuario.IsDelete && eraAdministrador && (request.IsDelete || !seraAdministrador)
            && await ContarAdministradoresActivosAsync(cancellationToken) <= 1)
            return Conflict("No se puede desactivar ni cambiar el perfil del último administrador activo.");

        usuario.UserName = request.UserName;
        if (!string.IsNullOrWhiteSpace(request.Password))
            usuario.Password = request.Password;
        usuario.Nombres = request.Nombres;
        usuario.Apellidos = request.Apellidos;
        usuario.DisplayName = request.DisplayName;
        usuario.Email = request.Email;
        usuario.PerfilId = request.PerfilId;
        usuario.IsDelete = request.IsDelete;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(ToDto(usuario, perfil.NombrePerfil));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DesactivarAdministracion(int id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var usuario = await context.Usuarios.SingleOrDefaultAsync(
            item => item.IdUser == id, cancellationToken);
        if (usuario is null)
            return NotFound("No se encontró el usuario.");
        if (usuario.IsDelete)
            return NoContent();

        if (await PerfilAdministrador.EsAdministradorAsync(context, usuario.PerfilId)
            && await ContarAdministradoresActivosAsync(cancellationToken) <= 1)
            return Conflict("No se puede desactivar el último administrador activo.");

        usuario.IsDelete = true;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    private async Task<List<PerfilRow>> LeerPerfilesAsync(CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        var cerrarConexion = connection.State != ConnectionState.Open;
        if (cerrarConexion)
            await context.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT PerfilId, COALESCE(NombrePerfil, ''), COALESCE(isDelete, 0)
                FROM Perfiles
                ORDER BY NombrePerfil, PerfilId;
                """;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var perfiles = new List<PerfilRow>();
            while (await reader.ReadAsync(cancellationToken))
            {
                perfiles.Add(new PerfilRow(
                    Convert.ToInt32(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture),
                    reader.GetString(1),
                    Convert.ToBoolean(reader.GetValue(2), System.Globalization.CultureInfo.InvariantCulture)));
            }
            return perfiles;
        }
        finally
        {
            if (cerrarConexion)
                await context.Database.CloseConnectionAsync();
        }
    }

    private Task<int> ContarAdministradoresActivosAsync(CancellationToken cancellationToken) =>
        context.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS Value
            FROM Usuarios AS usuario
            INNER JOIN Perfiles AS perfil ON perfil.PerfilId = usuario.PerfilId
            WHERE COALESCE(usuario.isDelete, 0) = 0
              AND COALESCE(perfil.isDelete, 0) = 0
              AND perfil.NombrePerfil = 'Administrador' COLLATE NOCASE
            """).SingleAsync(cancellationToken);

    private static void Normalizar(GuardarUsuarioAdministracionDto request)
    {
        request.UserName = request.UserName?.Trim() ?? string.Empty;
        request.Nombres = request.Nombres?.Trim() ?? string.Empty;
        request.Apellidos = request.Apellidos?.Trim() ?? string.Empty;
        request.DisplayName = request.DisplayName?.Trim() ?? string.Empty;
        request.Email = request.Email?.Trim() ?? string.Empty;
    }

    private static string? Validar(GuardarUsuarioAdministracionDto request, bool requierePassword)
    {
        if (string.IsNullOrWhiteSpace(request.UserName)
            || string.IsNullOrWhiteSpace(request.Nombres)
            || string.IsNullOrWhiteSpace(request.Apellidos)
            || string.IsNullOrWhiteSpace(request.DisplayName)
            || string.IsNullOrWhiteSpace(request.Email))
            return "Complete el usuario, nombres, apellidos, nombre visible y correo.";
        if (request.Nombres.Length > 80 || request.Apellidos.Length > 80
            || request.DisplayName.Length > 150 || request.Email.Length > 500)
            return "Uno o más datos superan la longitud permitida.";
        if (request.PerfilId <= 0)
            return "Seleccione un perfil vigente.";
        if (requierePassword && string.IsNullOrWhiteSpace(request.Password))
            return "La contraseña es obligatoria para crear un usuario.";
        return null;
    }

    private static UsuarioAdministracionDto ToDto(Usuario usuario, string nombrePerfil) => new()
    {
        IdUser = usuario.IdUser,
        UserName = usuario.UserName,
        Nombres = usuario.Nombres,
        Apellidos = usuario.Apellidos,
        DisplayName = usuario.DisplayName,
        Email = usuario.Email,
        PerfilId = usuario.PerfilId,
        NombrePerfil = nombrePerfil,
        IsDelete = usuario.IsDelete
    };

    private sealed record PerfilRow(int PerfilId, string NombrePerfil, bool IsDelete);
}
