using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.PhonePack.Configuration;
using Jellyfin.Plugin.PhonePack.Models;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PhonePack.Services;

/// <summary>
/// Core Phone Pack logic: find the next unwatched episodes, pre-transcode them
/// to a phone-friendly size with Jellyfin's own ffmpeg, and clean up packs
/// once they have been watched.
/// </summary>
public class PhonePackService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IMediaEncoder _mediaEncoder;
    private readonly IApplicationPaths _applicationPaths;
    private readonly PackManifestStore _manifestStore;
    private readonly ILogger<PhonePackService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhonePackService"/> class.
    /// </summary>
    public PhonePackService(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        IMediaEncoder mediaEncoder,
        IApplicationPaths applicationPaths,
        PackManifestStore manifestStore,
        ILogger<PhonePackService> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _mediaEncoder = mediaEncoder;
        _applicationPaths = applicationPaths;
        _manifestStore = manifestStore;
        _logger = logger;
    }

    /// <summary>
    /// Gets the current plugin configuration (defaults if the plugin is not loaded yet).
    /// </summary>
    public PluginConfiguration Configuration => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>
    /// Gets the folder packed files are written to.
    /// </summary>
    public string PackStorageDirectory
    {
        get
        {
            var configured = Configuration.PackStoragePath;
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured;
            }

            return Path.Combine(_applicationPaths.DataPath, "phone-pack");
        }
    }

    /// <summary>
    /// Resolves which user to pack for: the explicitly requested user, then the
    /// user id in settings, then the first user on the server.
    /// </summary>
    public User? ResolveUser(Guid? requestedUserId = null)
    {
        if (requestedUserId.HasValue)
        {
            var byRequest = _userManager.GetUserById(requestedUserId.Value);
            if (byRequest is not null)
            {
                return byRequest;
            }
        }

        if (Guid.TryParse(Configuration.UserId, out var configuredId))
        {
            var byConfig = _userManager.GetUserById(configuredId);
            if (byConfig is not null)
            {
                return byConfig;
            }
        }

        return _userManager.GetUsers().FirstOrDefault();
    }

    /// <summary>
    /// Gets the next unwatched episodes for a user, optionally limited to one series.
    /// Ordered by series, then season, then episode number.
    /// </summary>
    public IReadOnlyList<BaseItem> GetNextUnwatched(User user, int count, Guid? seriesId = null)
    {
        var query = new InternalItemsQuery(user)
        {
            IncludeItemTypes = [BaseItemKind.Episode],
            Recursive = true,
            IsPlayed = false,
            IsMissing = false,
            IsUnaired = false,
            Limit = 500
        };

        if (seriesId.HasValue)
        {
            query.AncestorIds = [seriesId.Value];
        }

        var result = _libraryManager.GetItemsResult(query);

        return result.Items
            .OrderBy(i => (i as Episode)?.SeriesName ?? i.Name)
            .ThenBy(i => i.ParentIndexNumber ?? 0)
            .ThenBy(i => i.IndexNumber ?? 0)
            .ThenBy(i => i.PremiereDate ?? DateTime.MaxValue)
            .Take(Math.Clamp(count, 1, 50))
            .ToList();
    }

    /// <summary>
    /// Previews what "Pack for tonight" would pack next, without transcoding anything.
    /// </summary>
    public IReadOnlyList<PackCandidate> PreviewNext(User user, int count, Guid? seriesId = null)
    {
        return GetNextUnwatched(user, count, seriesId)
            .Select(i => new PackCandidate
            {
                ItemId = i.Id,
                DisplayName = GetDisplayName(i),
                Kind = i.GetType().Name
            })
            .ToList();
    }

    /// <summary>
    /// Packs the next unwatched episodes: pre-transcodes each one and records it
    /// in the manifest. Already-packed episodes that are ready are skipped.
    /// </summary>
    public async Task<IReadOnlyList<PackedItem>> PackForTonightAsync(
        Guid? userId,
        int? count,
        Guid? seriesId,
        CancellationToken cancellationToken)
    {
        var user = ResolveUser(userId)
            ?? throw new InvalidOperationException("No Jellyfin user found to pack for. Create a user, or set Phone Pack > User ID in the plugin settings.");

        var items = GetNextUnwatched(user, count ?? Configuration.MaxItemsPerPack, seriesId);
        var results = new List<PackedItem>();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await PackItemAsync(item, user, cancellationToken).ConfigureAwait(false));
        }

        return results;
    }

    /// <summary>
    /// Pre-transcodes a single item (episode or movie) to a phone-friendly file.
    /// </summary>
    public async Task<PackedItem> PackItemAsync(BaseItem item, User user, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(PackStorageDirectory);
        var outputPath = Path.Combine(PackStorageDirectory, GetPackFileName(item));

        var existing = await _manifestStore.GetAsync(item.Id).ConfigureAwait(false);
        if (existing is not null && existing.Status == PackStatus.Ready && File.Exists(existing.OutputPath))
        {
            _logger.LogInformation("Pack for {Item} already exists at {Path}; skipping transcode", existing.DisplayName, existing.OutputPath);
            return existing;
        }

        var record = existing ?? new PackedItem
        {
            ItemId = item.Id,
            UserId = user.Id,
            CreatedUtc = DateTime.UtcNow
        };

        record.DisplayName = GetDisplayName(item);
        record.SourcePath = item.Path;
        record.OutputPath = outputPath;
        record.Status = PackStatus.Queued;
        record.Error = null;
        await _manifestStore.UpsertAsync(record).ConfigureAwait(false);

        record.Status = PackStatus.Transcoding;
        await _manifestStore.UpsertAsync(record).ConfigureAwait(false);

        try
        {
            await TranscodeAsync(item.Path, outputPath, Configuration, cancellationToken).ConfigureAwait(false);
            record.Status = PackStatus.Ready;
            record.CompletedUtc = DateTime.UtcNow;
            _logger.LogInformation("Packed {Item} to {Path}", record.DisplayName, outputPath);
        }
        catch (Exception ex)
        {
            record.Status = PackStatus.Failed;
            record.Error = ex.Message;
            _logger.LogError(ex, "Failed to pack {Item}", record.DisplayName);
        }

        await _manifestStore.UpsertAsync(record).ConfigureAwait(false);
        return record;
    }

    /// <summary>
    /// Deletes packed files whose source item is now marked as watched.
    /// Returns the number of packs deleted.
    /// </summary>
    public async Task<int> CleanupWatchedAsync(Guid? userId, CancellationToken cancellationToken)
    {
        if (!Configuration.AutoDeleteWatched)
        {
            return 0;
        }

        var user = ResolveUser(userId);
        if (user is null)
        {
            return 0;
        }

        var packs = await _manifestStore.GetAllAsync().ConfigureAwait(false);
        var deleted = 0;
        foreach (var pack in packs.Where(p => p.Status == PackStatus.Ready))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var item = _libraryManager.GetItemById(pack.ItemId);
            if (item is null)
            {
                continue;
            }

            var userData = _userDataManager.GetUserData(user, item);
            if (userData is null || !userData.Played)
            {
                continue;
            }

            try
            {
                if (File.Exists(pack.OutputPath))
                {
                    File.Delete(pack.OutputPath);
                }
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Could not delete watched pack {Path}; will retry on the next cleanup", pack.OutputPath);
                continue;
            }

            await _manifestStore.RemoveAsync(pack.ItemId).ConfigureAwait(false);
            deleted++;
            _logger.LogInformation("Deleted watched pack {Item} ({Path})", pack.DisplayName, pack.OutputPath);
        }

        return deleted;
    }

    /// <summary>
    /// Gets all tracked packs.
    /// </summary>
    public Task<IReadOnlyList<PackedItem>> ListPacksAsync()
        => _manifestStore.GetAllAsync();

    /// <summary>
    /// Gets one tracked pack by source item id, or null.
    /// </summary>
    public Task<PackedItem?> GetPackAsync(Guid itemId)
        => _manifestStore.GetAsync(itemId);

    /// <summary>
    /// Deletes a packed file and removes it from the manifest. Returns false if
    /// no pack was tracked for that item.
    /// </summary>
    public async Task<bool> DeletePackAsync(Guid itemId)
    {
        var pack = await _manifestStore.GetAsync(itemId).ConfigureAwait(false);
        if (pack is null)
        {
            return false;
        }

        try
        {
            if (File.Exists(pack.OutputPath))
            {
                File.Delete(pack.OutputPath);
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not delete pack file {Path}", pack.OutputPath);
        }

        return await _manifestStore.RemoveAsync(itemId).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds a human-readable display name for an item.
    /// </summary>
    public static string GetDisplayName(BaseItem item)
    {
        if (item is Episode episode && !string.IsNullOrEmpty(episode.SeriesName))
        {
            return $"{episode.SeriesName} - S{episode.ParentIndexNumber ?? 0:D2}E{episode.IndexNumber ?? 0:D2} - {episode.Name}";
        }

        if (item.ProductionYear.HasValue)
        {
            return $"{item.Name} ({item.ProductionYear.Value})";
        }

        return item.Name;
    }

    private static string GetPackFileName(BaseItem item)
    {
        var name = GetDisplayName(item);
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '-');
        }

        return name + ".mp4";
    }

    /// <summary>
    /// Transcodes a file to a phone-friendly MP4 using Jellyfin's own bundled ffmpeg.
    /// </summary>
    private async Task TranscodeAsync(string inputPath, string outputPath, PluginConfiguration config, CancellationToken cancellationToken)
    {
        var ffmpeg = _mediaEncoder.EncoderPath;
        if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
        {
            throw new InvalidOperationException("Jellyfin could not locate its ffmpeg encoder (IMediaEncoder.EncoderPath is empty or missing).");
        }

        if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
        {
            throw new InvalidOperationException($"Source file not found: {inputPath}");
        }

        var tempPath = outputPath + ".tmp";
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpeg,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        // 720p (or configured height) H.264 + AAC, faststart so the phone can
        // start playing/downloading before the whole file is written.
        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("-vf");
        startInfo.ArgumentList.Add($"scale=-2:{config.TargetHeight}");
        startInfo.ArgumentList.Add("-map");
        startInfo.ArgumentList.Add("0:v:0");
        startInfo.ArgumentList.Add("-map");
        startInfo.ArgumentList.Add("0:a?");
        startInfo.ArgumentList.Add("-c:v");
        startInfo.ArgumentList.Add("libx264");
        startInfo.ArgumentList.Add("-preset");
        startInfo.ArgumentList.Add("veryfast");
        startInfo.ArgumentList.Add("-crf");
        startInfo.ArgumentList.Add("23");
        startInfo.ArgumentList.Add("-maxrate");
        startInfo.ArgumentList.Add($"{config.VideoBitrateKbps}k");
        startInfo.ArgumentList.Add("-bufsize");
        startInfo.ArgumentList.Add($"{config.VideoBitrateKbps * 2}k");
        startInfo.ArgumentList.Add("-c:a");
        startInfo.ArgumentList.Add("aac");
        startInfo.ArgumentList.Add("-b:a");
        startInfo.ArgumentList.Add("128k");
        startInfo.ArgumentList.Add("-movflags");
        startInfo.ArgumentList.Add("+faststart");
        startInfo.ArgumentList.Add(tempPath);

        using var process = new Process { StartInfo = startInfo };
        using var registration = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // Process already exited; nothing to kill.
            }
        });

        process.Start();
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            var tail = stderr.Length > 2000 ? stderr[^2000..] : stderr;
            throw new InvalidOperationException($"ffmpeg exited with code {process.ExitCode}: {tail}");
        }

        File.Move(tempPath, outputPath, overwrite: true);
    }
}
