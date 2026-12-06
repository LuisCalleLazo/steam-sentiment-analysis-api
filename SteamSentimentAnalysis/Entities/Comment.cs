using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace SteamSentimentAnalysis.Entities;

/// <summary>
/// Reseña de Steam almacenada en MongoDB. El _id es el <c>recommendationid</c> de Steam,
/// por lo que una misma reseña no puede almacenarse dos veces (además existe un índice
/// único sobre <see cref="SteamReviewId"/>).
/// </summary>
[BsonIgnoreExtraElements]
public class Comment
{
  [BsonId]
  [BsonRepresentation(BsonType.String)]
  public string Id { get; set; } = null!;

  /// <summary>Identificador único de la reseña en Steam (recommendationid).</summary>
  public string? SteamReviewId { get; set; }

  public string GameId { get; set; } = null!;
  public string GameTitle { get; set; } = null!;

  /// <summary>Texto normalizado (sin BBCode ni espacios redundantes).</summary>
  public string Content { get; set; } = null!;

  /// <summary>
  /// Texto propio del autor sin las citas a otros usuarios. Solo se guarda cuando la reseña
  /// contiene citas ([quote]); en caso contrario coincide con <see cref="Content"/>.
  /// </summary>
  [BsonIgnoreIfNull]
  public string? AuthorContent { get; set; }

  public string Language { get; set; } = string.Empty;

  /// <summary>Fecha de creación de la reseña (UTC).</summary>
  public DateTime Date { get; set; }

  /// <summary>Fecha de la última edición de la reseña en Steam (UTC).</summary>
  public DateTime UpdatedAt { get; set; }

  /// <summary>Horas jugadas al momento de escribir la reseña.</summary>
  public double HoursGameplay { get; set; }

  /// <summary>Horas jugadas totales del autor.</summary>
  public double HoursTotal { get; set; }

  // ── Metadatos de Steam ──────────────────────────────────────────────────
  /// <summary>Recomendación explícita del autor (pulgar arriba / abajo).</summary>
  public bool VotedUp { get; set; }
  public int VotesUp { get; set; }
  public int VotesFunny { get; set; }
  public double WeightedVoteScore { get; set; }
  public int CommentCount { get; set; }
  public bool SteamPurchase { get; set; }
  public bool ReceivedForFree { get; set; }
  public bool WrittenDuringEarlyAccess { get; set; }

  // ── Resultado del análisis ──────────────────────────────────────────────
  /// <summary>Positive / Neutral / Negative / Irrelevant (ver <see cref="SentimentLabels"/>).</summary>
  public string Sentiment { get; set; } = SentimentLabels.Neutral;

  /// <summary>Puntuación de sentimiento hacia el juego en [-1, 1].</summary>
  public double SentimentScore { get; set; }

  /// <summary>Confianza de la clasificación en [0, 1].</summary>
  public double Confidence { get; set; }

  public bool IsRelevant { get; set; }
  public string RelevanceReason { get; set; } = RelevanceReasons.Relevant;

  /// <summary>Etiqueta que asignó el modelo de texto (antes de combinarla con el voto).</summary>
  public string ModelLabel { get; set; } = string.Empty;

  /// <summary>Polaridad del modelo de texto en [-1, 1].</summary>
  public double ModelScore { get; set; }

  /// <summary>El tono del texto contradice la recomendación explícita del autor.</summary>
  public bool ToneConflict { get; set; }

  /// <summary>Se detectaron marcadores de sarcasmo o ironía.</summary>
  public bool SarcasmSuspected { get; set; }

  public int AnalysisVersion { get; set; }
  public DateTime AnalyzedAt { get; set; }

  // Compatibilidad con el esquema anterior (IsGood/IsBad).
  public bool IsGood { get; set; }
  public bool IsBad { get; set; }

  public DateTime InsertedAt { get; set; }

  /// <summary>Resultados de los tres modelos del cuaderno (léxico, TF-IDF, Transformer).</summary>
  [BsonIgnoreIfNull]
  public ModelResults? Models { get; set; }
}
