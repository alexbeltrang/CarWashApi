using Carwash.API.Context;
using Carwash.API.DTOs;
using Carwash.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;

namespace Carwash.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class FormaPagoController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IFormaPagoAdministracionService _administration;

        public FormaPagoController(
            AppDbContext context,
            IFormaPagoAdministracionService administration)
        {
            _context = context;
            _administration = administration;
        }

        [HttpGet("GetAll")]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
        {
            var data = await _context.FormaPagos.ToListAsync(cancellationToken);
            return Ok(data);
        }

        /// <summary>Returns all payment methods for administrators.</summary>
        [HttpGet("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(IReadOnlyList<FormaPagoResponse>), StatusCodes.Status200OK)]
        public async Task<ActionResult<IReadOnlyList<FormaPagoResponse>>> GetAdministracion(
            CancellationToken cancellationToken) =>
            Ok(await _administration.GetAllAsync(cancellationToken));

        /// <summary>Returns one payment method for administrators.</summary>
        [HttpGet("Administracion/{id:int}")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(FormaPagoResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<FormaPagoResponse>> GetAdministracionPorId(
            int id,
            CancellationToken cancellationToken)
        {
            var formaPago = await _administration.GetByIdAsync(id, cancellationToken);
            return formaPago is null ? NotFound() : Ok(formaPago);
        }

        /// <summary>Creates a missing standard payment category for administrators.</summary>
        [HttpPost("Administracion")]
        [Authorize(Policy = AdministradorAuthorizationHandler.PolicyName)]
        [ProducesResponseType(typeof(FormaPagoResponse), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<FormaPagoResponse>> CrearAdministracion(
            [FromBody] CreateFormaPagoRequest request,
            CancellationToken cancellationToken)
        {
            var nombre = request.Nombre.Trim();
            var canonicalName = FormaPagoCategorias.Canonicalizar(nombre);
            if (canonicalName is null
                || !string.Equals(nombre, canonicalName, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new ProblemDetails { Title = "Seleccione una categoría de pago estándar." });

            var formaPago = await _administration.CreateIfMissingAsync(canonicalName, cancellationToken);
            if (formaPago is null)
                return Conflict(new ProblemDetails { Title = "La categoría de pago ya está registrada." });

            return CreatedAtAction(nameof(GetAdministracionPorId),
                new { id = formaPago.IdFormaPago }, formaPago);
        }
    }
}
