using System.Text.Json;

namespace Carwash.Printing.Contracts;

public sealed record AgentSessionRequest(Guid SessionId);

public sealed record ClaimPrintJobRequest(Guid SessionId, Guid ClaimRequestId);

public sealed record ClaimedPrintJobDto(Guid SolicitudId, Guid ClaimRequestId, Guid SessionId,
    string Estado, int AnchoMm, string Snapshot);

public sealed record ReportPrintResultRequest(Guid SessionId, Guid ClaimRequestId, string Estado, string? ErrorCodigo);

public sealed record CreatePrintAgentRequest(string Nombre);

public sealed record PrintAgentEnrollmentDto(Guid Id, string Nombre, string Token, DateTimeOffset CreadoEn);

public sealed record PrintAgentDto(Guid Id, string Nombre, DateTimeOffset CreadoEn,
    DateTimeOffset? UltimaConexionEn, DateTimeOffset? RevocadoEn);

public sealed record ReceiptPrintSnapshot(int Version, string Texto, string? LogoBase64, string? DocumentId = null);

public static class PrintPayloadReader
{
    public const string ReceiptPrefix = "CARWASH-RECEIPT-1\n";
    public const string InvoicePrefix = "CARWASH-INVOICE-1\n";

    public static bool IsInvoice(string payload) => payload.StartsWith(InvoicePrefix, StringComparison.Ordinal);

    public static ReceiptPrintSnapshot ReadSnapshot(string payload)
    {
        var prefix = IsInvoice(payload) ? InvoicePrefix : ReceiptPrefix;
        if (!payload.StartsWith(prefix, StringComparison.Ordinal)) return new(1, payload, null);
        var result = JsonSerializer.Deserialize<ReceiptPrintSnapshot>(payload[prefix.Length..]);
        return result is { Version: 1, Texto.Length: > 0 } ? result : throw new IOException("PRINT_SNAPSHOT_INVALID");
    }
}
