using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.PhonePack.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.PhonePack.Tasks;

/// <summary>
/// Scheduled task: deletes packed files whose episode/movie has been watched.
/// </summary>
public sealed class CleanupWatchedPacksTask : IScheduledTask
{
    private readonly PhonePackService _phonePackService;

    /// <summary>
    /// Initializes a new instance of the <see cref="CleanupWatchedPacksTask"/> class.
    /// </summary>
    public CleanupWatchedPacksTask(PhonePackService phonePackService)
    {
        _phonePackService = phonePackService;
    }

    /// <inheritdoc />
    public string Name => "Clean Up Watched Packs (Phone Pack)";

    /// <inheritdoc />
    public string Key => "PhonePackCleanupWatched";

    /// <inheritdoc />
    public string Description => "Deletes packed phone copies once the episode or movie has been marked as watched.";

    /// <inheritdoc />
    public string Category => "Phone Pack";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        await _phonePackService.CleanupWatchedAsync(null, cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.IntervalTrigger,
            IntervalTicks = TimeSpan.FromHours(1).Ticks
        };
    }
}
