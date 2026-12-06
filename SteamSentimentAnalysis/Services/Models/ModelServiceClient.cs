using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SteamSentimentAnalysis.Helpers;

namespace SteamSentimentAnalysis.Services.Models;

/// <summary>
/// Cliente del servicio Python (steam-sentiment-analysis-models) que ejecuta los tres modelos del
/// cuaderno ScriptModelos/ComentariosSteam.ipynb: léxico, TF-IDF + regresión logística y
/// Transformer (pysentimiento). Cualquier fallo se convierte en <see cref="ModelServiceException"/>
/// para que quien llama decida continuar sin los modelos.
/// </summary>
public class ModelServiceClient(HttpClient httpClient, IOptions<ModelServiceSettings> options)
{
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
  private readonly ModelServiceSettings _settings = options.Value;

  public bool Enabled => _settings.Enabled && !string.IsNullOrWhiteSpace(_settings.BaseUrl);
  public int BatchSize => Math.Clamp(_settings.BatchSize, 1, 500);

  public async Task<ModelServiceHealth> GetHealthAsync(CancellationToken ct)
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(5));
    return await SendAsync<ModelServiceHealth>(HttpMethod.Get, "health", null, timeout.Token);
  }

  /// <summary>Léxico y Transformer para un lote de textos (en el mismo orden).</summary>
  public async Task<List<TextPredictions>> PredictAsync(IReadOnlyList<string> texts, CancellationToken ct)
  {
    var response = await SendAsync<PredictResponse>(HttpMethod.Post, "predict", new { texts }, ct);
    if (response.Results.Count != texts.Count)
      throw new ModelServiceException("El servicio de modelos devolvió un número de resultados distinto al enviado.");
    return response.Results;
  }

  /// <summary>
  /// Entrena TF-IDF + regresión logística con las reseñas del juego (etiqueta: recomendación de
  /// Steam), con la misma partición 80/20 del cuaderno, y predice todas las reseñas.
  /// </summary>
  public Task<TfIdfResponse> TrainPredictTfIdfAsync(
    IReadOnlyList<string> texts, IReadOnlyList<bool> labels, CancellationToken ct) =>
    SendAsync<TfIdfResponse>(HttpMethod.Post, "tfidf/train-predict", new { texts, labels }, ct);

  private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
  {
    if (!Enabled)
      throw new ModelServiceException("El servicio de modelos está desactivado (ModelService:Enabled).");

    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _settings.TimeoutSeconds)));

    try
    {
      using var request = new HttpRequestMessage(method, $"{_settings.BaseUrl.TrimEnd('/')}/{path}");
      if (body is not null)
        request.Content = JsonContent.Create(body, options: Json);

      using var response = await httpClient.SendAsync(request, timeout.Token);
      if (!response.IsSuccessStatusCode)
      {
        var detail = await response.Content.ReadAsStringAsync(timeout.Token);
        throw new ModelServiceException(
          $"El servicio de modelos respondió {(int)response.StatusCode}: {Truncate(detail, 300)}",
          (int)response.StatusCode);
      }

      return await response.Content.ReadFromJsonAsync<T>(Json, timeout.Token)
             ?? throw new ModelServiceException("Respuesta vacía del servicio de modelos.");
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      throw new ModelServiceException("El servicio de modelos no respondió a tiempo.");
    }
    catch (HttpRequestException ex)
    {
      throw new ModelServiceException($"No se pudo conectar con el servicio de modelos ({_settings.BaseUrl}): {ex.Message}");
    }
    catch (JsonException ex)
    {
      throw new ModelServiceException($"Respuesta inválida del servicio de modelos: {ex.Message}");
    }
  }

  private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

  private sealed class PredictResponse
  {
    public List<TextPredictions> Results { get; set; } = [];
  }
}

public class ModelServiceException(string message, int? statusCode = null) : Exception(message)
{
  public int? StatusCode { get; } = statusCode;
}

public class ModelServiceHealth
{
  public string Status { get; set; } = "";

  /// <summary>Estado de cada modelo: ready | loading | error.</summary>
  public Dictionary<string, string> Models { get; set; } = [];
  public Dictionary<string, string> Errors { get; set; } = [];
}

public class TextPredictions
{
  public PredictionDto? Lexicon { get; set; }
  public PredictionDto? Transformer { get; set; }
}

public class PredictionDto
{
  public string Label { get; set; } = "";

  [JsonPropertyName("positive_score")] public double PositiveScore { get; set; }
  public double Confidence { get; set; }
  public double? Neutral { get; set; }
  public double? Negative { get; set; }
}

public class TfIdfResponse
{
  public double Accuracy { get; set; }
  public List<ClassReportDto> Report { get; set; } = [];
  [JsonPropertyName("train_size")] public int TrainSize { get; set; }
  [JsonPropertyName("test_size")] public int TestSize { get; set; }
  [JsonPropertyName("test_indices")] public List<int> TestIndices { get; set; } = [];
  public List<PredictionDto> Predictions { get; set; } = [];
}

public class ClassReportDto
{
  public string Label { get; set; } = "";
  public double Precision { get; set; }
  public double Recall { get; set; }
  public double F1 { get; set; }
  public int Support { get; set; }
}
