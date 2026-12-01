using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SteamSentimentAnalysis.Services.Analysis;

/// <summary>
/// Limpieza del texto de las reseñas de Steam: elimina BBCode, URLs y espacios redundantes
/// y separa las citas ([quote]) porque son palabras de otros usuarios, no del autor.
/// </summary>
public static partial class TextNormalizer
{
  public sealed record NormalizedText(
    string Display,      // texto legible que se almacena y se muestra
    string AuthorText,   // texto propio del autor (sin citas) usado para el análisis
    bool HasQuotes);

  public static NormalizedText Normalize(string? raw)
  {
    if (string.IsNullOrWhiteSpace(raw))
      return new NormalizedText(string.Empty, string.Empty, false);

    var text = WebUtility.HtmlDecode(raw).Replace("\r\n", "\n").Replace('\r', '\n');

    var hasQuotes = QuoteBlock().IsMatch(text);
    var display = QuoteBlock().Replace(text, m => $"\n«{m.Groups["body"].Value.Trim()}»\n");
    var author = QuoteBlock().Replace(text, " ");

    return new NormalizedText(Clean(display), Clean(author), hasQuotes);
  }

  /// <summary>Minúsculas y sin tildes, para comparar con los léxicos.</summary>
  public static string Fold(string text)
  {
    var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
    var sb = new StringBuilder(decomposed.Length);
    foreach (var ch in decomposed)
      if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
        sb.Append(ch);
    var folded = sb.ToString().Normalize(NormalizationForm.FormC)
      .Replace('’', '\'').Replace('´', '\'');

    // Alargamientos expresivos: "buenooo" → "bueno", "xddddd" → "xd".
    return Elongation().Replace(folded, "$1");
  }

  private static string Clean(string text)
  {
    text = UrlTag().Replace(text, "${label}");
    text = BbTag().Replace(text, " ");
    text = RawUrl().Replace(text, " ");
    text = InlineSpaces().Replace(text, " ");
    text = SpacesAroundNewline().Replace(text, "\n");
    text = MultiBlankLines().Replace(text, "\n\n");
    return text.Trim();
  }

  [GeneratedRegex(@"(\p{L})\1{2,}")]
  private static partial Regex Elongation();

  [GeneratedRegex(@"\[quote(?:=[^\]]*)?\](?<body>.*?)\[/quote\]",
    RegexOptions.IgnoreCase | RegexOptions.Singleline)]
  private static partial Regex QuoteBlock();

  [GeneratedRegex(@"\[url=[^\]]*\](?<label>.*?)\[/url\]",
    RegexOptions.IgnoreCase | RegexOptions.Singleline)]
  private static partial Regex UrlTag();

  [GeneratedRegex(@"\[/?(?:b|i|u|s|h1|h2|h3|strike|spoiler|noparse|hr|list|olist|code|table|tr|td|th|url|img|quote|\*)(?:=[^\]]*)?\]",
    RegexOptions.IgnoreCase)]
  private static partial Regex BbTag();

  [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)]
  private static partial Regex RawUrl();

  [GeneratedRegex(@"[ \t ]+")]
  private static partial Regex InlineSpaces();

  [GeneratedRegex(@" *\n *")]
  private static partial Regex SpacesAroundNewline();

  [GeneratedRegex(@"\n{3,}")]
  private static partial Regex MultiBlankLines();
}
