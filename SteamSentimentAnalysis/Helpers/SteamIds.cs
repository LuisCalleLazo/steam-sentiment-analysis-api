namespace SteamSentimentAnalysis.Helpers;

public static class SteamIds
{
  /// <summary>Los App ID de Steam son enteros positivos de 32 bits.</summary>
  public static bool IsValid(string? appId) =>
    !string.IsNullOrWhiteSpace(appId) && uint.TryParse(appId, out var id) && id > 0;
}
