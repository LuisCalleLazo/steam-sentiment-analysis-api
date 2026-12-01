using System.Globalization;
using System.Text.RegularExpressions;

namespace SteamSentimentAnalysis.Services.Analysis;

/// <summary>
/// Léxicos (español e inglés) usados como señales auxiliares del análisis:
/// vocabulario de opinión con manejo de negaciones, vocabulario del dominio "videojuego",
/// marcadores de contraste, de sarcasmo y extracción de calificaciones explícitas (8/10).
/// Todo el texto se compara "plegado" (minúsculas y sin tildes), ver <see cref="TextNormalizer.Fold"/>.
/// </summary>
public static partial class OpinionLexicon
{
  public sealed record LexiconScore(int Positive, int Negative, double? Rating)
  {
    public bool HasOpinion => Positive + Negative > 0 || Rating.HasValue;
    public bool IsMixed => Positive > 0 && Negative > 0;

    /// <summary>Polaridad léxica en [-1, 1] (0 si no hay términos de opinión).</summary>
    public double Polarity
    {
      get
      {
        var total = Positive + Negative;
        var lex = total == 0 ? 0 : (Positive - Negative) / (double)total;
        if (!Rating.HasValue) return lex;
        var rating = Math.Clamp((Rating.Value - 0.5) * 2, -1, 1);
        return total == 0 ? rating : (lex + rating) / 2;
      }
    }
  }

  // ── Opinión ──────────────────────────────────────────────────────────────
  private static readonly HashSet<string> PositiveWords = new(StringComparer.Ordinal)
  {
    // español
    "bueno", "buena", "buenos", "buenas", "buen", "buenisimo", "buenisima", "excelente",
    "excelentes", "genial", "geniales", "increible", "increibles", "recomiendo", "recomendado",
    "recomendable", "recomendadisimo", "divertido", "divertida", "divertidisimo", "encanta",
    "encanto", "encantado", "gusta", "gusto", "mejor", "mejores", "maravilloso", "maravilla",
    "perfecto", "perfecta", "joya", "epico", "epica", "adictivo", "adictiva", "entretenido",
    "entretenida", "hermoso", "hermosa", "precioso", "preciosa", "bonito", "bonita",
    "espectacular", "fantastico", "fantastica", "disfrute", "disfrutar", "disfruto",
    "disfrutando", "chido", "chevere", "bacan", "bacano", "fino", "solido", "pulido",
    "obra", "brillante", "satisfactorio", "inmersivo", "emocionante", "vale", "top",
    "goty", "lindo", "linda", "agradable", "original", "unico", "cumple", "amo", "ame",
    // jerga y variantes frecuentes en reseñas en español
    "juegazo", "juegardo", "juegaso", "joyita", "tremendo", "tremenda", "piola", "god", "goat",
    "weno", "wena", "wapo", "guapo", "chulo", "chula", "crack", "bestial", "buenardo", "buenarda",
    "gran", "grande", "bien", "rico", "potente", "excelentisimo", "increibe", "increile",
    "exelente", "exelent", "excelent", "recomendadisimo", "maravillosa", "mejorado", "facherito",
    "capo", "mortal", "bomba", "pasada", "arte", "favorito", "favorita", "goood",
    "guay", "buenaso", "buenazo", "buenasa", "buerno", "vuen", "vueno", "disfrutable", "comehoras",
    // inglés
    "good", "great", "amazing", "awesome", "excellent", "fun", "love", "loved", "loving",
    "best", "masterpiece", "recommend", "recommended", "enjoy", "enjoyed", "enjoyable",
    "fantastic", "beautiful", "perfect", "addictive", "gem", "solid", "worth", "nice",
    "incredible", "brilliant", "wonderful", "polished", "superb", "outstanding", "cool",
    "favorite", "favourite", "immersive", "satisfying", "charming", "fantastic", "epic",
    // emojis y expresiones
    "👍", "❤", "❤️", "😍", "🥰", "🔥", "💯", "👌", "😊", "😁", "⭐"
  };

  private static readonly HashSet<string> NegativeWords = new(StringComparer.Ordinal)
  {
    // español
    "malo", "mala", "malos", "malas", "mal", "malisimo", "malisima", "pesimo", "pesima",
    "horrible", "horribles", "basura", "aburrido", "aburrida", "aburre", "decepcion",
    "decepcionante", "decepcionado", "bug", "bugs", "bugueado", "bugeado", "crashea",
    "crash", "crasheos", "cierra", "lag", "injugable", "roto", "rota", "estafa", "caro",
    "abandonado", "abandonaron", "peor", "odio", "frustrante", "mierda", "desastre",
    "reembolso", "repetitivo", "repetitiva", "lento", "tramposos", "hackers", "cheaters",
    "fallos", "errores", "vacio", "muerto", "sobrevalorado", "triste", "asco", "pena",
    "timo", "robo", "verguenza", "lamentable", "inestable", "tedioso", "molesto",
    // jerga y variantes
    "flojo", "floja", "chafa", "malardo", "cagada", "mmda", "mrd", "mierdon", "kk", "porqueria",
    "pesado", "perdida", "reembolsar", "rembolso", "rembolsar", "rembolsando", "estafadores",
    "bugueo", "inacabado", "incompleto", "corto", "peores",
    // inglés
    "bad", "terrible", "awful", "boring", "worst", "trash", "garbage", "broken", "buggy",
    "crashes", "crashing", "laggy", "unplayable", "refund", "refunded", "scam", "waste",
    "disappointing", "disappointed", "overpriced", "hate", "frustrating", "repetitive",
    "dead", "abandoned", "avoid", "mediocre", "poor", "unfinished", "greedy", "cash",
    "grab", "tedious", "annoying", "sucks", "meh", "unstable", "lazy",
    // emojis
    "👎", "💩", "😡", "🤮", "😠", "🗑"
  };

  // Frases multipalabra (se evalúan antes que las palabras sueltas).
  private static readonly (string Phrase, int Polarity)[] Phrases =
  [
    ("vale la pena", 1), ("vale cada centavo", 1), ("lo recomiendo", 1), ("muy recomendado", 1),
    ("me encanta", 1), ("me encanto", 1), ("me gusta", 1), ("me gusto", 1), ("obra maestra", 1),
    ("lo mejor", 1), ("worth it", 1), ("must play", 1), ("must have", 1), ("highly recommend", 1),
    ("10/10", 1), ("simplemente arte", 1), ("esta bien", 1), ("esta bueno", 1), ("muy bien", 1),
    ("lo amo", 1), ("una joya", 1), ("100% recomendado", 1),
    ("no vale la pena", -1), ("no lo recomiendo", -1), ("no recomiendo", -1),
    ("no me gusta", -1), ("no me gusto", -1), ("perdida de tiempo", -1), ("perdida de dinero", -1),
    ("mal optimizado", -1), ("no funciona", -1), ("pay to win", -1), ("not worth", -1),
    ("waste of time", -1), ("waste of money", -1), ("do not buy", -1), ("dont buy", -1),
    ("don't buy", -1), ("not recommended", -1), ("cash grab", -1), ("no compren", -1),
    ("no lo compren", -1), ("no vale", -1), ("no lo recomendaria", -1), ("no se puede jugar", -1),
    ("no abre", -1), ("no carga", -1), ("no arranca", -1), ("mas flojo", -1), ("peor que", -1)
  ];

  // Raíces: cubren variantes y faltas de ortografía habituales ("divertidisimo", "bugeado").
  private static readonly string[] PositiveStems =
  [
    "excelen", "exelen", "increib", "divertid", "recomend", "maravill", "espectacul", "fantast",
    "hermos", "precios", "adictiv", "entreten", "genial", "buenisim", "perfect", "disfrut",
    "encant", "brillant", "amazing", "awesom", "masterpie", "enjoy", "incredib", "beautif"
  ];

  private static readonly string[] NegativeStems =
  [
    "aburr", "decepcion", "bugea", "buguea", "bugue", "crashe", "crashea", "horribl", "basur",
    "malisim", "pesim", "injugabl", "frustra", "estaf", "desastr", "mierd", "porquer", "lament",
    "disappoint", "frustrat", "unplayab", "garbag", "terribl", "horrib", "overpric", "boring"
  ];

  private static readonly HashSet<string> Negators = new(StringComparer.Ordinal)
  {
    "no", "nunca", "ni", "tampoco", "sin", "jamas", "nada",
    "not", "never", "dont", "doesnt", "didnt", "isnt", "wasnt", "cant", "cannot", "wont",
    "aint", "nor", "without", "don't", "doesn't", "didn't", "isn't", "wasn't", "can't", "won't"
  };

  // ── Dominio del videojuego ────────────────────────────────────────────────
  private static readonly HashSet<string> GameWords = new(StringComparer.Ordinal)
  {
    "juego", "juegos", "jueguito", "jugar", "jugando", "jugue", "juegas", "jugable",
    "jugabilidad", "game", "games", "gameplay", "play", "played", "playing", "plays",
    "graficos", "grafica", "graphics", "visuals", "historia", "story", "lore", "narrativa",
    "mapa", "mapas", "map", "maps", "mision", "misiones", "mission", "missions", "campana",
    "campaign", "personaje", "personajes", "character", "characters", "jefe", "jefes", "boss",
    "bosses", "enemigos", "enemies", "multijugador", "multiplayer", "online", "coop",
    "cooperativo", "co-op", "amigos", "friends", "servidor", "servidores", "server", "servers",
    "optimizacion", "optimization", "optimized", "rendimiento", "performance", "fps", "dlc",
    "actualizacion", "actualizaciones", "update", "updates", "parche", "patch", "mods", "mod",
    "controles", "controls", "mecanicas", "mechanics", "mecanica", "nivel", "niveles", "level",
    "levels", "musica", "music", "soundtrack", "sonido", "sound", "precio", "price", "oferta",
    "sale", "steam", "desarrolladores", "developers", "devs", "dev", "contenido", "content",
    "horas", "hours", "hrs", "partida", "partidas", "match", "matches", "ranked", "pvp", "pve",
    "mundo", "world", "arte", "art", "diseno", "design", "dificultad", "difficulty", "puzzle",
    "puzzles", "supervivencia", "survival", "construir", "building", "crafting", "armas",
    "weapons", "terror", "horror", "titulo", "secuela", "sequel", "saga", "rpg", "shooter",
    "estrategia", "strategy", "experiencia", "experience", "exploracion", "exploration",
    "combate", "combat", "pc", "mando", "controller", "deck", "bugs", "bug", "lag", "crash",
    "early", "acceso", "anticipado", "remake", "remaster", "franquicia", "franchise",
    "temporada", "season", "evento", "event", "skins", "logros", "achievements", "npc", "npcs",
    "ia", "ai", "matchmaking", "gratis", "free", "f2p", "dinero", "money", "compra", "buy",
    "comprar", "bought", "vale", "worth", "recomiendo", "recommend", "inventario", "inventory",
    "termine", "terminar", "terminarlo", "termina", "complete", "completar", "pasarlo", "pase",
    "primero", "primera", "segunda", "anterior", "original", "final", "finales", "ending",
    "jugarlo", "jugado", "juega", "jugue", "partidas", "coop", "solo", "solitario", "isla",
    "construccion", "base", "canibales", "mutantes", "kelvin", "virginia", "cuevas", "graficamente"
  };

  // ── Contraste, atribución y sarcasmo ─────────────────────────────────────
  private static readonly string[] ContrastMarkers =
  [
    " pero ", " aunque ", " sin embargo ", " no obstante ", " a pesar de ", " but ", " however ",
    " although ", " though ", " despite ", " even though ", " still "
  ];

  [GeneratedRegex(@"(?<!\w)(?:/s|10/10 would|would \w+ again|gracias por nada|thanks for nothing|yeah right|si claro|claro que si|obviamente|totally worth|que maravilla de|what a great|🤡|🙃|🙄|🤣|😂)(?!\w)",
    RegexOptions.IgnoreCase)]
  private static partial Regex SarcasmRegex();

  [GeneratedRegex(@"(?<![\d.])(?<n>\d{1,2}(?:[.,]\d)?)\s*(?:/|de|out of|sobre)\s*10(?!\d)")]
  private static partial Regex RatingOutOf10();

  [GeneratedRegex(@"(?<![\d.])(?<n>\d{1,3})\s*/\s*100(?!\d)")]
  private static partial Regex RatingOutOf100();

  [GeneratedRegex(@"[\p{L}\p{N}'/]+|\p{So}", RegexOptions.CultureInvariant)]
  private static partial Regex TokenRegex();

  public static List<string> Tokenize(string folded) =>
    TokenRegex().Matches(folded).Select(m => m.Value.Trim('\'')).Where(t => t.Length > 0).ToList();

  public static LexiconScore Score(string folded)
  {
    var positive = 0;
    var negative = 0;
    var remaining = " " + folded + " ";

    foreach (var (phrase, polarity) in Phrases.OrderByDescending(p => p.Phrase.Length))
    {
      var idx = remaining.IndexOf(phrase, StringComparison.Ordinal);
      while (idx >= 0)
      {
        if (polarity > 0) positive++; else negative++;
        remaining = remaining.Remove(idx, phrase.Length).Insert(idx, " ");
        idx = remaining.IndexOf(phrase, StringComparison.Ordinal);
      }
    }

    var tokens = Tokenize(remaining);
    for (var i = 0; i < tokens.Count; i++)
    {
      var token = tokens[i];
      var polarity = WordPolarity(token);
      if (polarity == 0) continue;

      // Negación en las 3 palabras anteriores: "no es bueno", "not fun at all".
      var negated = false;
      for (var j = Math.Max(0, i - 3); j < i; j++)
        if (Negators.Contains(tokens[j])) negated = true;

      if (negated) polarity = -polarity;
      if (polarity > 0) positive++; else negative++;
    }

    return new LexiconScore(positive, negative, ExtractRating(folded));
  }

  private static int WordPolarity(string token)
  {
    if (PositiveWords.Contains(token)) return 1;
    if (NegativeWords.Contains(token)) return -1;
    if (token.Length < 5) return 0;
    // "recomendado" no debe confundirse con "no recomendado": la negación se aplica después.
    foreach (var stem in NegativeStems)
      if (token.StartsWith(stem, StringComparison.Ordinal)) return -1;
    foreach (var stem in PositiveStems)
      if (token.StartsWith(stem, StringComparison.Ordinal)) return 1;
    return 0;
  }

  public static int CountGameTerms(string folded) =>
    Tokenize(folded).Count(GameWords.Contains);

  public static bool HasContrast(string folded)
  {
    var padded = " " + folded.Replace(',', ' ').Replace('.', ' ') + " ";
    return ContrastMarkers.Any(m => padded.Contains(m, StringComparison.Ordinal));
  }

  public static bool HasSarcasmMarkers(string folded) => SarcasmRegex().IsMatch(folded);

  /// <summary>Calificación explícita normalizada a [0, 1] (p. ej. "8/10" → 0.8).</summary>
  public static double? ExtractRating(string folded)
  {
    var m = RatingOutOf10().Match(folded);
    if (m.Success && double.TryParse(m.Groups["n"].Value.Replace(',', '.'),
          NumberStyles.Float, CultureInfo.InvariantCulture, out var r10) && r10 <= 10)
      return r10 / 10.0;

    m = RatingOutOf100().Match(folded);
    if (m.Success && int.TryParse(m.Groups["n"].Value, out var r100) && r100 <= 100)
      return r100 / 100.0;

    return null;
  }
}
