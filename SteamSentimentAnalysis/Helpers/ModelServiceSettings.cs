namespace SteamSentimentAnalysis.Helpers;

/// <summary>
/// Servicio Python con los tres modelos del cuaderno (sección "ModelService" de appsettings).
/// Si no está disponible, la API funciona igual y los resultados de los modelos se completan
/// en una sincronización posterior.
/// </summary>
public class ModelServiceSettings
{
  public bool Enabled { get; set; } = true;

  /// <summary>URL base del servicio, p. ej. http://localhost:8000</summary>
  public string BaseUrl { get; set; } = "http://localhost:8000";

  /// <summary>Reseñas por petición al servicio.</summary>
  public int BatchSize { get; set; } = 100;

  /// <summary>Tiempo máximo por petición (la primera carga del Transformer es lenta).</summary>
  public int TimeoutSeconds { get; set; } = 300;
}
