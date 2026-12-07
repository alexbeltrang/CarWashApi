namespace Carwash.API.DTOs;

public sealed class UsuarioAdministracionCatalogoDto
{
    public List<UsuarioAdministracionDto> Usuarios { get; init; } = [];
    public List<PerfilAdministracionDto> Perfiles { get; init; } = [];
}

public sealed class UsuarioAdministracionDto
{
    public int IdUser { get; init; }
    public string UserName { get; init; } = string.Empty;
    public string Nombres { get; init; } = string.Empty;
    public string Apellidos { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public int PerfilId { get; init; }
    public string NombrePerfil { get; init; } = string.Empty;
    public bool IsDelete { get; init; }
}

public sealed class PerfilAdministracionDto
{
    public int PerfilId { get; init; }
    public string NombrePerfil { get; init; } = string.Empty;
}

public sealed class GuardarUsuarioAdministracionDto
{
    public string UserName { get; set; } = string.Empty;
    public string? Password { get; set; }
    public string Nombres { get; set; } = string.Empty;
    public string Apellidos { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int PerfilId { get; set; }
    public bool IsDelete { get; set; }
}
