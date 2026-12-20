using System;
using System.Collections.Generic;
using System.IO;

namespace Cigarra.Core
{
  /// <summary>Where a .gha was found.</summary>
  public enum PluginSource
  {
    /// <summary>%APPDATA%\Grasshopper\Libraries (and the legacy ...\Grasshopper\6\Libraries).</summary>
    Libraries,
    /// <summary>A Package Manager (yak) folder: %APPDATA%\McNeel\Rhinoceros\packages\&lt;ver&gt;.</summary>
    Package,
    /// <summary>A folder added with GrasshopperDeveloperSettings.</summary>
    DevFolder,
    /// <summary>Anything else Grasshopper loads from (RHI installers, .ghlink files, Rhino plug-in folders).</summary>
    Other,
    /// <summary>A folder of User Objects (.ghuser). Grasshopper always loads them: no marker file can skip them.</summary>
    UserObjects,
  }

  /// <summary>A folder that is scanned for .gha files.</summary>
  public sealed class SearchRoot
  {
    public SearchRoot(string path, bool recursive, PluginSource source, string label = null)
    {
      Path = PathUtil.Normalize(path);
      Recursive = recursive;
      Source = source;
      Label = label;
    }

    public string Path { get; }
    public bool Recursive { get; }
    public PluginSource Source { get; }
    /// <summary>Optional extra text for the "source" column, e.g. "R8" for the Rhino 8 package folder.</summary>
    public string Label { get; }

    /// <summary>True if <paramref name="file"/> lies in this root (directly, or in a subfolder when recursive).</summary>
    public bool Covers(string file)
    {
      var dir = System.IO.Path.GetDirectoryName(PathUtil.Normalize(file));
      if (dir == null) return false;
      if (PathUtil.SameFolder(dir, Path)) return true;
      return Recursive && PathUtil.IsUnder(dir, Path);
    }

    public override string ToString() => $"{Source}: {Path}{(Recursive ? " (+subfolders)" : "")}";
  }

  /// <summary>A Grasshopper component contributed by a loaded library.</summary>
  public sealed class ComponentInfo
  {
    public string Name { get; set; }
    public string Tab { get; set; }
    public string Panel { get; set; }
  }

  /// <summary>One .gha file on disk, plus what we know about it in this Rhino session.</summary>
  public sealed class GhaEntry
  {
    public string Path { get; set; }
    public string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>Name used by profiles: file name without extension, case-insensitive.
    /// It survives package updates, which change the version folder but not the file name.</summary>
    public string Key => PathUtil.KeyFor(Path);

    public string No6Path => No6Manager.No6PathFor(Path);

    public PluginSource Source { get; set; }
    public string SourceLabel { get; set; }

    /// <summary>A .no6 file exists next to the .gha, so Grasshopper will skip it at the next start.</summary>
    public bool Disabled { get; set; }

    /// <summary>The .no6 file was created by this plug-in (otherwise it came from Grasshopper itself or another tool).</summary>
    public bool No6Managed { get; set; }

    /// <summary>For package files: &lt;packages&gt;\&lt;package&gt;\&lt;version&gt; (shared by its net48/net7.0/net8.0 copies).</summary>
    public string PackageVersionFolder { get; set; }

    /// <summary>For the running Rhino's packages with a manifest.txt: whether this is the active version.</summary>
    public bool? IsActivePackageVersion { get; set; }

    /// <summary>Grasshopper loaded this file in this session, but it is not in any folder Cigarra scans
    /// (for example a plug-in registered by an installer or loaded by another plug-in).</summary>
    public bool LoadedFromElsewhere { get; set; }

    /// <summary>This row is a group of User Objects (.ghuser), shown for information only: it cannot be disabled.</summary>
    public bool IsUserObjects { get; set; }

    /// <summary>For a User Objects row: its .ghuser files. For a package .gha: the .ghuser files in the same package
    /// version folder, which Grasshopper loads even when the .gha is disabled.</summary>
    public List<string> UserObjectFiles { get; } = new List<string>();

    /// <summary>Other files this Rhino will also load with the same assembly name (duplicate installs).</summary>
    public List<string> DuplicateOf { get; } = new List<string>();

    /// <summary>Other Rhino versions with a marker next to this .gha, e.g. "Rhino 6/7" for a .no6 seen from Rhino 8.</summary>
    public List<string> DisabledInOtherRhinos { get; } = new List<string>();

    /// <summary>State of the .no6 when Grasshopper started (null if the file did not exist at startup).</summary>
    public bool? DisabledAtStartup { get; set; }

    /// <summary>Grasshopper, in the Rhino version that is running, looks for .gha files in this file's folder.</summary>
    public bool SearchedByThisRhino { get; set; } = true;

    // ---- Filled from Instances.ComponentServer (only for loaded libraries) ----
    public bool Loaded { get; set; }
    public string LibraryName { get; set; }
    public string Version { get; set; }
    public string Author { get; set; }
    public List<ComponentInfo> Components { get; } = new List<ComponentInfo>();
    public SortedSet<string> Tabs { get; } = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

    public string DisplayName =>
      string.IsNullOrWhiteSpace(LibraryName) ? System.IO.Path.GetFileNameWithoutExtension(Path) : LibraryName;

    /// <summary>The state on disk differs from the state Grasshopper started with: a restart is needed.</summary>
    public bool PendingRestart =>
      SearchedByThisRhino && DisabledAtStartup.HasValue && DisabledAtStartup.Value != Disabled;

    public string SearchText =>
      string.Join("\n", new[] { DisplayName, FileName, Path, SourceLabel, Version, Author, string.Join("\n", Tabs), string.Join("\n", DisabledInOtherRhinos),
        string.Join("\n", UserObjectFiles.ConvertAll(System.IO.Path.GetFileNameWithoutExtension)) })
      + "\n" + string.Join("\n", Components.ConvertAll(c => c.Name + "\t" + c.Panel));
  }

  public static class PathUtil
  {
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    public static string Normalize(string path)
    {
      if (string.IsNullOrWhiteSpace(path)) return path;
      try { path = System.IO.Path.GetFullPath(path); } catch { /* keep as is */ }
      return path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
    }

    public static bool SameFolder(string a, string b) => Comparer.Equals(Normalize(a), Normalize(b));

    public static bool IsUnder(string path, string folder)
    {
      var p = Normalize(path);
      var f = Normalize(folder) + System.IO.Path.DirectorySeparatorChar;
      return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    public static string KeyFor(string ghaPath) =>
      System.IO.Path.GetFileNameWithoutExtension(ghaPath ?? "").ToLowerInvariant();
  }
}
