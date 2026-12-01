using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SteamSentimentAnalysis.Helpers;

namespace SteamSentimentAnalysis.Services.Steam;

/// <summary>
/// Cliente de la Web API oficial y gratuita de Steam para reseñas:
/// GET https://api.steampowered.com/IUserReviewsService/GetAppReviews/v1/?input_json={...}
///
/// Sustituye al antiguo endpoint store.steampowered.com/appreviews (retirado por Valve el
/// 22/10/2026, ahora responde 302) y al scraping de steamcommunity.com, que solo exponía
/// las reseñas cargadas por el scroll infinito. No requiere API key.
/// </summary>
public class SteamReviewsClient(
  HttpClient httpClient,
  IOptions<SteamReviewsSettings> options,
  ILogger<SteamReviewsClient> logger)
{
  private const string Endpoint =
    "https://api.steampowered.com/IUserReviewsService/GetAppReviews/v1/";

  // Valores de enumeración documentados por Steam.
  private const int FilterRecent = 1;      // EUserReviewsAppReviewsFilter.Recent
  private const int ReviewTypeAll = 0;     // EUserReviewsReviewType.All
  private const int PurchaseTypeAll = 1;   // EUserReviewsPurchaseType.All

  private static readonly JsonSerializerOptions JsonOptions = new()
  {
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString
  };

  private readonly SteamReviewsSettings _settings = options.Value;

  /// <summary>
  /// Obtiene una página de reseñas ordenadas de la más reciente a la más antigua.
  /// Reintenta con espera exponencial ante errores temporales (timeouts, 429, 5xx)
  /// y respeta la cabecera Retry-After cuando Steam la envía.
  /// </summary>
  public async Task<SteamReviewPage> GetPageAsync(
    string appId, string cursor, Action<string>? onRetry, CancellationToken ct)
  {
    if (!uint.TryParse(appId, out var numericAppId))
      throw new ArgumentException($"'{appId}' no es un Steam App ID válido.", nameof(appId));

    var input = new Dictionary<string, object>
    {
      ["appid"] = numericAppId,
      ["filter"] = FilterRecent,
      ["languages"] = new[] { _settings.Language },
      ["review_type"] = ReviewTypeAll,
      ["purchase_type"] = PurchaseTypeAll,
      ["num_per_page"] = Math.Clamp(_settings.PageSize, 1, 100),
      ["cursor"] = cursor,
      // Incluir también la actividad marcada como "fuera de tema" (review bombing):
      // el clasificador de relevancia decide después si cada reseña es útil.
      ["filter_offtopic_activity"] = false,
      ["display_language"] = "spanish"
    };

    var url = $"{Endpoint}?input_json={Uri.EscapeDataString(JsonSerializer.Serialize(input))}";

    for (var attempt = 0; ; attempt++)
    {
      ct.ThrowIfCancellationRequested();
      TimeSpan? retryAfter = null;
      string failure;

      try
      {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(_settings.RequestTimeoutSeconds));

        using var response = await httpClient.GetAsync(url, timeout.Token);

        if (response.IsSuccessStatusCode)
        {
          await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
          var envelope = await JsonSerializer.DeserializeAsync<Envelope>(
            stream, JsonOptions, timeout.Token);

          return envelope?.Response ?? new SteamReviewPage();
        }

        if (!IsTransient(response.StatusCode))
          throw new HttpRequestException(
            $"Steam respondió {(int)response.StatusCode} {response.ReasonPhrase} para la app {appId}.",
            null, response.StatusCode);

        retryAfter = response.Headers.RetryAfter?.Delta;
        failure = $"HTTP {(int)response.StatusCode}";
      }
      catch (OperationCanceledException) when (!ct.IsCancellationRequested)
      {
        failure = "tiempo de espera agotado";
      }
      catch (HttpRequestException ex) when (ex.StatusCode is null)
      {
        failure = $"error de red: {ex.Message}";
      }
      catch (JsonException ex)
      {
        failure = $"respuesta JSON inválida: {ex.Message}";
      }

      if (attempt >= _settings.MaxRetries)
        throw new HttpRequestException(
          $"No se pudo obtener la página de reseñas de la app {appId} tras " +
          $"{attempt + 1} intentos ({failure}).");

      // Espera exponencial con jitter: 2s, 4s, 8s, 16s... (máximo 60s).
      var backoff = retryAfter ?? TimeSpan.FromSeconds(
        Math.Min(60, Math.Pow(2, attempt + 1)) + Random.Shared.NextDouble());

      logger.LogWarning(
        "Steam GetAppReviews app={AppId} intento {Attempt} falló ({Failure}); reintentando en {Delay:F1}s",
        appId, attempt + 1, failure, backoff.TotalSeconds);
      onRetry?.Invoke(failure);

      await Task.Delay(backoff, ct);
    }
  }

  private static bool IsTransient(HttpStatusCode status) =>
    status == HttpStatusCode.TooManyRequests ||
    status == HttpStatusCode.RequestTimeout ||
    (int)status >= 500;

  private sealed class Envelope
  {
    [JsonPropertyName("response")]
    public SteamReviewPage? Response { get; set; }
  }
}

public class SteamReviewPage
{
  [JsonPropertyName("query_summary")]
  public SteamQuerySummary? QuerySummary { get; set; }

  [JsonPropertyName("reviews")]
  public List<SteamReview> Reviews { get; set; } = [];

  [JsonPropertyName("cursor")]
  public string? Cursor { get; set; }

  [JsonPropertyName("total_matching")]
  public int? TotalMatching { get; set; }
}

public class SteamQuerySummary
{
  [JsonPropertyName("num_reviews")] public int NumReviews { get; set; }
  [JsonPropertyName("review_score")] public int? ReviewScore { get; set; }
  [JsonPropertyName("review_score_desc")] public string? ReviewScoreDesc { get; set; }
  [JsonPropertyName("total_positive")] public int? TotalPositive { get; set; }
  [JsonPropertyName("total_negative")] public int? TotalNegative { get; set; }
  [JsonPropertyName("total_reviews")] public int? TotalReviews { get; set; }
}

public class SteamReview
{
  [JsonPropertyName("recommendationid")] public string RecommendationId { get; set; } = "";
  [JsonPropertyName("author")] public SteamAuthor? Author { get; set; }
  [JsonPropertyName("language")] public string Language { get; set; } = "";
  [JsonPropertyName("review")] public string Review { get; set; } = "";
  [JsonPropertyName("timestamp_created")] public long TimestampCreated { get; set; }
  [JsonPropertyName("timestamp_updated")] public long TimestampUpdated { get; set; }
  [JsonPropertyName("voted_up")] public bool VotedUp { get; set; }
  [JsonPropertyName("votes_up")] public int VotesUp { get; set; }
  [JsonPropertyName("votes_funny")] public long VotesFunny { get; set; }
  [JsonPropertyName("weighted_vote_score")] public double WeightedVoteScore { get; set; }
  [JsonPropertyName("comment_count")] public int CommentCount { get; set; }
  [JsonPropertyName("steam_purchase")] public bool SteamPurchase { get; set; }
  [JsonPropertyName("received_for_free")] public bool ReceivedForFree { get; set; }
  [JsonPropertyName("written_during_early_access")] public bool WrittenDuringEarlyAccess { get; set; }
}

public class SteamAuthor
{
  /// <summary>Minutos jugados en total.</summary>
  [JsonPropertyName("playtime_forever")] public int PlaytimeForever { get; set; }

  /// <summary>Minutos jugados al escribir la reseña.</summary>
  [JsonPropertyName("playtime_at_review")] public int? PlaytimeAtReview { get; set; }
}
