using System.Globalization;
using System.Text;

namespace Carwash.API.Services;

public static class FormaPagoCategorias
{
    public static string? Canonicalizar(string? nombre) =>
        CodigoContable(nombre) switch
        {
            "EFECTIVO" => "Efectivo",
            "TRANSFERENCIA" => "Transferencia",
            "DATAFONO" => "Datafono",
            "CREDITO" => "Credito",
            _ => null
        };

    public static string CodigoContable(string? nombre)
    {
        var normalized = new string((nombre ?? string.Empty).Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray()).Trim().ToUpperInvariant();

        return normalized switch
        {
            "EFECTIVO" => "EFECTIVO",
            "TRANSFERENCIA" or "TRANSFERENCIAS" => "TRANSFERENCIA",
            "DATAFONO" => "DATAFONO",
            "CREDITO" => "CREDITO",
            _ => string.Empty
        };
    }
}
