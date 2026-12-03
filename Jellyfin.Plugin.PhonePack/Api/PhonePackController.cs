using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.PhonePack.Models;
using Jellyfin.Plugin.PhonePack.Services;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.PhonePack.Api;

/// <summary>
/// Phone Pack HTTP API. All endpoints require an admin (elevated) Jellyfin user.
/// Jellyfin discovers this controller automatically because it derives from
/// ControllerBase and lives in the plugin assembly.
/// </summary>
[ApiController]
[Route("PhonePack")]
[Authorize(Policy = Policies.RequiresElevation)]
public class PhonePackController : ControllerBase
{
    private readonly PhonePackService _phonePackService;
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhonePackController"/> class.
    /// </summary>
    public PhonePackController(PhonePackService phonePackService, ILibraryManager libraryManager)
    {
        _phonePackService = phonePackService;
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Lists all tracked packs and their status.
    /// </summary>
    /// <returns>The tracked packs.</returns>
    [HttpGet("packs")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetPacks()
    {
        var packs = await _phonePackService.ListPacksAsync().ConfigureAwait(false);
        return Ok(packs);
    }

    /// <summary>
    /// Previews the next unwatched episodes that "Pack for tonight" would pack,
    /// without transcoding anything.
    /// </summary>
    /// <param name="count">How many episodes to preview (1-50).</param>
    /// <param name="seriesId">Optional series id to limit the preview to one show.</param>
    /// <param name="userId">Optional user id to preview for.</param>
    [HttpGet("next")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult GetNext([FromQuery] int count = 3, [FromQuery] Guid? seriesId = null, [FromQuery] Guid? userId = null)
    {
        var user = _phonePackService.ResolveUser(userId);
        if (user is null)
        {
            return NotFound("No Jellyfin user found.");
        }

        return Ok(_phonePackService.PreviewNext(user, Math.Clamp(count, 1, 50), seriesId));
    }

    /// <summary>
    /// Packs the next unwatched episodes for tonight (pre-transcodes them to 720p).
    /// Note: this transcodes synchronously, so it can take a while for several episodes.
    /// For unattended packing, use the "Pack for Tonight" scheduled task instead.
    /// </summary>
    /// <param name="count">How many episodes to pack (defaults to the MaxItemsPerPack setting).</param>
    /// <param name="seriesId">Optional series id to pack from one show only.</param>
    /// <param name="userId">Optional user id to pack for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost("pack-tonight")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> PackTonight(
        [FromQuery] int? count = null,
        [FromQuery] Guid? seriesId = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var results = await _phonePackService.PackForTonightAsync(userId, count, seriesId, cancellationToken).ConfigureAwait(false);
        return Ok(results);
    }

    /// <summary>
    /// Packs one specific item (episode or movie) by its Jellyfin id.
    /// </summary>
    /// <param name="itemId">The Jellyfin id of the item to pack.</param>
    /// <param name="userId">Optional user id to pack for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost("pack/{itemId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> PackItem(
        [FromRoute] Guid itemId,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return NotFound($"No library item with id {itemId}.");
        }

        var user = _phonePackService.ResolveUser(userId);
        if (user is null)
        {
            return NotFound("No Jellyfin user found.");
        }

        var result = await _phonePackService.PackItemAsync(item, user, cancellationToken).ConfigureAwait(false);
        return Ok(result);
    }

    /// <summary>
    /// Downloads a packed file (range requests supported, so the phone can resume).
    /// </summary>
    /// <param name="itemId">The Jellyfin id of the source item.</param>
    [HttpGet("packs/{itemId}/file")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DownloadPack([FromRoute] Guid itemId)
    {
        var pack = await _phonePackService.GetPackAsync(itemId).ConfigureAwait(false);
        if (pack is null || pack.Status != PackStatus.Ready || !System.IO.File.Exists(pack.OutputPath))
        {
            return NotFound("That pack is not ready (or no longer exists).");
        }

        return PhysicalFile(pack.OutputPath, "video/mp4", Path.GetFileName(pack.OutputPath), enableRangeProcessing: true);
    }

    /// <summary>
    /// Deletes a packed file and removes it from the list.
    /// </summary>
    /// <param name="itemId">The Jellyfin id of the source item.</param>
    [HttpDelete("packs/{itemId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeletePack([FromRoute] Guid itemId)
    {
        var deleted = await _phonePackService.DeletePackAsync(itemId).ConfigureAwait(false);
        return deleted ? NoContent() : NotFound($"No pack tracked for item {itemId}.");
    }

    /// <summary>
    /// Runs the watched-pack cleanup now (normally runs hourly on a schedule).
    /// </summary>
    /// <param name="userId">Optional user id to clean up for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost("cleanup")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult> Cleanup(
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var deleted = await _phonePackService.CleanupWatchedAsync(userId, cancellationToken).ConfigureAwait(false);
        return Ok(new { Deleted = deleted });
    }
}
