using SteamSentimentAnalysis.DTOs;

namespace SteamSentimentAnalysis.Services.Interfaces;

public interface ISentimentAnalysis
{
  /// <summary>True si el modelo de texto considera positivo el comentario.</summary>
  Task<bool> GetAnalysisSentimentByComment(string comment);

  /// <summary>True si la mayoría de los comentarios son positivos.</summary>
  Task<bool> GetAnalysisSentimentByComment(List<string> comment);

  /// <summary>Histograma de horas jugadas de las reseñas de un juego.</summary>
  Task<HistogramResultDto> GetHistogramByGameId(
    string gameId,
    DateTime? startDate,
    DateTime? endDate);

  /// <summary>Juegos analizados ordenados por el límite inferior de Wilson de aprobación.</summary>
  Task<List<RankedGameDto>> GetRankedGames();

  /// <summary>Textos más repetidos entre las reseñas relevantes (opcionalmente de un juego).</summary>
  Task<List<CommentTop>> GetCommentsTop(
    DateTime? startDate,
    DateTime? endDate,
    string? gameId = null);

  /// <summary>Estadísticas completas de sentimiento de un juego.</summary>
  Task<GameStatsDto> GetGameStats(
    string gameId,
    DateTime? startDate,
    DateTime? endDate);
}
