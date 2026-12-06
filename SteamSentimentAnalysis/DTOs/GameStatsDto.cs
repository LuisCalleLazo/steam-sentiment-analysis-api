namespace SteamSentimentAnalysis.DTOs;

/// <summary>
/// Estadísticas de un juego calculadas sobre las reseñas almacenadas en MongoDB.
/// Los porcentajes de sentimiento se calculan solo sobre reseñas relevantes: las no
/// clasificables no distorsionan las estadísticas.
/// </summary>
public class GameStatsDto
{
  public string GameId { get; set; } = null!;
  public string GameTitle { get; set; } = string.Empty;
  public string ImageUrl { get; set; } = string.Empty;
  public string Developer { get; set; } = string.Empty;
  public string Category { get; set; } = string.Empty;
  public string Language { get; set; } = string.Empty;
  public string AnalysisEngine { get; set; } = string.Empty;

  public DateTime? StartDate { get; set; }
  public DateTime? EndDate { get; set; }
  public DateTime? FirstReviewDate { get; set; }
  public DateTime? LastReviewDate { get; set; }

  // ── Cobertura de la extracción ─────────────────────────────────────────
  public long TotalStored { get; set; }
  public int SteamTotalReviews { get; set; }
  public int SteamTotalPositive { get; set; }
  public int SteamTotalNegative { get; set; }
  public string SteamReviewScoreDesc { get; set; } = string.Empty;
  public long PendingReviews { get; set; }
  public double CoveragePct { get; set; }
  public DateTime? LastSyncAt { get; set; }

  // ── Resultados en el rango seleccionado ─────────────────────────────────
  public int TotalInRange { get; set; }
  public int Relevant { get; set; }
  public int Irrelevant { get; set; }
  public int Positive { get; set; }
  public int Neutral { get; set; }
  public int Negative { get; set; }
  public double PositivePct { get; set; }
  public double NeutralPct { get; set; }
  public double NegativePct { get; set; }
  public double IrrelevantPct { get; set; }

  /// <summary>Límite inferior de Wilson (95 %) de la proporción positiva entre positivas y negativas.</summary>
  public double WilsonPositiveLowerBound { get; set; }

  /// <summary>Reseñas que recomiendan el juego en Steam (pulgar arriba).</summary>
  public int SteamRecommended { get; set; }

  /// <summary>% de reseñas que recomiendan el juego en Steam (pulgar arriba).</summary>
  public double SteamRecommendedPct { get; set; }

  /// <summary>% de reseñas relevantes en las que el modelo de texto coincide con el voto.</summary>
  public double ModelVoteAgreementPct { get; set; }
  public int ToneConflicts { get; set; }
  public int SarcasmSuspected { get; set; }
  public double AverageConfidence { get; set; }

  public DescriptiveStatsDto Score { get; set; } = new();
  public DescriptiveStatsDto Hours { get; set; } = new();

  /// <summary>% de reseñas relevantes con |puntuación| &gt; 0,6.</summary>
  public double PolarizationIndex { get; set; }

  /// <summary>Correlación de Pearson entre horas jugadas y puntuación de sentimiento.</summary>
  public double HoursScoreCorrelation { get; set; }

  /// <summary>day | week | month</summary>
  public string TimelineGranularity { get; set; } = "month";
  public List<TimelinePointDto> Timeline { get; set; } = [];
  public List<SentimentBucketDto> PlaytimeBuckets { get; set; } = [];
  public List<HistogramBinDto> ScoreHistogram { get; set; } = [];
  public List<LabelCountDto> IrrelevanceReasons { get; set; } = [];
  public List<LabelCountDto> Languages { get; set; } = [];

  /// <summary>Resumen ejecutivo redactado a partir de las cifras.</summary>
  public string Summary { get; set; } = string.Empty;

  /// <summary>Conclusiones principales (solo las que los datos permiten sostener).</summary>
  public List<string> Insights { get; set; } = [];

  /// <summary>Comparativa de los tres modelos del cuaderno (léxico, TF-IDF, Transformer).</summary>
  public ModelComparisonDto Models { get; set; } = new();
}

public class DescriptiveStatsDto
{
  public int Count { get; set; }
  public double Mean { get; set; }
  public double Median { get; set; }
  public double StandardDeviation { get; set; }
  public double Min { get; set; }
  public double Max { get; set; }
  public double Q1 { get; set; }
  public double Q3 { get; set; }

  /// <summary>Coeficiente de variación (σ / |media|) × 100.</summary>
  public double CoefficientOfVariation { get; set; }
}

public class TimelinePointDto
{
  public DateTime PeriodStart { get; set; }
  public string Label { get; set; } = string.Empty;

  /// <summary>Etiqueta compacta para ejes de gráficos.</summary>
  public string ShortLabel { get; set; } = string.Empty;
  public int Positive { get; set; }
  public int Neutral { get; set; }
  public int Negative { get; set; }
  public int Irrelevant { get; set; }
  public int Total { get; set; }
  public double PositivePct { get; set; }
  public double AverageScore { get; set; }
}

public class SentimentBucketDto
{
  public string Label { get; set; } = string.Empty;
  public double MinHours { get; set; }
  public double? MaxHours { get; set; }
  public int Positive { get; set; }
  public int Neutral { get; set; }
  public int Negative { get; set; }
  public int Total { get; set; }
  public double PositivePct { get; set; }
}

public class LabelCountDto
{
  public string Key { get; set; } = string.Empty;
  public string Label { get; set; } = string.Empty;
  public int Count { get; set; }
  public double Pct { get; set; }
}

public class RankedGameDto : GameDto
{
  public int Rank { get; set; }
  public int TotalReviews { get; set; }
  public int Relevant { get; set; }
  public int Positive { get; set; }
  public int Neutral { get; set; }
  public int Negative { get; set; }
  public double PositivePct { get; set; }
  public double NegativePct { get; set; }
  public double WilsonScore { get; set; }
  public double AverageScore { get; set; }
  public double AverageHours { get; set; }
  public int SteamTotalReviews { get; set; }
  public DateTime? LastSyncAt { get; set; }
}

public class SyncStatusDto
{
  public string GameId { get; set; } = null!;
  public string GameTitle { get; set; } = string.Empty;

  /// <summary>Idle | Queued | Running | Paused | Completed | Failed</summary>
  public string Status { get; set; } = null!;

  /// <summary>Se pidió pausar y la sincronización se está deteniendo.</summary>
  public bool PauseRequested { get; set; }
  public string Phase { get; set; } = string.Empty;
  public bool IsActive { get; set; }
  public int PagesFetched { get; set; }
  public int ReviewsFetched { get; set; }
  public int Inserted { get; set; }
  public int Updated { get; set; }
  public int Unchanged { get; set; }
  public int Reanalyzed { get; set; }
  public int Retries { get; set; }
  public int ModelsAnalyzed { get; set; }
  public string? ModelsWarning { get; set; }
  public int? TotalAvailable { get; set; }
  public long StoredTotal { get; set; }

  /// <summary>Reseñas que Steam informa y aún no están almacenadas (si Steam da el total).</summary>
  public long? Pending { get; set; }
  public bool HistoryCompleted { get; set; }
  public bool LimitReached { get; set; }
  public DateTime? StartedAt { get; set; }
  public DateTime? FinishedAt { get; set; }
  public DateTime? LastSyncAt { get; set; }
  public string? Error { get; set; }
}
