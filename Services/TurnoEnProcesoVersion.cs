using System.Security.Cryptography;
using System.Text.Json;
using Carwash.API.Modelos;

namespace Carwash.API.Services;

internal static class TurnoEnProcesoVersion
{
    public static string Create(Turnos turn, IEnumerable<int> serviceIds)
    {
        var snapshot = new
        {
            turn.IdTurno,
            turn.idCajaDiaria,
            turn.Estado,
            turn.Pagado,
            turn.PagadoNomina,
            turn.NombreCliente,
            turn.NumeroCelular,
            turn.CorreoElectronico,
            turn.Marca,
            turn.Observaciones,
            turn.IdTipoVehiculo,
            turn.Valor,
            turn.ValorBaseComision,
            turn.PorcentajeComision,
            turn.ValorComision,
            IdServicios = serviceIds.Distinct().Order().ToArray()
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot)));
    }
}
