using Microsoft.AspNetCore.Mvc;
using SteamSentimentAnalysis.Helpers;
using SteamSentimentAnalysis.Services.Interfaces;

namespace SteamSentimentAnalysis.Controllers;

[Route("api/sentiment")]
[ApiController]
public class SentimentController(ISentimentAnalysis service) : ControllerBase
{
  /// <summary>
  /// GET /api/sentiment/stats?gameId={gameId}&amp;startDate={date}&amp;endDate={date}
  /// Estadísticas completas del juego: distribución de sentimientos, relevancia,
  /// evolución temporal, sentimiento por horas jugadas, estadística descriptiva, etc.
  /// </summary>
  [HttpGet("stats")]
  public async Task<IActionResult> GetStats(
    string gameId, DateTime? startDate = null, DateTime? endDate = null)
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      return Ok(await service.GetGameStats(gameId, startDate, endDate));
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// GET /api/sentiment/histogram?gameId={gameId}&amp;startDate={date}&amp;endDate={date}
  /// Histograma de horas jugadas de las reseñas de un juego, filtrable por fecha.
  /// </summary>
  [HttpGet("histogram")]
  public async Task<IActionResult> GetHistogram(
    string gameId,
    DateTime? startDate = null,
    DateTime? endDate = null)
  {
    try
    {
      var result = await service.GetHistogramByGameId(gameId, startDate, endDate);
      return Ok(result);
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// GET /api/sentiment/ranked
  /// Juegos analizados ordenados por el límite inferior de Wilson (95 %) de su proporción
  /// de reseñas positivas, con sus estadísticas principales.
  /// </summary>
  [HttpGet("ranked")]
  public async Task<IActionResult> GetRankedGames()
  {
    try
    {
      var result = await service.GetRankedGames();
      return Ok(result);
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// GET /api/sentiment/top?gameId={gameId}&amp;startDate={date}&amp;endDate={date}
  /// Los 10 textos más repetidos entre las reseñas relevantes. gameId es opcional.
  /// </summary>
  [HttpGet("top")]
  public async Task<IActionResult> GetTopComments(
    DateTime? startDate = null,
    DateTime? endDate = null,
    string? gameId = null)
  {
    try
    {
      var result = await service.GetCommentsTop(startDate, endDate, gameId);
      return Ok(result);
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }
}
