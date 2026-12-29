using System.IO;
using System.Xml.Linq;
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
var mixed = new (string Title, int Season, int Episode)[]
{
    ("Ordinary video", 1, 2),
    ("Show S01E10 - finale", 1, 10),
    ("s1e1", 1, 1),
    ("Series_S02E05_HD", 2, 5),
    ("Repeated S2e5", 2, 2),
    ("s02E01 first", 2, 1),
    ("Other 2x08 (2026)", 1, 3),
    ("S4E7", 4, 7),
    ("S01E10 duplicate", 1, 4),
    ("S00E03 special", 0, 3),
    ("Season 6 Episode 2", 1, 5),
    ("S999999999999E02", 1, 6)
};
var items = new VideoMetadata[mixed.Length];
for (int i = 0; i < items.Length; i++)
    items[i] = new VideoMetadata { Title = mixed[i].Title, SyncId = i.ToString(), PlaylistEpisodeNumber = i + 1 };
Array.Reverse(items);
var map = SyncSeasonLayout.BuildSeasonEpisodeCounters(items, playlist);
foreach (var item in items)
{
    var expected = mixed[int.Parse(item.SyncId)];
    if (SyncSeasonLayout.GetSeasonFolderName(item, playlist) != $"Season {expected.Season:00}" ||
        SyncSeasonLayout.GetEpisodeNumber(item, map, playlist) != expected.Episode || item.Title != expected.Title)
        throw new Exception("Playlist marker mismatch: " + expected.Title);
}
second.Title = "Channel S02E09";
Check(new SourceDefinition { Type = SourceType.Channel, Mode = SourceMode.Series }, 2016, "Season 2016");
Check(new SourceDefinition { Type = SourceType.Playlist, Mode = SourceMode.Movies }, null, "");
second.PlaylistSeasonNumber = 4;
Check(new SourceDefinition { Type = SourceType.Channel, Feed = ChannelFeed.Playlists, Mode = SourceMode.Series }, 4, "Season 04");
Console.WriteLine("Layout checks passed");

var sandbox = Directory.CreateTempSubdirectory();
try
{
    var root = sandbox.CreateSubdirectory("library").FullName;
    var data = sandbox.CreateSubdirectory("data").FullName;
    ManagedLibrary Open() => new(root, data);
    var old = Path.Combine(root, "Kids", "Season 01");
    var renamed = Path.Combine(root, "Lessons", "Season 01");
    var other = Path.Combine(root, "Adults");
    var run = Open();
    run.EnsureDirectory(old);
    run.EnsureDirectory(other);
    var unrelated = Path.Combine(other, "keep.strm");
    File.WriteAllText(unrelated, "personal");
    var modified = Path.Combine(other, "movie.nfo");
    await run.WriteAsync(modified, "<movie><title>A</title></movie>", default, "TV-MA");
    var shortcut = Path.Combine(old, "lesson.strm");
    await run.WriteAsync(shortcut, "stream", default);
    await run.CreateArtworkAsync(Path.Combine(old, "poster.jpg"), new byte[] {1,2}, default);
    run.Commit(_ => throw new Exception());
    File.WriteAllText(modified, "edited");
    run = Open();
    run.SaveWithoutCleanup();
    if (!File.Exists(shortcut)) throw new Exception("Unsuccessful sync removed media");
    run = Open();
    run.EnsureDirectory(renamed);
    foreach (var tag in new[] { "tvshow", "season", "episodedetails", "movie" })
    {
        var nfo = Path.Combine(renamed, tag + ".nfo");
        var original = $"<{tag}><title>Demo</title></{tag}>";
        File.WriteAllText(nfo, original);
        await run.WriteAsync(nfo, original, default, "TV-G");
        var doc = XElement.Load(nfo);
        if (doc.Element("customrating")?.Value != "TV-G" || doc.Element("mpaa")?.Value != "TV-G")
            throw new Exception("Missing rating on " + tag);
    }
    run.Commit(file => { if (file != modified) throw new Exception(file); });
    if (Directory.Exists(old) || !Directory.Exists(renamed) || File.ReadAllText(unrelated) != "personal" || File.ReadAllText(modified) != "edited")
        throw new Exception("Unsafe rename or cleanup");
    Open().Commit(_ => throw new Exception());
    if (Directory.Exists(renamed)) throw new Exception("Last source retained");
    var link = Path.Combine(root, "linked");
    Directory.CreateSymbolicLink(link, other);
    try { Open().EnsureDirectory(Path.Combine(link, "child")); throw new Exception("Link followed"); }
    catch (IOException) { }
    Directory.Delete(link);
    Console.WriteLine("Ratings, interrupted sync, rename, removal and preservation checks passed");
}
finally { sandbox.Delete(true); }
