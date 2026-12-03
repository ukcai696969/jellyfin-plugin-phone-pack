# Phone Pack — Jellyfin plugin

A solo-user Jellyfin plugin that pre-transcodes the next unwatched episodes
(or a movie you pick) to a phone-friendly 720p MP4, ready to download — and
auto-deletes the phone copies once you've watched them.

- **Targets:** Jellyfin **12.x** (targetAbi `12.0.0.0`), **.NET 10** (`net10.0`)
- **Plugin ID (GUID):** `9418178f-3c52-4c76-917e-67b44d23810e`
- **Version:** 1.0.0.0

## What it does

- **Pack for tonight** — a scheduled task (daily, 5pm by default) that finds
  the next unwatched episodes and pre-transcodes them to 720p H.264 + AAC
  MP4s using Jellyfin's own bundled ffmpeg (`IMediaEncoder.EncoderPath`).
- **Pack one item** — pack a specific episode or movie by its Jellyfin id.
- **Preview** — see what would be packed next, without transcoding anything.
- **Download** — packed files are served over HTTP with range support
  (`GET /PhonePack/packs/{itemId}/file`), so a download can pause/resume.
- **Auto-delete** — an hourly task deletes packed files once the episode or
  movie is marked as watched (toggleable).
- Packs are tracked in `packs.json` in the pack storage folder.

## Install

1. Build it (see below) or grab the release zip.
2. Copy `Jellyfin.Plugin.PhonePack.dll` **and** `meta.json` into your Jellyfin plugins folder,
   e.g. `<jellyfin-data>/plugins/PhonePack_1.0.0.0/` (create the folder if needed).
   The folder name must include the version (`_1.0.0.0`); that is the layout
   Jellyfin's plugin loader expects, and the plugin will not load without a
   valid `meta.json` next to the DLL.
3. Restart Jellyfin. The plugin appears under **Dashboard → Plugins** as
   **Phone Pack**.

## Settings (Dashboard → Plugins → Phone Pack)

| Setting | Default | What to fill in |
|---|---|---|
| Target height (px) | `720` | 720 = 720p. Lower = smaller/faster, higher = more detail. |
| Video bitrate (kbps) | `2500` | Good balance for 720p on a phone. |
| Max episodes per pack | `3` | How many unwatched episodes one "Pack for tonight" run prepares. |
| Pack storage folder | *(empty)* | Leave empty to use `<jellyfin-data>/phone-pack`. Or set a path the Jellyfin server can write to — e.g. a folder shared to your phone. |
| User ID to pack for | *(empty)* | Leave empty to pack for the first user on the server (fine for a solo setup). Otherwise paste a user ID from Dashboard → Users. |
| Auto-delete watched packs | on | Deletes a packed file once its episode/movie is marked watched. |

No API key, token, URL or password is needed — the plugin runs inside
Jellyfin and uses its own services.

## API

All endpoints need an admin Jellyfin user. Authenticate the way Jellyfin 12
expects: `Authorization: MediaBrowser Token="YOUR_API_KEY"` header, or
`?ApiKey=YOUR_API_KEY`. (Create an API key under Dashboard → API Keys.)
Replace `http://YOUR-SERVER:8096` with your server address.

```bash
# Preview what would be packed next (no transcoding)
curl -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/next?count=3"

# Pack tonight's episodes now (transcodes synchronously — can take a while)
curl -X POST -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/pack-tonight?count=3"

# Pack tonight's episodes from one show only (seriesId = the show's Jellyfin id)
curl -X POST -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/pack-tonight?count=3&seriesId=SERIES_ID"

# Pack one specific episode or movie
curl -X POST -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/pack/ITEM_ID"

# List packs and their status
curl -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/packs"

# Download a packed file (itemId = the source episode/movie id)
curl -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  -o episode.mp4 "http://YOUR-SERVER:8096/PhonePack/packs/ITEM_ID/file"

# Delete a pack
curl -X DELETE -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/packs/ITEM_ID"

# Run the watched-pack cleanup now
curl -X POST -H 'Authorization: MediaBrowser Token="YOUR_API_KEY"' \
  "http://YOUR-SERVER:8096/PhonePack/cleanup"
```

You can also run both scheduled tasks on demand from
**Dashboard → Scheduled Tasks → Phone Pack**.

## Getting the files onto your phone — read this

This plugin does the **server side**: it transcodes and hosts the packed
files. Jellyfin's mobile apps don't have a "download this arbitrary file the
plugin made" button, so the phone side still needs one step from you:

- **Easiest:** open `http://YOUR-SERVER:8096/PhonePack/packs/{itemId}/file`
  in your phone's browser (with your API key) and save the MP4, then play it
  in any video player. Range support means interrupted downloads can resume.
- **Or:** point **Pack storage folder** at a folder your phone can already
  reach (e.g. a Syncthing / SMB / cloud-synced folder) and the packed MP4s
  just appear on the phone.
- **Or:** use the Jellyfin app's normal offline-download feature for the
  original episodes — the plugin is for when you want small, pre-transcoded
  files instead.

What the plugin does **not** do: push files to the phone by itself, or make
the Jellyfin app's built-in download button serve the packed copy.

## How "next unwatched" is picked

Episodes are ordered by series name, then season, then episode number, and
the first N unwatched, non-missing, aired episodes are packed. Episodes
already packed and ready are skipped (not re-transcoded).

## Build

Requires the .NET 10 SDK.

```bash
dotnet build Jellyfin.Plugin.PhonePack.slnx -c Release
```

The DLL lands in
`Jellyfin.Plugin.PhonePack/bin/Release/net10.0/Jellyfin.Plugin.PhonePack.dll`.

`build.yaml` / `meta.json` follow the official
[jellyfin-plugin-template](https://github.com/jellyfin/jellyfin-plugin-template)
layout, updated for Jellyfin 12 / .NET 10 (the template itself still targets
10.11 / net9.0). The plugin references `Jellyfin.Controller` and
`Jellyfin.Model` **12.0.0** with runtime assets excluded, so it loads against
the server's own assemblies.

## Verification status

- ✅ Compiles clean with `dotnet build` (.NET SDK 10.0.404) against
  Jellyfin.Controller / Jellyfin.Model 12.0.0.
- ❌ **Not live-tested against a Jellyfin server.** The scheduled tasks, API
  endpoints and ffmpeg transcode path have not been run on a real server yet.
  Install it on a test server first and check the logs if a pack fails.

## Files

```
phone-pack/
├── build.yaml                          # plugin repo build metadata (template layout)
├── meta.json                           # plugin metadata (guid, version, targetAbi)
├── README.md                           # this file
├── Jellyfin.Plugin.PhonePack.slnx
└── Jellyfin.Plugin.PhonePack/
    ├── Jellyfin.Plugin.PhonePack.csproj
    ├── Plugin.cs                       # BasePlugin + config page registration
    ├── PluginServiceRegistrator.cs     # DI: service, manifest store, tasks
    ├── Configuration/
    │   ├── PluginConfiguration.cs      # settings
    │   └── configPage.html             # dashboard settings page
    ├── Api/
    │   └── PhonePackController.cs      # /PhonePack/* endpoints
    ├── Services/
    │   ├── PhonePackService.cs         # find next episodes, transcode, cleanup
    │   └── PackManifestStore.cs        # packs.json tracking
    ├── Tasks/
    │   ├── PackForTonightTask.cs       # daily 5pm pack run
    │   └── CleanupWatchedPacksTask.cs  # hourly watched-pack cleanup
    └── Models/
        └── PackedItem.cs               # pack record + status enum
```
