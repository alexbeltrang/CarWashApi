using System.Drawing;
using System.Drawing.Printing;
using System.Runtime.Versioning;
using Carwash.Printing.Contracts;

namespace Carwash.Printing.Windows;

public interface IReceiptPrinter
{
    void Submit(string printerName, string snapshot, int widthMm, string documentName);
}

public sealed class PrinterUnavailableException : IOException;
public sealed class PrintPreparationException(Exception innerException) : IOException("PRINT_PREPARATION_FAILED", innerException);
public sealed class PrintSubmissionUnknownException(Exception innerException) : IOException("PRINT_RESULT_UNKNOWN", innerException);

[SupportedOSPlatform("windows")]
public sealed class WindowsReceiptPrinter(int maximumPaperWidthMm = 80) : IReceiptPrinter
{
    public void Submit(string printerName, string snapshot, int widthMm, string documentName)
    {
        if (string.IsNullOrWhiteSpace(printerName) || widthMm is not (58 or 60 or 80)
            || maximumPaperWidthMm is not (58 or 60 or 80))
            throw new PrinterUnavailableException();

        try
        {
            widthMm = Math.Min(widthMm, maximumPaperWidthMm);
            var receipt = PrintPayloadReader.ReadSnapshot(snapshot);
            using var logoStream = receipt.LogoBase64 is null ? null : new MemoryStream(Convert.FromBase64String(receipt.LogoBase64));
            using var logo = logoStream is null ? null : Image.FromStream(logoStream);
            using var document = new PrintDocument();
            document.PrinterSettings.PrinterName = printerName;
            document.PrinterSettings.Copies = 1;
            document.PrinterSettings.PrintToFile = false;
            if (!document.PrinterSettings.IsValid) throw new PrinterUnavailableException();
            document.PrintController = new StandardPrintController();
            document.DocumentName = documentName;
            var paperWidth = (int)Math.Round(widthMm * 100m / 25.4m);
            var paper = document.PrinterSettings.PaperSizes.Cast<PaperSize>()
                .Where(size => IsPaperWidth(size.Width, widthMm)).OrderBy(size => size.Height).FirstOrDefault();
            document.DefaultPageSettings.PaperSize = paper ?? new PaperSize($"CarWash {widthMm} mm", paperWidth,
                document.DefaultPageSettings.PaperSize.Height);
            document.DefaultPageSettings.Margins = new Margins(8, 8, 8, 8);
            var offset = 0;
            document.BeginPrint += (_, _) => offset = 0;
            document.PrintPage += (_, args) =>
            {
                var width = Math.Min(args.MarginBounds.Width, paperWidth - 16);
                offset = DrawDocumentPage(args.Graphics!, new Rectangle(args.MarginBounds.Left, args.MarginBounds.Top,
                    width, args.MarginBounds.Height), receipt.Texto, logo, offset);
                args.HasMorePages = offset < receipt.Texto.Length;
            };
            if (!document.PrinterSettings.IsValid) throw new PrinterUnavailableException();
            try { document.Print(); }
            catch (Exception error) { throw new PrintSubmissionUnknownException(error); }
        }
        catch (PrinterUnavailableException) { throw; }
        catch (PrintSubmissionUnknownException) { throw; }
        catch (Exception error) { throw new PrintPreparationException(error); }
    }

    public static bool IsPaperWidth(int widthHundredthsOfInch, int widthMm) =>
        Math.Abs(widthHundredthsOfInch - (int)Math.Round(widthMm * 100m / 25.4m)) <= 2;

    public static bool Is80Mm(int widthHundredthsOfInch) => IsPaperWidth(widthHundredthsOfInch, 80);

    public static int DrawDocumentPage(Graphics graphics, Rectangle bounds, string text, Image? logo, int offset)
    {
        if (offset == 0 && logo is not null)
        {
            var scale = Math.Min(Math.Min(160f, bounds.Width) / logo.Width, Math.Min(100f, bounds.Height / 3f) / logo.Height);
            var width = logo.Width * scale;
            var height = logo.Height * scale;
            graphics.DrawImage(logo, bounds.Left + (bounds.Width - width) / 2f, bounds.Top, width, height);
            var used = (int)Math.Ceiling(height) + 10;
            bounds = new Rectangle(bounds.Left, bounds.Top + used, bounds.Width, bounds.Height - used);
        }
        return DrawPage(graphics, bounds, text, offset);
    }

    public static int DrawPage(Graphics graphics, Rectangle bounds, string text, int offset)
    {
        using var font = new Font("Consolas", 9);
        using var format = StringFormat.GenericTypographic;
        format.FormatFlags &= ~StringFormatFlags.NoClip;
        var remaining = text[offset..];
        graphics.MeasureString(remaining, font, bounds.Size, format, out var characters, out _);
        if (characters <= 0) throw new IOException("PRINT_LAYOUT_UNAVAILABLE");
        graphics.DrawString(remaining[..characters], font, Brushes.Black, bounds, format);
        return offset + characters;
    }
}
