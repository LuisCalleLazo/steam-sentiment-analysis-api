using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SteamSentimentAnalysis.DTOs;
using static SteamSentimentAnalysis.Services.Reports.ReportTheme;

namespace SteamSentimentAnalysis.Services.Reports;

/// <summary>Informe comparativo de todos los juegos analizados.</summary>
public class RankingReportDocument(List<RankedGameDto> games, DateTime generatedAt) : IDocument
{
  private const int ChartLimit = 15;

  public DocumentMetadata GetMetadata() => new()
  {
    Title = "Ranking comparativo de sentimiento — Steam",
    Author = "Steam Sentiment Analysis",
    CreationDate = generatedAt
  };

  public void Compose(IDocumentContainer container)
  {
    container.Page(page =>
    {
      PageSetup(page);
      page.Header().Element(c => RunningHeader(c, "Ranking comparativo", games.Count == 1 ? "1 juego analizado" : $"{games.Count} juegos analizados"));
      page.Footer().Element(c => Footer(c, generatedAt));
      page.Content().Column(col =>
      {
        col.Spacing(4);
        col.Item().Text("Ranking comparativo de sentimiento").FontSize(22).Bold().FontColor(Brand);
        col.Item().Text($"Generado el {generatedAt.ToLocalTime().ToString("dd 'de' MMMM 'de' yyyy", Es)}")
          .FontSize(9).FontColor(InkMuted);

        var reviews = games.Sum(g => g.TotalReviews);
        var relevant = games.Sum(g => g.Relevant);
        var positive = games.Sum(g => g.Positive);
        col.Item().PaddingTop(10).Row(row =>
        {
          row.Spacing(6);
          row.RelativeItem().Element(c => Kpi(c, "Juegos analizados", N(games.Count)));
          row.RelativeItem().Element(c => Kpi(c, "Reseñas analizadas", N(reviews)));
          row.RelativeItem().Element(c => Kpi(c, "Reseñas relevantes", N(relevant)));
          row.RelativeItem().Element(c => Kpi(c, "Positivas (global)", Pct(relevant == 0 ? 0 : positive * 100.0 / relevant), null, Positive));
        });

        col.Item().Element(c => SectionTitle(c, "1.", "Metodología del ranking"));
        col.Item().Element(c => Paragraph(c,
          "Los juegos se ordenan por el límite inferior del intervalo de confianza de Wilson (95 %) para la proporción " +
          "de reseñas positivas frente a negativas. A diferencia del porcentaje simple, este criterio penaliza las " +
          "muestras pequeñas: un juego con 3 reseñas positivas de 3 no supera a otro con 950 de 1.000. Solo se " +
          "consideran las reseñas relevantes (las que opinan sobre el juego)."));

        var top = games.Take(ChartLimit).ToList();
        col.Item().Element(c => SectionTitle(c, "2.", "Puntuación de Wilson"));
        col.Item().Element(c => Chart(c, SvgCharts.HorizontalBars(
          top.Select(g => $"{g.Rank}. {g.Title}").ToList(),
          top.Select(g => g.WilsonScore).ToList(),
          Positive, v => Pct(v), max: 100)));
        col.Item().Element(c => Caption(c, top.Count == 1 ? "Figura 1. Límite inferior de Wilson (%)." : $"Figura 1. Límite inferior de Wilson (%) de los {top.Count} primeros juegos."));

        col.Item().Element(c => SectionTitle(c, "3.", "Distribución del sentimiento por juego"));
        col.Item().Element(c => Chart(c, SvgCharts.Stacked100Rows(
          top.Select(g => Short(g.Title)).ToList(),
          [
            new("Positivo", Positive, top.Select(g => (double)g.Positive).ToList()),
            new("Neutral", Neutral, top.Select(g => (double)g.Neutral).ToList()),
            new("Negativo", Negative, top.Select(g => (double)g.Negative).ToList())
          ],
          top.Select(g => "n = " + N(g.Relevant)).ToList())));
        col.Item().Element(c => Caption(c, "Figura 2. Proporción de reseñas positivas, neutrales y negativas."));

        col.Item().PageBreak();
        col.Item().Element(c => SectionTitle(c, "4.", "Tabla comparativa"));
        col.Item().Table(table =>
        {
          table.ColumnsDefinition(c =>
          {
            c.ConstantColumn(24);
            c.RelativeColumn(4);
            c.RelativeColumn(1.6f);
            c.RelativeColumn(1.4f);
            c.RelativeColumn(1.4f);
            c.RelativeColumn(1.4f);
            c.RelativeColumn(1.4f);
            c.RelativeColumn(1.4f);
          });
          table.Header(h =>
          {
            h.Cell().Element(HeaderCell).Text("#");
            h.Cell().Element(HeaderCell).Text("Juego");
            h.Cell().Element(HeaderCell).AlignRight().Text("Reseñas");
            h.Cell().Element(HeaderCell).AlignRight().Text("Positivas");
            h.Cell().Element(HeaderCell).AlignRight().Text("Neutrales");
            h.Cell().Element(HeaderCell).AlignRight().Text("Negativas");
            h.Cell().Element(HeaderCell).AlignRight().Text("Wilson");
            h.Cell().Element(HeaderCell).AlignRight().Text("Horas x̄");
          });

          foreach (var g in games)
          {
            table.Cell().Element(BodyCell).Text(g.Rank.ToString());
            table.Cell().Element(BodyCell).Text(g.Title);
            table.Cell().Element(BodyCell).AlignRight().Text(N(g.TotalReviews));
            table.Cell().Element(BodyCell).AlignRight().Text(Pct(g.PositivePct));
            table.Cell().Element(BodyCell).AlignRight().Text(Pct(g.Relevant == 0 ? 0 : g.Neutral * 100.0 / g.Relevant));
            table.Cell().Element(BodyCell).AlignRight().Text(Pct(g.NegativePct));
            table.Cell().Element(BodyCell).AlignRight().Text(Pct(g.WilsonScore));
            table.Cell().Element(BodyCell).AlignRight().Text(Dec(g.AverageHours, 1));
          }
        });
        col.Item().Element(c => Caption(c,
          "Tabla 1. Porcentajes calculados sobre las reseñas relevantes de cada juego. Horas x̄: media de horas jugadas al reseñar."));
      });
    });
  }

  private static string Short(string s) => s.Length <= 22 ? s : s[..21] + "…";
}
