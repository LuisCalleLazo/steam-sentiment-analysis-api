namespace SteamSentimentAnalysis.Helpers;

/// <summary>
/// Configuración de la extracción de reseñas mediante la Web API oficial de Steam
/// (IUserReviewsService/GetAppReviews/v1). Sección "SteamReviews" de appsettings.
/// </summary>
public class SteamReviewsSettings
{
  /// <summary>Idioma de las reseñas (código de Steam: spanish, latam, english, all...).</summary>
  public string Language { get; set; } = "spanish";

  /// <summary>Reseñas por página (máximo admitido por Steam: 100).</summary>
  public int PageSize { get; set; } = 100;

  /// <summary>
  /// Máximo de reseñas descargadas en una sola sincronización. Los juegos muy populares
  /// tienen cientos de miles de reseñas; las siguientes sincronizaciones continúan desde
  /// el cursor guardado hasta completar el histórico.
  /// </summary>
  public int MaxReviewsPerSync { get; set; } = 5000;

  /// <summary>Pausa entre peticiones consecutivas para respetar el límite de Steam.</summary>
  public int DelayBetweenRequestsMs { get; set; } = 1000;

  /// <summary>Reintentos ante errores temporales (timeouts, 429, 5xx).</summary>
  public int MaxRetries { get; set; } = 5;

  /// <summary>Tiempo máximo de cada petición HTTP.</summary>
  public int RequestTimeoutSeconds { get; set; } = 30;
}
