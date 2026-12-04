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
    public class OperariosController : ControllerBase
    {
        private readonly AppDbContext _context;

        public OperariosController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/Operarios
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var data = await _context.Operarios.ToListAsync();
            return Ok(data);
        }

        // GET: api/Operarios/5
        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var operario = await _context.Operarios.FindAsync(id);

            if (operario == null)
                return NotFound();

            return Ok(operario);
        }

        // GET: api/Operarios/getOperariosActivos
        [HttpGet("getOperariosActivos")]
        public async Task<IActionResult> getOperariosActivos()
        {
            var operarios = await _context.Operarios.Where(o => o.isDelete == false).ToListAsync();

            if (operarios == null || operarios.Count == 0)
                return NotFound();

            return Ok(operarios);
        }

        [HttpGet("OperadoresDisponibles")]
        public async Task<IActionResult> OperadoresDisponibles()
        {
            try
            {
                var ocupados = _context.Turnos
                    .Where(t => t.idOperario != null && t.OperadorOcupado == true)
                    .Select(t => t.idOperario);

                var operadoresDisponibles = await _context.Operarios
                    .Where(o => o.isDelete == false && !ocupados.Contains(o.idOperario))
                    .Select(o => new OperariosDTO
                    {
                        idOperario = o.idOperario,
                        Nombres = o.Nombres,
                        Apellidos = o.Apellidos
                    })
                    .ToListAsync();

                return Ok(operadoresDisponibles);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error al obtener operadores disponibles: {ex.Message}");
            }
        }

        [HttpGet("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<ActionResult<OperarioAdministracionCatalogoDto>> GetAdministracion(CancellationToken cancellationToken)
        {
                var operarios = await _context.Operarios.AsNoTracking()
                    .OrderBy(row => row.isDelete)
                    .ThenBy(row => row.Apellidos)
                    .ThenBy(row => row.Nombres)
                    .ThenBy(row => row.idOperario)
                    .ToListAsync(cancellationToken);
                var ids = operarios.Select(row => row.idOperario).ToArray();
                var comisiones = await _context.OperarioComisiones.AsNoTracking()
                    .Where(row => ids.Contains(row.idOperario))
                    .OrderBy(row => row.idOperario).ThenBy(row => row.DiaSemana)
                    .ToListAsync(cancellationToken);
                var comisionesPorOperario = comisiones.GroupBy(row => row.idOperario)
                    .ToDictionary(group => group.Key, group => group.Select(ToDto).ToList());

                return Ok(new OperarioAdministracionCatalogoDto
                {
                    Operarios = operarios.Select(row => ToDto(
                        row, comisionesPorOperario.GetValueOrDefault(row.idOperario) ?? [])).ToList()
                });
        }

            [HttpPost("Administracion")]
            [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
            public async Task<ActionResult<OperarioAdministracionDto>> CrearAdministracion(
                [FromBody] GuardarOperarioAdministracionDto request,
                CancellationToken cancellationToken)
            {
                NormalizarDatos(request);
                var error = ValidarDatos(request);
                if (error != null) return BadRequest(error);

                var reglas = request.Comisiones!.Select(Normalizar).ToList();
                error = ValidarComisiones(reglas);
                if (error != null) return BadRequest(error);

                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                var operario = new Operarios();
                ActualizarDatos(operario, request);
                _context.Operarios.Add(operario);
                await _context.SaveChangesAsync(cancellationToken);

                foreach (var regla in reglas)
                    regla.idOperario = operario.idOperario;
                _context.OperarioComisiones.AddRange(reglas);
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Ok(ToDto(operario, reglas.Select(ToDto).ToList()));
            }

            [HttpPut("Administracion/{id:int}")]
            [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
            public async Task<ActionResult<OperarioAdministracionDto>> ActualizarAdministracion(
                int id,
                [FromBody] GuardarOperarioAdministracionDto request,
                CancellationToken cancellationToken)
            {
                NormalizarDatos(request);
                var error = ValidarDatos(request);
                if (error != null) return BadRequest(error);

                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                var operario = await _context.Operarios.SingleOrDefaultAsync(
                    row => row.idOperario == id, cancellationToken);
                if (operario == null) return NotFound();

                var actuales = await _context.OperarioComisiones
                    .Where(row => row.idOperario == id)
                    .ToListAsync(cancellationToken);
                var solicitadas = request.Comisiones!;
                var idsSolicitados = solicitadas.Where(row => row.IdOperarioComision.GetValueOrDefault() > 0)
                    .Select(row => row.IdOperarioComision!.Value).ToArray();
                if (idsSolicitados.Distinct().Count() != idsSolicitados.Length
                    || solicitadas.Any(row => row.IdOperarioComision < 0)
                    || solicitadas.Where(row => row.IdOperarioComision.GetValueOrDefault() > 0)
                        .Any(row => actuales.All(actual => actual.IdOperarioComision != row.IdOperarioComision)))
                    return BadRequest("Una comision no pertenece a este operario o esta repetida.");

                var solicitadasPorId = solicitadas.Where(row => row.IdOperarioComision.GetValueOrDefault() > 0)
                    .ToDictionary(row => row.IdOperarioComision!.Value);
                var reglasResultantes = actuales.Select(actual =>
                    solicitadasPorId.TryGetValue(actual.IdOperarioComision, out var cambio)
                        ? Normalizar(cambio)
                        : actual).ToList();
                reglasResultantes.AddRange(solicitadas
                    .Where(row => row.IdOperarioComision.GetValueOrDefault() == 0)
                    .Select(Normalizar));

                error = ValidarComisiones(reglasResultantes);
                if (error != null) return BadRequest(error);

                ActualizarDatos(operario, request);
                foreach (var regla in actuales)
                {
                    if (!solicitadasPorId.TryGetValue(regla.IdOperarioComision, out var cambio))
                        continue;
                    CopiarRegla(regla, Normalizar(cambio));
                }

                var nuevas = reglasResultantes.Where(row => row.IdOperarioComision == 0).ToList();
                foreach (var regla in nuevas)
                    regla.idOperario = id;
                _context.OperarioComisiones.AddRange(nuevas);
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Ok(ToDto(operario, reglasResultantes.Select(ToDto).ToList()));
        }

        // POST: api/Operarios
        [HttpPost]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<IActionResult> Create([FromBody] Operarios operario)
        {

            _context.Operarios.Add(operario);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetById), new { id = operario.idOperario }, operario);
        }

        // PUT: api/Operarios/5
        [HttpPut("ActualizarOperario/{id}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<IActionResult> Update(int id, [FromBody] Operarios operario)
        {
            if (id != operario.idOperario)
                return BadRequest();

            _context.Entry(operario).State = EntityState.Modified;

            await _context.SaveChangesAsync();

            return NoContent();
        }

        // DELETE: api/Operarios/5
        [HttpDelete("{id}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        public async Task<IActionResult> Delete(int id)
        {
            var operario = await _context.Operarios.FindAsync(id);

            if (operario == null)
                return NotFound();

            operario.isDelete = true;
            await _context.SaveChangesAsync();

            return NoContent();
        }

        private static string? ValidarDatos(GuardarOperarioAdministracionDto request)
        {
            if (string.IsNullOrWhiteSpace(request.Nombres) || request.Nombres.Trim().Length > 80)
                return "Los nombres son obligatorios y no pueden superar 80 caracteres.";
            if (string.IsNullOrWhiteSpace(request.Apellidos) || request.Apellidos.Trim().Length > 80)
                return "Los apellidos son obligatorios y no pueden superar 80 caracteres.";
            if (request.Email?.Length > 150)
                return "El correo no puede superar 150 caracteres.";
            if (request.Celular?.Length > 20)
                return "El celular no puede superar 20 caracteres.";
            if (request.Comisiones == null)
                return "Debe enviar las reglas de comision.";
            return null;
        }

        private static void NormalizarDatos(GuardarOperarioAdministracionDto request)
        {
            request.Nombres = request.Nombres?.Trim().ToUpperInvariant();
            request.Apellidos = request.Apellidos?.Trim().ToUpperInvariant();
            request.Email = string.IsNullOrWhiteSpace(request.Email)
                ? null
                : request.Email.Trim().ToLowerInvariant();
            request.Celular = string.IsNullOrWhiteSpace(request.Celular)
                ? null
                : request.Celular.Trim();
        }

        private static string? ValidarComisiones(IReadOnlyCollection<OperarioComisiones> reglas)
        {
            if (reglas.Any(row => row.DiaSemana is < 0 or > 6))
                return "El dia de semana debe estar entre domingo (0) y sabado (6).";
            if (reglas.Any(row => row.Porcentaje is <= 0 or > 100))
                return "Cada porcentaje debe ser mayor que 0 y menor o igual que 100.";
            if (reglas.Count != 7 || Enumerable.Range(0, 7).Any(day =>
                reglas.Count(row => row.DiaSemana == day) != 1))
                return "Debe existir exactamente una comision para cada dia de la semana.";
            return null;
        }

        private static void ActualizarDatos(Operarios operario, GuardarOperarioAdministracionDto request)
        {
            operario.Nombres = request.Nombres!;
            operario.Apellidos = request.Apellidos!;
            operario.Email = request.Email;
            operario.Celular = request.Celular;
            operario.isDelete = request.IsDelete;
        }

        private static OperarioComisiones Normalizar(OperarioComisionAdministracionDto request) => new()
        {
            IdOperarioComision = request.IdOperarioComision.GetValueOrDefault(),
            DiaSemana = request.DiaSemana,
            Porcentaje = request.Porcentaje
        };

        private static void CopiarRegla(OperarioComisiones target, OperarioComisiones source)
        {
            target.DiaSemana = source.DiaSemana;
            target.Porcentaje = source.Porcentaje;
        }

        private static OperarioAdministracionDto ToDto(Operarios operario, List<OperarioComisionAdministracionDto> comisiones) => new()
        {
            IdOperario = operario.idOperario,
            Nombres = operario.Nombres,
            Apellidos = operario.Apellidos,
            Email = operario.Email,
            Celular = operario.Celular,
            IsDelete = operario.isDelete,
            Comisiones = comisiones
        };

        private static OperarioComisionAdministracionDto ToDto(OperarioComisiones regla) => new()
        {
            IdOperarioComision = regla.IdOperarioComision,
            DiaSemana = regla.DiaSemana,
            Porcentaje = regla.Porcentaje
        };

    }
}
