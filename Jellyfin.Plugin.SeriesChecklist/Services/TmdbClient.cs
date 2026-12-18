using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SeriesChecklist.Services;

public sealed class TmdbCollection
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("poster_path")] public string? PosterPath { get; set; }
    [JsonPropertyName("parts")] public List<TmdbPart> Parts { get; set; } = new();
}

public sealed class TmdbPart
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("release_date")] public string? ReleaseDate { get; set; }
    [JsonPropertyName("poster_path")] public string? PosterPath { get; set; }
    [JsonPropertyName("media_type")] public string? MediaType { get; set; }
    [JsonPropertyName("genre_ids")] public List<int> GenreIds { get; set; } = new();
}

public sealed class TmdbCredits
{
    [JsonPropertyName("cast")] public List<TmdbCastCredit> Cast { get; set; } = new();
}

public sealed class TmdbCastCredit
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("release_date")] public string? ReleaseDate { get; set; }
    [JsonPropertyName("poster_path")] public string? PosterPath { get; set; }
    [JsonPropertyName("character")] public string? Character { get; set; }
    [JsonPropertyName("genre_ids")] public List<int> GenreIds { get; set; } = new();
    [JsonPropertyName("vote_count")] public int VoteCount { get; set; }
    [JsonPropertyName("order")] public int Order { get; set; }
}

public sealed class TmdbTv
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("seasons")] public List<TmdbTvSeason> Seasons { get; set; } = new();
    [JsonPropertyName("last_episode_to_air")] public TmdbEpisodeRef? LastEpisodeToAir { get; set; }
}

public sealed class TmdbTvSeason
{
    [JsonPropertyName("season_number")] public int SeasonNumber { get; set; }
    [JsonPropertyName("episode_count")] public int EpisodeCount { get; set; }
    [JsonPropertyName("air_date")] public string? AirDate { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("poster_path")] public string? PosterPath { get; set; }
}

public sealed class TmdbEpisodeRef
{
    [JsonPropertyName("season_number")] public int SeasonNumber { get; set; }
    [JsonPropertyName("episode_number")] public int EpisodeNumber { get; set; }
}

public sealed class TmdbSeasonDetail
{
    [JsonPropertyName("episodes")] public List<TmdbEpisode> Episodes { get; set; } = new();
}

public sealed class TmdbEpisode
{
    [JsonPropertyName("episode_number")] public int EpisodeNumber { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("air_date")] public string? AirDate { get; set; }
}

internal sealed class TmdbMovie
{
    [JsonPropertyName("belongs_to_collection")] public TmdbCollectionRef? Collection { get; set; }
}

internal sealed class TmdbCollectionRef
{
    [JsonPropertyName("id")] public int Id { get; set; }
}

/// <summary>Small TMDb v3 client with an in-memory cache of plain DTOs.</summary>
public sealed class TmdbClient
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(12);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<TmdbClient> _logger;
    private readonly ConcurrentDictionary<string, (DateTime At, object? Value)> _cache = new();
    private readonly SemaphoreSlim _throttle = new(8);

    public TmdbClient(IHttpClientFactory httpClientFactory, ILogger<TmdbClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public Task<TmdbCollection?> GetCollectionAsync(int collectionId, CancellationToken ct)
        => GetCachedAsync<TmdbCollection>($"collection/{collectionId}", ct);

    public Task<TmdbCredits?> GetPersonMovieCreditsAsync(int personId, CancellationToken ct)
        => GetCachedAsync<TmdbCredits>($"person/{personId}/movie_credits", ct);

    public Task<TmdbTv?> GetTvAsync(int tvId, CancellationToken ct)
        => GetCachedAsync<TmdbTv>($"tv/{tvId}", ct);

    public Task<TmdbSeasonDetail?> GetTvSeasonAsync(int tvId, int season, CancellationToken ct)
        => GetCachedAsync<TmdbSeasonDetail>($"tv/{tvId}/season/{season}", ct);

    public async Task<int?> GetCollectionIdForMovieAsync(int movieId, CancellationToken ct)
    {
        var movie = await GetCachedAsync<TmdbMovie>($"movie/{movieId}", ct).ConfigureAwait(false);
        return movie?.Collection?.Id;
    }

    public void ClearCache() => _cache.Clear();

    private async Task<T?> GetCachedAsync<T>(string path, CancellationToken ct)
        where T : class
    {
        var language = Plugin.Instance?.Configuration.Language ?? "en-US";
        var key = path + "|" + language;
        if (_cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < CacheFor)
        {
            return hit.Value as T;
        }

        var apiKey = ResolveApiKey();
        if (string.IsNullOrEmpty(apiKey))
        {
            _logger.LogWarning("Series Checklist: no TMDb API key available; set one on the plugin page");
            return null;
        }

        await _throttle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var url = $"https://api.themoviedb.org/3/{path}?api_key={Uri.EscapeDataString(apiKey)}&language={Uri.EscapeDataString(language)}";
            using var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);
            using var response = await client.GetAsync(url, ct).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _cache[key] = (DateTime.UtcNow, null);
                return null;
            }

            response.EnsureSuccessStatusCode();
            var value = await response.Content.ReadFromJsonAsync<T>(ct).ConfigureAwait(false);
            _cache[key] = (DateTime.UtcNow, value);
            return value;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Series Checklist: TMDb request for {Path} failed", path);
            return null;
        }
        finally
        {
            _throttle.Release();
        }
    }

    private static string? ResolveApiKey()
    {
        var configured = Plugin.Instance?.Configuration.TmdbApiKey;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        // Fall back to the key Jellyfin's own TMDb metadata provider ships with.
        var providers = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "MediaBrowser.Providers");
        var field = providers?.GetType("MediaBrowser.Providers.Plugins.Tmdb.TmdbUtils")
            ?.GetField("ApiKey", BindingFlags.Public | BindingFlags.Static);
        return field?.GetRawConstantValue() as string ?? field?.GetValue(null) as string;
    }
}
