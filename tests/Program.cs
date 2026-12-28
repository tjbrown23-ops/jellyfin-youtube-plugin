using System;
using Jellyfin.Plugin.YouTubeSync.Configuration;
using Jellyfin.Plugin.YouTubeSync.Metadata;
using Jellyfin.Plugin.YouTubeSync.Sync;

var playlist = new SourceDefinition { Type = SourceType.Playlist, Mode = SourceMode.Series };
var first = new VideoMetadata { SyncId = "new", PublishedUtc = new DateTime(2025, 5, 1), PlaylistEpisodeNumber = 1 };
var second = new VideoMetadata { SyncId = "old", PublishedUtc = new DateTime(2016, 1, 2), PlaylistEpisodeNumber = 3 };
var counters = SyncSeasonLayout.BuildSeasonEpisodeCounters(new[] { second, first }, playlist);
if (counters.Count != 1 || counters[1]["new"] != 1 || counters[1]["old"] != 2)
    throw new Exception("Mixed-year playlist order or numbering failed");
void Check(SourceDefinition source, int? number, string folder)
{
    if (SyncSeasonLayout.GetSeasonNumber(second, source) != number ||
        SyncSeasonLayout.GetSeasonFolderName(second, source) != folder)
        throw new Exception($"Expected {folder} for {source.Type}/{source.Mode}");
}
Check(playlist, 1, "Season 01");
Check(new SourceDefinition { Type = SourceType.Playlist, Mode = SourceMode.Movies }, null, "");
Check(new SourceDefinition { Type = SourceType.Channel, Mode = SourceMode.Series }, 2016, "Season 2016");
second.PlaylistSeasonNumber = 4;
Check(new SourceDefinition { Type = SourceType.Channel, Feed = ChannelFeed.Playlists, Mode = SourceMode.Series }, 4, "Season 04");
Console.WriteLine("Layout checks passed");
