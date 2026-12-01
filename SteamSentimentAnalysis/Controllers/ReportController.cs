using Microsoft.AspNetCore.Mvc;
using SteamSentimentAnalysis.Helpers;
using SteamSentimentAnalysis.Services.Interfaces;

namespace SteamSentimentAnalysis.Controllers;

[Route("api/report")]
[ApiController]
public class ReportController(IReportService service) : ControllerBase
{
  /// <summary>
  /// GET /api/report/game?gameId={gameId}&amp;startDate={date}&amp;endDate={date}
  /// Informe estadístico en PDF (QuestPDF) del análisis de sentimientos de un juego.
  /// </summary>
  [HttpGet("game")]
  public async Task<IActionResult> GetGameReport(
    string gameId, DateTime? startDate = null, DateTime? endDate = null)
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      var pdf = await service.GetGameReportPdf(gameId, startDate, endDate);
      return File(pdf, "application/pdf",
        $"informe-sentimiento-{gameId}-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }
    catch (InvalidOperationException e)
    {
      return NotFound(e.Message);
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// GET /api/report/ranking
  /// Informe comparativo en PDF de todos los juegos analizados.
  /// </summary>
  [HttpGet("ranking")]
  public async Task<IActionResult> GetRankingReport()
  {
    try
    {
      var pdf = await service.GetRankingReportPdf();
      return File(pdf, "application/pdf",
        $"ranking-sentimiento-{DateTime.UtcNow:yyyyMMdd}.pdf");
    }
    catch (InvalidOperationException e)
    {
      return NotFound(e.Message);
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }
}
