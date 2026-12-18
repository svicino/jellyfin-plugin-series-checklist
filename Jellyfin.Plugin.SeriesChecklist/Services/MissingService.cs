using System.Globalization;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.SeriesChecklist.Services;

public sealed class MissingMovie
{
    public int TmdbId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int? Year { get; set; }
    public string? ReleaseDate { get; set; }

    /// <summary>Gets or sets one of: missing, digital, unreleased.</summary>
    public string Status { get; set; } = "missing";
    public string? ItemId { get; set; }
    public string? PosterUrl { get; set; }
    public List<string> Genres { get; set; } = new();
    public List<MissingSeriesLink> Series { get; set; } = new();
    public List<MissingActorLink> Actors { get; set; } = new();
}

public sealed class MissingSeriesLink
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Position { get; set; }
    public int Total { get; set; }
}

public sealed class MissingActorLink
{
    public string Name { get; set; } = string.Empty;
    public string? Character { get; set; }
}

public sealed class MissingSeriesSummary
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Total { get; set; }
    public int Owned { get; set; }
}

public sealed class MissingActorSummary
{
    public string Name { get; set; } = string.Empty;
    public string? ItemId { get; set; }

    /// <summary>Gets or sets how many of their movies are in the library (disc or digital).</summary>
    public int InLibrary { get; set; }
}

public sealed class MissingShow
{
    public string Name { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    public int SeasonsComplete { get; set; }
    public int SeasonsReleased { get; set; }

    /// <summary>Gets or sets the seasons not fully in the library (partial, missing, unreleased).</summary>
    public List<SeriesEntry> Seasons { get; set; } = new();
}

public sealed class MissingResult
{
    public List<MissingShow> Tv { get; set; } = new();
    public DateTime GeneratedAt { get; set; }
    public int MinActorMovies { get; set; }
    public List<MissingMovie> Movies { get; set; } = new();
    public List<MissingSeriesSummary> Series { get; set; } = new();
    public List<MissingActorSummary> Actors { get; set; } = new();
}

/// <summary>Everything missing from series you've started and from the filmographies of actors you collect.</summary>
public sealed class MissingService
{
    private const string TmdbImageBase = "https://image.tmdb.org/t/p/w185";
    private const int TopBilledInLibrary = 6;
    private const int TopBilledOnTmdb = 8;
    private const int MinVotesForActorMovies = 100;
    private const int MaxActors = 200;
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(15);

    private static readonly Dictionary<int, string> GenreNames = new()
    {
        [28] = "Action", [12] = "Adventure", [16] = "Animation", [35] = "Comedy", [80] = "Crime",
        [99] = "Documentary", [18] = "Drama", [10751] = "Family", [14] = "Fantasy", [36] = "History",
        [27] = "Horror", [10402] = "Music", [9648] = "Mystery", [10749] = "Romance", [878] = "Science Fiction",
        [10770] = "TV Movie", [53] = "Thriller", [10752] = "War", [37] = "Western"
    };

    private readonly ILibraryManager _libraryManager;
    private readonly ChecklistService _checklist;
    private readonly TmdbClient _tmdb;
    private readonly SemaphoreSlim _buildLock = new(1);
    private readonly Dictionary<int, (DateTime At, MissingResult Result)> _cache = new();

    public MissingService(ILibraryManager libraryManager, ChecklistService checklist, TmdbClient tmdb)
    {
        _libraryManager = libraryManager;
        _checklist = checklist;
        _tmdb = tmdb;
    }

    public void ClearCache()
    {
        lock (_cache)
        {
            _cache.Clear();
        }
    }

    public async Task<MissingResult> GetAsync(int minActorMovies, CancellationToken ct)
    {
        minActorMovies = Math.Clamp(minActorMovies, 2, 20);
        lock (_cache)
        {
            if (_cache.TryGetValue(minActorMovies, out var hit) && DateTime.UtcNow - hit.At < CacheFor)
            {
                return hit.Result;
            }
        }

        // One build at a time: the first one warms the TMDb cache for the rest.
        await _buildLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_cache)
            {
                if (_cache.TryGetValue(minActorMovies, out var hit) && DateTime.UtcNow - hit.At < CacheFor)
                {
                    return hit.Result;
                }
            }

            var result = await BuildAsync(minActorMovies, ct).ConfigureAwait(false);
            lock (_cache)
            {
                _cache[minActorMovies] = (DateTime.UtcNow, result);
            }

            return result;
        }
        finally
        {
            _buildLock.Release();
        }
    }

    private async Task<MissingResult> BuildAsync(int minActorMovies, CancellationToken ct)
    {
        var index = _checklist.BuildLibraryIndex();
        var digitalTag = Plugin.Instance?.Configuration.DigitalTag ?? string.Empty;
        var today = DateTime.UtcNow.Date;
        var result = new MissingResult { GeneratedAt = DateTime.UtcNow, MinActorMovies = minActorMovies };
        var movies = new Dictionary<int, MissingMovie>();

        MissingMovie? Track(int tmdbId, string title, string? releaseDate, string? posterPath, IEnumerable<int> genreIds)
        {
            var key = tmdbId.ToString(CultureInfo.InvariantCulture);
            string status;
            string? itemId = null;
            var released = ChecklistService.ParseDate(releaseDate);
            if (index.TryGetValue(key, out var owned))
            {
                var isDigital = !string.IsNullOrEmpty(digitalTag)
                    && owned.Tags.Any(t => string.Equals(t, digitalTag, StringComparison.OrdinalIgnoreCase));
                if (!isDigital)
                {
                    return null;
                }

                status = "digital";
                itemId = owned.Id.ToString("N", CultureInfo.InvariantCulture);
            }
            else
            {
                status = released is null || released > today ? "unreleased" : "missing";
            }

            if (!movies.TryGetValue(tmdbId, out var movie))
            {
                movie = new MissingMovie
                {
                    TmdbId = tmdbId,
                    Title = title,
                    ReleaseDate = releaseDate,
                    Year = released?.Year,
                    Status = status,
                    ItemId = itemId,
                    PosterUrl = string.IsNullOrEmpty(posterPath) ? null : TmdbImageBase + posterPath,
                    Genres = genreIds.Where(GenreNames.ContainsKey).Select(g => GenreNames[g]).Distinct().ToList()
                };
                movies[tmdbId] = movie;
            }

            return movie;
        }

        // Series you've started.
        var collectionIds = index.Values
            .Select(i => i.GetProviderId("TmdbCollection"))
            .Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(n => n > 0)
            .Distinct()
            .ToList();
        var collections = await Task.WhenAll(collectionIds.Select(id => _tmdb.GetCollectionAsync(id, ct))).ConfigureAwait(false);
        foreach (var collection in collections)
        {
            if (collection is null)
            {
                continue;
            }

            var parts = collection.Parts
                .Where(p => p.MediaType is null || p.MediaType == "movie")
                .OrderBy(p => ChecklistService.ParseDate(p.ReleaseDate) ?? DateTime.MaxValue)
                .ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (parts.Count < 2)
            {
                continue;
            }

            var summary = new MissingSeriesSummary { Id = collection.Id, Name = collection.Name, Total = parts.Count };
            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                var movie = Track(part.Id, part.Title, part.ReleaseDate, part.PosterPath, part.GenreIds);
                if (movie is null)
                {
                    summary.Owned++;
                    continue;
                }

                movie.Series.Add(new MissingSeriesLink { Id = collection.Id, Name = collection.Name, Position = i + 1, Total = parts.Count });
            }

            result.Series.Add(summary);
        }

        // Actors you collect: top-billed in at least minActorMovies movies in the library.
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var movie in index.Values)
        {
            var actors = _libraryManager.GetPeople(movie)
                .Where(p => p.Type == PersonKind.Actor && (p.SortOrder ?? int.MaxValue) < TopBilledInLibrary)
                .Select(p => p.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var name in actors)
            {
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }

        var collected = counts
            .Where(kv => kv.Value >= minActorMovies)
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(MaxActors)
            .Select(kv => (Name: kv.Key, Count: kv.Value, Person: _libraryManager.GetPerson(kv.Key)))
            .Where(a => a.Person is not null)
            .ToList();

        var credits = await Task.WhenAll(collected.Select(async a =>
        {
            var ok = int.TryParse(a.Person!.GetProviderId(MetadataProvider.Tmdb), NumberStyles.Integer, CultureInfo.InvariantCulture, out var personId);
            return ok ? await _tmdb.GetPersonMovieCreditsAsync(personId, ct).ConfigureAwait(false) : null;
        })).ConfigureAwait(false);

        for (var i = 0; i < collected.Count; i++)
        {
            var (name, count, person) = collected[i];
            var credit = credits[i];
            if (credit is null)
            {
                continue;
            }

            result.Actors.Add(new MissingActorSummary
            {
                Name = name,
                ItemId = person!.Id.ToString("N", CultureInfo.InvariantCulture),
                InLibrary = count
            });

            // Only reasonably well-known movies where they are a lead, not every cameo or obscure early film.
            foreach (var role in credit.Cast.Where(c => c.Order < TopBilledOnTmdb && c.VoteCount >= MinVotesForActorMovies && ChecklistService.IsRealRole(c)).GroupBy(c => c.Id).Select(g => g.First()))
            {
                var movie = Track(role.Id, role.Title, role.ReleaseDate, role.PosterPath, role.GenreIds);
                if (movie is not null && !movie.Actors.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    movie.Actors.Add(new MissingActorLink { Name = name, Character = role.Character });
                }
            }
        }

        // TV shows: seasons you don't have all of.
        var shows = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Series },
            Recursive = true
        }).OfType<MediaBrowser.Controller.Entities.TV.Series>().ToList();
        var tvResults = await Task.WhenAll(shows.Select(show => _checklist.BuildTvAsync(show, null, ct))).ConfigureAwait(false);
        for (var i = 0; i < shows.Count; i++)
        {
            var tv = tvResults[i];
            if (tv is null)
            {
                continue;
            }

            var gaps = tv.Movies.Where(m => m.Status != "owned").ToList();
            if (gaps.Count == 0)
            {
                continue;
            }

            result.Tv.Add(new MissingShow
            {
                Name = shows[i].Name,
                ItemId = shows[i].Id.ToString("N", CultureInfo.InvariantCulture),
                SeasonsComplete = tv.Owned,
                SeasonsReleased = tv.Movies.Count - tv.Unreleased,
                Seasons = gaps
            });
        }

        result.Tv = result.Tv.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();

        result.Movies = movies.Values
            .OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        result.Series = result.Series.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return result;
    }
}
