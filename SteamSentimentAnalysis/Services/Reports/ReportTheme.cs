using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SteamSentimentAnalysis.Services.Reports;

/// <summary>Estilo visual compartido por los reportes y componentes reutilizables.</summary>
public static class ReportTheme
{
  public static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

  // Tinta y superficies
  public const string Ink = "#0b0b0b";
  public const string InkSecondary = "#52514e";
  public const string InkMuted = "#898781";
  public const string Hairline = "#e1e0d9";
  public const string Surface = "#f6f6f3";
  public const string Brand = "#1b2838";
  public const string Accent = "#2a78d6";

  // Sentimiento (polaridad: azul ↔ rojo con gris neutro en el centro)
  public const string Positive = "#2a78d6";
  public const string Neutral = "#8f8d86";
  public const string Negative = "#e34948";
  public const string Irrelevant = "#d9d7cf";

  public static string N(double n) => n.ToString("N0", Es);
  public static string Pct(double pct) => pct.ToString("0.0", Es) + " %";
  public static string Dec(double v, int digits = 2) => v.ToString("N" + digits, Es);
  public static string Date(DateTime? d) => d?.ToString("dd MMM yyyy", Es) ?? "—";

  public static void PageSetup(PageDescriptor page)
  {
    page.Size(PageSizes.A4);
    page.MarginHorizontal(2, Unit.Centimetre);
    page.MarginVertical(1.6f, Unit.Centimetre);
    page.PageColor(Colors.White);
    page.DefaultTextStyle(x => x.FontFamily(Fonts.Lato).FontSize(10).FontColor(Ink).LineHeight(1.35f));
  }

  public static void RunningHeader(IContainer container, string title, string subtitle)
  {
    container.PaddingBottom(10).BorderBottom(0.6f).BorderColor(Hairline).PaddingBottom(6).Row(row =>
    {
      row.RelativeItem().Text(t =>
      {
        t.Span(title).SemiBold().FontSize(9).FontColor(Brand);
        t.Span("  ·  " + subtitle).FontSize(9).FontColor(InkMuted);
      });
      row.AutoItem().AlignRight().Text("Steam Sentiment Analysis").FontSize(8).FontColor(InkMuted);
    });
  }

  public static void Footer(IContainer container, DateTime generatedAt)
  {
    container.PaddingTop(6).BorderTop(0.6f).BorderColor(Hairline).PaddingTop(5).Row(row =>
    {
      row.RelativeItem().Text($"Generado el {generatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Es)} · Datos: Steam Web API (IUserReviewsService)")
        .FontSize(7.5f).FontColor(InkMuted);
      row.AutoItem().AlignRight().Text(t =>
      {
        t.DefaultTextStyle(x => x.FontSize(8).FontColor(InkSecondary));
        t.Span("Página ");
        t.CurrentPageNumber();
        t.Span(" de ");
        t.TotalPages();
      });
    });
  }

  public static void SectionTitle(IContainer container, string number, string title)
  {
    // Evita títulos huérfanos al final de una página.
    container.EnsureSpace(280).PaddingTop(6).PaddingBottom(8).Row(row =>
    {
      row.AutoItem().Text(number).FontSize(15).Bold().FontColor(Accent);
      row.ConstantItem(8);
      row.RelativeItem().Text(title).FontSize(15).Bold().FontColor(Brand);
    });
  }

  public static void SubTitle(IContainer container, string title) =>
    container.EnsureSpace(90).PaddingTop(8).PaddingBottom(4).Text(title).FontSize(11).SemiBold().FontColor(Brand);

  public static void Caption(IContainer container, string text) =>
    container.PaddingTop(3).PaddingBottom(6).Text(text).FontSize(8).Italic().FontColor(InkMuted);

  public static void Paragraph(IContainer container, string text) =>
    container.PaddingBottom(6).Text(text).Justify();

  /// <summary>Párrafo con encabezado en línea ("Relevancia. Texto...").</summary>
  public static void Paragraph(IContainer container, string lead, string text) =>
    container.PaddingBottom(6).Text(t =>
    {
      t.Justify();
      t.Span(lead + " ").SemiBold().FontColor(Brand);
      t.Span(text);
    });

  public static void Kpi(IContainer container, string label, string value, string? note = null, string? swatch = null)
  {
    container.Background(Surface).Padding(9).Column(col =>
    {
      col.Item().Row(r =>
      {
        if (swatch is not null)
        {
          r.ConstantItem(7).Height(7).PaddingTop(2).Background(swatch);
          r.ConstantItem(5);
        }
        r.RelativeItem().Text(label).FontSize(8).FontColor(InkSecondary);
      });
      col.Item().PaddingTop(3).Text(value).FontSize(17).Bold().FontColor(Ink);
      if (note is not null)
        col.Item().Text(note).FontSize(7.5f).FontColor(InkMuted);
    });
  }

  public static IContainer HeaderCell(IContainer c) =>
    c.Background(Brand).PaddingVertical(5).PaddingHorizontal(6)
      .DefaultTextStyle(x => x.FontSize(8.5f).SemiBold().FontColor(Colors.White));

  public static IContainer BodyCell(IContainer c) =>
    c.BorderBottom(0.5f).BorderColor(Hairline).PaddingVertical(4).PaddingHorizontal(6)
      .DefaultTextStyle(x => x.FontSize(8.5f));

  public static void Chart(IContainer container, string svg) =>
    container.PaddingVertical(4).Svg(svg).FitWidth();
}
