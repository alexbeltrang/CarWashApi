using Carwash.API.Modelos;

namespace Carwash.API.Services;

public static class OperarioComisionResolver
{
    public static List<OperarioComisiones> Aplicables(
        IEnumerable<OperarioComisiones> comisiones,
        DateTime fecha)
    {
        var dia = (int)fecha.DayOfWeek;
        return comisiones.Where(comision => comision.DiaSemana == dia)
            .ToList();
    }
}
