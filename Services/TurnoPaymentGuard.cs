using Carwash.API.Context;
using Carwash.API.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Carwash.API.Services;

internal static class TurnoPaymentGuard
{
    internal static Task<bool> TienePagosAsync(
        AppDbContext context,
        Turnos turn,
        CancellationToken cancellationToken) =>
        turn.Pagado
            ? Task.FromResult(true)
            : context.TurnosMovimientos.AnyAsync(
                movement => movement.IdTurno == turn.IdTurno,
                cancellationToken);
}
