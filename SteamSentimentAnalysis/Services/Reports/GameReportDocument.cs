using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Entities;
using static SteamSentimentAnalysis.Services.Reports.ReportTheme;

namespace SteamSentimentAnalysis.Services.Reports;

/// <summary>
/// Informe estadístico de un juego: portada, resumen ejecutivo, metodología, distribución,
/// evolución temporal, comparativas, estadística descriptiva, relevancia, reseñas
/// representativas y conclusiones. Todas las cifras provienen de <see cref="GameStatsDto"/>.
/// </summary>
public class GameReportDocument(
  GameStatsDto stats,
  CommentHighlightsDto highlights,
  byte[]? coverImage,
  DateTime generatedAt) : IDocument
{
  private string Title => string.IsNullOrWhiteSpace(stats.GameTitle) ? $"App {stats.GameId}" : stats.GameTitle;

  public DocumentMetadata GetMetadata() => new()
  {
    Title = $"Informe de análisis de sentimientos — {Title}",
    Author = "Steam Sentiment Analysis",
    Subject = "Análisis de relevancia y sentimiento de reseñas de Steam",
    CreationDate = generatedAt
  };

  public void Compose(IDocumentContainer container)
  {
    container.Page(page =>
    {
      PageSetup(page);
      page.Margin(0);
      page.Content().Element(ComposeCover);
    });

    container.Page(page =>
    {
      PageSetup(page);
      page.Header().Element(c => RunningHeader(c, "Informe de sentimientos", Title));
      page.Footer().Element(c => Footer(c, generatedAt));
      page.Content().Column(col =>
      {
        col.Spacing(4);
        col.Item().Element(SectionSummary);
        col.Item().Element(SectionMethodology);
        col.Item().PageBreak();
        col.Item().Element(SectionDistribution);
        col.Item().Element(SectionTimeline);
        col.Item().Element(SectionPlaytime);
        col.Item().Element(SectionDescriptive);
        col.Item().Element(SectionRelevance);
        col.Item().Element(SectionHighlights);
        col.Item().Element(SectionModels);
        col.Item().Element(SectionConclusions);
      });
    });
  }

  // ── Portada ───────────────────────────────────────────────────────────────
  private void ComposeCover(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().Background(Brand).PaddingHorizontal(2, Unit.Centimetre).PaddingTop(2.6f, Unit.Centimetre)
        .PaddingBottom(1.4f, Unit.Centimetre).Column(head =>
        {
          head.Item().Text("INFORME ESTADÍSTICO").FontSize(10).LetterSpacing(0.15f).FontColor("#8fb8e8");
          head.Item().PaddingTop(10).Text("Análisis de sentimientos de reseñas de Steam")
            .FontSize(26).Bold().FontColor(Colors.White).LineHeight(1.15f);
          head.Item().PaddingTop(14).Text(Title).FontSize(20).SemiBold().FontColor("#c7d5e0");
          if (!string.IsNullOrWhiteSpace(stats.Developer) || !string.IsNullOrWhiteSpace(stats.Category))
            head.Item().PaddingTop(4).Text(string.Join(" · ",
                new[] { stats.Developer, stats.Category }.Where(x => !string.IsNullOrWhiteSpace(x))))
              .FontSize(10).FontColor("#8fa3b5");
        });

      if (coverImage is not null)
        col.Item().PaddingHorizontal(2, Unit.Centimetre).PaddingTop(1.2f, Unit.Centimetre)
          .Image(coverImage).FitWidth();

      col.Item().PaddingHorizontal(2, Unit.Centimetre).PaddingTop(1.2f, Unit.Centimetre).Table(table =>
      {
        table.ColumnsDefinition(c =>
        {
          c.ConstantColumn(150);
          c.RelativeColumn();
        });

        void Row(string label, string value)
        {
          table.Cell().BorderBottom(0.5f).BorderColor(Hairline).PaddingVertical(6)
            .Text(label).FontSize(9).FontColor(InkSecondary);
          table.Cell().BorderBottom(0.5f).BorderColor(Hairline).PaddingVertical(6)
            .Text(value).FontSize(10).SemiBold();
        }

        Row("Steam App ID", stats.GameId);
        Row("Periodo analizado", PeriodText());
        Row("Reseñas analizadas", N(stats.TotalInRange));
        Row("Idioma de las reseñas", string.IsNullOrEmpty(stats.Language) ? "—" : stats.Language);
        Row("Fecha de generación", generatedAt.ToLocalTime().ToString("dd 'de' MMMM 'de' yyyy, HH:mm", Es));
        Row("Fuente de datos", "Steam Web API — IUserReviewsService/GetAppReviews");
      });
    });
  }

  // ── 1. Resumen ejecutivo ──────────────────────────────────────────────────
  private void SectionSummary(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().Element(c => SectionTitle(c, "1.", "Resumen ejecutivo"));
      col.Item().Element(c => Paragraph(c, stats.Summary));

      col.Item().PaddingTop(4).Row(row =>
      {
        row.Spacing(6);
        row.RelativeItem().Element(c => Kpi(c, "Positivas", Pct(stats.PositivePct), $"{N(stats.Positive)} reseñas", Positive));
        row.RelativeItem().Element(c => Kpi(c, "Neutrales", Pct(stats.NeutralPct), $"{N(stats.Neutral)} reseñas", Neutral));
        row.RelativeItem().Element(c => Kpi(c, "Negativas", Pct(stats.NegativePct), $"{N(stats.Negative)} reseñas", Negative));
      });
      col.Item().PaddingTop(6).Row(row =>
      {
        row.Spacing(6);
        row.RelativeItem().Element(c => Kpi(c, "Reseñas relevantes", N(stats.Relevant), $"de {N(stats.TotalInRange)} analizadas"));
        row.RelativeItem().Element(c => Kpi(c, "No clasificables", Pct(stats.IrrelevantPct), $"{N(stats.Irrelevant)} reseñas", Irrelevant));
        row.RelativeItem().Element(c => Kpi(c, "Aprobación mínima (95 %)", Pct(stats.WilsonPositiveLowerBound), "límite inferior de Wilson"));
      });

      if (stats.Insights.Count > 0)
      {
        col.Item().Element(c => SubTitle(c, "Hallazgos principales"));
        foreach (var insight in stats.Insights.Take(4))
          col.Item().PaddingBottom(3).Row(r =>
          {
            r.ConstantItem(12).Text("•").FontColor(Accent).Bold();
            r.RelativeItem().Text(insight).FontSize(9.5f);
          });
      }
    });
  }

  // ── 2. Datos y metodología ───────────────────────────────────────────────
  private void SectionMethodology(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().PaddingTop(10).Element(c => SectionTitle(c, "2.", "Datos y metodología"));
      col.Item().Element(c => SubTitle(c, "2.1 Obtención de los datos"));
      col.Item().Element(c => Paragraph(c,
        "Las reseñas se obtienen de la Web API oficial y gratuita de Steam (IUserReviewsService/GetAppReviews), " +
        "recorriendo todas las páginas disponibles mediante su cursor de paginación, de la más reciente a la más antigua. " +
        "Cada reseña se identifica por su recommendationid, que actúa como clave única en la base de datos: una reseña " +
        "nunca se almacena dos veces y, si su autor la edita, se actualiza el registro existente."));

      col.Item().PaddingTop(2).Table(table =>
      {
        table.ColumnsDefinition(c =>
        {
          c.RelativeColumn(2);
          c.RelativeColumn(3);
        });
        table.Header(h =>
        {
          h.Cell().Element(HeaderCell).Text("Indicador de cobertura");
          h.Cell().Element(HeaderCell).Text("Valor");
        });

        void Row(string k, string v)
        {
          table.Cell().Element(BodyCell).Text(k);
          table.Cell().Element(BodyCell).Text(v);
        }

        Row("Reseñas que informa Steam (idioma configurado)", stats.SteamTotalReviews > 0 ? N(stats.SteamTotalReviews) : "No disponible");
        Row("Reseñas almacenadas", N(stats.TotalStored));
        Row("Cobertura", stats.SteamTotalReviews > 0 ? Pct(stats.CoveragePct) : "—");
        Row("Pendientes de descarga", stats.SteamTotalReviews > 0 ? N(stats.PendingReviews) : "—");
        Row("Valoración global de Steam", string.IsNullOrEmpty(stats.SteamReviewScoreDesc) ? "—" : stats.SteamReviewScoreDesc);
        Row("Última sincronización", Date(stats.LastSyncAt));
        Row("Motor de análisis de texto", stats.AnalysisEngine);
      });

      col.Item().Element(c => SubTitle(c, "2.2 Clasificación en dos dimensiones"));
      col.Item().Element(c => Paragraph(c, "Relevancia.",
        "Antes de medir el sentimiento se determina si la reseña habla realmente del juego. Se descartan " +
        "los textos vacíos, el spam y el arte ASCII, los comentarios fuera de tema, los que carecen de contexto suficiente " +
        "y los que solo responden a otros usuarios. Las citas y las frases dirigidas a terceros se eliminan del texto " +
        "analizado. Las reseñas no clasificables no intervienen en los porcentajes de sentimiento."));
      col.Item().Element(c => Paragraph(c, "Sentimiento hacia el juego.",
        "Se combinan tres señales: la polaridad del modelo DistilBERT multilingüe ejecutado " +
        "en local, un léxico bilingüe que detecta opiniones mixtas y calificaciones explícitas (p. ej. «7/10») y la " +
        "recomendación explícita del autor en Steam. Cuando el tono del texto contradice la recomendación (sarcasmo, " +
        "ironía, críticas a otros jugadores) prevalece la postura del autor hacia el juego; las opiniones equilibradas " +
        "o descriptivas se clasifican como neutrales."));
      col.Item().Element(c => Paragraph(c, "Control de calidad.",
        $"En las reseñas cuyo texto tiene una polaridad clara el modelo coincide con la " +
        $"recomendación del autor en el {Pct(stats.ModelVoteAgreementPct)} de los casos. La confianza media de la " +
        $"clasificación es {Dec(stats.AverageConfidence * 100, 1)} %."));
    });
  }

  // ── 3. Distribución y comparativas ───────────────────────────────────────
  private void SectionDistribution(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().Element(c => SectionTitle(c, "3.", "Distribución de sentimientos"));
      col.Item().Element(c => Paragraph(c,
        "Distribución de las reseñas relevantes según su sentimiento hacia el juego. La barra representa el 100 % de las " +
        "reseñas que expresan una opinión."));
      col.Item().Element(c => Chart(c, SvgCharts.SegmentedBar(
      [
        new("Positivo", stats.Positive, Positive),
        new("Neutral", stats.Neutral, Neutral),
        new("Negativo", stats.Negative, Negative)
      ])));
      col.Item().Element(c => Caption(c, $"Figura 1. Distribución del sentimiento (n = {N(stats.Relevant)} reseñas relevantes)."));

      col.Item().Element(c => SubTitle(c, "3.1 Comparativa: recomendación en Steam frente al análisis"));
      col.Item().Element(c => Paragraph(c,
        "La recomendación de Steam es binaria (recomienda o no). El análisis añade la categoría neutral para las opiniones " +
        "equilibradas y separa los comentarios que no opinan sobre el juego."));

      var recommended = stats.SteamRecommended;
      col.Item().Element(c => Chart(c, SvgCharts.Stacked100Rows(
        ["Recomendación Steam", "Análisis de sentimiento"],
        [
          new("Positivo / Recomienda", Positive, [recommended, stats.Positive]),
          new("Neutral", Neutral, [0, stats.Neutral]),
          new("Negativo / No recomienda", Negative, [stats.TotalInRange - recommended, stats.Negative]),
          new("No clasificable", Irrelevant, [0, stats.Irrelevant])
        ],
        [N(stats.TotalInRange), N(stats.TotalInRange)])));
      col.Item().Element(c => Caption(c, "Figura 2. Proporción de cada categoría sobre el total de reseñas del periodo."));

      col.Item().Table(table =>
      {
        table.ColumnsDefinition(c =>
        {
          c.RelativeColumn(3);
          c.RelativeColumn(2);
          c.RelativeColumn(2);
          c.RelativeColumn(2);
        });
        table.Header(h =>
        {
          h.Cell().Element(HeaderCell).Text("Categoría");
          h.Cell().Element(HeaderCell).AlignRight().Text("Reseñas");
          h.Cell().Element(HeaderCell).AlignRight().Text("% del total");
          h.Cell().Element(HeaderCell).AlignRight().Text("% de relevantes");
        });

        void Row(string label, int n, bool relevant)
        {
          table.Cell().Element(BodyCell).Text(label);
          table.Cell().Element(BodyCell).AlignRight().Text(N(n));
          table.Cell().Element(BodyCell).AlignRight().Text(Pct(stats.TotalInRange == 0 ? 0 : n * 100.0 / stats.TotalInRange));
          table.Cell().Element(BodyCell).AlignRight().Text(relevant && stats.Relevant > 0 ? Pct(n * 100.0 / stats.Relevant) : "—");
        }

        Row("Positivo", stats.Positive, true);
        Row("Neutral", stats.Neutral, true);
        Row("Negativo", stats.Negative, true);
        Row("No clasificable", stats.Irrelevant, false);
        table.Cell().Element(BodyCell).Text("Total").SemiBold();
        table.Cell().Element(BodyCell).AlignRight().Text(N(stats.TotalInRange)).SemiBold();
        table.Cell().Element(BodyCell).AlignRight().Text(stats.TotalInRange > 0 ? "100,0 %" : "—").SemiBold();
        table.Cell().Element(BodyCell).AlignRight().Text("");
      });
      col.Item().Element(c => Caption(c, "Tabla 1. Frecuencias absolutas y relativas por categoría."));
    });
  }

  // ── 4. Evolución temporal ────────────────────────────────────────────────
  private void SectionTimeline(IContainer container)
  {
    var unit = stats.TimelineGranularity switch { "day" => "día", "week" => "semana", _ => "mes" };
    var labels = stats.Timeline.Select(t => t.ShortLabel).ToList();

    container.Column(col =>
    {
      col.Item().PageBreak();
      col.Item().Element(c => SectionTitle(c, "4.", "Evolución temporal"));
      col.Item().Element(c => Paragraph(c,
        $"Número de reseñas publicadas por {unit}, desglosadas por sentimiento, y proporción de opiniones positivas " +
        "sobre las reseñas relevantes de cada periodo."));

      col.Item().Element(c => Chart(c, SvgCharts.StackedColumns(labels,
      [
        new("Positivo", Positive, stats.Timeline.Select(t => (double)t.Positive).ToList()),
        new("Neutral", Neutral, stats.Timeline.Select(t => (double)t.Neutral).ToList()),
        new("Negativo", Negative, stats.Timeline.Select(t => (double)t.Negative).ToList()),
        new("No clasificable", Irrelevant, stats.Timeline.Select(t => (double)t.Irrelevant).ToList())
      ], yTitle: "Reseñas")));
      col.Item().Element(c => Caption(c, $"Figura 3. Reseñas por {unit} según su sentimiento."));

      col.Item().Element(c => Chart(c, SvgCharts.Line(labels,
        stats.Timeline.Select(t => t.Positive + t.Neutral + t.Negative > 0 ? (double?)t.PositivePct : null).ToList(),
        Positive, 0, 100, v => v.ToString("0", Es) + " %", yTitle: "% positivas")));
      col.Item().Element(c => Caption(c,
        $"Figura 4. Porcentaje de reseñas positivas por {unit}. Los periodos sin reseñas relevantes no se dibujan."));
    });
  }

  // ── 5. Horas jugadas ─────────────────────────────────────────────────────
  private void SectionPlaytime(IContainer container)
  {
    var buckets = stats.PlaytimeBuckets;
    container.Column(col =>
    {
      col.Item().Element(c => SectionTitle(c, "5.", "Sentimiento según las horas jugadas"));
      col.Item().Element(c => Paragraph(c,
        "Comparación del sentimiento entre grupos de jugadores según las horas que habían jugado al escribir la reseña."));
      col.Item().Element(c => Chart(c, SvgCharts.Stacked100Rows(
        buckets.Select(b => b.Label).ToList(),
        [
          new("Positivo", Positive, buckets.Select(b => (double)b.Positive).ToList()),
          new("Neutral", Neutral, buckets.Select(b => (double)b.Neutral).ToList()),
          new("Negativo", Negative, buckets.Select(b => (double)b.Negative).ToList())
        ],
        buckets.Select(b => "n = " + N(b.Total)).ToList())));
      col.Item().Element(c => Caption(c, "Figura 5. Distribución del sentimiento por grupo de horas jugadas."));
    });
  }

  // ── 6. Estadística descriptiva ───────────────────────────────────────────
  private void SectionDescriptive(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().PageBreak();
      col.Item().Element(c => SectionTitle(c, "6.", "Estadística descriptiva"));
      col.Item().Element(c => Paragraph(c,
        "La puntuación de sentimiento es una medida continua entre −1 (muy negativo) y +1 (muy positivo) calculada para " +
        "cada reseña relevante. Las horas jugadas se miden al momento de escribir la reseña."));

      col.Item().Table(table =>
      {
        table.ColumnsDefinition(c =>
        {
          c.RelativeColumn(3);
          c.RelativeColumn(2);
          c.RelativeColumn(2);
        });
        table.Header(h =>
        {
          h.Cell().Element(HeaderCell).Text("Estadístico");
          h.Cell().Element(HeaderCell).AlignRight().Text("Puntuación de sentimiento");
          h.Cell().Element(HeaderCell).AlignRight().Text("Horas jugadas");
        });

        void Row(string label, string a, string b)
        {
          table.Cell().Element(BodyCell).Text(label);
          table.Cell().Element(BodyCell).AlignRight().Text(a);
          table.Cell().Element(BodyCell).AlignRight().Text(b);
        }

        var s = stats.Score;
        var h = stats.Hours;
        Row("Tamaño de la muestra (n)", N(s.Count), N(h.Count));
        Row("Media (x̄)", Dec(s.Mean, 3), Dec(h.Mean, 1));
        Row("Mediana", Dec(s.Median, 3), Dec(h.Median, 1));
        Row("Desviación estándar (s)", Dec(s.StandardDeviation, 3), Dec(h.StandardDeviation, 1));
        Row("Primer cuartil (Q1)", Dec(s.Q1, 3), Dec(h.Q1, 1));
        Row("Tercer cuartil (Q3)", Dec(s.Q3, 3), Dec(h.Q3, 1));
        Row("Mínimo", Dec(s.Min, 3), Dec(h.Min, 1));
        Row("Máximo", Dec(s.Max, 3), Dec(h.Max, 1));
        Row("Coeficiente de variación", Pct(s.CoefficientOfVariation), Pct(h.CoefficientOfVariation));
      });
      col.Item().Element(c => Caption(c, "Tabla 2. Estadísticos descriptivos (desviación estándar muestral, cuartiles por interpolación lineal)."));

      col.Item().Row(row =>
      {
        row.Spacing(6);
        row.RelativeItem().Element(c => Kpi(c, "Índice de polarización", Pct(stats.PolarizationIndex), "reseñas con |puntuación| > 0,6"));
        row.RelativeItem().Element(c => Kpi(c, "Correlación horas–sentimiento",
          stats.HoursScoreCorrelation.ToString("0.00", Es), "r de Pearson: " + InsightBuilder.CorrelationText(stats.HoursScoreCorrelation)));
        row.RelativeItem().Element(c => Kpi(c, "Concordancia con Steam", Pct(stats.ModelVoteAgreementPct), "texto con polaridad clara"));
      });

      var bins = stats.ScoreHistogram;
      col.Item().PaddingTop(10).Element(c => Chart(c, SvgCharts.Columns(
        bins.Select(b => b.BinLabel.Replace(" a ", "…")).ToList(),
        bins.Select(b => (double)b.Frequency).ToList(),
        bins.Select(b => b.UpperLimit <= 0 ? Negative : b.LowerLimit >= 0 ? Positive : Neutral).ToList(),
        yTitle: "Reseñas")));
      col.Item().Element(c => Caption(c, "Figura 6. Histograma de la puntuación de sentimiento (10 clases de amplitud 0,2)."));
    });
  }

  // ── 7. Relevancia ────────────────────────────────────────────────────────
  private void SectionRelevance(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().PageBreak();
      col.Item().Element(c => SectionTitle(c, "7.", "Relevancia de los comentarios"));
      col.Item().Element(c => Paragraph(c,
        $"Del total de {N(stats.TotalInRange)} reseñas, {N(stats.Irrelevant)} ({Pct(stats.IrrelevantPct)}) no expresan una " +
        "opinión sobre el juego. Se muestran los motivos de exclusión."));

      if (stats.IrrelevanceReasons.Count > 0)
      {
        col.Item().Element(c => Chart(c, SvgCharts.HorizontalBars(
          stats.IrrelevanceReasons.Select(r => r.Label).ToList(),
          stats.IrrelevanceReasons.Select(r => (double)r.Count).ToList(),
          Neutral,
          v => $"{N(v)} ({Pct(stats.Irrelevant == 0 ? 0 : v * 100 / stats.Irrelevant)})")));
        col.Item().Element(c => Caption(c, "Figura 7. Motivos por los que se descartaron reseñas."));
      }

      col.Item().Table(table =>
      {
        table.ColumnsDefinition(c =>
        {
          c.RelativeColumn(4);
          c.RelativeColumn(1);
        });
        table.Header(h =>
        {
          h.Cell().Element(HeaderCell).Text("Casos especiales detectados en reseñas relevantes");
          h.Cell().Element(HeaderCell).AlignRight().Text("Reseñas");
        });
        table.Cell().Element(BodyCell).Text("El tono del texto contradice la recomendación del autor");
        table.Cell().Element(BodyCell).AlignRight().Text(N(stats.ToneConflicts));
        table.Cell().Element(BodyCell).Text("Con marcadores explícitos de sarcasmo o ironía");
        table.Cell().Element(BodyCell).AlignRight().Text(N(stats.SarcasmSuspected));
      });
      col.Item().Element(c => Caption(c, "Tabla 3. Estos casos se clasifican según la postura del autor hacia el juego, no según el tono."));
    });
  }

  // ── 8. Reseñas representativas ───────────────────────────────────────────
  private void SectionHighlights(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().PaddingTop(10).Element(c => SectionTitle(c, "8.", "Reseñas representativas"));
      col.Item().Element(c => Paragraph(c,
        "Reseñas de cada categoría mejor valoradas por la comunidad de Steam (votos de utilidad)."));

      void Group(string title, string color, List<CommentDto> items)
      {
        if (items.Count == 0) return;
        col.Item().Element(c => SubTitle(c, title));
        foreach (var item in items)
          col.Item().PaddingBottom(6).BorderLeft(2.5f).BorderColor(color).PaddingLeft(8).Column(r =>
          {
            r.Item().Text(Shorten(item.Comment, 520)).FontSize(9).Italic();
            r.Item().PaddingTop(2).Text(
                $"{Date(item.Date)} · {Dec(item.HoursGameplay, 1)} h jugadas · {N(item.VotesUp)} votos útiles · " +
                $"{(item.VotedUp ? "Recomienda" : "No recomienda")} · confianza {Dec(item.Confidence * 100, 0)} %")
              .FontSize(7.5f).FontColor(InkMuted);
          });
      }

      Group("Positivas", Positive, highlights.Positive);
      Group("Neutrales", Neutral, highlights.Neutral);
      Group("Negativas", Negative, highlights.Negative);
    });
  }

  // ── 9. Conclusiones ──────────────────────────────────────────────────────
  // ── 9. Comparativa de los tres modelos del cuaderno ─────────────────────
  private void SectionModels(IContainer container)
  {
    var m = stats.Models;
    container.Column(col =>
    {
      col.Item().PageBreak();
      col.Item().Element(c => SectionTitle(c, "9.", "Comparativa de modelos de análisis"));
      col.Item().Element(c => Paragraph(c,
        "Además del análisis del sistema, cada reseña se clasifica con los tres modelos del cuaderno " +
        "ComentariosSteam.ipynb: un modelo basado en léxico (sentiment-analysis-spanish), TF-IDF con regresión " +
        "logística (scikit-learn) entrenado con la recomendación de Steam y el Transformer RoBERTuito " +
        "(pysentimiento). Se comparan con la recomendación del autor en Steam, como en el cuaderno."));

      if (m.EvaluationSize == 0)
      {
        col.Item().Element(c => Paragraph(c,
          $"Todavía no hay reseñas analizadas por los tres modelos en este periodo ({N(m.PendingAnalysis)} pendientes)."));
        return;
      }

      col.Item().Element(c => Paragraph(c, m.EvaluationScope == "test"
        ? $"Las métricas se calculan sobre las {N(m.EvaluationSize)} reseñas del 20 % de prueba de TF-IDF, que este " +
          "modelo no vio al entrenar. Una predicción neutral cuenta como fallo porque la recomendación es binaria."
        : $"Las métricas se calculan sobre {N(m.EvaluationSize)} reseñas analizadas. Aún no hay partición de prueba " +
          "suficiente, por lo que TF-IDF aparece favorecido."));

      col.Item().Table(table =>
      {
        table.ColumnsDefinition(c =>
        {
          c.RelativeColumn(3);
          foreach (var _ in m.Models) c.RelativeColumn(2);
        });
        table.Header(h =>
        {
          h.Cell().Element(HeaderCell).Text("Métrica");
          foreach (var model in m.Models)
            h.Cell().Element(HeaderCell).AlignRight().Text($"{model.Level}: {model.Name}");
        });

        void Row(string label, Func<DTOs.ModelStatsDto, string> value)
        {
          table.Cell().Element(BodyCell).Text(label);
          foreach (var model in m.Models)
          {
            var cell = table.Cell().Element(BodyCell).AlignRight().Text(value(model));
            if (model.Key == m.BestModelKey && label == "F1 macro") cell.SemiBold();
          }
        }

        string E(DTOs.ModelStatsDto x, Func<DTOs.ModelEvaluationDto, double> f) =>
          x.Evaluation is null ? "—" : Pct(f(x.Evaluation));

        Row("Exactitud", x => E(x, e => e.Accuracy));
        Row("Exactitud sin neutrales", x => E(x, e => e.PolarAccuracy));
        Row("F1 macro", x => E(x, e => e.MacroF1));
        Row("Precisión (positivo)", x => E(x, e => e.PrecisionPositive));
        Row("Recall (positivo)", x => E(x, e => e.RecallPositive));
        Row("F1 (negativo)", x => E(x, e => e.F1Negative));
        Row("Predicciones neutrales", x => E(x, e => e.NeutralPct));
        Row("Reseñas positivas (todas)", x => Pct(x.Distribution.PositivePct));
        Row("Confianza media", x => Pct(x.AverageConfidence));
      });
      col.Item().Element(c => Caption(c, "Tabla 4. Métricas de los tres modelos frente a la recomendación de Steam."));

      var majority = Math.Max(m.SteamReference.PositivePct, 100 - m.SteamReference.PositivePct);
      if (majority >= 80)
        col.Item().Element(c => Paragraph(c, "Clases desbalanceadas.",
          $"El {Pct(m.SteamReference.PositivePct)} de los autores recomienda el juego: un modelo que responda siempre " +
          "lo mismo obtiene una exactitud alta sin distinguir nada. Por eso el mejor modelo se elige por F1 macro, " +
          "que pesa igual las dos clases."));

      col.Item().Element(c => Chart(c, SvgCharts.Stacked100Rows(
        ["Recomendación Steam", .. m.Models.Select(x => $"{x.Level}: " + x.Key switch
        {
          "tfidf" => "TF-IDF + LR",
          "transformer" => "Transformer",
          _ => x.Name
        })],
        [
          new("Positivo / Recomienda", Positive, [m.SteamReference.Positive, .. m.Models.Select(x => (double)x.Distribution.Positive)]),
          new("Neutral", Neutral, [0, .. m.Models.Select(x => (double)x.Distribution.Neutral)]),
          new("Negativo / No recomienda", Negative, [m.SteamReference.Negative, .. m.Models.Select(x => (double)x.Distribution.Negative)])
        ],
        [N(m.SteamReference.Total), .. m.Models.Select(x => "n = " + N(x.Distribution.Total))])));
      col.Item().Element(c => Caption(c, "Figura 8. Distribución del sentimiento según cada modelo."));

      var t = m.TfIdfTraining;
      if (t is { Error: null })
        col.Item().Element(c => Paragraph(c,
          $"TF-IDF se entrenó con {N(t.TrainSize)} reseñas y se evaluó con {N(t.TestSize)} " +
          $"(exactitud en prueba: {Pct(t.Accuracy)}). Los tres modelos coinciden en el " +
          $"{Pct(m.UnanimousPct)} de las reseñas."));
    });
  }

  private void SectionConclusions(IContainer container)
  {
    container.Column(col =>
    {
      col.Item().PaddingTop(10).Element(c => SectionTitle(c, "10.", "Conclusiones"));
      if (stats.Insights.Count == 0)
      {
        col.Item().Element(c => Paragraph(c, "No hay datos suficientes para extraer conclusiones."));
        return;
      }

      var i = 1;
      foreach (var insight in stats.Insights)
      {
        var n = i++;
        col.Item().PaddingBottom(5).Row(r =>
        {
          r.ConstantItem(22).Text($"{n}.").SemiBold().FontColor(Accent);
          r.RelativeItem().Text(insight).Justify();
        });
      }

      col.Item().PaddingTop(10).Background(Surface).Padding(8).Text(
          "Nota: los porcentajes de sentimiento se calculan sobre las reseñas relevantes. Las cifras corresponden a las " +
          "reseñas almacenadas en la base de datos en el momento de generar el informe.")
        .FontSize(8).FontColor(InkSecondary);
    });
  }

  private string PeriodText()
  {
    var from = stats.StartDate ?? stats.FirstReviewDate;
    var to = stats.EndDate ?? stats.LastReviewDate;
    return from.HasValue && to.HasValue ? $"{Date(from)} — {Date(to)}" : "Sin reseñas";
  }

  private static string Shorten(string text, int max)
  {
    var clean = text.Replace("\n", " ").Trim();
    return clean.Length <= max ? $"«{clean}»" : $"«{clean[..max].TrimEnd()}…»";
  }
}
