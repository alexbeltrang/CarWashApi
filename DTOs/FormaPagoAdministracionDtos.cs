using System.ComponentModel.DataAnnotations;

namespace Carwash.API.DTOs;

/// <summary>Payload used to create one missing standard payment category.</summary>
public sealed record CreateFormaPagoRequest
{
    [Required, StringLength(50)]
    public required string Nombre { get; init; }
}

/// <summary>Payment method returned by the administration API.</summary>
public sealed record FormaPagoResponse(int IdFormaPago, string? Nombre);
