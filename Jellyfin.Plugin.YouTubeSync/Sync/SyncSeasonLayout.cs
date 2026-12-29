using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.YouTubeSync.Configuration;
using Jellyfin.Plugin.YouTubeSync.Metadata;

namespace Jellyfin.Plugin.YouTubeSync.Sync;

internal static class SyncSeasonLayout
{
    private static readonly Regex EpisodeTag = new(
        @"[Ss]([0-9]+)[Ee]([0-9]+)", RegexOptions.NonBacktracking);

    private static (int Season, int? Episode) PlaylistPosition(VideoMetadata video)
    {
        var match = EpisodeTag.Match(video.Title ?? string.Empty);
        if (match.Success &&
            int.TryParse(match.Groups[1].ValueSpan, out var season) &&
            int.TryParse(match.Groups[2].ValueSpan, out var episode) && episode > 0)
        {
            return (season, episode);
        }

        return (1, null);
    }

    public static Dictionary<int, Dictionary<string, int>> BuildSeasonEpisodeCounters(
        IReadOnlyList<VideoMetadata> videos,
        SourceDefinition source)
    {
        var counters = new Dictionary<int, Dictionary<string, int>>();
        if (source.Mode == SourceMode.Movies)
        {
            return counters;
        }

        foreach (var seasonGroup in videos
                     .GroupBy(video => GetSeasonNumber(video, source) ?? 0)
                     .OrderBy(group => group.Key))
        {
            var seasonEpisodes = new Dictionary<string, int>(StringComparer.Ordinal);
            var ordered = seasonGroup
                .OrderBy(video => video.PlaylistEpisodeNumber ?? int.MaxValue)
                .ThenBy(video => video.PublishedUtc ?? DateTime.MinValue)
                .ThenBy(video => video.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Reserve explicit slots first. The earliest playlist entry wins a tie.
            var used = new HashSet<int>();
            if (source.Type == SourceType.Playlist)
            {
                foreach (var video in ordered)
                {
                    if (PlaylistPosition(video).Episode is int number && used.Add(number))
                        seasonEpisodes.Add(video.SyncId, number);
                }
            }

            var next = 1;
            foreach (var video in ordered)
            {
                if (seasonEpisodes.ContainsKey(video.SyncId)) continue;
                while (used.Contains(next)) next++;
                seasonEpisodes[video.SyncId] = next++;
            }

            counters[seasonGroup.Key] = seasonEpisodes;
        }

        return counters;
    }

    public static int? GetEpisodeNumber(
        VideoMetadata video,
        IReadOnlyDictionary<int, Dictionary<string, int>> seasonEpisodeCounters,
        SourceDefinition source)
    {
        if (source.Mode == SourceMode.Movies)
        {
            return null;
        }

        var seasonNumber = GetSeasonNumber(video, source) ?? 0;
        return seasonEpisodeCounters.TryGetValue(seasonNumber, out var seasonMap)
            && seasonMap.TryGetValue(video.SyncId, out var episode)
            ? episode
            : null;
    }

    public static int? GetSeasonNumber(VideoMetadata video, SourceDefinition source)
    {
        if (source.Mode == SourceMode.Movies)
        {
            return null;
        }

        if (source.Type == SourceType.Channel && source.Feed == ChannelFeed.Playlists)
        {
            return video.PlaylistSeasonNumber;
        }

        return source.Type == SourceType.Playlist ? PlaylistPosition(video).Season : video.PublishedUtc?.Year;
    }

    public static string GetSeasonFolderName(VideoMetadata video, SourceDefinition source)
    {
        return GetSeasonNumber(video, source) is int season
            ? $"Season {season:00}"
            : string.Empty;
    }

    public static string BuildVideoFolderName(string title, string videoId)
    {
        var safeTitle = SanitizeFileName(string.IsNullOrWhiteSpace(title) ? videoId : title);
        return $"{safeTitle} [{videoId}]";
    }

    public static string SanitizeFileName(string name)
    {
        var sb = new StringBuilder(name);
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            sb.Replace(c, '_');
        }

        return sb.ToString();
    }
}
