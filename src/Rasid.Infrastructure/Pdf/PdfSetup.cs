using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

namespace Rasid.Infrastructure.Pdf;

/// <summary>QuestPDF settings and fonts (ADR 0008). Process-wide, so it runs once.</summary>
public static class PdfSetup
{
    /// <summary>Arabic text. Latin letters and signs come from Lato, which ships inside QuestPDF.</summary>
    public const string Arabic = "Noto Naskh Arabic";
    public const string Latin = "Lato";

    private static readonly Lock Gate = new();
    private static bool done;

    public static void Run()
    {
        lock (Gate)
        {
            if (done)
            {
                return;
            }

            QuestPDF.Settings.License = LicenseType.Community;
            // Only our own fonts, so a PDF made on a laptop and in the container look the same.
            QuestPDF.Settings.UseSystemFonts = false;
            // A missing glyph would print as an empty box on a tax document; fail loudly instead.
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;

            var assembly = typeof(PdfSetup).Assembly;
            foreach (var name in new[] { "Rasid.Fonts.NotoNaskhArabic-Regular.ttf", "Rasid.Fonts.NotoNaskhArabic-Bold.ttf" })
            {
                using var stream = assembly.GetManifestResourceStream(name)
                    ?? throw new InvalidOperationException($"Font {name} is not embedded.");
                FontManager.RegisterFontFromStream(stream);
            }

            done = true;
        }
    }
}
