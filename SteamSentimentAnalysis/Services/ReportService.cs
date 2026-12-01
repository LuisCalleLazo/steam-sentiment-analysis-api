using QuestPDF.Fluent;
using SteamSentimentAnalysis.Services.Interfaces;
using SteamSentimentAnalysis.Services.Reports;

namespace SteamSentimentAnalysis.Services;

/// <summary>
/// Genera los reportes PDF con QuestPDF a partir de las estadísticas reales almacenadas.
/// </summary>
public class ReportService(
  IGameStatisticsService statistics,
  ICommentService comments,
  IHttpClientFactory httpClientFactory,
  ILogger<ReportService> logger) : IReportService
{
  public async Task<byte[]> GetGameReportPdf(string gameId, DateTime? startDate, DateTime? endDate)
  {
    var stats = await statistics.GetGameStats(gameId, startDate, endDate);
    if (stats.TotalStored == 0)
      throw new InvalidOperationException(
        "El juego no tiene reseñas almacenadas. Sincronice sus reseñas antes de generar el informe.");

    var highlights = await comments.GetHighlights(gameId, startDate, endDate, 2);
    var cover = await TryDownloadImage(stats.ImageUrl);

    var document = new GameReportDocument(stats, highlights, cover, DateTime.UtcNow);
    return document.GeneratePdf();
  }

  public async Task<byte[]> GetRankingReportPdf()
  {
    var ranking = await statistics.GetRanking();
    if (ranking.Count == 0)
      throw new InvalidOperationException("Todavía no hay juegos analizados para comparar.");

    return new RankingReportDocument(ranking, DateTime.UtcNow).GeneratePdf();
  }

  /// <summary>La imagen de portada es opcional: si no se puede descargar, se omite.</summary>
  private async Task<byte[]?> TryDownloadImage(string url)
  {
    if (string.IsNullOrWhiteSpace(url) ||
        !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
        !uri.Host.EndsWith("steamstatic.com", StringComparison.OrdinalIgnoreCase))
      return null;

    try
    {
      var client = httpClientFactory.CreateClient();
      client.Timeout = TimeSpan.FromSeconds(10);
      return await client.GetByteArrayAsync(uri);
    }
    catch (Exception ex)
    {
      logger.LogWarning(ex, "No se pudo descargar la imagen de portada {Url}", url);
      return null;
    }
  }
}
