using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Cigarra.Core
{
  /// <summary>What the running Rhino needs to know to tell which package files it will load.</summary>
  public sealed class PackageContext
  {
    /// <summary>Package Manager folder of the running Rhino, e.g. %APPDATA%\McNeel\Rhinoceros\packages\8.0.</summary>
    public string ActivePackagesRoot { get; set; }

    /// <summary>True when Rhino runs on .NET Core / .NET 5+ (Rhino 8 default), false on .NET Framework.</summary>
    public bool CoreRuntime { get; set; }

    /// <summary>Major version of the .NET runtime when <see cref="CoreRuntime"/> (e.g. 8).</summary>
    public int CoreMajor { get; set; }
  }

  /// <summary>
  /// Layout used by the Package Manager:
  ///   packages\&lt;rhino&gt;\&lt;package&gt;\manifest.txt            (Rhino 8: the active version, e.g. "2.2.0.0")
  ///   packages\&lt;rhino&gt;\&lt;package&gt;\&lt;version&gt;\x.gha
  ///   packages\&lt;rhino&gt;\&lt;package&gt;\&lt;version&gt;\net48\x.gha     (multi-target packages, one folder per framework)
  /// </summary>
  public static class PackageLayout
  {
    /// <summary>Splits a .gha path under a packages root. Returns false if it is not &lt;package&gt;\&lt;version&gt;\...</summary>
    public static bool TryParse(string packagesRoot, string ghaPath, out string packageDir, out string version, out string framework)
    {
      packageDir = version = framework = null;
      var root = PathUtil.Normalize(packagesRoot);
      var path = PathUtil.Normalize(ghaPath);
      if (!PathUtil.IsUnder(path, root)) return false;
      var rel = path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
      var parts = rel.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
      if (parts.Length < 3) return false;              // <package>\<version>\x.gha at least
      packageDir = Path.Combine(root, parts[0]);
      version = parts[1];
      framework = parts.Length >= 4 ? parts[2] : null; // <package>\<version>\<framework>\x.gha
      return true;
    }

    /// <summary>Active version written by the Package Manager in &lt;package&gt;\manifest.txt; null if unknown.</summary>
    public static string ReadActiveVersion(string packageDir)
    {
      try
      {
        var file = Path.Combine(packageDir, "manifest.txt");
        if (!File.Exists(file)) return null;
        foreach (var line in File.ReadAllLines(file))
          if (!string.IsNullOrWhiteSpace(line)) return line.Trim();
      }
      catch { }
      return null;
    }

    /// <summary>How well a framework folder suits the running .NET; -1 = cannot be loaded, higher = preferred.</summary>
    public static int FrameworkRank(string framework, bool coreRuntime, int coreMajor)
    {
      if (string.IsNullOrEmpty(framework)) return 0;                  // .gha directly in the version folder
      var f = framework.ToLowerInvariant();
      if (f.StartsWith("net4") || f.StartsWith("netstandard")) return 1; // .NET Framework builds load everywhere
      if (f.StartsWith("net") && f.Length > 3 && char.IsDigit(f[3]))
      {
        var digits = new string(f.Substring(3).TakeWhile(char.IsDigit).ToArray());
        if (int.TryParse(digits, out var major) && major >= 5)
          return coreRuntime && major <= coreMajor ? 10 + major : -1;
      }
      return 0;
    }

    /// <summary>
    /// Fills PackageVersionFolder for package files and, for the running Rhino's packages, decides which copy
    /// Grasshopper loads at the next start: the active version (manifest.txt) and the framework folder that suits
    /// the runtime. This is also right when the Package Manager updated a package during the session, which
    /// Grasshopper's own folder list only reflects after a restart. Files whose package has no manifest are left as
    /// they were (decided by Grasshopper's folder list).
    /// </summary>
    public static void Resolve(IList<GhaEntry> entries, IEnumerable<string> packagesRoots, PackageContext ctx)
    {
      var roots = packagesRoots.Where(r => !string.IsNullOrEmpty(r)).Select(PathUtil.Normalize).ToList();
      var active = ctx?.ActivePackagesRoot == null ? null : PathUtil.Normalize(ctx.ActivePackagesRoot);
      var manifest = new Dictionary<string, string>(PathUtil.Comparer);
      var activeCopies = new List<(GhaEntry e, string pkg, int rank)>();

      foreach (var e in entries)
      {
        if (e.Source != PluginSource.Package) continue;
        foreach (var root in roots)
        {
          if (!TryParse(root, e.Path, out var pkg, out var version, out var fw)) continue;
          e.PackageVersionFolder = Path.Combine(pkg, version);
          if (active != null && PathUtil.Comparer.Equals(root, active))
          {
            if (!manifest.TryGetValue(pkg, out var activeVersion))
              manifest[pkg] = activeVersion = ReadActiveVersion(pkg);
            if (activeVersion != null)
            {
              e.IsActivePackageVersion = string.Equals(version, activeVersion, StringComparison.OrdinalIgnoreCase);
              if (e.IsActivePackageVersion == true)
                activeCopies.Add((e, pkg, FrameworkRank(fw, ctx.CoreRuntime, ctx.CoreMajor)));
              else
                e.SearchedByThisRhino = false; // an old version: removed by the Package Manager, never loaded
            }
          }
          break;
        }
      }

      // Among the copies of the active version, only the best framework folder is loaded.
      foreach (var g in activeCopies.GroupBy(c => c.pkg + "|" + c.e.Key, StringComparer.OrdinalIgnoreCase))
      {
        int best = g.Max(c => c.rank);
        foreach (var c in g) c.e.SearchedByThisRhino = c.rank >= 0 && c.rank == best;
      }
    }

    /// <summary>
    /// Adds the sibling copies of a package (same file name, same version, other framework folder: net48, net7.0,
    /// net8.0...) to a plan, with the same wanted state. Otherwise switching Rhino 8 to .NET Framework
    /// (SetDotNetRuntime) would load the net48 copy of a plug-in you disabled.
    /// </summary>
    public static List<KeyValuePair<GhaEntry, bool>> WithSiblings(IEnumerable<KeyValuePair<GhaEntry, bool>> plan, IEnumerable<GhaEntry> all)
    {
      var result = plan.ToList();
      var inPlan = new HashSet<string>(result.Select(p => p.Key.Path), PathUtil.Comparer);
      var allList = all.ToList();
      foreach (var p in result.ToList())
      {
        var e = p.Key;
        if (e.PackageVersionFolder == null) continue;
        foreach (var s in allList)
          if (!ReferenceEquals(s, e) && s.PackageVersionFolder != null &&
              PathUtil.Comparer.Equals(s.PackageVersionFolder, e.PackageVersionFolder) &&
              PathUtil.Comparer.Equals(s.Key, e.Key) && inPlan.Add(s.Path))
            result.Add(new KeyValuePair<GhaEntry, bool>(s, p.Value));
      }
      return result;
    }
  }

  /// <summary>Finds the same plug-in installed more than once (e.g. in Libraries and as a package), which makes
  /// Grasshopper show "component ID conflict" at startup.</summary>
  public static class Duplicates
  {
    /// <summary>Marks entries that this Rhino will load and that share their assembly name with another one.
    /// Reads only the assembly metadata (AssemblyName.GetAssemblyName), nothing is loaded.</summary>
    public static void Mark(IList<GhaEntry> entries)
    {
      foreach (var e in entries) e.DuplicateOf.Clear();
      var candidates = new List<(GhaEntry e, string name)>();
      foreach (var e in entries)
      {
        if (!e.SearchedByThisRhino || e.Disabled) continue;
        string name = null;
        try { name = AssemblyName.GetAssemblyName(e.Path).Name; } catch { }
        if (!string.IsNullOrEmpty(name)) candidates.Add((e, name));
      }
      foreach (var g in candidates.GroupBy(c => c.name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        foreach (var c in g)
          c.e.DuplicateOf.AddRange(g.Where(o => !ReferenceEquals(o.e, c.e)).Select(o => o.e.Path));
    }
  }
}
