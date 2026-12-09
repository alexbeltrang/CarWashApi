using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TipoVehiculoController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ITipoVehiculoAdministracionService _administration;

        public TipoVehiculoController(
            AppDbContext context,
            ITipoVehiculoAdministracionService administration)
        {
            _context = context;
            _administration = administration;
        }

        [HttpGet("GetAll")]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
        {
            var data = await _context.TipoVehiculo.ToListAsync(cancellationToken);
            return Ok(data);
        }

        /// <summary>Returns all vehicle types, including inactive records, for administrators.</summary>
        [HttpGet("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(IReadOnlyList<TipoVehiculoResponse>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IReadOnlyList<TipoVehiculoResponse>>> GetAdministracion(
            CancellationToken cancellationToken) =>
            Ok(await _administration.GetAllAsync(cancellationToken));

        /// <summary>Returns one vehicle type for administrators.</summary>
        [HttpGet("Administracion/{id:int}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(TipoVehiculoResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<TipoVehiculoResponse>> GetAdministracionPorId(
            int id,
            CancellationToken cancellationToken)
        {
            var tipo = await _administration.GetByIdAsync(id, cancellationToken);
            return tipo == null ? NotFound() : Ok(tipo);
        }

        /// <summary>Creates a vehicle type for administrators.</summary>
        [HttpPost("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(TipoVehiculoResponse), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<TipoVehiculoResponse>> CrearAdministracion(
            [FromBody] CreateTipoVehiculoRequest request,
            CancellationToken cancellationToken)
        {
            var nombre = request.Nombre.Trim();
            if (nombre.Length == 0) return BadRequest(new ProblemDetails { Title = "El nombre es obligatorio." });
            if (nombre.Length > 50) return BadRequest(new ProblemDetails { Title = "El nombre admite hasta 50 caracteres." });

            var tipo = await _administration.CreateAsync(nombre, cancellationToken);
            return CreatedAtAction(nameof(GetAdministracionPorId), new { id = tipo.IdTipoVehiculo }, tipo);
        }

        /// <summary>Updates the vehicle type name and active state for administrators.</summary>
        [HttpPut("Administracion/{id:int}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(TipoVehiculoResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<TipoVehiculoResponse>> ActualizarAdministracion(
            int id,
            [FromBody] UpdateTipoVehiculoRequest request,
            CancellationToken cancellationToken)
        {
            var nombre = request.Nombre.Trim();
            if (nombre.Length == 0) return BadRequest(new ProblemDetails { Title = "El nombre es obligatorio." });
            if (nombre.Length > 50) return BadRequest(new ProblemDetails { Title = "El nombre admite hasta 50 caracteres." });

            var tipo = await _administration.UpdateAsync(id, nombre, request.IsDelete, cancellationToken);
            return tipo == null ? NotFound() : Ok(tipo);
        }

        /// <summary>Soft-deletes a vehicle type while preserving historical references.</summary>
        [HttpDelete("Administracion/{id:int}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DesactivarAdministracion(int id, CancellationToken cancellationToken)
        {
            var updated = await _administration.DeactivateAsync(id, cancellationToken);
            return updated ? NoContent() : NotFound();
        }
    }
}
