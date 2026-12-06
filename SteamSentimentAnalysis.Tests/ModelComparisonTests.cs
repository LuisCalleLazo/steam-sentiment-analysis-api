using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Models;

namespace SteamSentimentAnalysis.Tests;

public class ModelComparisonTests
{
  private const string P = SentimentLabels.Positive, N = SentimentLabels.Negative, U = SentimentLabels.Neutral;

  [Fact]
  public void Evaluate_counts_neutral_as_a_miss_and_reports_binary_metrics()
  {
    // 4 recomiendan, 2 no. Predicciones: 3 aciertos positivos, 1 neutral, 1 acierto negativo, 1 fallo.
    var items = new List<(string, bool)>
    {
      (P, true), (P, true), (P, true), (U, true),
      (N, false), (P, false)
    };

    var e = ModelComparisonBuilder.Evaluate(items);

    Assert.Equal(6, e.N);
    Assert.Equal(66.67, e.Accuracy);           // 4 de 6
    Assert.Equal(80, e.PolarAccuracy);         // 4 de 5 sin el neutral
    Assert.Equal(75, e.PrecisionPositive);     // 3 de 4 predichos positivos
    Assert.Equal(75, e.RecallPositive);        // 3 de 4 que recomiendan
    Assert.Equal(100, e.PrecisionNegative);
    Assert.Equal(50, e.RecallNegative);
    Assert.Equal(66.67, e.F1Negative);
    Assert.Equal(70.83, e.MacroF1);            // (75 + 66,67) / 2
    Assert.Equal(16.67, e.NeutralPct);
  }

  private static CommentStatRow Row(bool votedUp, string lex, string tfidf, string tr, bool inTest, bool hasText = true) =>
    new(DateTime.UtcNow, 1, SentimentLabels.Positive, 0.5, 0.8, true, RelevanceReasons.Relevant, votedUp, 0.5,
      false, false, "spanish", hasText, new ModelResults
      {
        Lexicon = new ModelPrediction { Label = lex, Confidence = 0.7 },
        TfIdf = new ModelPrediction { Label = tfidf, Confidence = 0.8 },
        Transformer = new ModelPrediction { Label = tr, Confidence = 0.9 },
        InTestSet = inTest
      });

  [Fact]
  public void Build_evaluates_on_the_tfidf_test_split_and_picks_the_best_model()
  {
    var rows = new List<CommentStatRow>();
    // 12 reseñas de prueba: el Transformer acierta todas, el léxico dice siempre positivo.
    for (var i = 0; i < 6; i++) rows.Add(Row(true, P, P, P, inTest: true));
    for (var i = 0; i < 6; i++) rows.Add(Row(false, P, N, N, inTest: true));
    // Reseñas de entrenamiento: no cuentan en la evaluación.
    for (var i = 0; i < 20; i++) rows.Add(Row(false, P, N, P, inTest: false));

    var c = ModelComparisonBuilder.Build(rows, null);

    Assert.Equal("test", c.EvaluationScope);
    Assert.Equal(12, c.EvaluationSize);
    Assert.Equal(100, c.Models.Single(m => m.Key == "transformer").Evaluation!.Accuracy);
    Assert.Equal(50, c.Models.Single(m => m.Key == "lexicon").Evaluation!.Accuracy);
    Assert.Contains(c.BestModelKey, new[] { "tfidf", "transformer" });
    Assert.Equal(32, c.Models.Single(m => m.Key == "lexicon").Distribution.Total);
    Assert.Equal(0, c.PendingAnalysis);
  }

  [Fact]
  public void Build_counts_pending_reviews_and_ignores_reviews_without_text()
  {
    var rows = new List<CommentStatRow>
    {
      Row(true, P, P, P, inTest: false),
      Row(true, P, P, P, inTest: false, hasText: false),
      new(DateTime.UtcNow, 1, SentimentLabels.Positive, 0.5, 0.8, true, RelevanceReasons.Relevant, true, 0.5,
        false, false, "spanish", true, null)
    };

    var c = ModelComparisonBuilder.Build(rows, null);

    Assert.Equal(2, c.TotalWithText);
    Assert.Equal(1, c.PendingAnalysis);
    Assert.Equal("all", c.EvaluationScope); // no hay partición de prueba suficiente
    Assert.Equal(100, c.UnanimousPct);
  }
}
