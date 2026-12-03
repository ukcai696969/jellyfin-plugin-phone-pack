using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.PhonePack.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.PhonePack.Tasks;

/// <summary>
/// Scheduled task: "Pack for tonight". Pre-transcodes the next unwatched
/// episodes so they are ready to download to the phone.
/// </summary>
public sealed class PackForTonightTask : IScheduledTask
{
    private readonly PhonePackService _phonePackService;

    /// <summary>
    /// Initializes a new instance of the <see cref="PackForTonightTask"/> class.
    /// </summary>
    public PackForTonightTask(PhonePackService phonePackService)
    {
        _phonePackService = phonePackService;
    }

    /// <inheritdoc />
    public string Name => "Pack for Tonight (Phone Pack)";

    /// <inheritdoc />
    public string Key => "PhonePackPackForTonight";

    /// <inheritdoc />
    public string Description => "Pre-transcodes the next unwatched episodes to 720p so they are ready to download to your phone.";

    /// <inheritdoc />
    public string Category => "Phone Pack";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = _phonePackService.Configuration;
        var results = await _phonePackService.PackForTonightAsync(null, config.MaxItemsPerPack, null, cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Every day at 5pm, so tonight's episodes are ready before the evening.
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(17).Ticks
        };
    }
}
