using SteamSentimentAnalysis.Entities;

namespace SteamSentimentAnalysis.Repositories;

public interface ICommentRepository
{
  Task<List<Comment>> GetAllAsync();

  Task<Comment?> GetByIdAsync(string id);

  Task<List<Comment>> GetByGameIdAsync(string gameId);

  /// <summary>Comentarios de un juego en un rango de fechas opcional.</summary>
  Task<List<Comment>> GetByGameIdAsync(string gameId, DateTime? startDate, DateTime? endDate);

  /// <summary>Proyección ligera (sin texto) para el cálculo de estadísticas.</summary>
  Task<List<CommentStatRow>> GetStatRowsAsync(string gameId, DateTime? startDate, DateTime? endDate);

  /// <summary>Página de comentarios con filtros (sentimiento, texto, fechas).</summary>
  Task<(List<Comment> Items, long Total)> SearchAsync(CommentQuery query);

  /// <summary>Reseñas más útiles (según la votación de la comunidad) por sentimiento.</summary>
  Task<List<Comment>> GetMostHelpfulAsync(
    string gameId, string sentiment, int limit, DateTime? startDate, DateTime? endDate);

  /// <summary>Estado actual (fecha de edición y versión de análisis) de un lote de reseñas.</summary>
  Task<Dictionary<string, (DateTime UpdatedAt, int AnalysisVersion, DateTime InsertedAt)>>
    GetStatesAsync(IReadOnlyCollection<string> ids);

  /// <summary>
  /// Inserta o actualiza reseñas usando su id de Steam como clave (upsert idempotente).
  /// </summary>
  Task<(int Inserted, int Updated)> UpsertManyAsync(IReadOnlyCollection<Comment> comments);

  /// <summary>Comentarios analizados con una versión anterior del algoritmo.</summary>
  Task<List<Comment>> GetOutdatedAnalysisAsync(string gameId, int currentVersion, int limit);

  /// <summary>Elimina documentos del esquema antiguo (sin id de Steam) de un juego.</summary>
  Task<long> DeleteLegacyAsync(string gameId);

  Task<long> CountByGameIdAsync(string gameId);

  // ── Modelos del cuaderno (léxico, TF-IDF, Transformer) ─────────────────────
  /// <summary>Reseñas con texto que aún no tienen resultado del léxico o del Transformer.</summary>
  Task<List<Comment>> GetMissingModelResultsAsync(string gameId, int limit);

  Task SetModelPredictionsAsync(
    IReadOnlyCollection<(string Id, ModelPrediction? Lexicon, ModelPrediction? Transformer)> items);

  /// <summary>Texto y recomendación de todas las reseñas con texto (datos de entrenamiento de TF-IDF).</summary>
  Task<List<TrainingRow>> GetTrainingRowsAsync(string gameId);

  Task SetTfIdfPredictionsAsync(
    IReadOnlyCollection<(string Id, ModelPrediction Prediction, bool InTestSet)> items);

  Task<List<GameAggregate>> AggregateByGameAsync();

  Task CreateAsync(Comment comment);

  Task CreateManyAsync(List<Comment> comments);

  Task UpdateAsync(string id, Comment comment);

  Task DeleteAsync(string id);
}

public class CommentQuery
{
  public string GameId { get; set; } = null!;
  public string? Sentiment { get; set; }
  public string? Search { get; set; }
  public DateTime? StartDate { get; set; }
  public DateTime? EndDate { get; set; }
  /// <summary>recent | helpful | hours</summary>
  public string Sort { get; set; } = "recent";
  public int Page { get; set; } = 1;
  public int PageSize { get; set; } = 20;
}

public record CommentStatRow(
  DateTime Date,
  double HoursGameplay,
  string Sentiment,
  double SentimentScore,
  double Confidence,
  bool IsRelevant,
  string RelevanceReason,
  bool VotedUp,
  double ModelScore,
  bool ToneConflict,
  bool SarcasmSuspected,
  string Language,
  bool HasText,
  ModelResults? Models);

public record TrainingRow(string Id, string Text, bool VotedUp);

/// <summary>Conteos por juego calculados con una agregación de MongoDB.</summary>
public class GameAggregate
{
  public string GameId { get; set; } = null!;
  public string GameTitle { get; set; } = string.Empty;
  public int Total { get; set; }
  public int Positive { get; set; }
  public int Neutral { get; set; }
  public int Negative { get; set; }
  public int Irrelevant { get; set; }
  public double AvgHours { get; set; }
  public double AvgScore { get; set; }
}
