namespace SteamSentimentAnalysis.Entities;

/// <summary>Categorías finales de sentimiento hacia el videojuego.</summary>
public static class SentimentLabels
{
  public const string Positive = "Positive";
  public const string Neutral = "Neutral";
  public const string Negative = "Negative";

  /// <summary>Comentario no clasificable: no expresa una opinión sobre el juego.</summary>
  public const string Irrelevant = "Irrelevant";

  public static string ToSpanish(string label) => label switch
  {
    Positive => "Positivo",
    Neutral => "Neutral",
    Negative => "Negativo",
    Irrelevant => "No clasificable",
    _ => label
  };
}

/// <summary>Motivos por los que un comentario se considera irrelevante.</summary>
public static class RelevanceReasons
{
  public const string Relevant = "Relevant";
  public const string Empty = "Empty";
  public const string Spam = "Spam";
  public const string OffTopic = "OffTopic";
  public const string ReplyToUsers = "ReplyToUsers";
  public const string InsufficientContext = "InsufficientContext";

  public static string ToSpanish(string reason) => reason switch
  {
    Relevant => "Relevante",
    Empty => "Sin texto",
    Spam => "Spam / arte ASCII",
    OffTopic => "Fuera de tema",
    ReplyToUsers => "Dirigido a otros usuarios",
    InsufficientContext => "Contexto insuficiente",
    _ => reason
  };
}
