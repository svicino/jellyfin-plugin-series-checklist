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

    public SeriesChecklistController(ChecklistService checklist, TmdbClient tmdb)
    {
        _checklist = checklist;
        _tmdb = tmdb;
    }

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
        return NoContent();
    }

    /// <summary>The movie-page script injected into the web client.</summary>
    [HttpGet("checklist.js")]
    [AllowAnonymous]
    public ActionResult GetScript()
    {
        var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("Jellyfin.Plugin.SeriesChecklist.Web.checklist.js");
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        return File(stream, "application/javascript; charset=utf-8");
    }
}
