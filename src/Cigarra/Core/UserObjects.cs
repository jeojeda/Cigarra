using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cigarra.Core
{
  /// <summary>
  /// User Objects (.ghuser): Grasshopper loads every one under its user object folders (the default
  /// %APPDATA%\Grasshopper\UserObjects and the active package version folders), with no marker check.
  /// Cigarra lists them so the tabs they add are explained, but never changes them.
  /// </summary>
  public static class UserObjects
  {
    /// <summary>One row per group: the default folder is split by its first-level subfolders, every other folder
    /// (a package version folder) is one group. Read-only.</summary>
    public static List<GhaEntry> Scan(string defaultFolder, IEnumerable<string> folders, Action<string> log = null)
    {
      var groups = new Dictionary<string, GhaEntry>(PathUtil.Comparer);
      var seen = new HashSet<string>(PathUtil.Comparer);
      foreach (var raw in folders ?? Enumerable.Empty<string>())
      {
        var folder = PathUtil.Normalize(raw);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
        bool isDefault = !string.IsNullOrEmpty(defaultFolder) && PathUtil.SameFolder(folder, defaultFolder);
        string[] files;
        try { files = Directory.GetFiles(folder, "*.ghuser", SearchOption.AllDirectories); }
        catch (Exception ex) { log?.Invoke("cannot read " + folder + ": " + ex.Message); continue; }

        foreach (var f in files)
        {
          var path = PathUtil.Normalize(f);
          if (!seen.Add(path)) continue;
          var key = isDefault ? FirstLevel(folder, path) : folder;
          if (!groups.TryGetValue(key, out var g))
            groups[key] = g = NewGroup(key, isDefault, folder);
          g.UserObjectFiles.Add(path);
        }
      }
      var list = groups.Values.ToList();
      foreach (var g in list) g.UserObjectFiles.Sort(PathUtil.Comparer);
      list.Sort((a, b) => PathUtil.Comparer.Compare(a.Path, b.Path));
      return list;
    }

    /// <summary>Gives each package .gha the .ghuser files of its package version, which keep loading when it is disabled.</summary>
    public static void Link(IEnumerable<GhaEntry> plugins, IEnumerable<GhaEntry> groups)
    {
      var g = groups.ToList();
      foreach (var e in plugins)
      {
        if (string.IsNullOrEmpty(e.PackageVersionFolder)) continue;
        foreach (var grp in g)
          if (PathUtil.SameFolder(grp.Path, e.PackageVersionFolder) || PathUtil.IsUnder(grp.Path, e.PackageVersionFolder) ||
              PathUtil.IsUnder(e.PackageVersionFolder, grp.Path))
            e.UserObjectFiles.AddRange(grp.UserObjectFiles.Where(f => !e.UserObjectFiles.Contains(f, PathUtil.Comparer)));
      }
    }

    static string FirstLevel(string root, string file)
    {
      var rel = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
      int i = rel.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
      return i < 0 ? root : Path.Combine(root, rel.Substring(0, i));
    }

    static GhaEntry NewGroup(string key, bool isDefault, string root)
    {
      string name, version = null;
      if (isDefault)
        name = PathUtil.SameFolder(key, root) ? "User Objects" : "User Objects\\" + Path.GetFileName(key);
      else
      {
        // packages\<rhino>\<package>\<version>[\<framework>]
        var dir = key;
        if (Path.GetFileName(dir).StartsWith("net", StringComparison.OrdinalIgnoreCase)) dir = Path.GetDirectoryName(dir) ?? dir;
        version = Path.GetFileName(dir);
        name = Path.GetFileName(Path.GetDirectoryName(dir) ?? dir) ?? key;
      }
      return new GhaEntry
      {
        Path = key,
        IsUserObjects = true,
        Source = PluginSource.UserObjects,
        LibraryName = name,
        Version = version,
        DisabledAtStartup = false,
        SearchedByThisRhino = true,
      };
    }
  }
}
