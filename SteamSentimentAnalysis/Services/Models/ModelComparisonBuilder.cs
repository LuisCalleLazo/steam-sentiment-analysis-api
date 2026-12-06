using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;

namespace SteamSentimentAnalysis.Services.Models;

/// <summary>Calcula la comparativa de los tres modelos a partir de los datos almacenados.</summary>
public static class ModelComparisonBuilder
{
  /// <summary>Por debajo de este tamaño la partición de prueba no es representativa.</summary>
  public const int MinTestSet = 10;

  private sealed record ModelDef(
    string Key, string Name, string Level, string Technique, string Library, string Description,
    bool HasNeutral, Func<ModelResults, ModelPrediction?> Get);

  private static readonly ModelDef[] Defs =
  [
    new("lexicon", "Léxico", "Nivel 1", "Basado en léxico", "sentiment-analysis-spanish",
      "Modelo preentrenado de la librería (n-gramas + Naive Bayes) que devuelve una probabilidad de positividad; positivo si > 0,5. No se entrena con las reseñas del juego.",
      false, m => m.Lexicon),
    new("tfidf", "TF-IDF + Regresión logística", "Nivel 2", "Machine learning tradicional", "scikit-learn + NLTK",
      "Vectoriza el texto limpio (sin stopwords) con TF-IDF de 1.000 términos y entrena una regresión logística con la recomendación de Steam (80 % entrenamiento, 20 % prueba).",
      false, m => m.TfIdf),
    new("transformer", "Transformer RoBERTuito", "Nivel 3", "Deep learning (Transformers)", "pysentimiento",
      "Red neuronal preentrenada en español de redes sociales. Usa el texto original y distingue positivo, neutral y negativo.",
      true, m => m.Transformer)
  ];

  public static ModelComparisonDto Build(IReadOnlyList<CommentStatRow> rows, TfIdfTrainingInfo? training)
  {
    var withText = rows.Where(r => r.HasText).ToList();
    var analyzed = withText.Where(r => r.Models is not null).ToList();

    // Evaluación justa: el 20 % de prueba de TF-IDF, con los tres modelos presentes.
    var complete = analyzed.Where(r => Defs.All(d => d.Get(r.Models!) is not null)).ToList();
    var testSet = complete.Where(r => r.Models!.InTestSet).ToList();
    var (scope, evalRows) = testSet.Count >= MinTestSet
      ? ("test", testSet)
      : complete.Count > 0 ? ("all", complete) : ("none", new List<CommentStatRow>());

    var result = new ModelComparisonDto
    {
      TotalWithText = withText.Count,
      PendingAnalysis = withText.Count(r => r.Models?.Lexicon is null || r.Models.Transformer is null),
      EvaluationScope = scope,
      EvaluationSize = evalRows.Count,
      SteamReference = Distribution(withText.Select(r => r.VotedUp ? SentimentLabels.Positive : SentimentLabels.Negative)),
      CombinedAnalysis = Distribution(withText.Select(r => r.Sentiment)),
      TfIdfTraining = training is null ? null : new TfIdfTrainingDto
      {
        TrainedAt = training.TrainedAt,
        TrainSize = training.TrainSize,
        TestSize = training.TestSize,
        Accuracy = Math.Round(training.Accuracy * 100, 2),
        Error = training.Error,
        Report = training.Report.Select(r => new ClassReportRowDto
        {
          Label = r.Label,
          Precision = Math.Round(r.Precision * 100, 2),
          Recall = Math.Round(r.Recall * 100, 2),
          F1 = Math.Round(r.F1 * 100, 2),
          Support = r.Support
        }).ToList()
      }
    };

    foreach (var def in Defs)
    {
      var predictions = analyzed.Select(r => def.Get(r.Models!)).OfType<ModelPrediction>().ToList();
      result.Models.Add(new ModelStatsDto
      {
        Key = def.Key,
        Name = def.Name,
        Level = def.Level,
        Technique = def.Technique,
        Library = def.Library,
        Description = def.Description,
        HasNeutral = def.HasNeutral,
        Distribution = Distribution(predictions.Select(p => p.Label)),
        AverageConfidence = predictions.Count == 0 ? 0 : Math.Round(predictions.Average(p => p.Confidence) * 100, 2),
        Evaluation = evalRows.Count == 0
          ? null
          : Evaluate(evalRows.Select(r => (def.Get(r.Models!)!.Label, r.VotedUp)).ToList())
      });
    }

    result.BestModelKey = result.Models
      .Where(m => m.Evaluation is not null)
      .OrderByDescending(m => m.Evaluation!.MacroF1)
      .Select(m => m.Key)
      .FirstOrDefault();

    for (var i = 0; i < Defs.Length; i++)
      for (var j = i + 1; j < Defs.Length; j++)
      {
        var (a, b) = (Defs[i], Defs[j]);
        var pairs = analyzed
          .Select(r => (A: a.Get(r.Models!), B: b.Get(r.Models!)))
          .Where(p => p.A is not null && p.B is not null)
          .ToList();
        result.Agreement.Add(new ModelAgreementDto
        {
          A = a.Key,
          B = b.Key,
          N = pairs.Count,
          Pct = Statistics.Pct(pairs.Count(p => p.A!.Label == p.B!.Label), pairs.Count)
        });
      }

    result.UnanimousBase = complete.Count;
    result.UnanimousCount = complete.Count(r => Defs.Select(d => d.Get(r.Models!)!.Label).Distinct().Count() == 1);
    result.UnanimousPct = Statistics.Pct(result.UnanimousCount, result.UnanimousBase);
    return result;
  }

  /// <summary>Métricas binarias frente al voto de Steam (la clase neutral cuenta como fallo).</summary>
  public static ModelEvaluationDto Evaluate(IReadOnlyList<(string Predicted, bool VotedUp)> items)
  {
    int tp = 0, fp = 0, tn = 0, fn = 0, neutral = 0, actualPos = 0, actualNeg = 0;
    foreach (var (predicted, votedUp) in items)
    {
      if (votedUp) actualPos++; else actualNeg++;
      switch (predicted)
      {
        case SentimentLabels.Positive when votedUp: tp++; break;
        case SentimentLabels.Positive: fp++; break;
        case SentimentLabels.Negative when !votedUp: tn++; break;
        case SentimentLabels.Negative: fn++; break;
        default: neutral++; break;
      }
    }

    static double Ratio(int a, int b) => b == 0 ? 0 : (double)a / b;
    static double F1(double p, double r) => p + r == 0 ? 0 : 2 * p * r / (p + r);

    var precisionPos = Ratio(tp, tp + fp);
    var recallPos = Ratio(tp, actualPos);
    var precisionNeg = Ratio(tn, tn + fn);
    var recallNeg = Ratio(tn, actualNeg);
    var f1Pos = F1(precisionPos, recallPos);
    var f1Neg = F1(precisionNeg, recallNeg);

    static double P(double v) => Math.Round(v * 100, 2);
    return new ModelEvaluationDto
    {
      N = items.Count,
      Accuracy = P(Ratio(tp + tn, items.Count)),
      PolarAccuracy = P(Ratio(tp + tn, items.Count - neutral)),
      PrecisionPositive = P(precisionPos),
      RecallPositive = P(recallPos),
      F1Positive = P(f1Pos),
      PrecisionNegative = P(precisionNeg),
      RecallNegative = P(recallNeg),
      F1Negative = P(f1Neg),
      MacroF1 = P((f1Pos + f1Neg) / 2),
      NeutralPct = P(Ratio(neutral, items.Count))
    };
  }

  private static ModelDistributionDto Distribution(IEnumerable<string> labels)
  {
    var list = labels.ToList();
    int pos = list.Count(l => l == SentimentLabels.Positive);
    int neu = list.Count(l => l == SentimentLabels.Neutral);
    int neg = list.Count(l => l == SentimentLabels.Negative);
    int other = list.Count - pos - neu - neg;
    return new ModelDistributionDto
    {
      Total = list.Count,
      Positive = pos,
      Neutral = neu,
      Negative = neg,
      Other = other,
      PositivePct = Statistics.Pct(pos, list.Count),
      NeutralPct = Statistics.Pct(neu, list.Count),
      NegativePct = Statistics.Pct(neg, list.Count),
      OtherPct = Statistics.Pct(other, list.Count)
    };
  }
}
