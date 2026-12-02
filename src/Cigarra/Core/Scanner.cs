using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cigarra.Core
{
  /// <summary>Finds .gha files under a set of roots. Read-only: never touches the disk.</summary>
  public static class Scanner
  {
    /// <param name="roots">Folders to scan. When a file is under several roots the first one wins,
    /// so pass the most specific roots first.</param>
    /// <param name="ghSearchedRoots">The folders the running Grasshopper actually loads from
    /// (Grasshopper.Folders.AssemblyFolders). Used to tell "disabled" from "not looked at by this Rhino".
    /// Null means "assume all are searched".</param>
    /// <param name="excludedFileNames">File names never listed (this plug-in itself).</param>
    public static List<GhaEntry> Scan(
      IEnumerable<SearchRoot> roots,
      IList<SearchRoot> ghSearchedRoots,
      ICollection<string> excludedFileNames,
      IList<string> managedNo6,
      Action<string> log = null)
    {
      var result = new List<GhaEntry>();
      var seen = new HashSet<string>(PathUtil.Comparer);
      var excluded = new HashSet<string>(excludedFileNames ?? Array.Empty<string>(), PathUtil.Comparer);

      foreach (var root in roots)
      {
        if (string.IsNullOrEmpty(root.Path) || !Directory.Exists(root.Path)) continue;
        foreach (var file in EnumerateGha(root.Path, root.Recursive, log))
        {
          var path = PathUtil.Normalize(file);
          if (excluded.Contains(Path.GetFileName(path))) continue;
          if (!seen.Add(path)) continue;

          var no6 = No6Manager.No6PathFor(path);
          var disabled = File.Exists(no6);
          var entry = new GhaEntry
          {
            Path = path,
            Source = root.Source,
            SourceLabel = root.Label,
            Disabled = disabled,
            No6Managed = disabled && No6Manager.IsManaged(no6, managedNo6),
            SearchedByThisRhino = ghSearchedRoots == null || ghSearchedRoots.Any(r => r.Covers(path)),
          };
          foreach (var ext in No6Manager.KnownExtensions)
            if (!string.Equals(ext, No6Manager.Extension, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.ChangeExtension(path, ext)))
              entry.DisabledInOtherRhinos.Add(No6Manager.RhinoNameForExtension(ext));
          result.Add(entry);
        }
      }

      result.Sort((a, b) =>
      {
        var c = string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
        return c != 0 ? c : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
      });
      return result;
    }

    /// <summary>Like Directory.GetFiles(..., AllDirectories) but survives folders we may not read.</summary>
    static IEnumerable<string> EnumerateGha(string folder, bool recursive, Action<string> log)
    {
      var pending = new Stack<string>();
      pending.Push(folder);
      while (pending.Count > 0)
      {
        var dir = pending.Pop();
        string[] files = null, dirs = null;
        try
        {
          files = Directory.GetFiles(dir, "*.gha");
          if (recursive) dirs = Directory.GetDirectories(dir);
        }
        catch (Exception ex)
        {
          log?.Invoke($"Cannot read {dir}: {ex.Message}");
        }

        if (files != null)
          foreach (var f in files)
            // "*.gha" also matches "*.gha_old" etc. on Windows (8.3 short names); filter exactly.
            if (f.EndsWith(".gha", StringComparison.OrdinalIgnoreCase))
              yield return f;

        if (dirs != null)
          foreach (var d in dirs)
          {
            // Do not follow junctions/symlinks: avoids loops.
            try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; }
            catch { continue; }
            pending.Push(d);
          }
      }
    }

    /// <summary>Copies the "disabled at startup" snapshot onto freshly scanned entries.</summary>
    public static void ApplyStartupSnapshot(IEnumerable<GhaEntry> entries, IDictionary<string, bool> snapshot)
    {
      if (snapshot == null) return;
      foreach (var e in entries)
        e.DisabledAtStartup = snapshot.TryGetValue(e.Path, out var d) ? d : (bool?)null;
    }

    public static Dictionary<string, bool> TakeSnapshot(IEnumerable<GhaEntry> entries)
    {
      var snap = new Dictionary<string, bool>(PathUtil.Comparer);
      foreach (var e in entries) snap[e.Path] = e.Disabled;
      return snap;
    }
  }
}
