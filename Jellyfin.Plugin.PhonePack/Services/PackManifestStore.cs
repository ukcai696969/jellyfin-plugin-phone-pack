using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.PhonePack.Configuration;
using Jellyfin.Plugin.PhonePack.Models;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PhonePack.Services;

/// <summary>
/// Persists the list of packed items as JSON (packs.json) in the pack storage folder.
/// </summary>
public class PackManifestStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IApplicationPaths _applicationPaths;
    private readonly ILogger<PackManifestStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="PackManifestStore"/> class.
    /// </summary>
    /// <param name="applicationPaths">Jellyfin application paths.</param>
    /// <param name="logger">Logger.</param>
    public PackManifestStore(IApplicationPaths applicationPaths, ILogger<PackManifestStore> logger)
    {
        _applicationPaths = applicationPaths;
        _logger = logger;
    }

    private string StorageDirectory
    {
        get
        {
            var config = Plugin.Instance?.Configuration;
            if (config is not null && !string.IsNullOrWhiteSpace(config.PackStoragePath))
            {
                return config.PackStoragePath;
            }

            return Path.Combine(_applicationPaths.DataPath, "phone-pack");
        }
    }

    private string ManifestPath => Path.Combine(StorageDirectory, "packs.json");

    /// <summary>
    /// Gets all tracked packs.
    /// </summary>
    public async Task<IReadOnlyList<PackedItem>> GetAllAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            return ReadAll();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Gets one tracked pack by source item id, or null.
    /// </summary>
    public async Task<PackedItem?> GetAsync(Guid itemId)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            return ReadAll().FirstOrDefault(p => p.ItemId == itemId);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Inserts or updates a tracked pack.
    /// </summary>
    public async Task UpsertAsync(PackedItem item)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var all = ReadAll().ToList();
            var index = all.FindIndex(p => p.ItemId == item.ItemId);
            if (index >= 0)
            {
                all[index] = item;
            }
            else
            {
                all.Add(item);
            }

            WriteAll(all);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Removes a tracked pack by source item id. Returns true if one was removed.
    /// </summary>
    public async Task<bool> RemoveAsync(Guid itemId)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var all = ReadAll().ToList();
            var removed = all.RemoveAll(p => p.ItemId == itemId);
            if (removed > 0)
            {
                WriteAll(all);
            }

            return removed > 0;
        }
        finally
        {
            _lock.Release();
        }
    }

    private IReadOnlyList<PackedItem> ReadAll()
    {
        var path = ManifestPath;
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<List<PackedItem>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.LogWarning(ex, "Could not read pack manifest at {Path}; treating it as empty", path);
            return [];
        }
    }

    private void WriteAll(IReadOnlyList<PackedItem> items)
    {
        Directory.CreateDirectory(StorageDirectory);
        var tmpPath = ManifestPath + ".tmp";
        File.WriteAllText(tmpPath, JsonSerializer.Serialize(items, JsonOptions));
        File.Move(tmpPath, ManifestPath, overwrite: true);
    }
}
