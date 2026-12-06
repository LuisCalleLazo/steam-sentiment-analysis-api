namespace SteamSentimentAnalysis.DTOs;

/// <summary>
/// Comparativa de los tres modelos del cuaderno ScriptModelos/ComentariosSteam.ipynb sobre las
/// reseñas del periodo. La evaluación usa como referencia la recomendación del autor en Steam,
/// igual que el cuaderno, y se mide sobre el 20 % de prueba que TF-IDF no vio al entrenar.
/// </summary>
public class ModelComparisonDto
{
  /// <summary>Reseñas del periodo con texto (las que pueden analizar los modelos).</summary>
  public int TotalWithText { get; set; }

  /// <summary>Reseñas con texto a las que aún les falta el léxico o el Transformer.</summary>
  public int PendingAnalysis { get; set; }

  /// <summary>test: partición de prueba de TF-IDF · all: todas las reseñas analizadas · none.</summary>
  public string EvaluationScope { get; set; } = "none";
  public int EvaluationSize { get; set; }

  public List<ModelStatsDto> Models { get; set; } = [];

  /// <summary>Distribución de la recomendación de Steam (referencia) en las mismas reseñas.</summary>
  public ModelDistributionDto SteamReference { get; set; } = new();

  /// <summary>Distribución del análisis combinado del sistema (DistilBERT + léxico + voto).</summary>
  public ModelDistributionDto CombinedAnalysis { get; set; } = new();

  public List<ModelAgreementDto> Agreement { get; set; } = [];

  /// <summary>Reseñas en las que los tres modelos dan la misma etiqueta.</summary>
  public int UnanimousCount { get; set; }
  public int UnanimousBase { get; set; }
  public double UnanimousPct { get; set; }

  /// <summary>Clave del modelo con mayor F1 macro en la evaluación.</summary>
  public string? BestModelKey { get; set; }

  public TfIdfTrainingDto? TfIdfTraining { get; set; }
}

public class ModelDistributionDto
{
  public int Total { get; set; }
  public int Positive { get; set; }
  public int Neutral { get; set; }
  public int Negative { get; set; }
  public int Other { get; set; }
  public double PositivePct { get; set; }
  public double NeutralPct { get; set; }
  public double NegativePct { get; set; }
  public double OtherPct { get; set; }
}

public class ModelStatsDto
{
  /// <summary>lexicon | tfidf | transformer</summary>
  public string Key { get; set; } = null!;
  public string Name { get; set; } = null!;
  public string Level { get; set; } = null!;
  public string Technique { get; set; } = null!;
  public string Library { get; set; } = null!;
  public string Description { get; set; } = null!;

  /// <summary>true si el modelo distingue la clase neutral (solo el Transformer).</summary>
  public bool HasNeutral { get; set; }

  public ModelDistributionDto Distribution { get; set; } = new();
  public double AverageConfidence { get; set; }
  public ModelEvaluationDto? Evaluation { get; set; }
}

/// <summary>
/// Métricas frente a la recomendación de Steam. Una predicción neutral no coincide con ninguna
/// de las dos clases, así que cuenta como fallo en la exactitud y en el recall.
/// </summary>
public class ModelEvaluationDto
{
  public int N { get; set; }
  public double Accuracy { get; set; }

  /// <summary>Exactitud solo sobre las predicciones positivas o negativas.</summary>
  public double PolarAccuracy { get; set; }
  public double PrecisionPositive { get; set; }
  public double RecallPositive { get; set; }
  public double F1Positive { get; set; }
  public double PrecisionNegative { get; set; }
  public double RecallNegative { get; set; }
  public double F1Negative { get; set; }
  public double MacroF1 { get; set; }
  public double NeutralPct { get; set; }
}

public class ModelAgreementDto
{
  public string A { get; set; } = null!;
  public string B { get; set; } = null!;
  public int N { get; set; }
  public double Pct { get; set; }
}

public class TfIdfTrainingDto
{
  public DateTime TrainedAt { get; set; }
  public int TrainSize { get; set; }
  public int TestSize { get; set; }
  public double Accuracy { get; set; }
  public List<ClassReportRowDto> Report { get; set; } = [];
  public string? Error { get; set; }
}

public class ClassReportRowDto
{
  public string Label { get; set; } = null!;
  public double Precision { get; set; }
  public double Recall { get; set; }
  public double F1 { get; set; }
  public int Support { get; set; }
}
