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

    /// <summary>Settings the pages need to build store links.</summary>
    [HttpGet("Shop")]
    [Authorize]
    public ActionResult<ShopSettings> GetShop()
    {
        var config = Plugin.Instance?.Configuration;
        var domain = (config?.AmazonDomain ?? string.Empty).Trim().Replace("https://", string.Empty, StringComparison.OrdinalIgnoreCase).Replace("http://", string.Empty, StringComparison.OrdinalIgnoreCase).TrimEnd('/');
        var valid = System.Text.RegularExpressions.Regex.IsMatch(domain, @"^(www\.)?amazon\.[a-z.]{2,10}$");
        var tag = (config?.AmazonTag ?? string.Empty).Trim();
        return Ok(new ShopSettings
        {
            Amazon = (config?.AmazonLinks ?? false) && valid,
            AmazonDomain = valid ? domain : "www.amazon.com",
            AmazonTag = System.Text.RegularExpressions.Regex.IsMatch(tag, @"^[A-Za-z0-9-]{1,64}$") ? tag : string.Empty,
            AmazonFormat = config?.AmazonFormat ?? "DVD"
        });
    }

    /// <summary>Preview of the text TV and phone apps get at the top of an item's description.</summary>
    [HttpGet("Describe/{itemId}")]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<ActionResult> Describe([FromRoute] Guid itemId, CancellationToken ct)
    {
        var result = await _checklist.GetForItemAsync(itemId, ct).ConfigureAwait(false);
        var text = result is null ? null : Web.DescriptionInjectionMiddleware.Describe(result);
        return text is null ? NoContent() : Content(text, "text/plain; charset=utf-8");
    }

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

public sealed class ShopSettings
{
    public bool Amazon { get; set; }
    public string AmazonDomain { get; set; } = "www.amazon.com";
    public string AmazonTag { get; set; } = string.Empty;
    public string AmazonFormat { get; set; } = "DVD";
}
