using System.Globalization;
using System.Text.Json;
using HtmlAgilityPack;
using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Services.Interfaces;

namespace SteamSentimentAnalysis.Services;

public class GameService(HttpClient httpClient) : IGameService
{
  public async Task<List<DropdownOptionDto>> GetGamesOfSteam(
    string search)
  {
    if (string.IsNullOrWhiteSpace(search))
      return [];

    var url =
      $"https://store.steampowered.com/search/?term={Uri.EscapeDataString(search)}";

    using var request = new HttpRequestMessage(HttpMethod.Get, url);

    request.Headers.UserAgent.ParseAdd(
      "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
      "AppleWebKit/537.36 (KHTML, like Gecko) " +
      "Chrome/130.0.0.0 Safari/537.36");

    request.Headers.AcceptLanguage.ParseAdd("es-ES,es;q=0.9");

    using var response = await httpClient.SendAsync(request);
    response.EnsureSuccessStatusCode();

    var html = await response.Content.ReadAsStringAsync();

    var document = new HtmlDocument();
    document.LoadHtml(html);

    var rows = document.DocumentNode.SelectNodes(
      "//*[@id='search_resultsRows']/a[contains(@class, 'search_result_row')]");

    if (rows is null)
      return [];

    return rows
      .Select(row =>
      {
        var id = row.GetAttributeValue("data-ds-appid", "");

        var name = row.SelectSingleNode(
            ".//span[contains(@class, 'title')]")
          ?.InnerText.Trim();

        return new DropdownOptionDto
        {
          Id = id,
          Name = HtmlEntity.DeEntitize(name ?? "")
        };
      })
      .Where(game =>
        !string.IsNullOrWhiteSpace(game.Id) &&
        !string.IsNullOrWhiteSpace(game.Name))
      .Take(20)
      .ToList();
  }

  /// <summary>
  /// Detalle del juego. Usa primero la API JSON pública de la tienda (appdetails) y,
  /// si no responde, recurre al scraping de la página del juego.
  /// </summary>
  public async Task<GameDto> GetGameDetail(string gameId)
  {
    try
    {
      var fromApi = await GetGameDetailFromApi(gameId);
      if (fromApi is not null)
        return fromApi;
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
    {
      // Se intenta con la página HTML.
    }

    return await GetGameDetailFromHtml(gameId);
  }

  private async Task<GameDto?> GetGameDetailFromApi(string gameId)
  {
    var url = "https://store.steampowered.com/api/appdetails" +
              $"?appids={Uri.EscapeDataString(gameId)}&l=spanish";

    using var response = await httpClient.GetAsync(url);
    response.EnsureSuccessStatusCode();

    using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    if (!json.RootElement.TryGetProperty(gameId, out var entry) ||
        !entry.TryGetProperty("success", out var success) || !success.GetBoolean() ||
        !entry.TryGetProperty("data", out var data))
      return null;

    string Str(JsonElement e, string name) =>
      e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
        ? HtmlEntity.DeEntitize(v.GetString() ?? "").Trim()
        : string.Empty;

    string FirstOf(string name, string? inner = null)
    {
      if (!data.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
        return string.Empty;
      var items = arr.EnumerateArray()
        .Select(x => inner is null ? x.GetString() ?? "" : Str(x, inner))
        .Where(x => x.Length > 0)
        .Take(3);
      return string.Join(", ", items);
    }

    var releaseText = data.TryGetProperty("release_date", out var rel) ? Str(rel, "date") : "";

    return new GameDto
    {
      Id = gameId,
      Title = Str(data, "name"),
      Description = Str(data, "short_description"),
      Date = ParseDate(releaseText),
      Developer = FirstOf("developers"),
      Category = FirstOf("genres", "description"),
      ImageUrl = Str(data, "header_image")
    };
  }

  private async Task<GameDto> GetGameDetailFromHtml(string gameId)
  {
    var url = $"https://store.steampowered.com/app/{Uri.EscapeDataString(gameId)}/?l=english";

    using var request = new HttpRequestMessage(HttpMethod.Get, url);

    request.Headers.UserAgent.ParseAdd(
      "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
      "AppleWebKit/537.36 (KHTML, like Gecko) " +
      "Chrome/130.0.0.0 Safari/537.36");

    request.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.9");

    // Evita la pantalla de verificación de edad
    request.Headers.Add(
      "Cookie",
      "birthtime=568022401; lastagecheckage=1-0-1988; mature_content=1");

    using var response = await httpClient.SendAsync(request);
    response.EnsureSuccessStatusCode();

    var html = await response.Content.ReadAsStringAsync();

    var document = new HtmlDocument();
    document.LoadHtml(html);

    var root = document.DocumentNode;

    var title = Clean(root.SelectSingleNode(
      "//*[@id='appHubAppName']")?.InnerText);

    if (string.IsNullOrWhiteSpace(title))
      throw new KeyNotFoundException(
        $"No se encontró el juego con id '{gameId}'.");

    var description = Clean(root.SelectSingleNode(
      "//div[contains(@class, 'game_description_snippet')]")?.InnerText);

    var developer = Clean(root.SelectSingleNode(
      "//*[@id='developers_list']//a")?.InnerText);

    var dateText = Clean(root.SelectSingleNode(
      "//div[contains(@class, 'release_date')]//div[contains(@class, 'date')]")
      ?.InnerText);

    var category = Clean(root.SelectSingleNode(
      "(//div[contains(@class, 'blockbg')]//a)[2]")?.InnerText);

    var imageUrl = root.SelectSingleNode(
        "//div[contains(@class,'game_background_glow')]//*[@id='gameHeaderImageCtn']//img")
      ?.GetAttributeValue("src", "") ?? "";

    return new GameDto
    {
      Id = gameId,
      Title = title,
      Description = description,
      Date = ParseDate(dateText),
      Developer = developer,
      Category = category,
      ImageUrl = imageUrl
    };
  }

  private static string Clean(string? text) =>
    HtmlEntity.DeEntitize(text ?? "").Trim();

  private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
  {
    ["jan"] = 1, ["ene"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["abr"] = 4, ["may"] = 5,
    ["jun"] = 6, ["jul"] = 7, ["aug"] = 8, ["ago"] = 8, ["sep"] = 9, ["set"] = 9, ["oct"] = 10,
    ["nov"] = 11, ["dec"] = 12, ["dic"] = 12
  };

  /// <summary>Interpreta fechas de Steam en inglés o español ("22 FEB 2024", "22 feb. 2024", "Feb 22, 2024").</summary>
  private static DateTime ParseDate(string text)
  {
    if (string.IsNullOrWhiteSpace(text))
      return default;

    var tokens = text.Replace(",", " ").Replace(".", " ")
      .Split(' ', StringSplitOptions.RemoveEmptyEntries);
    int? day = null, month = null, year = null;
    foreach (var token in tokens)
    {
      if (int.TryParse(token, out var n))
      {
        if (n > 31) year = n;
        else day ??= n;
      }
      else if (token.Length >= 3 && Months.TryGetValue(token[..3], out var m))
        month = m;
    }

    if (year.HasValue && month.HasValue)
      return new DateTime(year.Value, month.Value, Math.Clamp(day ?? 1, 1,
        DateTime.DaysInMonth(year.Value, month.Value)), 0, 0, 0, DateTimeKind.Utc);

    string[] formats =
    [
      "d MMM, yyyy", "dd MMM, yyyy", "MMM d, yyyy", "MMM yyyy", "yyyy"
    ];

    foreach (var culture in new[] { "en-US", "es-ES" })
    {
      if (DateTime.TryParseExact(
            text,
            formats,
            CultureInfo.GetCultureInfo(culture),
            DateTimeStyles.None,
            out var date))
        return date;
    }

    return default;
  }
}