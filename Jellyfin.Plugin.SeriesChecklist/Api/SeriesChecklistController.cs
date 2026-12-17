using System.Reflection;
using Jellyfin.Plugin.SeriesChecklist.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SeriesChecklist.Api;

[ApiController]
[Route("SeriesChecklist")]
public class SeriesChecklistController : ControllerBase
{
    private readonly ChecklistService _checklist;
    private readonly TmdbClient _tmdb;
    private readonly MissingService _missing;

    public SeriesChecklistController(ChecklistService checklist, TmdbClient tmdb, MissingService missing)
    {
        _checklist = checklist;
        _tmdb = tmdb;
        _missing = missing;
    }

    /// <summary>Everything missing from series you've started and from actors you collect.</summary>
    [HttpGet("Missing")]
    [Authorize]
    public async Task<ActionResult<MissingResult>> GetMissing([FromQuery] int minActorMovies = 3, CancellationToken ct = default)
        => Ok(await _missing.GetAsync(minActorMovies, ct).ConfigureAwait(false));

    /// <summary>The "What we're missing" page. Signs in with the web client's stored session.</summary>
    [HttpGet("MissingPage")]
    [AllowAnonymous]
    public ActionResult GetMissingPage() => Resource("missing.html", "text/html; charset=utf-8");

    /// <summary>The series a movie belongs to, in release order, with ownership. 204 when it is not part of one.</summary>
    [HttpGet("Item/{itemId}")]
    [Authorize]
    public async Task<ActionResult<SeriesResult>> GetForItem([FromRoute] Guid itemId, CancellationToken ct)
    {
        var result = await _checklist.GetForItemAsync(itemId, ct).ConfigureAwait(false);
        return result is null ? NoContent() : Ok(result);
    }

    /// <summary>Every series with at least one movie in the library.</summary>
    [HttpGet("All")]
    [Authorize]
    public async Task<ActionResult<List<SeriesResult>>> GetAll(CancellationToken ct)
        => Ok(await _checklist.GetAllAsync(ct).ConfigureAwait(false));

    [HttpPost("ClearCache")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult ClearCache()
    {
        _tmdb.ClearCache();
        _missing.ClearCache();
        return NoContent();
    }

    /// <summary>The movie-page script injected into the web client.</summary>
    [HttpGet("checklist.js")]
    [AllowAnonymous]
    public ActionResult GetScript() => Resource("checklist.js", "application/javascript; charset=utf-8");

    private ActionResult Resource(string name, string contentType)
    {
        var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("Jellyfin.Plugin.SeriesChecklist.Web." + name);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        return File(stream, contentType);
    }
}
