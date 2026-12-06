using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using SteamSentimentAnalysis.Context;
using SteamSentimentAnalysis.Entities;

namespace SteamSentimentAnalysis.Repositories;

public class CommentRepository(MongoDbContext context) : ICommentRepository
{
  private const int DuplicateKeyCode = 11000;
  private readonly IMongoCollection<Comment> _comments = context.Comments;

  public async Task<List<Comment>> GetAllAsync()
  {
    return await _comments
      .Find(FilterDefinition<Comment>.Empty)
      .ToListAsync();
  }

  public async Task<Comment?> GetByIdAsync(string id)
  {
    return await _comments
      .Find(c => c.Id == id)
      .FirstOrDefaultAsync();
  }

  public async Task<List<Comment>> GetByGameIdAsync(string gameId)
  {
    return await _comments
      .Find(c => c.GameId == gameId)
      .ToListAsync();
  }

  public async Task<List<Comment>> GetByGameIdAsync(
    string gameId, DateTime? startDate, DateTime? endDate)
  {
    return await _comments
      .Find(BuildGameFilter(gameId, startDate, endDate))
      .ToListAsync();
  }

  public async Task<List<CommentStatRow>> GetStatRowsAsync(
    string gameId, DateTime? startDate, DateTime? endDate)
  {
    return await _comments
      .Find(BuildGameFilter(gameId, startDate, endDate))
      .Project(c => new CommentStatRow(c.Date, c.HoursGameplay, c.Sentiment, c.SentimentScore,
        c.Confidence, c.IsRelevant, c.RelevanceReason, c.VotedUp, c.ModelScore, c.ToneConflict,
        c.SarcasmSuspected, c.Language, c.Content != "", c.Models))
      .ToListAsync();
  }

  public async Task<(List<Comment> Items, long Total)> SearchAsync(CommentQuery query)
  {
    var f = Builders<Comment>.Filter;
    var filter = BuildGameFilter(query.GameId, query.StartDate, query.EndDate);

    if (!string.IsNullOrWhiteSpace(query.Sentiment))
      filter &= f.Eq(c => c.Sentiment, query.Sentiment);

    if (!string.IsNullOrWhiteSpace(query.Search))
      filter &= f.Regex(c => c.Content,
        new BsonRegularExpression(Regex.Escape(query.Search.Trim()), "i"));

    var sort = query.Sort switch
    {
      "helpful" => Builders<Comment>.Sort.Descending(c => c.WeightedVoteScore)
        .Descending(c => c.VotesUp),
      "hours" => Builders<Comment>.Sort.Descending(c => c.HoursGameplay),
      _ => Builders<Comment>.Sort.Descending(c => c.Date)
    };

    var page = Math.Max(query.Page, 1);
    var size = Math.Clamp(query.PageSize, 1, 100);

    var totalTask = _comments.CountDocumentsAsync(filter);
    var itemsTask = _comments.Find(filter)
      .Sort(sort)
      .Skip((page - 1) * size)
      .Limit(size)
      .ToListAsync();

    await Task.WhenAll(totalTask, itemsTask);
    return (itemsTask.Result, totalTask.Result);
  }

  public async Task<List<Comment>> GetMostHelpfulAsync(
    string gameId, string sentiment, int limit, DateTime? startDate, DateTime? endDate)
  {
    var filter = BuildGameFilter(gameId, startDate, endDate)
                 & Builders<Comment>.Filter.Eq(c => c.Sentiment, sentiment);

    return await _comments.Find(filter)
      .Sort(Builders<Comment>.Sort
        .Descending(c => c.WeightedVoteScore)
        .Descending(c => c.VotesUp))
      .Limit(limit)
      .ToListAsync();
  }

  public async Task<Dictionary<string, (DateTime UpdatedAt, int AnalysisVersion, DateTime InsertedAt)>>
    GetStatesAsync(IReadOnlyCollection<string> ids)
  {
    if (ids.Count == 0)
      return [];

    var docs = await _comments
      .Find(Builders<Comment>.Filter.In(c => c.Id, ids))
      .Project(c => new { c.Id, c.UpdatedAt, c.AnalysisVersion, c.InsertedAt })
      .ToListAsync();

    return docs.ToDictionary(d => d.Id, d => (d.UpdatedAt, d.AnalysisVersion, d.InsertedAt));
  }

  public async Task<(int Inserted, int Updated)> UpsertManyAsync(
    IReadOnlyCollection<Comment> comments)
  {
    if (comments.Count == 0)
      return (0, 0);

    try
    {
      var result = await _comments.BulkWriteAsync(
        comments.Select(ToUpsert),
        new BulkWriteOptions { IsOrdered = false });

      return (result.Upserts.Count, (int)result.ModifiedCount);
    }
    catch (MongoBulkWriteException<Comment> ex)
      when (ex.WriteErrors.All(e => e.Code == DuplicateKeyCode))
    {
      // Dos upserts concurrentes sobre la misma reseña pueden chocar con el índice único:
      // el documento ya existe, así que basta con repetir esas operaciones como reemplazo.
      var inserted = ex.Result.Upserts.Count;
      var updated = (int)ex.Result.ModifiedCount;
      var failed = ex.WriteErrors.Select(e => comments.ElementAt(e.Index)).ToList();

      foreach (var comment in failed)
      {
        var r = await _comments.ReplaceOneAsync(
          c => c.Id == comment.Id, comment, new ReplaceOptions { IsUpsert = false });
        if (r.ModifiedCount > 0)
          updated++;
      }

      return (inserted, updated);
    }
  }

  public async Task<List<Comment>> GetOutdatedAnalysisAsync(
    string gameId, int currentVersion, int limit)
  {
    return await _comments
      .Find(c => c.GameId == gameId && c.AnalysisVersion < currentVersion
                                    && c.SteamReviewId != null)
      .Limit(limit)
      .ToListAsync();
  }

  public async Task<long> DeleteLegacyAsync(string gameId)
  {
    var f = Builders<Comment>.Filter;
    var result = await _comments.DeleteManyAsync(
      f.Eq(c => c.GameId, gameId) &
      f.Not(f.Type(c => c.SteamReviewId, BsonType.String)));
    return result.DeletedCount;
  }

  public async Task<List<Comment>> GetMissingModelResultsAsync(string gameId, int limit)
  {
    var f = Builders<Comment>.Filter;
    var filter = BuildGameFilter(gameId, null, null)
                 & f.Ne(c => c.Content, "")
                 & (f.Eq("Models.Lexicon", BsonNull.Value) | f.Eq("Models.Transformer", BsonNull.Value));

    return await _comments.Find(filter).Limit(limit).ToListAsync();
  }

  public async Task SetModelPredictionsAsync(
    IReadOnlyCollection<(string Id, ModelPrediction? Lexicon, ModelPrediction? Transformer)> items)
  {
    if (items.Count == 0) return;
    var u = Builders<Comment>.Update;
    var writes = items.Select(i => new UpdateOneModel<Comment>(
      Builders<Comment>.Filter.Eq(c => c.Id, i.Id),
      u.Set("Models.Lexicon", i.Lexicon).Set("Models.Transformer", i.Transformer)));
    await _comments.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false });
  }

  public async Task<List<TrainingRow>> GetTrainingRowsAsync(string gameId)
  {
    var filter = BuildGameFilter(gameId, null, null) & Builders<Comment>.Filter.Ne(c => c.Content, "");
    var docs = await _comments.Find(filter)
      .SortBy(c => c.Id) // orden estable: la misma partición 80/20 si los datos no cambian
      .Project(c => new { c.Id, c.Content, c.AuthorContent, c.VotedUp })
      .ToListAsync();
    return docs.Select(d => new TrainingRow(d.Id, d.AuthorContent ?? d.Content, d.VotedUp)).ToList();
  }

  public async Task SetTfIdfPredictionsAsync(
    IReadOnlyCollection<(string Id, ModelPrediction Prediction, bool InTestSet)> items)
  {
    if (items.Count == 0) return;
    var u = Builders<Comment>.Update;
    foreach (var chunk in items.Chunk(1000))
    {
      var writes = chunk.Select(i => new UpdateOneModel<Comment>(
        Builders<Comment>.Filter.Eq(c => c.Id, i.Id),
        u.Set("Models.TfIdf", i.Prediction).Set("Models.InTestSet", i.InTestSet)));
      await _comments.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false });
    }
  }

  public Task<long> CountByGameIdAsync(string gameId) =>
    _comments.CountDocumentsAsync(c => c.GameId == gameId);

  public async Task<List<GameAggregate>> AggregateByGameAsync()
  {
    BsonDocument CountIf(string sentiment) => new("$sum", new BsonDocument("$cond",
      new BsonArray { new BsonDocument("$eq", new BsonArray { "$Sentiment", sentiment }), 1, 0 }));

    var group = new BsonDocument
    {
      { "_id", "$GameId" },
      { "GameTitle", new BsonDocument("$last", "$GameTitle") },
      { "Total", new BsonDocument("$sum", 1) },
      { "Positive", CountIf(SentimentLabels.Positive) },
      { "Neutral", CountIf(SentimentLabels.Neutral) },
      { "Negative", CountIf(SentimentLabels.Negative) },
      { "Irrelevant", CountIf(SentimentLabels.Irrelevant) },
      { "AvgHours", new BsonDocument("$avg", "$HoursGameplay") },
      {
        "AvgScore", new BsonDocument("$avg", new BsonDocument("$cond", new BsonArray
        {
          new BsonDocument("$eq", new BsonArray { "$IsRelevant", true }), "$SentimentScore",
          BsonNull.Value
        }))
      }
    };

    var docs = await _comments.Aggregate()
      // Solo reseñas obtenidas de la API oficial (el esquema antiguo no tiene id de Steam).
      .Match(Builders<Comment>.Filter.Type(c => c.SteamReviewId, BsonType.String))
      .Group(group)
      .ToListAsync();

    return docs.Select(d => new GameAggregate
    {
      GameId = d["_id"].AsString,
      GameTitle = d["GameTitle"].IsBsonNull ? string.Empty : d["GameTitle"].AsString,
      Total = d["Total"].ToInt32(),
      Positive = d["Positive"].ToInt32(),
      Neutral = d["Neutral"].ToInt32(),
      Negative = d["Negative"].ToInt32(),
      Irrelevant = d["Irrelevant"].ToInt32(),
      AvgHours = d["AvgHours"].IsBsonNull ? 0 : d["AvgHours"].ToDouble(),
      AvgScore = d["AvgScore"].IsBsonNull ? 0 : d["AvgScore"].ToDouble()
    }).ToList();
  }

  public async Task CreateAsync(Comment comment)
  {
    await _comments.InsertOneAsync(comment);
  }

  public async Task CreateManyAsync(List<Comment> comments)
  {
    if (comments.Count == 0)
      return;

    // Se usa upsert para que una inserción repetida nunca genere duplicados.
    await UpsertManyAsync(comments);
  }

  public async Task UpdateAsync(string id, Comment comment)
  {
    comment.Id = id;

    await _comments.ReplaceOneAsync(
      c => c.Id == id,
      comment);
  }

  public async Task DeleteAsync(string id)
  {
    await _comments.DeleteOneAsync(c => c.Id == id);
  }

  private static FilterDefinition<Comment> BuildGameFilter(
    string gameId, DateTime? startDate, DateTime? endDate)
  {
    var f = Builders<Comment>.Filter;
    var filter = f.Eq(c => c.GameId, gameId)
                 & f.Type(c => c.SteamReviewId, BsonType.String);

    if (startDate.HasValue)
      filter &= f.Gte(c => c.Date, DateTime.SpecifyKind(startDate.Value.Date, DateTimeKind.Utc));

    if (endDate.HasValue)
      // Fecha final inclusiva: hasta el final del día indicado.
      filter &= f.Lt(c => c.Date,
        DateTime.SpecifyKind(endDate.Value.Date.AddDays(1), DateTimeKind.Utc));

    return filter;
  }

  private static WriteModel<Comment> ToUpsert(Comment comment) =>
    new ReplaceOneModel<Comment>(
      Builders<Comment>.Filter.Eq(c => c.Id, comment.Id), comment)
    {
      IsUpsert = true
    };
}
