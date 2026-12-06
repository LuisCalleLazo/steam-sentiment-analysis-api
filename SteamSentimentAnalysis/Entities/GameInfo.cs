using MongoDB.Bson.Serialization.Attributes;

namespace SteamSentimentAnalysis.Entities;

/// <summary>
/// Metadatos de un juego y estado de la sincronización de sus reseñas (colección "Games").
/// </summary>
[BsonIgnoreExtraElements]
public class GameInfo
{
  /// <summary>Steam App ID.</summary>
  [BsonId]
  public string Id { get; set; } = null!;

  public string Title { get; set; } = string.Empty;
  public string Description { get; set; } = string.Empty;
  public string Developer { get; set; } = string.Empty;
  public string Category { get; set; } = string.Empty;
  public string ImageUrl { get; set; } = string.Empty;
  public DateTime ReleaseDate { get; set; }

  // ── Resumen que publica Steam para el idioma configurado ────────────────
  public string Language { get; set; } = string.Empty;
  public int SteamTotalReviews { get; set; }
  public int SteamTotalPositive { get; set; }
  public int SteamTotalNegative { get; set; }
  public string SteamReviewScoreDesc { get; set; } = string.Empty;

  // ── Estado de sincronización ────────────────────────────────────────────
  /// <summary>Cursor de Steam desde el que continuar la descarga del histórico.</summary>
  public string? BackfillCursor { get; set; }

  /// <summary>Se alcanzó el final de las reseñas disponibles.</summary>
  public bool BackfillCompleted { get; set; }

  /// <summary>
  /// Cursor pendiente cuando una sincronización incremental agotó su límite antes de
  /// alcanzar las reseñas ya almacenadas (evita dejar huecos entre sincronizaciones).
  /// </summary>
  public string? GapCursor { get; set; }

  public int StoredReviews { get; set; }
  public DateTime? LastSyncAt { get; set; }
  public string LastSyncStatus { get; set; } = string.Empty;
  public string? LastSyncError { get; set; }

  /// <summary>Último entrenamiento de TF-IDF + regresión logística (modelo de nivel 2).</summary>
  [BsonIgnoreIfNull]
  public TfIdfTrainingInfo? TfIdfModel { get; set; }
}
