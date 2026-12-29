# YouTubeSync – Jellyfin Plugin

Watch YouTube channels and playlists directly in Jellyfin — no downloading required.

The plugin syncs metadata and artwork from YouTube into your library and streams videos on demand using [yt-dlp](https://github.com/yt-dlp/yt-dlp).

## Installation

Add the plugin repository in Jellyfin under **Dashboard → Plugins → Repositories → +** :

```
https://raw.githubusercontent.com/tjbrown23-ops/jellyfin-youtube-plugin/main/manifest.json
```

Then install **YouTubeSync** from the plugin catalogue and restart Jellyfin.

### Requirements

- **Jellyfin 12.1** or later (the plugin runs on .NET 10). Jellyfin 10.11 is not supported by this repository.
- **yt-dlp** available on PATH (or configured in plugin settings)
- **ffmpeg** (only needed for Enhanced playback mode)

## Getting started

1. Open **Dashboard → Plugins → YouTubeSync → Settings**.
2. Set the **Library folder** to a path inside one of your Jellyfin libraries (e.g. `/media/youtube`).
3. Set the **Jellyfin address** to the URL your playback devices use to reach the server.
4. Click **+ Add Channel or Playlist**, paste a YouTube URL, give it a name, and save.
5. The sync task runs automatically every 6 hours. You can also trigger it manually from **Dashboard → Scheduled Tasks**.

Standalone playlists in series mode read the first S01E10-style marker anywhere in each title, including s1e2 and S4E7. Season 0 is for specials. Episode numbers must be positive. Untagged videos use Season 1. Explicit slots are reserved first. The first video in playlist order keeps a duplicate number and later copies take the lowest available slot in that season. Unnumbered videos fill gaps in playlist order. Repeated video IDs appear once at their first position. Publication dates are retained. Channels and movie sources keep their existing layouts.

Before upgrading, back up the generated library and Jellyfin data. The first sync can move numbered videos to new season folders and renumber mixed playlists. Rescan the library and check watch history and parental ratings on both accounts before allowing kids access.

## Playback modes

| Mode | What it does | Needs ffmpeg? |
|---|---|---|
| **Simple** (default) | Hands Jellyfin a direct YouTube stream URL. Lightweight and easy. | No |
| **Enhanced** | Re-streams through a local ffmpeg process for more consistent quality. Falls back to Simple automatically if anything goes wrong. | Yes |

You can switch between modes in the plugin settings at any time.

## Known limitations

- Simple mode may cap at 720p to keep playback stable across different clients.
- Enhanced mode currently outputs a single 1080p HLS profile.
- Age-restricted or members-only videos will not play (no cookie support yet).

## Build from source

Requires the .NET 10 SDK.

```bash
dotnet publish Jellyfin.Plugin.YouTubeSync/Jellyfin.Plugin.YouTubeSync.csproj \
  -c Release --no-self-contained -o publish/
```

Copy the resulting DLL and `meta.json` into your Jellyfin plugins folder and restart.

## Playlist management from v1.1.1

Back up Jellyfin and the generated library. Run **YouTube Sync** successfully once with existing sources before editing or deleting them. The library root must be an existing dedicated directory. Give every source a different name.

Choose **Parental rating** on each source, save, then run **YouTube Sync** and scan the library. The plugin writes both mpaa and customrating to local NFO files. **No plugin rating** leaves the tags out. Jellyfin can retain manual ratings or locked metadata. Verify ratings and playback with both accounts before allowing child access. A renamed source can lose its Jellyfin watch history.

Removing or renaming a source retires unchanged tracked files on the next successful sync, even for the final source. The inventory is stored under Jellyfin's data directory in YouTubeSync-inventory. Existing matching shortcuts and metadata are adopted. Pre-upgrade artwork, untracked files, modified files and old folders removed before the first inventory may remain. Review these manually. A conflicting output file stops sync. Move the conflicting file outside the library after reviewing it, then retry. Keep the inventory with your backups.
