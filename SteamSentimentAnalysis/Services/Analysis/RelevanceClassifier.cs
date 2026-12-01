using System.Text.RegularExpressions;
using SteamSentimentAnalysis.Entities;

namespace SteamSentimentAnalysis.Services.Analysis;

/// <summary>
/// Primera dimensión del análisis: ¿el comentario expresa una opinión sobre el videojuego?
///
/// Además de decidir la relevancia, extrae el "texto dirigido al juego": descarta las frases
/// que responden o atacan a otros usuarios ("a los que dicen que es malo...") y las opiniones
/// atribuidas a terceros, para que el modelo de sentimiento no las tome como opinión del autor.
/// </summary>
public static partial class RelevanceClassifier
{
  public sealed record RelevanceResult(
    bool IsRelevant,
    string Reason,
    string GameDirectedText,
    bool ContainsReplies);

  public static RelevanceResult Classify(string authorText)
  {
    var text = authorText.Trim();
    if (text.Length == 0 || !text.Any(ch => char.IsLetterOrDigit(ch) || char.IsSymbol(ch)))
      return new RelevanceResult(false, RelevanceReasons.Empty, string.Empty, false);

    if (IsSpam(text))
      return new RelevanceResult(false, RelevanceReasons.Spam, string.Empty, false);

    // Separar frases dirigidas a otros usuarios u opiniones atribuidas a terceros.
    var kept = new List<string>();
    var replies = 0;
    foreach (var sentence in SplitSentences(text))
    {
      var folded = TextNormalizer.Fold(sentence);
      if (ReplyRegex().IsMatch(folded))
      {
        replies++;
        // "la gente dice que es malo, pero a mí me encanta" → conservar lo posterior al contraste.
        var after = AfterContrast(sentence);
        if (after is not null) kept.Add(after);
        continue;
      }
      kept.Add(sentence);
    }

    var gameText = string.Join(" ", kept).Trim();
    var gameFolded = TextNormalizer.Fold(gameText);
    var lexicon = OpinionLexicon.Score(gameFolded);
    var gameTerms = OpinionLexicon.CountGameTerms(gameFolded);
    var tokens = OpinionLexicon.Tokenize(gameFolded);

    if (replies > 0 && (tokens.Count == 0 || (!lexicon.HasOpinion && gameTerms == 0)))
      return new RelevanceResult(false, RelevanceReasons.ReplyToUsers, gameText, true);

    if (!lexicon.HasOpinion && gameTerms == 0)
    {
      // Sin vocabulario de opinión ni referencias al juego.
      var reason = tokens.Count < 4
        ? RelevanceReasons.InsufficientContext
        : RelevanceReasons.OffTopic;
      return new RelevanceResult(false, reason, gameText, replies > 0);
    }

    // Una o dos palabras sin carga de opinión ("ok", "juego", "hmm") no son clasificables.
    if (!lexicon.HasOpinion && tokens.Count <= 2)
      return new RelevanceResult(false, RelevanceReasons.InsufficientContext, gameText, replies > 0);

    return new RelevanceResult(true, RelevanceReasons.Relevant, gameText, replies > 0);
  }

  private static bool IsSpam(string text)
  {
    var visible = text.Where(ch => !char.IsWhiteSpace(ch)).ToList();
    if (visible.Count == 0) return true;

    // Arte ASCII / braille / bloques: muy pocas letras respecto al total.
    var letters = visible.Count(char.IsLetter);
    var art = visible.Count(ch => ch is >= '─' and <= '▟' or >= '⠀' and <= '⣿');
    if (art >= 15) return true;
    if (visible.Count >= 20 && letters / (double)visible.Count < 0.35) return true;

    // Repetición de la misma palabra ("a a a a a a a a a a").
    var tokens = OpinionLexicon.Tokenize(TextNormalizer.Fold(text));
    return tokens.Count >= 10 && tokens.Distinct().Count() / (double)tokens.Count < 0.2;
  }

  private static IEnumerable<string> SplitSentences(string text) =>
    SentenceSplit().Split(text).Select(s => s.Trim()).Where(s => s.Length > 0);

  private static string? AfterContrast(string sentence)
  {
    var m = ContrastSplit().Match(sentence);
    return m.Success ? sentence[(m.Index + m.Length)..].Trim() : null;
  }

  [GeneratedRegex(@"(?<=[.!?¡¿\n])\s+|\n+")]
  private static partial Regex SentenceSplit();

  [GeneratedRegex(@"\b(?:pero|aunque|sin embargo|but|however|although|though)\b", RegexOptions.IgnoreCase)]
  private static partial Regex ContrastSplit();

  // Frases que se dirigen a otros usuarios o reproducen opiniones ajenas (texto ya plegado).
  [GeneratedRegex(
    @"^\s*@|^\s*>|" +
    @"\b(?:para|a) (?:todos )?(?:los|las|aquellos|quienes) que\b|" +
    @"\blos que (?:dicen|critican|se quejan|lloran|comentan|opinan)\b|" +
    @"\b(?:la gente|muchos|algunos|todos) (?:dice|dicen|piensa|piensan|opina|opinan|se queja|se quejan) que\b|" +
    @"\b(?:el|la) de arriba\b|\bcomentario de arriba\b|\b(?:tu|su) (?:comentario|resena|review)\b|" +
    @"\b(?:respondiendo|en respuesta) a\b|\bhaters?\b|\b(?:resenas|reviews|criticas) negativas\b|" +
    @"\bmalas (?:resenas|reviews|criticas)\b|\b(?:no|ni) (?:les )?hagan caso\b|" +
    @"\byou guys\b|\bpeople (?:who|that) (?:say|said|complain|cry)\b|" +
    @"\beveryone (?:saying|who says|complaining)\b|\bto (?:all )?(?:the )?(?:people|those|everyone|haters) (?:who|that|saying)\b|" +
    @"\b(?:reply|replying|responding) to\b|\bthe (?:guy|person|review) above\b|\bnegative reviews\b|" +
    @"\bignore the\b|\byour review\b|\byou(?:'re| are) (?:wrong|an idiot|stupid)\b",
    RegexOptions.CultureInvariant)]
  private static partial Regex ReplyRegex();
}
