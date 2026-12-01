using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Services.Analysis;

namespace SteamSentimentAnalysis.Tests;

/// <summary>
/// Reglas de combinación de señales. El modelo de texto se sustituye por uno fijo para que
/// las pruebas sean deterministas y no necesiten descargar DistilBERT.
/// </summary>
public class ReviewAnalyzerTests
{
  private sealed class FixedModel(double polarity) : ITextSentimentModel
  {
    public string EngineName => "fixed";

    public TextSentimentModel.TextSentiment Analyze(string text) =>
      new(polarity > 0 ? "Positive" : polarity < 0 ? "Negative" : "Neutral", polarity, 0.9, "fixed");
  }

  private static ReviewAnalyzer.AnalysisResult Analyze(string text, bool votedUp, double modelPolarity) =>
    new ReviewAnalyzer(new FixedModel(modelPolarity)).Analyze(text, votedUp);

  [Fact]
  public void Text_and_vote_agree_gives_high_confidence()
  {
    var r = Analyze("Un juegazo, lo recomiendo muchísimo", votedUp: true, modelPolarity: 0.9);
    Assert.Equal(SentimentLabels.Positive, r.Sentiment);
    Assert.False(r.ToneConflict);
    Assert.True(r.Confidence >= 0.75);
    Assert.True(r.Score > 0.6);
  }

  [Fact]
  public void Sarcasm_follows_the_authors_recommendation_not_the_tone()
  {
    // Tono aparentemente positivo, pero el autor NO recomienda el juego.
    var r = Analyze("Está lleno de bugs, me encanta, 10/10 would crash again", votedUp: false, modelPolarity: 0.8);
    Assert.Equal(SentimentLabels.Negative, r.Sentiment);
    Assert.True(r.ToneConflict);
    Assert.True(r.SarcasmSuspected);
  }

  [Fact]
  public void Insults_to_other_players_do_not_make_a_positive_review_negative()
  {
    // La parte negativa va dirigida a otros usuarios y se descarta antes del análisis.
    var r = Analyze("Los que dicen que es malo no saben jugar. Gran juego, muy divertido", votedUp: true, modelPolarity: 0.7);
    Assert.Equal(SentimentLabels.Positive, r.Sentiment);
  }

  [Fact]
  public void Balanced_opinion_is_neutral()
  {
    var r = Analyze("Buenos gráficos y divertido, pero aburrido a la larga y con bugs", votedUp: true, modelPolarity: 0.1);
    Assert.Equal(SentimentLabels.Neutral, r.Sentiment);
  }

  [Fact]
  public void Irrelevant_comments_are_not_classified()
  {
    var r = Analyze("Virginia", votedUp: true, modelPolarity: 0.9);
    Assert.Equal(SentimentLabels.Irrelevant, r.Sentiment);
    Assert.False(r.IsRelevant);
    Assert.Equal(0, r.Score);
  }

  [Fact]
  public void Apply_keeps_legacy_flags_consistent()
  {
    var comment = new Comment { Id = "1", GameId = "1", GameTitle = "", Content = "juegazo" };
    ReviewAnalyzer.Apply(comment, Analyze("juegazo", votedUp: true, modelPolarity: 0.5));
    Assert.True(comment.IsGood);
    Assert.False(comment.IsBad);
    Assert.Equal(ReviewAnalyzer.CurrentVersion, comment.AnalysisVersion);
  }
}
