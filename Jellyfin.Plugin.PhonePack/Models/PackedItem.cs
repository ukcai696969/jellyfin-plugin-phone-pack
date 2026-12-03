using System;

namespace Jellyfin.Plugin.PhonePack.Models;

/// <summary>
/// Status of a packed file.
/// </summary>
public enum PackStatus
{
    /// <summary>Queued, not started yet.</summary>
    Queued,

    /// <summary>Currently being transcoded.</summary>
    Transcoding,

    /// <summary>Transcoded and ready to download.</summary>
    Ready,

    /// <summary>Transcoding failed; see <see cref="PackedItem.Error"/>.</summary>
    Failed
}

/// <summary>
/// One packed (pre-transcoded) item, tracked in packs.json.
/// </summary>
public class PackedItem
{
    /// <summary>
    /// Gets or sets the Jellyfin id of the source episode/movie.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin user id this pack was made for.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the human-readable name, e.g. "Show Name - S01E02 - Episode Title".
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the path of the original library file.
    /// </summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the path of the packed (transcoded) file.
    /// </summary>
    public string OutputPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the pack status.
    /// </summary>
    public PackStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the pack was created (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the pack finished transcoding (UTC), if it did.
    /// </summary>
    public DateTime? CompletedUtc { get; set; }

    /// <summary>
    /// Gets or sets the error message if the pack failed.
    /// </summary>
    public string? Error { get; set; }
}

/// <summary>
/// A preview of an item that "Pack for tonight" would pack next.
/// </summary>
public class PackCandidate
{
    /// <summary>
    /// Gets or sets the Jellyfin id of the item.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the human-readable name.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the item kind (e.g. "Episode", "Movie").
    /// </summary>
    public string Kind { get; set; } = string.Empty;
}
