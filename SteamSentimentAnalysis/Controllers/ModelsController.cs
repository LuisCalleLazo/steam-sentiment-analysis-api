using Microsoft.AspNetCore.Mvc;
using SteamSentimentAnalysis.Services.Models;

namespace SteamSentimentAnalysis.Controllers;

[Route("api/models")]
[ApiController]
public class ModelsController(ModelServiceClient client) : ControllerBase
{
  /// <summary>
  /// GET /api/models/status
  /// Estado del servicio Python con los tres modelos del cuaderno (léxico, TF-IDF, Transformer).
  /// Nunca falla: si el servicio no responde, lo indica en la respuesta.
  /// </summary>
  [HttpGet("status")]
  public async Task<IActionResult> GetStatus(CancellationToken ct)
  {
    if (!client.Enabled)
      return Ok(new { available = false, enabled = false, models = new Dictionary<string, string>(), error = "Desactivado en la configuración (ModelService:Enabled)." });

    try
    {
      var health = await client.GetHealthAsync(ct);
      return Ok(new
      {
        available = health.Models.Values.All(v => v == "ready"),
        enabled = true,
        models = health.Models,
        error = health.Errors.Count > 0 ? string.Join(" · ", health.Errors.Select(e => $"{e.Key}: {e.Value}")) : null
      });
    }
    catch (ModelServiceException ex)
    {
      return Ok(new { available = false, enabled = true, models = new Dictionary<string, string>(), error = ex.Message });
    }
  }
}
