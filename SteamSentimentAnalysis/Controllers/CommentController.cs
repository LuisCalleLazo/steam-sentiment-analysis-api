using Microsoft.AspNetCore.Mvc;
using SteamSentimentAnalysis.Helpers;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Interfaces;

namespace SteamSentimentAnalysis.Controllers;

[Route("api/comment")]
[ApiController]
public class CommentController(ICommentService service) : ControllerBase
{
  /// <summary>
  /// GET /api/comment/list?gameId={gameId}&amp;page=1&amp;pageSize=20&amp;sentiment=Positive&amp;search=...&amp;sort=recent
  /// Comentarios analizados almacenados en MongoDB, paginados. Si el juego nunca se
  /// sincronizó, encola automáticamente su extracción desde Steam.
  /// </summary>
  [HttpGet("list")]
  public async Task<IActionResult> GetComments(
    string gameId,
    int page = 1,
    int pageSize = 20,
    string? sentiment = null,
    string? search = null,
    DateTime? startDate = null,
    DateTime? endDate = null,
    string sort = "recent")
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      var comments = await service.GetCommentsByGameId(new CommentQuery
      {
        GameId = gameId,
        Page = page,
        PageSize = pageSize,
        Sentiment = sentiment,
        Search = search,
        StartDate = startDate,
        EndDate = endDate,
        Sort = sort
      });
      return Ok(comments);
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// GET /api/comment/highlights?gameId={gameId}&amp;limit=3
  /// Reseñas más útiles según la comunidad para cada sentimiento.
  /// </summary>
  [HttpGet("highlights")]
  public async Task<IActionResult> GetHighlights(
    string gameId, DateTime? startDate = null, DateTime? endDate = null, int limit = 3)
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      return Ok(await service.GetHighlights(gameId, startDate, endDate, limit));
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// POST /api/comment/sync?gameId={gameId}
  /// Encola la extracción completa (paginada) de reseñas desde la Web API de Steam.
  /// Responde inmediatamente con el estado; el progreso se consulta en /sync-status.
  /// </summary>
  [HttpPost("sync")]
  public async Task<IActionResult> StartSync(string gameId)
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      return Accepted(await service.StartSync(gameId));
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// POST /api/comment/sync/pause?gameId={gameId}
  /// Pausa la extracción en curso de forma segura. Lo descargado se conserva; para
  /// reanudar desde el mismo punto basta con volver a llamar a POST /api/comment/sync.
  /// </summary>
  [HttpPost("sync/pause")]
  public async Task<IActionResult> PauseSync(string gameId)
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      return Ok(await service.PauseSync(gameId));
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }

  /// <summary>
  /// GET /api/comment/sync-status?gameId={gameId}
  /// Progreso de la extracción: páginas, reseñas obtenidas, almacenadas y pendientes.
  /// </summary>
  [HttpGet("sync-status")]
  public async Task<IActionResult> GetSyncStatus(string gameId)
  {
    if (!SteamIds.IsValid(gameId))
      return BadRequest("gameId debe ser un Steam App ID numérico.");

    try
    {
      return Ok(await service.GetSyncStatus(gameId));
    }
    catch (Exception e)
    {
      return BadRequest(e.Message);
    }
  }
}
