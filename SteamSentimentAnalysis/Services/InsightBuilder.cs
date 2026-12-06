using System.Globalization;
using SteamSentimentAnalysis.DTOs;

namespace SteamSentimentAnalysis.Services;

/// <summary>
/// Redacta el resumen ejecutivo y las conclusiones a partir de las estadísticas reales.
/// Cada conclusión solo se emite si hay datos suficientes para sostenerla.
/// </summary>
public static class InsightBuilder
{
  private const int MinGroupSize = 10;
  private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

  public static string Verdict(double positivePct) => positivePct switch
  {
    >= 80 => "muy favorable",
    >= 65 => "favorable",
    >= 45 => "dividida",
    >= 30 => "desfavorable",
    _ => "muy desfavorable"
  };

  public static string ExecutiveSummary(GameStatsDto s)
  {
    if (s.Relevant == 0)
      return $"No hay reseñas relevantes de {Name(s)} en el periodo seleccionado, por lo que no es posible " +
             "extraer conclusiones sobre el sentimiento de los jugadores.";

    var text =
      $"Se analizaron {N(s.TotalInRange)} reseñas de {Name(s)} publicadas en Steam" +
      $"{Period(s)}. De ellas, {N(s.Relevant)} expresan una opinión sobre el juego y " +
      $"{N(s.Irrelevant)} ({P(s.IrrelevantPct)}) se descartaron por no ser clasificables. " +
      $"Entre las reseñas relevantes, el {P(s.PositivePct)} es positivo, el {P(s.NeutralPct)} neutral " +
      $"y el {P(s.NegativePct)} negativo, lo que indica una valoración {Verdict(s.PositivePct)}. ";

    if (s.Positive + s.Negative >= MinGroupSize)
      text += $"Con un 95 % de confianza, la proporción real de opiniones positivas (frente a negativas) " +
              $"es de al menos el {P(s.WilsonPositiveLowerBound)}.";

    return text;
  }

  public static List<string> Conclusions(GameStatsDto s)
  {
    var list = new List<string>();
    if (s.Relevant == 0)
      return list;

    list.Add($"La percepción general de {Name(s)} es {Verdict(s.PositivePct)}: " +
             $"{P(s.PositivePct)} de opiniones positivas frente a {P(s.NegativePct)} negativas.");

    // Tendencia: primera mitad vs segunda mitad de los periodos con datos suficientes.
    var periods = s.Timeline.Where(t => t.Positive + t.Neutral + t.Negative >= 5).ToList();
    if (periods.Count >= 4)
    {
      var half = periods.Count / 2;
      var first = Share(periods.Take(half));
      var second = Share(periods.Skip(half));
      var diff = second - first;
      list.Add(Math.Abs(diff) < 5
        ? $"El sentimiento se mantiene estable en el tiempo (variación de {Pp(diff)} entre la primera y la segunda mitad del periodo)."
        : diff > 0
          ? $"El sentimiento mejora con el tiempo: las opiniones positivas pasan del {P(first)} al {P(second)} ({Pp(diff)})."
          : $"El sentimiento empeora con el tiempo: las opiniones positivas bajan del {P(first)} al {P(second)} ({Pp(diff)}).");
    }

    // Horas jugadas.
    var buckets = s.PlaytimeBuckets.Where(b => b.Total >= MinGroupSize).ToList();
    if (buckets.Count >= 2)
    {
      var best = buckets.MaxBy(b => b.PositivePct)!;
      var worst = buckets.MinBy(b => b.PositivePct)!;
      if (best.PositivePct - worst.PositivePct >= 10)
        list.Add($"Las horas jugadas influyen en la opinión: el grupo de {best.Label} registra un {P(best.PositivePct)} " +
                 $"de reseñas positivas, frente al {P(worst.PositivePct)} del grupo de {worst.Label}.");
      else
        list.Add("La valoración es similar independientemente de las horas jugadas " +
                 $"(diferencia máxima de {Pp(best.PositivePct - worst.PositivePct)} entre grupos).");
    }

    var r = s.HoursScoreCorrelation;
    if (s.Score.Count >= 30)
      list.Add($"La correlación entre horas jugadas y sentimiento es {CorrelationText(r)} (r = {r.ToString("0.00", Es)}).");

    if (s.Score.Count >= 30)
      list.Add(s.PolarizationIndex >= 60
        ? $"Las opiniones están muy polarizadas: el {P(s.PolarizationIndex)} de las reseñas tiene una puntuación extrema."
        : s.PolarizationIndex >= 35
          ? $"Existe una polarización moderada ({P(s.PolarizationIndex)} de reseñas con puntuación extrema)."
          : $"Predominan las opiniones matizadas: solo el {P(s.PolarizationIndex)} de las reseñas tiene una puntuación extrema.");

    if (s.Irrelevant > 0 && s.IrrelevantPct >= 5)
      list.Add($"El {P(s.IrrelevantPct)} de las reseñas no habla del juego (bromas, spam, respuestas a otros usuarios o " +
               "textos sin contexto); se excluyeron para no distorsionar las estadísticas.");

    if (s.ToneConflicts > 0)
      list.Add($"En {N(s.ToneConflicts)} reseñas el tono del texto contradice la recomendación del autor " +
               "(posible sarcasmo, ironía o quejas dirigidas a terceros)" +
               (s.SarcasmSuspected > 0 ? $"; {N(s.SarcasmSuspected)} contienen marcadores explícitos de sarcasmo" : "") +
               ". Se clasificaron según la postura del autor hacia el juego.");

    var bestModel = s.Models.Models.FirstOrDefault(m => m.Key == s.Models.BestModelKey);
    if (bestModel?.Evaluation is { } eval && s.Models.EvaluationSize >= 30)
      list.Add($"De los tres modelos del cuaderno, {bestModel.Name} ({bestModel.Level.ToLowerInvariant()}) es el que mejor " +
               $"reproduce la recomendación de los autores: F1 macro de {P(eval.MacroF1)} y exactitud de " +
               $"{P(eval.Accuracy)} (n = {N(s.Models.EvaluationSize)}).");

    if (s.SteamTotalReviews > 0 && s.TotalStored < s.SteamTotalReviews)
      list.Add($"La muestra cubre el {P(s.CoveragePct)} de las {N(s.SteamTotalReviews)} reseñas que Steam informa " +
               "para el idioma configurado; los resultados corresponden a las reseñas más recientes.");

    return list;
  }

  private static double Share(IEnumerable<TimelinePointDto> points)
  {
    var list = points.ToList();
    var pos = list.Sum(p => p.Positive);
    var rel = list.Sum(p => p.Positive + p.Neutral + p.Negative);
    return rel == 0 ? 0 : pos * 100.0 / rel;
  }

  public static string CorrelationText(double r)
  {
    var abs = Math.Abs(r);
    var dir = r >= 0 ? "positiva" : "negativa";
    return abs switch
    {
      >= 0.7 => $"fuerte y {dir}",
      >= 0.4 => $"moderada y {dir}",
      >= 0.2 => $"débil y {dir}",
      _ => "prácticamente nula"
    };
  }

  private static string Name(GameStatsDto s) =>
    string.IsNullOrWhiteSpace(s.GameTitle) ? $"la app {s.GameId}" : s.GameTitle;

  private static string Period(GameStatsDto s)
  {
    var from = s.StartDate ?? s.FirstReviewDate;
    var to = s.EndDate ?? s.LastReviewDate;
    return from.HasValue && to.HasValue
      ? $" entre el {from.Value.ToString("d 'de' MMMM 'de' yyyy", Es)} y el {to.Value.ToString("d 'de' MMMM 'de' yyyy", Es)}"
      : string.Empty;
  }

  private static string N(long n) => n.ToString("N0", Es);
  private static string P(double pct) => pct.ToString("0.0", Es) + " %";
  private static string Pp(double diff) => (diff >= 0 ? "+" : "−") + Math.Abs(diff).ToString("0.0", Es) + " p.p.";
}
