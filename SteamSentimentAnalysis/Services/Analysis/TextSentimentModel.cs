using SentimentAnalyzer.Onnx.Multilingual;
using SentimentAnalyzer;

namespace SteamSentimentAnalysis.Services.Analysis;

/// <summary>Modelo de sentimiento de texto (abstracción para poder sustituirlo en pruebas).</summary>
public interface ITextSentimentModel
{
  string EngineName { get; }
  TextSentimentModel.TextSentiment Analyze(string text);
}

/// <summary>
/// Modelo de sentimiento de texto que se ejecuta en local: DistilBERT multilingüe
/// (paquete SentimentAnalyzer.Onnx.Multilingual, ONNX Runtime, 3 clases).
/// El modelo (~270 MB) se descarga una sola vez en %LOCALAPPDATA%\SentimentAnalyzer\models.
/// Si no puede cargarse se usa el léxico bilingüe como respaldo, y así se indica en el resultado.
/// </summary>
public sealed class TextSentimentModel(ILogger<TextSentimentModel> logger) : ITextSentimentModel, IDisposable
{
  // El modelo admite como máximo 512 tokens: en reseñas largas se evalúan el inicio y el
  // final (donde suelen estar la introducción y la conclusión) y se promedian.
  private const int ChunkChars = 1200;

  private readonly object _gate = new();
  private SentimentAnalyzer.SentimentAnalyzer? _analyzer;
  private bool _loadFailed;

  public sealed record TextSentiment(string Label, double Polarity, double Confidence, string Engine);

  public string EngineName => _loadFailed ? "Léxico bilingüe (respaldo: el modelo no pudo cargarse)" : "DistilBERT multilingüe (ONNX, local) + léxico bilingüe + recomendación de Steam";

  public TextSentiment Analyze(string text)
  {
    if (string.IsNullOrWhiteSpace(text))
      return new TextSentiment("Neutral", 0, 0, EngineName);

    var analyzer = GetAnalyzer();
    if (analyzer is null)
      return LexiconFallback(text);
    const string engine = "DistilBERT";

    var chunks = text.Length <= ChunkChars * 2
      ? [text]
      : new[] { text[..ChunkChars], text[^ChunkChars..] };

    var results = new List<(double Polarity, double Confidence)>();
    lock (_gate)
    {
      foreach (var chunk in chunks)
      {
        var r = analyzer.Analyze(chunk);
        results.Add((ToPolarity(r), r.Confidence));
      }
    }

    var polarity = results.Average(r => r.Polarity);
    var confidence = results.Average(r => r.Confidence);
    var label = polarity >= 0.2 ? "Positive" : polarity <= -0.2 ? "Negative" : "Neutral";
    return new TextSentiment(label, polarity, confidence, engine);
  }

  /// <summary>
  /// Score es la probabilidad de sentimiento positivo (0 = negativo, 1 = positivo).
  /// Calibración: medido sobre reseñas reales en español, el modelo asigna ≈ 0,6 a textos sin
  /// carga emocional (palabras sueltas, texto sin sentido, descripciones), es decir, tiene un
  /// sesgo positivo. Se toma 0,6 como punto neutro para obtener una polaridad en [-1, 1].
  /// </summary>
  public const double NeutralPoint = 0.6;

  private static double ToPolarity(SentimentResult r) =>
    r.Score >= NeutralPoint
      ? Math.Clamp((r.Score - NeutralPoint) / (1 - NeutralPoint), 0, 1)
      : Math.Clamp((r.Score - NeutralPoint) / NeutralPoint, -1, 0);

  private static TextSentiment LexiconFallback(string text)
  {
    var score = OpinionLexicon.Score(TextNormalizer.Fold(text));
    var polarity = score.Polarity;
    var label = polarity >= 0.2 ? "Positive" : polarity <= -0.2 ? "Negative" : "Neutral";
    var confidence = score.HasOpinion ? Math.Min(0.9, 0.4 + 0.1 * (score.Positive + score.Negative)) : 0.2;
    return new TextSentiment(label, polarity, confidence, "Lexicon");
  }

  private SentimentAnalyzer.SentimentAnalyzer? GetAnalyzer()
  {
    if (_analyzer is not null || _loadFailed)
      return _analyzer;

    lock (_gate)
    {
      if (_analyzer is not null || _loadFailed)
        return _analyzer;

      try
      {
        logger.LogInformation("Cargando modelo DistilBERT multilingüe (la primera vez se descarga ~270 MB)...");
        _analyzer = SentimentAnalyzer.SentimentAnalyzer.CreateBuilder()
          // Sin zona neutral en el motor: la neutralidad se decide en ReviewAnalyzer
          // combinando la polaridad continua con las demás señales.
          .WithBinaryClassification()
          .UseDistilBert()
          .Build();
        logger.LogInformation("Modelo DistilBERT cargado.");
      }
      catch (Exception ex)
      {
        _loadFailed = true;
        logger.LogError(ex, "No se pudo cargar el modelo DistilBERT; se usará el léxico como respaldo.");
      }

      return _analyzer;
    }
  }

  public void Dispose() => _analyzer?.Dispose();
}
