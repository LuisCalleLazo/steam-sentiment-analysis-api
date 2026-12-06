using MongoDB.Bson.Serialization.Attributes;

namespace SteamSentimentAnalysis.Entities;

/// <summary>
/// Resultados de los tres modelos del cuaderno ScriptModelos/ComentariosSteam.ipynb,
/// calculados por el servicio de modelos (steam-sentiment-analysis-models).
/// </summary>
[BsonIgnoreExtraElements]
public class ModelResults
{
  /// <summary>Nivel 1: léxico (sentiment-analysis-spanish).</summary>
  [BsonIgnoreIfNull]
  public ModelPrediction? Lexicon { get; set; }

  /// <summary>Nivel 2: TF-IDF + regresión logística (scikit-learn).</summary>
  [BsonIgnoreIfNull]
  public ModelPrediction? TfIdf { get; set; }

  /// <summary>Nivel 3: Transformer RoBERTuito (pysentimiento).</summary>
  [BsonIgnoreIfNull]
  public ModelPrediction? Transformer { get; set; }

  /// <summary>
  /// La reseña pertenece al 20 % de prueba del último entrenamiento de TF-IDF. La comparativa
  /// de los tres modelos se mide sobre este conjunto, que TF-IDF no vio al entrenar.
  /// </summary>
  public bool InTestSet { get; set; }
}

[BsonIgnoreExtraElements]
public class ModelPrediction
{
  /// <summary>Positive / Neutral / Negative.</summary>
  public string Label { get; set; } = null!;

  /// <summary>Probabilidad (o puntuación en [0, 1]) de que la reseña sea positiva.</summary>
  public double PositiveScore { get; set; }

  /// <summary>Probabilidad de la clase elegida (confianza).</summary>
  public double Confidence { get; set; }

  [BsonIgnoreIfNull] public double? Neutral { get; set; }
  [BsonIgnoreIfNull] public double? Negative { get; set; }

  public DateTime AnalyzedAt { get; set; }
}

/// <summary>Resultado del último entrenamiento de TF-IDF + regresión logística de un juego.</summary>
[BsonIgnoreExtraElements]
public class TfIdfTrainingInfo
{
  public DateTime TrainedAt { get; set; }
  public int TrainSize { get; set; }
  public int TestSize { get; set; }
  public double Accuracy { get; set; }
  public List<ClassReport> Report { get; set; } = [];

  /// <summary>Reseñas almacenadas cuando se entrenó (para saber si hay que reentrenar).</summary>
  public int TrainedOnReviews { get; set; }

  [BsonIgnoreIfNull] public string? Error { get; set; }
}

/// <summary>Una fila del classification_report de scikit-learn.</summary>
public class ClassReport
{
  public string Label { get; set; } = null!;
  public double Precision { get; set; }
  public double Recall { get; set; }
  public double F1 { get; set; }
  public int Support { get; set; }
}
