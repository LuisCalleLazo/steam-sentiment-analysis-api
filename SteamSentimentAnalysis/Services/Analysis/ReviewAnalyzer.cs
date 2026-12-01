using SteamSentimentAnalysis.Entities;

namespace SteamSentimentAnalysis.Services.Analysis;

/// <summary>
/// Clasifica una reseña en dos dimensiones:
///   1. Relevancia: ¿habla del videojuego? (<see cref="RelevanceClassifier"/>)
///   2. Sentimiento hacia el videojuego: positivo, neutral o negativo.
///
/// El sentimiento combina tres señales independientes:
///   • Polaridad del modelo DistilBERT sobre el texto dirigido al juego (sin citas ni
///     respuestas a otros usuarios).
///   • Léxico bilingüe: detecta opiniones mixtas ("buenos gráficos, pero...") y
///     calificaciones explícitas ("7/10").
///   • Recomendación explícita del autor en Steam (pulgar arriba/abajo): es la postura del
///     autor hacia el juego, así que resuelve los casos en los que el tono del texto engaña
///     (sarcasmo, insultos dirigidos a otros jugadores, críticas a terceros).
/// </summary>
public class ReviewAnalyzer(ITextSentimentModel model)
{
  /// <summary>Se incrementa cuando cambia el algoritmo, para re-analizar lo almacenado.</summary>
  public const int CurrentVersion = 4;

  // Umbrales de decisión.
  private const double StrongTextPolarity = 0.45;  // el texto está claramente polarizado
  private const double NeutralTextPolarity = 0.15; // el texto no tiene una polaridad apreciable

  public sealed record AnalysisResult(
    string Sentiment,
    double Score,
    double Confidence,
    bool IsRelevant,
    string RelevanceReason,
    string ModelLabel,
    double ModelScore,
    bool ToneConflict,
    bool SarcasmSuspected);

  public string EngineName => model.EngineName;

  public AnalysisResult Analyze(string authorText, bool votedUp)
  {
    var relevance = RelevanceClassifier.Classify(authorText);

    if (!relevance.IsRelevant)
      return new AnalysisResult(SentimentLabels.Irrelevant, 0, 0.6, false, relevance.Reason,
        string.Empty, 0, false, false);

    var text = relevance.GameDirectedText;
    var folded = TextNormalizer.Fold(text);
    var lexicon = OpinionLexicon.Score(folded);
    var textResult = model.Analyze(text);

    // Polaridad del texto: modelo + léxico a partes iguales. El léxico reconoce la jerga y
    // las faltas de ortografía habituales que el modelo interpreta mal ("juegazo", "una mierda").
    var p = textResult.Polarity;
    var opinionTerms = lexicon.Positive + lexicon.Negative;
    if (opinionTerms > 0)
      p = 0.5 * p + 0.5 * (lexicon.Positive - lexicon.Negative) / (double)opinionTerms;

    // Una calificación explícita ("8/10") es una señal de texto muy fiable.
    if (lexicon.Rating.HasValue)
      p = 0.5 * p + 0.5 * Math.Clamp((lexicon.Rating.Value - 0.5) * 2, -1, 1);

    var vote = votedUp ? 1.0 : -1.0;
    var strongText = Math.Abs(p) >= StrongTextPolarity;
    var agrees = Math.Sign(p) == Math.Sign(vote);

    // Opinión mixta: aspectos positivos y negativos equilibrados, unidos por un contraste
    // ("buenos gráficos, pero se cuelga") y sin una polaridad global clara.
    var mixed = lexicon.IsMixed
                && Math.Min(lexicon.Positive, lexicon.Negative) * 2 >= Math.Max(lexicon.Positive, lexicon.Negative)
                && OpinionLexicon.HasContrast(folded)
                && !strongText;

    string sentiment;
    double score;
    double confidence;
    var conflict = false;
    var sarcasm = false;

    if (strongText && agrees)
    {
      // Texto y recomendación coinciden: clasificación de alta confianza.
      sentiment = votedUp ? SentimentLabels.Positive : SentimentLabels.Negative;
      score = 0.6 * vote + 0.4 * p;
      confidence = 0.75 + 0.25 * Math.Abs(p);
    }
    else if (strongText)
    {
      // El tono contradice la recomendación explícita: suele tratarse de sarcasmo o ironía,
      // de quejas dirigidas a otros (comunidad, tramposos, precio) o de un "me gusta, pero...".
      conflict = true;
      sarcasm = OpinionLexicon.HasSarcasmMarkers(folded);
      sentiment = votedUp ? SentimentLabels.Positive : SentimentLabels.Negative;
      score = 0.6 * vote + 0.4 * p;
      confidence = sarcasm ? 0.65 : 0.55;
    }
    else if (mixed || Math.Abs(p) < NeutralTextPolarity && !lexicon.HasOpinion)
    {
      // Opinión equilibrada o descriptiva, sin una postura clara en el texto.
      sentiment = SentimentLabels.Neutral;
      score = 0.25 * vote + 0.25 * p;
      confidence = 0.5;
    }
    else
    {
      // Texto con polaridad débil: la recomendación explícita decide.
      sentiment = votedUp ? SentimentLabels.Positive : SentimentLabels.Negative;
      score = 0.6 * vote + 0.4 * p;
      confidence = 0.55 + 0.2 * Math.Abs(p);
    }

    return new AnalysisResult(
      sentiment,
      Math.Round(Math.Clamp(score, -1, 1), 4),
      Math.Round(Math.Clamp(confidence, 0, 1), 4),
      true,
      RelevanceReasons.Relevant,
      $"{textResult.Engine}:{textResult.Label}",
      Math.Round(p, 4),
      conflict,
      sarcasm);
  }

  /// <summary>Aplica el resultado del análisis a la entidad.</summary>
  public static void Apply(Comment comment, AnalysisResult r)
  {
    comment.Sentiment = r.Sentiment;
    comment.SentimentScore = r.Score;
    comment.Confidence = r.Confidence;
    comment.IsRelevant = r.IsRelevant;
    comment.RelevanceReason = r.RelevanceReason;
    comment.ModelLabel = r.ModelLabel;
    comment.ModelScore = r.ModelScore;
    comment.ToneConflict = r.ToneConflict;
    comment.SarcasmSuspected = r.SarcasmSuspected;
    comment.IsGood = r.Sentiment == SentimentLabels.Positive;
    comment.IsBad = r.Sentiment == SentimentLabels.Negative;
    comment.AnalysisVersion = CurrentVersion;
    comment.AnalyzedAt = DateTime.UtcNow;
  }
}
