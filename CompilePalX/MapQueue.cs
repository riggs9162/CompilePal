using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CompilePalX;

/// <summary>What happened when maps were added to the queue.</summary>
internal sealed record MapQueueResult(IReadOnlyList<Map> Added, int AlreadyQueued, Map? Focus)
{
    /// <summary>One line that tells the user what the drop or the file picker did.</summary>
    public string Describe()
    {
        string added = Added.Count switch
        {
            0 => "",
            1 => $"Added {Added[0].FullMapName} to the queue",
            _ => $"Added {Added.Count} maps to the queue",
        };
        string skipped = AlreadyQueued switch
        {
            0 => "",
            1 when Added.Count == 0 && Focus != null => $"{Focus.FullMapName} is already in the queue",
            1 => "1 map was already in the queue",
            _ => $"{AlreadyQueued} maps were already in the queue",
        };
        return added.Length > 0 && skipped.Length > 0 ? $"{added} · {skipped}" : added + skipped;
    }
}

/// <summary>
/// The one place that knows which files can be queued, and that adds them, so the Add Map button, files
/// dropped on the window and files passed on the command line all follow the same rules.
/// </summary>
internal static class MapQueue
{
    public const string CompiledExtension = ".bsp";
    public const string DialogFilter = "Map Files (*.vmf;*.vmm;*.vmx;*.bsp)|*.vmf;*.vmm;*.vmx;*.bsp|All Files (*.*)|*.*";
    public static readonly IReadOnlyList<string> SourceExtensions = [".vmf", ".vmm", ".vmx"];

    public static bool IsSourceMap(string path) =>
        SourceExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static bool IsCompiledMap(string path) =>
        string.Equals(Path.GetExtension(path), CompiledExtension, StringComparison.OrdinalIgnoreCase);

    public static bool IsMapFile(string path) => IsSourceMap(path) || IsCompiledMap(path);

    /// <summary>
    /// Turns dropped files and folders into the map files they stand for. A file counts when it is a map.
    /// A folder stands for the map sources directly inside it, or for its compiled maps when it holds no
    /// sources, so dropping a map source folder does not also queue the compiled copies next to them.
    /// </summary>
    public static List<string> FindMaps(IEnumerable<string> paths)
    {
        var maps = new List<string>();
        foreach (string path in paths)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    var files = Directory.EnumerateFiles(path).Where(IsMapFile).OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToList();
                    var sources = files.Where(IsSourceMap).ToList();
                    maps.AddRange(sources.Count > 0 ? sources : files);
                }
                else if (IsMapFile(path) && File.Exists(path))
                {
                    maps.Add(path);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
            }
        }
        return maps.DistinctBy(FullPath, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The full form of a path, or the path as given when it cannot be resolved.</summary>
    private static string FullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return path;
        }
    }

    /// <summary>Whether a map file is already in the queue.</summary>
    public static bool IsQueued(string file) => FindQueued(FullPath(file)) != null;

    private static Map? FindQueued(string fullPath) =>
        CompilingManager.MapFiles.FirstOrDefault(map => string.Equals(FullPath(map.File), fullPath, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Adds map files to the end of the queue and saves the queue once. A map that is already queued is
    /// not added again. New maps get <paramref name="preferredPreset"/> when it applies to them, otherwise
    /// the first known preset that does, otherwise simply the first known preset.
    /// </summary>
    public static MapQueueResult Add(IEnumerable<string> files, Preset? preferredPreset)
    {
        var added = new List<Map>();
        Map? existing = null;
        int alreadyQueued = 0;
        PersistenceManager.SaveOnce(() =>
        {
            foreach (string file in files)
            {
                string fullPath = FullPath(file);
                Map? queued = FindQueued(fullPath);
                if (queued != null)
                {
                    existing ??= queued;
                    alreadyQueued++;
                    continue;
                }

                Preset? preset = preferredPreset != null && preferredPreset.IsValidMap(fullPath)
                    ? preferredPreset
                    : ConfigurationManager.KnownPresets.FirstOrDefault(known => known.IsValidMap(fullPath)) ?? ConfigurationManager.KnownPresets.FirstOrDefault();
                var map = new Map(fullPath, preset: preset);
                CompilingManager.MapFiles.Add(map);
                added.Add(map);
            }
        });
        return new MapQueueResult(added, alreadyQueued, added.LastOrDefault() ?? existing);
    }
}
