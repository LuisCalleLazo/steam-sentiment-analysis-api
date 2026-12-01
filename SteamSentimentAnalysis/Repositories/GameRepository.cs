using MongoDB.Driver;
using SteamSentimentAnalysis.Context;
using SteamSentimentAnalysis.Entities;

namespace SteamSentimentAnalysis.Repositories;

public interface IGameRepository
{
  Task<GameInfo?> GetAsync(string gameId);
  Task<List<GameInfo>> GetManyAsync(IEnumerable<string> gameIds);
  Task SaveAsync(GameInfo game);
}

public class GameRepository(MongoDbContext context) : IGameRepository
{
  private readonly IMongoCollection<GameInfo> _games = context.Games;

  public async Task<GameInfo?> GetAsync(string gameId) =>
    await _games.Find(g => g.Id == gameId).FirstOrDefaultAsync();

  public async Task<List<GameInfo>> GetManyAsync(IEnumerable<string> gameIds) =>
    await _games.Find(Builders<GameInfo>.Filter.In(g => g.Id, gameIds)).ToListAsync();

  public async Task SaveAsync(GameInfo game) =>
    await _games.ReplaceOneAsync(g => g.Id == game.Id, game,
      new ReplaceOptions { IsUpsert = true });
}
