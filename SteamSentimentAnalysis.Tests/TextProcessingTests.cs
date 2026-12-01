using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Services.Analysis;

namespace SteamSentimentAnalysis.Tests;

public class TextNormalizerTests
{
  [Fact]
  public void Removes_bbcode_and_urls_but_keeps_text()
  {
    var r = TextNormalizer.Normalize("[h1]Gran juego[/h1] [b]muy[/b] [url=https://x.y]divertido[/url] https://spam.com");
    Assert.Equal("Gran juego muy divertido", r.Display);
  }

  [Fact]
  public void Separates_quotes_from_author_text()
  {
    var r = TextNormalizer.Normalize("[quote]este juego es basura[/quote] Pues a mí me encanta");
    Assert.True(r.HasQuotes);
    Assert.Contains("«este juego es basura»", r.Display);
    Assert.Equal("Pues a mí me encanta", r.AuthorText);
  }

  [Theory]
  [InlineData("Buenooooo", "bueno")]
  [InlineData("EXCELENTÍSIMO", "excelentisimo")]
  [InlineData("xdddddd", "xd")]
  [InlineData("llorar", "llorar")] // las letras dobles legítimas se conservan
  public void Fold_lowercases_removes_accents_and_elongations(string input, string expected) =>
    Assert.Equal(expected, TextNormalizer.Fold(input));
}

public class OpinionLexiconTests
{
  private static OpinionLexicon.LexiconScore Score(string s) => OpinionLexicon.Score(TextNormalizer.Fold(s));

  [Theory]
  [InlineData("juegazo")]
  [InlineData("es muy buenooo")]
  [InlineData("lo recomiendo")]
  [InlineData("vale la pena")]
  [InlineData("excelentisimo, divertidísimo")]
  public void Detects_positive_opinions(string text) => Assert.True(Score(text).Polarity > 0);

  [Theory]
  [InlineData("es una mierda")]
  [InlineData("no lo recomiendo")]
  [InlineData("no es bueno")] // negación
  [InlineData("está lleno de bugs y crashea")]
  [InlineData("not fun at all")]
  public void Detects_negative_opinions(string text) => Assert.True(Score(text).Polarity < 0);

  [Theory]
  [InlineData("le doy un 8/10", 0.8)]
  [InlineData("4 de 10", 0.4)]
  [InlineData("nota: 75/100", 0.75)]
  public void Extracts_explicit_ratings(string text, double expected) =>
    Assert.Equal(expected, OpinionLexicon.ExtractRating(TextNormalizer.Fold(text))!.Value, 3);

  [Fact]
  public void Detects_mixed_opinions_with_contrast()
  {
    var folded = TextNormalizer.Fold("Buenos gráficos, pero se cuelga constantemente y es aburrido");
    var s = OpinionLexicon.Score(folded);
    Assert.True(s.IsMixed);
    Assert.True(OpinionLexicon.HasContrast(folded));
  }
}

public class RelevanceClassifierTests
{
  [Theory]
  [InlineData("", RelevanceReasons.Empty)]
  [InlineData(".", RelevanceReasons.Empty)]
  [InlineData("⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿⣿", RelevanceReasons.Spam)]
  [InlineData("Virginia", RelevanceReasons.InsufficientContext)]
  [InlineData("xd", RelevanceReasons.InsufficientContext)]
  [InlineData("hola mamá estoy saliendo en internet saludos", RelevanceReasons.OffTopic)]
  public void Flags_non_opinions(string text, string reason)
  {
    var r = RelevanceClassifier.Classify(text);
    Assert.False(r.IsRelevant);
    Assert.Equal(reason, r.Reason);
  }

  [Theory]
  [InlineData("juegazo")]
  [InlineData("Gran juego")]
  [InlineData("Muy bueno para jugar con amigos")]
  [InlineData("Está lleno de bugs")]
  public void Keeps_opinions_about_the_game(string text) =>
    Assert.True(RelevanceClassifier.Classify(text).IsRelevant);

  [Fact]
  public void Reply_only_to_other_users_is_not_relevant()
  {
    var r = RelevanceClassifier.Classify("@pepe tu comentario no tiene sentido, la gente que dice eso está loca");
    Assert.False(r.IsRelevant);
    Assert.Equal(RelevanceReasons.ReplyToUsers, r.Reason);
  }

  [Fact]
  public void Attributed_negative_opinions_are_removed_from_the_analysed_text()
  {
    var r = RelevanceClassifier.Classify("La gente dice que es malo y aburrido, pero a mí me encanta. Gran juego.");
    Assert.True(r.IsRelevant);
    Assert.True(r.ContainsReplies);
    Assert.DoesNotContain("aburrido", r.GameDirectedText);
    Assert.Contains("me encanta", r.GameDirectedText);
  }
}
