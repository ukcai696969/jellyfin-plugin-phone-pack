using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.PhonePack.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PluginConfiguration"/> class.
    /// </summary>
    public PluginConfiguration()
    {
        TargetHeight = 720;
        VideoBitrateKbps = 2500;
        MaxItemsPerPack = 3;
        AutoDeleteWatched = true;
        PackStoragePath = string.Empty;
        UserId = string.Empty;
    }

    /// <summary>
    /// Gets or sets the target video height in pixels. 720 = 720p.
    /// </summary>
    public int TargetHeight { get; set; }

    /// <summary>
    /// Gets or sets the target video bitrate in kilobits per second.
    /// </summary>
    public int VideoBitrateKbps { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of episodes packed by one "Pack for tonight" run.
    /// </summary>
    public int MaxItemsPerPack { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether packed files are automatically deleted
    /// once the episode/movie is marked as watched.
    /// </summary>
    public bool AutoDeleteWatched { get; set; }

    /// <summary>
    /// Gets or sets the folder packed files are written to.
    /// Leave empty to use Jellyfin's data folder (phone-pack subfolder).
    /// </summary>
    public string PackStoragePath { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin user id to pack for.
    /// Leave empty to use the first user on the server (fine for a solo setup).
    /// </summary>
    public string UserId { get; set; }
}
