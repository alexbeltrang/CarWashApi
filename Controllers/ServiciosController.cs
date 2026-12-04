using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Modelos;
using Carwash.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ServiciosController : ControllerBase
    {
        private readonly AppDbContext _context;

        public ServiciosController(AppDbContext context)
        {
            _context = context;
        }


        // GET: api/CajaDiaria/5
        [HttpGet("GetListaCompletaServicios")]
        public async Task<IActionResult> GetListaCompletaServicios()
        {
            var result = await (
                from psr in _context.PrecioServicioVehiculo
                join tpv in _context.TipoVehiculo
                on psr.IdTipoVehiculo equals tpv.IdTipoVehiculo
                join ser in _context.Servicios
                on psr.idServicio equals ser.idServicio
                where ser.IsDelete == false
                select new ServicioComboDTO
                {
                    idServicio = ser.idServicio,
                    Nombre = ser.Nombre,
                    precio = psr.Precio,
                    precioBaseComision = psr.PrecioBaseComision,
                    idTipoVehiculo = tpv.IdTipoVehiculo
                }
                ).ToListAsync();
            return Ok(result);
        }

        [HttpGet("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<IActionResult> GetAdministracion(CancellationToken cancellationToken)
        {
            var servicios = await _context.Servicios.AsNoTracking()
                .OrderBy(servicio => servicio.Nombre)
                .ToListAsync(cancellationToken);
            var tipos = await _context.TipoVehiculo.AsNoTracking()
                .OrderBy(tipo => tipo.Nombre)
                .ToListAsync(cancellationToken);
            var precios = await _context.PrecioServicioVehiculo.AsNoTracking()
                .ToListAsync(cancellationToken);
            var tiposPorId = tipos.ToDictionary(tipo => tipo.IdTipoVehiculo);

            return Ok(new ServicioAdministracionCatalogoDto
            {
                Servicios = servicios.Select(servicio => CrearDto(
                    servicio,
                    precios.Where(precio => precio.idServicio == servicio.idServicio),
                    tiposPorId)).ToList(),
                TiposVehiculo = tipos.Select(tipo => new TipoVehiculoServicioDto
                {
                    IdTipoVehiculo = tipo.IdTipoVehiculo,
                    Nombre = tipo.Nombre,
                    IsDelete = tipo.IsDelete
                }).ToList()
            });
        }

        [HttpPost("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<IActionResult> CrearAdministracion(
            [FromBody] GuardarServicioAdministracionDto request,
            CancellationToken cancellationToken)
        {
            var error = await ValidarRequestAsync(request, cancellationToken);
            if (error != null) return BadRequest(new ProblemDetails { Title = error });

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var servicio = new Servicios
            {
                Nombre = request.Nombre.Trim(),
                IsDelete = request.IsDelete
            };
            _context.Servicios.Add(servicio);
            await _context.SaveChangesAsync(cancellationToken);

            var tipos = await ObtenerTiposAsync(request, cancellationToken);
            var tiposPorId = tipos.ToDictionary(tipo => tipo.IdTipoVehiculo);
            var precios = request.Precios.Select(precio => new PrecioServicioVehiculo
            {
                idServicio = servicio.idServicio,
                IdTipoVehiculo = precio.IdTipoVehiculo,
                Precio = precio.Precio,
                PrecioBaseComision = precio.PrecioBaseComision
            }).ToList();
            _context.PrecioServicioVehiculo.AddRange(precios);
            if (precios.Count > 0) await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Ok(CrearDto(servicio, precios, tiposPorId));
        }

        [HttpPut("Administracion/{idServicio:int}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<IActionResult> ActualizarAdministracion(
            int idServicio,
            [FromBody] GuardarServicioAdministracionDto request,
            CancellationToken cancellationToken)
        {
            var error = await ValidarRequestAsync(request, cancellationToken);
            if (error != null) return BadRequest(new ProblemDetails { Title = error });

            var servicio = await _context.Servicios
                .SingleOrDefaultAsync(row => row.idServicio == idServicio, cancellationToken);
            if (servicio == null) return NotFound();

            var tipos = await ObtenerTiposAsync(request, cancellationToken);
            var tiposPorId = tipos.ToDictionary(tipo => tipo.IdTipoVehiculo);
            var preciosActuales = await _context.PrecioServicioVehiculo
                .Where(precio => precio.idServicio == idServicio)
                .ToListAsync(cancellationToken);
            var tiposSolicitados = request.Precios.Select(precio => precio.IdTipoVehiculo).ToHashSet();

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            servicio.Nombre = request.Nombre.Trim();
            servicio.IsDelete = request.IsDelete;
            _context.PrecioServicioVehiculo.RemoveRange(
                preciosActuales.Where(precio => !tiposSolicitados.Contains(precio.IdTipoVehiculo)));

            foreach (var precioRequest in request.Precios)
            {
                var precio = preciosActuales.FirstOrDefault(
                    row => row.IdTipoVehiculo == precioRequest.IdTipoVehiculo);
                if (precio == null)
                {
                    precio = new PrecioServicioVehiculo
                    {
                        idServicio = idServicio,
                        IdTipoVehiculo = precioRequest.IdTipoVehiculo
                    };
                    _context.PrecioServicioVehiculo.Add(precio);
                }

                precio.Precio = precioRequest.Precio;
                precio.PrecioBaseComision = precioRequest.PrecioBaseComision;
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var preciosActualizados = await _context.PrecioServicioVehiculo.AsNoTracking()
                .Where(precio => precio.idServicio == idServicio)
                .ToListAsync(cancellationToken);

            return Ok(CrearDto(servicio, preciosActualizados, tiposPorId));
        }

        [HttpGet("ServiciosPorTurno")]
        public async Task<IActionResult> ServiciosPorTurno([FromQuery] int idTurno)
        {
            try
            {
                var serviciosAdquiridos = await (
                    from ser in _context.Servicios
                    join tus in _context.TurnoServicios
                        on ser.idServicio equals tus.idServicios
                    where tus.IsDeleted == false && tus.IdTurno == idTurno
                    select new ServicioListaDTO
                    {
                        IdTurnoServicio = tus.idTunoServicios,
                        idServicio = ser.idServicio,
                        Nombre = ser.Nombre
                    }
                ).ToListAsync();

                return Ok(serviciosAdquiridos);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error al obtener servicios: {ex.Message}");
            }
        }

        private async Task<string?> ValidarRequestAsync(
                GuardarServicioAdministracionDto request,
                CancellationToken cancellationToken)
            {
                if (string.IsNullOrWhiteSpace(request.Nombre))
                    return "El nombre del servicio es obligatorio.";
                if (request.Precios == null)
                    return "La lista de precios no es válida.";
                if (request.Precios.Any(precio => precio == null || precio.IdTipoVehiculo <= 0
                    || precio.Precio < 0 || precio.PrecioBaseComision < 0))
                    return "Revise los tipos de vehículo y los valores de precio y comisión.";
                if (request.Precios.Select(precio => precio.IdTipoVehiculo).Distinct().Count()
                    != request.Precios.Count)
                    return "No se puede repetir un tipo de vehículo para el mismo servicio.";

                var tipos = await ObtenerTiposAsync(request, cancellationToken);
                return tipos.Count == request.Precios.Select(precio => precio.IdTipoVehiculo).Distinct().Count()
                    ? null
                    : "Uno o más tipos de vehículo ya no están disponibles.";
            }

            private Task<List<TipoVehiculo>> ObtenerTiposAsync(
                GuardarServicioAdministracionDto request,
                CancellationToken cancellationToken)
            {
                var ids = request.Precios.Select(precio => precio.IdTipoVehiculo).Distinct().ToArray();
                return _context.TipoVehiculo.Where(tipo => ids.Contains(tipo.IdTipoVehiculo))
                    .ToListAsync(cancellationToken);
            }

            private static ServicioAdministracionDto CrearDto(
                Servicios servicio,
                IEnumerable<PrecioServicioVehiculo> precios,
                IReadOnlyDictionary<int, TipoVehiculo> tiposPorId) =>
                new()
                {
                    IdServicio = servicio.idServicio,
                    Nombre = servicio.Nombre,
                    IsDelete = servicio.IsDelete,
                    Precios = precios.Select(precio => new PrecioServicioVehiculoDto
                    {
                        IdTipoVehiculo = precio.IdTipoVehiculo,
                        NombreTipoVehiculo = tiposPorId.TryGetValue(precio.IdTipoVehiculo, out var tipo)
                            ? tipo.Nombre : $"Tipo #{precio.IdTipoVehiculo}",
                        Precio = precio.Precio,
                        PrecioBaseComision = precio.PrecioBaseComision
                    }).OrderBy(precio => precio.NombreTipoVehiculo).ToList()
                };
    }
}
