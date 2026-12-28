using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.YouTubeSync.Sync;

/// <summary>One sync's file inventory. Keep the trusted record outside the media tree.</summary>
internal sealed class ManagedLibrary
{
    private readonly string root;
    private readonly string inventory;
    private readonly Dictionary<string, string> previous;
    private readonly ConcurrentDictionary<string, string> current = new(StringComparer.Ordinal);

    internal ManagedLibrary(string library, string dataDirectory)
    {
        if (!Path.IsPathFullyQualified(library))
            throw new IOException("Configure an absolute library folder.");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(library));
        if (root == Path.GetPathRoot(root) || !Directory.Exists(root))
            throw new IOException("The dedicated YouTube library folder must exist.");
        Check(root);
        Directory.CreateDirectory(dataDirectory);
        inventory = Path.Combine(dataDirectory, Digest(Encoding.UTF8.GetBytes(root)) + ".json");
        previous = File.Exists(inventory)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(inventory))
                ?? throw new InvalidDataException("Invalid YouTubeSync inventory.")
            : new();
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string FileDigest(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private string Check(string path)
    {
        var full = Path.GetFullPath(path);
        var key = Path.GetRelativePath(root, full);
        if (Path.IsPathRooted(key) || key == ".." || key.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("Path outside the YouTube library.");
        for (string? item = full; item != null; item = Path.GetDirectoryName(item))
        {
            if (new FileInfo(item).LinkTarget != null ||
                ((File.Exists(item) || Directory.Exists(item)) && File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint)))
                throw new IOException($"Refusing to follow a linked path: {item}");
        }
        return key;
    }

    internal void EnsureDirectory(string path)
    {
        Check(path);
        Directory.CreateDirectory(path);
    }

    internal void KeepArtwork(string directory, IReadOnlyList<string> names)
    {
        foreach (var name in names)
        foreach (var ext in new[] { ".jpg", ".jpeg", ".png", ".webp" })
        {
            var path = Path.Combine(directory, name + ext);
            var key = Path.GetRelativePath(root, path);
            if (previous.TryGetValue(key, out var hash) && File.Exists(path))
                current[key] = hash;
        }
    }

    internal async Task CreateArtworkAsync(string path, byte[] bytes, CancellationToken token)
    {
        var key = Check(path);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await file.WriteAsync(bytes, token).ConfigureAwait(false);
        current[key] = Digest(bytes);
    }

    internal async Task<bool> WriteAsync(string path, string content, CancellationToken token, string rating = "")
    {
        var key = Check(path);
        var output = WithRating(content, rating);
        if (File.Exists(path))
        {
            var existing = await File.ReadAllTextAsync(path, token).ConfigureAwait(false);
            if (existing == output)
            {
                current[key] = FileDigest(path);
                return false;
            }

            // On upgrade accept exact v1.1.0 output, including when adding the first rating.
            var known = current.TryGetValue(key, out var hash) || previous.TryGetValue(key, out hash);
            if (existing != content && (!known || FileDigest(path) != hash))
                throw new IOException($"Preserving an unrecognized or modified file: {path}");
        }

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, output, Encoding.UTF8, token).ConfigureAwait(false);
            var digest = FileDigest(temp);
            File.Move(temp, path, true);
            current[key] = digest;
            return true;
        }
        finally { File.Delete(temp); }
    }

    internal static string WithRating(string content, string rating)
    {
        if (string.IsNullOrWhiteSpace(rating)) return content;
        if (rating is not ("TV-Y" or "TV-Y7" or "TV-G" or "TV-PG" or "TV-14" or "TV-MA" or "G" or "PG" or "PG-13" or "R" or "NC-17"))
            throw new InvalidDataException("Unrecognized parental rating.");
        return content.Insert(content.IndexOf("<title>", StringComparison.Ordinal),
            $"<mpaa>{rating}</mpaa>\n  <customrating>{rating}</customrating>\n  ");
    }

    internal void Commit(Action<string> preserved)
    {
        var dirs = new HashSet<string>();
        foreach (var (key, hash) in previous)
        {
            if (current.ContainsKey(key)) continue;
            var path = Path.Combine(root, key);
            if (Check(path) != key || !File.Exists(path)) continue;
            if (FileDigest(path) != hash)
            {
                preserved(path);
                continue;
            }
            File.Delete(path);
            for (var dir = Path.GetDirectoryName(path); dir != null && dir != root; dir = Path.GetDirectoryName(dir))
                dirs.Add(dir);
        }
        foreach (var dir in dirs.OrderByDescending(d => d.Length))
        {
            Check(dir);
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir, false);
        }
        Save(current);
    }

    // A failed fetch must never retire another source or orphan completed writes.
    internal void SaveWithoutCleanup()
    {
        foreach (var item in current) previous[item.Key] = item.Value;
        Save(previous);
    }

    private void Save(IDictionary<string, string> entries)
    {
        var temp = inventory + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries));
        File.Move(temp, inventory, true);
    }
}
