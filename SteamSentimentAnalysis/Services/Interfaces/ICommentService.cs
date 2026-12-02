using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Repositories;

namespace SteamSentimentAnalysis.Services.Interfaces;

public interface ICommentService
{
  /// <summary>
  /// Comentarios almacenados de un juego, paginados y filtrados. Si el juego nunca se
  /// sincronizó, encola automáticamente su sincronización.
  /// </summary>
  Task<PagedResultDto<CommentDto>> GetCommentsByGameId(CommentQuery query);

  /// <summary>Reseñas más valoradas por la comunidad para cada sentimiento.</summary>
  Task<CommentHighlightsDto> GetHighlights(
    string gameId, DateTime? startDate, DateTime? endDate, int limit);

  /// <summary>Inicia (o devuelve, si ya está en curso) la sincronización con Steam.</summary>
  Task<SyncStatusDto> StartSync(string gameId);

  /// <summary>
  /// Pausa la sincronización en curso. Lo descargado se conserva y la siguiente
  /// sincronización (StartSync) continúa desde el mismo punto.
  /// </summary>
  Task<SyncStatusDto> PauseSync(string gameId);

  Task<SyncStatusDto> GetSyncStatus(string gameId);
}
