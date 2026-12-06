using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Sync;

namespace SteamSentimentAnalysis.Services.Models;

/// <summary>
/// Aplica los tres modelos del cuaderno a las reseñas almacenadas:
///   • Nivel 1 (léxico) y Nivel 3 (Transformer): por reseña, a medida que se descargan y,
///     al final de cada sincronización, a las reseñas que aún no tienen resultado.
///   • Nivel 2 (TF-IDF + regresión logística): necesita entrenarse con las reseñas del juego,
///     así que se entrena al final de la sincronización y predice todas sus reseñas.
/// Si el servicio Python no responde, se registra el aviso y la sincronización continúa:
/// los resultados pendientes se completan en la siguiente.
/// </summary>
public class ModelAnalysisService(
  ModelServiceClient client,
  ICommentRepository comments,
  IGameRepository games,
  ILogger<ModelAnalysisService> logger)
{
  /// <summary>Mínimo de reseñas y de ejemplos por clase para entrenar TF-IDF.</summary>
  public const int MinTrainingReviews = 30;
  public const int MinPerClass = 5;

  /// <summary>Estado de los modelos durante una sincronización.</summary>
  public sealed class RunState
  {
    public string? Unavailable { get; set; }
    public bool Changed { get; set; }
  }

  public bool Enabled => client.Enabled;

  /// <summary>Añade léxico y Transformer a reseñas nuevas o editadas antes de guardarlas.</summary>
  public async Task AttachAsync(IReadOnlyList<Comment> batch, RunState state, SyncProgress progress, CancellationToken ct)
  {
    var targets = batch.Where(c => !string.IsNullOrWhiteSpace(TextOf(c))).ToList();
    if (targets.Count == 0 || !CanRun(state)) return;

    try
    {
      foreach (var chunk in targets.Chunk(client.BatchSize))
      {
        var results = await client.PredictAsync(chunk.Select(TextOf).ToList(), ct);
        var now = DateTime.UtcNow;
        for (var i = 0; i < chunk.Length; i++)
        {
          var c = chunk[i];
          c.Models ??= new ModelResults();
          c.Models.Lexicon = ToEntity(results[i].Lexicon, now);
          c.Models.Transformer = ToEntity(results[i].Transformer, now);
        }
        progress.AddModelsAnalyzed(chunk.Length);
      }
      state.Changed = true;
    }
    catch (ModelServiceException ex)
    {
      MarkUnavailable(state, progress, ex);
    }
  }

  /// <summary>Analiza las reseñas almacenadas que todavía no tienen léxico o Transformer.</summary>
  public async Task AnalyzePendingAsync(GameInfo game, RunState state, SyncProgress progress, CancellationToken ct)
  {
    if (!CanRun(state)) return;
    var failed = new HashSet<string>();

    while (true)
    {
      ct.ThrowIfCancellationRequested();
      var pending = (await comments.GetMissingModelResultsAsync(game.Id, client.BatchSize + failed.Count))
        .Where(c => !failed.Contains(c.Id))
        .Take(client.BatchSize)
        .ToList();
      if (pending.Count == 0) return;

      List<TextPredictions> results;
      try
      {
        results = await client.PredictAsync(pending.Select(TextOf).ToList(), ct);
      }
      catch (ModelServiceException ex)
      {
        MarkUnavailable(state, progress, ex);
        return;
      }

      var now = DateTime.UtcNow;
      var updates = new List<(string, ModelPrediction?, ModelPrediction?)>(pending.Count);
      for (var i = 0; i < pending.Count; i++)
      {
        var lexicon = ToEntity(results[i].Lexicon, now);
        var transformer = ToEntity(results[i].Transformer, now);
        // Un texto que el servicio no pudo procesar no se vuelve a pedir en esta ejecución.
        if (lexicon is null || transformer is null) failed.Add(pending[i].Id);
        updates.Add((pending[i].Id, lexicon, transformer));
      }

      await comments.SetModelPredictionsAsync(updates);
      progress.AddModelsAnalyzed(pending.Count);
      state.Changed = true;
    }
  }

  /// <summary>
  /// Entrena TF-IDF + regresión logística con las reseñas del juego (etiqueta: recomendación de
  /// Steam) y guarda la predicción de cada reseña y la partición de prueba.
  /// </summary>
  public async Task TrainTfIdfAsync(
    GameInfo game, bool reviewsChanged, RunState state, SyncProgress progress, CancellationToken ct)
  {
    if (!CanRun(state)) return;

    var rows = await comments.GetTrainingRowsAsync(game.Id);
    var alreadyTrained = game.TfIdfModel is { Error: null } model && model.TrainedOnReviews == rows.Count;
    if (alreadyTrained && !reviewsChanged) return;

    var positives = rows.Count(r => r.VotedUp);
    var negatives = rows.Count - positives;
    if (rows.Count < MinTrainingReviews || positives < MinPerClass || negatives < MinPerClass)
    {
      game.TfIdfModel = new TfIdfTrainingInfo
      {
        TrainedAt = DateTime.UtcNow,
        TrainedOnReviews = rows.Count,
        Error = $"Se necesitan al menos {MinTrainingReviews} reseñas con texto y {MinPerClass} de cada clase " +
                $"(hay {rows.Count}: {positives} recomiendan y {negatives} no)."
      };
      await games.SaveAsync(game);
      return;
    }

    ct.ThrowIfCancellationRequested();
    TfIdfResponse response;
    try
    {
      response = await client.TrainPredictTfIdfAsync(
        rows.Select(r => r.Text).ToList(), rows.Select(r => r.VotedUp).ToList(), ct);
    }
    catch (ModelServiceException ex)
    {
      MarkUnavailable(state, progress, ex);
      return;
    }

    if (response.Predictions.Count != rows.Count)
    {
      logger.LogWarning("TF-IDF devolvió {Got} predicciones para {Sent} reseñas", response.Predictions.Count, rows.Count);
      return;
    }

    var testSet = response.TestIndices.ToHashSet();
    var now = DateTime.UtcNow;
    var updates = rows.Select((r, i) =>
      (r.Id, ToEntity(response.Predictions[i], now)!, testSet.Contains(i))).ToList();
    await comments.SetTfIdfPredictionsAsync(updates);

    game.TfIdfModel = new TfIdfTrainingInfo
    {
      TrainedAt = now,
      TrainSize = response.TrainSize,
      TestSize = response.TestSize,
      Accuracy = response.Accuracy,
      TrainedOnReviews = rows.Count,
      Report = response.Report.Select(r => new ClassReport
      {
        Label = r.Label, Precision = r.Precision, Recall = r.Recall, F1 = r.F1, Support = r.Support
      }).ToList()
    };
    await games.SaveAsync(game);
    logger.LogInformation("Juego {GameId}: TF-IDF entrenado con {Train} reseñas, exactitud en prueba {Acc:P1}",
      game.Id, response.TrainSize, response.Accuracy);
  }

  private bool CanRun(RunState state) => client.Enabled && state.Unavailable is null;

  private void MarkUnavailable(RunState state, SyncProgress progress, ModelServiceException ex)
  {
    state.Unavailable = ex.Message;
    progress.SetModelsWarning(ex.Message);
    logger.LogWarning("Servicio de modelos no disponible; se continúa sin él: {Message}", ex.Message);
  }

  private static string TextOf(Comment c) => c.AuthorContent ?? c.Content;

  private static ModelPrediction? ToEntity(PredictionDto? dto, DateTime now) =>
    dto is null || string.IsNullOrEmpty(dto.Label)
      ? null
      : new ModelPrediction
      {
        Label = dto.Label,
        PositiveScore = Math.Round(dto.PositiveScore, 4),
        Confidence = Math.Round(dto.Confidence, 4),
        Neutral = dto.Neutral is { } n ? Math.Round(n, 4) : null,
        Negative = dto.Negative is { } g ? Math.Round(g, 4) : null,
        AnalyzedAt = now
      };
}
