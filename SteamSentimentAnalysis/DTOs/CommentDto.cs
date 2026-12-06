namespace SteamSentimentAnalysis.DTOs;

public class CommentDto
{
  public string Id { get; set; } = null!;
  public string Comment { get; set; } = null!;
  public double HoursGameplay { get; set; }

  /// <summary>
  /// Sentimiento hacia el juego: 1 = positivo, -1 = negativo, 0 = neutral o no clasificable.
  /// </summary>
  public int Sentiment { get; set; }

  /// <summary>Positive / Neutral / Negative / Irrelevant.</summary>
  public string SentimentLabel { get; set; } = null!;

  /// <summary>Puntuación continua en [-1, 1].</summary>
  public double SentimentScore { get; set; }
  public double Confidence { get; set; }
  public bool IsRelevant { get; set; }
  public string RelevanceReason { get; set; } = null!;
  public bool ToneConflict { get; set; }
  public bool SarcasmSuspected { get; set; }

  /// <summary>Recomendación explícita del autor en Steam.</summary>
  public bool VotedUp { get; set; }
  public int VotesUp { get; set; }
  public int VotesFunny { get; set; }
  public string Language { get; set; } = string.Empty;
  public DateTime Date { get; set; }

  /// <summary>Resultado de los tres modelos del cuaderno (null si aún no se analizó).</summary>
  public CommentModelsDto? Models { get; set; }
}

public class CommentModelsDto
{
  public CommentModelPredictionDto? Lexicon { get; set; }
  public CommentModelPredictionDto? TfIdf { get; set; }
  public CommentModelPredictionDto? Transformer { get; set; }
}

public class CommentModelPredictionDto
{
  public string Label { get; set; } = null!;
  public double PositiveScore { get; set; }
  public double Confidence { get; set; }
}

public class CommentTop
{
  public string Comment { get; set; } = null!;
  public int Count { get; set; }
  public bool IsBad { get; set; }
  public bool IsGood { get; set; }
}

public class PagedResultDto<T>
{
  public List<T> Items { get; set; } = [];
  public int Page { get; set; }
  public int PageSize { get; set; }
  public long Total { get; set; }
  public int TotalPages { get; set; }
}

public class CommentHighlightsDto
{
  public List<CommentDto> Positive { get; set; } = [];
  public List<CommentDto> Negative { get; set; } = [];
  public List<CommentDto> Neutral { get; set; } = [];
}
