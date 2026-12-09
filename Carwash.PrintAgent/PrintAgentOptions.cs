namespace Carwash.PrintAgent;

public sealed class PrintAgentOptions
{
    public string ApiBaseUrl { get; set; } = "https://hbeltran-001-site1.ctempurl.com/";
    public string PrinterName { get; set; } = "";
    public int PollIntervalSeconds { get; set; } = 1;
    public int MaximumPaperWidthMm { get; set; } = 60;
}
