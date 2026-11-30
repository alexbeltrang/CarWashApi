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
    [Authorize]
    [Route("api/[controller]")]
    public class TurnoServiciosController : ControllerBase
    {
        private readonly AppDbContext _context;

        public TurnoServiciosController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet("Cancelaciones")]
        public async Task<IActionResult> Cancelaciones(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50,
            CancellationToken cancellationToken = default)
        {
            if (page < 1 || pageSize < 1 || pageSize > 100 ||
                (long)(page - 1) * pageSize > int.MaxValue)
                return BadRequest("Parámetros de paginación inválidos.");

            var total = await _context.TurnoCancelaciones.LongCountAsync(cancellationToken);
            var records = await _context.TurnoCancelaciones
                .AsNoTracking()
                .OrderByDescending(entry => entry.FechaHoraCancelacionUtc)
                .ThenByDescending(entry => entry.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);
            var items = records.Select(entry => new TurnoCancelacionDto
                {
                    Id = entry.Id,
                    IdTurno = entry.IdTurno,
                    NumeroTurno = entry.NumeroTurno,
                    Observacion = entry.Observacion,
                    Servicios = System.Text.Json.JsonSerializer.Deserialize<List<TurnoCancelacionServicioDto>>(
                        entry.ServiciosJson) ?? throw new InvalidDataException("Snapshot de cancelación inválido."),
                    SaldoPendienteAnulado = entry.SaldoPendienteAnulado,
                    FechaHoraCancelacionUtc = entry.FechaHoraCancelacionUtc
                })
                .ToList();

            return Ok(new TurnoCancelacionesPageDto
            {
                Total = total,
                Page = page,
                PageSize = pageSize,
                Items = items
            });
        }

        // GET: api/CajaDiaria
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var data = await _context.TurnoServicios.ToListAsync();
            return Ok(data);
        }

        // GET: api/Turnos/5
        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var turno = await _context.TurnoServicios.FindAsync(id);

            if (turno == null)
                return NotFound();

            return Ok(turno);
        }

        private async Task<IActionResult?> GuardAsync(params int[] identifiers)
        {
            foreach (var identifier in identifiers.Distinct())
            {
                var turn = await _context.Turnos.AsNoTracking().SingleOrDefaultAsync(row => row.IdTurno == identifier);
                if (turn == null) return CajaHttp.Error(HttpContext, 404, "NOT_FOUND");
                if (await _context.TurnoCancelaciones.AnyAsync(row => row.IdTurno == identifier))
                    return CajaHttp.Error(HttpContext, 409, "TURN_ALREADY_CANCELLED");
                if (turn.Estado || turn.PagadoNomina || await _context.Facturas.AnyAsync(row => row.IdTurno == identifier))
                    return CajaHttp.Error(HttpContext, 409, "DEPENDENCY_LOCKED");
            }
            return null;
        }

        // POST: api/Turnos
        [HttpPost("RegistrarTurnoServicio")]
        public async Task<IActionResult> Create([FromBody] TurnoServicios turnoServicio)
        {
            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                var rejection = await GuardAsync(turnoServicio.IdTurno);
                if (rejection != null) return rejection;
                _context.TurnoServicios.Add(turnoServicio);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return CreatedAtAction(nameof(GetById), new { id = turnoServicio.idTunoServicios }, turnoServicio);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error al crear el turno servicio: {ex.Message}");
            }
        }

        // PUT: api/Turnos/5
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] TurnoServicios turnoServicio)
        {
            if (id != turnoServicio.idTunoServicios)
                return BadRequest();


            await using var transaction = await _context.Database.BeginTransactionAsync();
            var current = await _context.TurnoServicios.AsNoTracking().SingleOrDefaultAsync(row => row.idTunoServicios == id);
            if (current == null) return NotFound();
            var rejection = await GuardAsync(current.IdTurno, turnoServicio.IdTurno);
            if (rejection != null) return rejection;
            _context.Entry(turnoServicio).State = EntityState.Modified;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return NoContent();
        }

        // The active service relation identifies the turn; the whole turn is cancelled.
        [HttpDelete("{id:long}")]
        public async Task<IActionResult> Delete(
            long id,
            [FromBody] TurnoCancelacionRequest? request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request?.Observacion))
                return CajaHttp.Error(HttpContext, 400, "OBSERVATION_REQUIRED");
            var observacion = request.Observacion.Trim();

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var relation = await _context.TurnoServicios
                .SingleOrDefaultAsync(row => row.idTunoServicios == id, cancellationToken);

            if (relation == null)
                return NotFound();

            var turn = await _context.Turnos
                .SingleOrDefaultAsync(row => row.IdTurno == relation.IdTurno, cancellationToken);
            if (turn == null) return NotFound();
            if (await _context.TurnoCancelaciones.AnyAsync(row => row.IdTurno == turn.IdTurno, cancellationToken))
                return CajaHttp.Error(HttpContext, 409, "TURN_ALREADY_CANCELLED");
            if ((turn.Estado && !turn.Pagado) || turn.PagadoNomina ||
                await _context.Facturas.AnyAsync(row => row.IdTurno == turn.IdTurno, cancellationToken))
                return CajaHttp.Error(HttpContext, 409, "DEPENDENCY_LOCKED");
            if (relation.IsDeleted)
                return CajaHttp.Error(HttpContext, 409, "TURN_NOT_ACTIVE");

            var activeRelations = await _context.TurnoServicios
                .Where(row => row.IdTurno == turn.IdTurno && !row.IsDeleted)
                .ToListAsync(cancellationToken);
            if (activeRelations.Count == 0)
                return CajaHttp.Error(HttpContext, 409, "TURN_NOT_ACTIVE");

            var serviceIds = activeRelations.Select(row => row.idServicios).Distinct().ToArray();
            var serviceNames = await _context.Servicios
                .AsNoTracking()
                .Where(row => serviceIds.Contains(row.idServicio))
                .ToDictionaryAsync(row => row.idServicio, row => row.Nombre, cancellationToken);
            if (serviceIds.Any(serviceId => !serviceNames.ContainsKey(serviceId)))
                return CajaHttp.Error(HttpContext, 409, "SERVICE_NOT_FOUND");

            var movements = await _context.TurnosMovimientos
                .AsNoTracking()
                .Where(row => row.IdTurno == turn.IdTurno)
                .Select(row => new { row.Naturaleza, row.MontoPagado })
                .ToListAsync(cancellationToken);
            if (movements.Any(row => row.Naturaleza is not ("COBRO" or "CREDITO")))
                return CajaHttp.Error(HttpContext, 409, "INVALID_SOURCE_DATA");
            var received = movements
                .Where(row => row.Naturaleza == "COBRO")
                .Sum(row => row.MontoPagado);
            if (received < 0 || received > turn.Valor)
                return CajaHttp.Error(HttpContext, 409, "INVALID_SOURCE_DATA");

            var services = activeRelations.Select(row => new TurnoCancelacionServicioDto
            {
                IdTurnoServicio = row.idTunoServicios,
                IdServicio = row.idServicios,
                NombreServicio = serviceNames[row.idServicios]
            }).ToList();
            foreach (var activeRelation in activeRelations)
                activeRelation.IsDeleted = true;

            _context.TurnoCancelaciones.Add(new TurnoCancelacion
            {
                IdTurno = turn.IdTurno,
                NumeroTurno = turn.NumeroTurno,
                Observacion = observacion,
                ServiciosJson = System.Text.Json.JsonSerializer.Serialize(services),
                SaldoPendienteAnulado = turn.Valor - received,
                FechaHoraCancelacionUtc = DateTime.UtcNow
            });

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return NoContent();
        }
    }
}
