using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grasshopper;
using Grasshopper.Kernel;
using Cigarra.Core;

namespace Cigarra.Gh
{
  /// <summary>Process-wide state: settings, the startup snapshot and the glue to the Grasshopper API.</summary>
  internal static class Session
  {
    public static string SettingsFolder =>
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cigarra");

    public static SettingsStore Store { get; private set; }
    public static SettingsData Settings { get; private set; }
    public static No6Manager Manager { get; private set; }

    /// <summary>.no6 state of every .gha when Grasshopper started (Grasshopper had just decided what to load).</summary>
    public static Dictionary<string, bool> StartupSnapshot { get; private set; }

    /// <summary>Package files re-disabled in this session because a disabled package was updated.</summary>
    public static List<GhaEntry> Reapplied { get; } = new List<GhaEntry>();

    /// <summary>File names of this plug-in, never listed so it cannot disable itself. Assembly.Location is
    /// empty when Grasshopper loads .gha files as COFF byte arrays, hence the fixed name as well.</summary>
    public static string[] OwnFileNames
    {
      get
      {
        string loc = null;
        try { loc = Path.GetFileName(typeof(Session).Assembly.Location); } catch { }
        return string.IsNullOrEmpty(loc) ? new[] { "Cigarra.gha" } : new[] { "Cigarra.gha", loc };
      }
    }

    static bool _initialized;

    /// <summary>Called from PriorityLoad, i.e. right after Grasshopper built its list of files to load.</summary>
    public static void Initialize()
    {
      if (_initialized) return;
      var clock = System.Diagnostics.Stopwatch.StartNew();

      // Grasshopper skips "<name>.no6" in Rhino 7 and 8.0-8.7, and "<name>.no8" from Rhino 8.8, the version that
      // added GH_ComponentServer.NoLoadExtension. Test for that property rather than guessing from the version.
      bool perVersion = typeof(GH_ComponentServer).GetProperty("NoLoadExtension",
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) != null;
      No6Manager.Extension = No6Manager.ExtensionForRhino(Rhino.RhinoApp.ExeVersion, perVersion);

      Store = new SettingsStore(Path.Combine(SettingsFolder, "settings.json"));
      Settings = Store.Load();
      Manager = new No6Manager(Settings);

      var entries = ScanDisk();
      StartupSnapshot = Scanner.TakeSnapshot(entries);

      Manager.PruneRegistry();
      ReapplyNow(entries);
      _initialized = true;
      SaveSettings();
      // Startup cost of Cigarra itself, to tell it apart from the plug-ins Grasshopper loads afterwards.
      Rhino.RhinoApp.WriteLine($"Cigarra: checked {entries.Count} plug-ins in {clock.ElapsedMilliseconds} ms.");

      // The Package Manager may update a package during the session (it did with automatic updates). Catch it
      // when Rhino closes, so the new version is already disabled at the next start.
      Rhino.RhinoApp.Closing += (s, a) => { try { ReapplyNow(); } catch { } };
    }

    /// <summary>
    /// Re-creates the marker of packages the user disabled here and that the Package Manager has updated
    /// (the new version folder comes without it). Runs at startup, when the window is opened or refreshed, and
    /// when Rhino closes.
    /// </summary>
    public static List<GhaEntry> ReapplyNow(List<GhaEntry> entries = null)
    {
      if (Settings == null || !Settings.KeepPackagesDisabledAfterUpdate) return new List<GhaEntry>();
      var done = Manager.ReapplyAfterPackageUpdates(entries ?? ScanDisk());
      if (done.Count > 0)
      {
        Reapplied.AddRange(done);
        Rhino.RhinoApp.WriteLine("Cigarra: " + UI.S.Reapplied(done.Count,
          string.Join("", done.Select(e => "  " + e.Path + "\n"))).Replace("\n", " "));
        SaveSettings();
      }
      return done;
    }

    public static void EnsureInitialized()
    {
      if (!_initialized) Initialize();
    }

    public static void SaveSettings()
    {
      try { Store.Save(Settings); }
      catch (Exception ex) { Rhino.RhinoApp.WriteLine("Cigarra: cannot save settings: " + ex.Message); }
    }

    // ------------------------------------------------------------------ folders

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static string LibrariesFolder => Path.Combine(AppData, "Grasshopper", "Libraries");

    static string PackagesFolder(string version) => Path.Combine(AppData, "McNeel", "Rhinoceros", "packages", version);

    static bool IsPackagePath(string path) =>
      path.IndexOf(Path.DirectorySeparatorChar + "packages" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 &&
      path.IndexOf("Rhinoceros", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>The folders Grasshopper loads .gha files from in this Rhino (minus its own Components folder).</summary>
    static List<SearchRoot> GrasshopperFolders()
    {
      var list = new List<SearchRoot>();
      foreach (var f in Folders.AssemblyFolders)
      {
        if (f.Type == GH_PluginFolderType.Core || string.IsNullOrEmpty(f.Folder)) continue;
        var recursive = f.SearchOption == SearchOption.AllDirectories;
        PluginSource source;
        switch (f.Type)
        {
          case GH_PluginFolderType.Default: source = PluginSource.Libraries; break;
          case GH_PluginFolderType.UserFolder: source = PluginSource.DevFolder; break;
          default: source = IsPackagePath(f.Folder) ? PluginSource.Package : PluginSource.Other; break;
        }
        list.Add(new SearchRoot(f.Folder, recursive, source));
      }
      return list;
    }

    /// <summary>All folders we list, most specific first (a file under several roots takes the first).</summary>
    static List<SearchRoot> RootsToScan(List<SearchRoot> ghFolders)
    {
      var roots = new List<SearchRoot>();

      // 1. GrasshopperDeveloperSettings folders, read from the Grasshopper API.
      foreach (var f in Folders.CustomAssemblyFolders)
        roots.Add(new SearchRoot(f, true, PluginSource.DevFolder));

      // 2. Package Manager folders of Rhino 7, 8 and 9, including inactive versions and the other Rhinos' packages.
      foreach (var v in PackageVersions)
        roots.Add(new SearchRoot(PackagesFolder(v + ".0"), true, PluginSource.Package, "R" + v));

      // 3. Libraries (and the legacy Grasshopper 6 Libraries folder Grasshopper still reads).
      roots.Add(new SearchRoot(LibrariesFolder, true, PluginSource.Libraries));
      roots.Add(new SearchRoot(Path.Combine(AppData, "Grasshopper", "6", "Libraries"), true, PluginSource.Libraries, "GH6"));

      // 4. Anything else Grasshopper loads from (installers, .ghlink, other package locations).
      roots.AddRange(ghFolders.Where(f => f.Source == PluginSource.Other || f.Source == PluginSource.Package));
      return roots;
    }

    static readonly int[] PackageVersions = { 7, 8, 9 };

    static PackageContext PackageContext => new PackageContext
    {
      ActivePackagesRoot = PackagesFolder(Rhino.RhinoApp.ExeVersion + ".0"),
      CoreRuntime = Environment.Version.Major >= 5,   // .NET Framework reports 4.0.30319
      CoreMajor = Environment.Version.Major,
    };

    static List<GhaEntry> ScanDisk()
    {
      var gh = GrasshopperFolders();
      var entries = Scanner.Scan(RootsToScan(gh), gh, OwnFileNames, Settings.ManagedNo6,
        msg => Rhino.RhinoApp.WriteLine("Cigarra: " + msg));
      PackageLayout.Resolve(entries, PackageVersions.Select(v => PackagesFolder(v + ".0")), PackageContext);
      return entries;
    }

    /// <summary>Scans the disk and adds what Grasshopper loaded in this session.</summary>
    public static List<GhaEntry> Scan()
    {
      EnsureInitialized();
      ReapplyNow();
      var entries = ScanDisk();
      Scanner.ApplyStartupSnapshot(entries, StartupSnapshot);
      AddLoadedInfo(entries);
      Duplicates.Mark(entries);
      return entries;
    }

    static void AddLoadedInfo(List<GhaEntry> entries)
    {
      var server = Instances.ComponentServer;
      if (server == null) return;

      var byPath = new Dictionary<string, GH_AssemblyInfo>(PathUtil.Comparer);
      foreach (var lib in server.Libraries)
      {
        try
        {
          if (lib == null || lib.IsCoreLibrary || string.IsNullOrEmpty(lib.Location)) continue;
          byPath[PathUtil.Normalize(lib.Location)] = lib;
        }
        catch { /* a third-party GH_AssemblyInfo that throws must not break the list */ }
      }

      var proxiesByLibrary = new Dictionary<Guid, List<IGH_ObjectProxy>>();
      foreach (var proxy in server.ObjectProxies)
      {
        try
        {
          if (proxy == null || proxy.Obsolete) continue;
          if (!proxiesByLibrary.TryGetValue(proxy.LibraryGuid, out var l))
            proxiesByLibrary[proxy.LibraryGuid] = l = new List<IGH_ObjectProxy>();
          l.Add(proxy);
        }
        catch { }
      }

      // Libraries Grasshopper loaded from a folder Cigarra does not scan: list them too, so that no tab is left
      // unexplained (Rhino's own plug-ins, such as Kangaroo2, are skipped).
      var known = new HashSet<string>(entries.Select(x => x.Path), PathUtil.Comparer);
      foreach (var kv in byPath)
      {
        if (known.Contains(kv.Key) || IsRhinoOwn(kv.Key) ||
            OwnFileNames.Contains(Path.GetFileName(kv.Key), PathUtil.Comparer)) continue;   // never list Cigarra itself
        bool disabled = File.Exists(No6Manager.No6PathFor(kv.Key));
        entries.Add(new GhaEntry
        {
          Path = kv.Key,
          Source = PluginSource.Other,
          SourceLabel = UI.S.ElsewhereLabel,
          LoadedFromElsewhere = true,
          Disabled = disabled,
          No6Managed = disabled && No6Manager.IsManaged(No6Manager.No6PathFor(kv.Key), Settings.ManagedNo6),
          DisabledAtStartup = false,   // it is loaded, so it was not disabled when Grasshopper started
          SearchedByThisRhino = true,
        });
      }
      entries.Sort((a, b) =>
      {
        var c = string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
        return c != 0 ? c : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
      });

      foreach (var e in entries)
      {
        if (!byPath.TryGetValue(e.Path, out var lib)) continue;
        e.Loaded = true;
        try { e.LibraryName = lib.Name; } catch { }
        try { e.Version = lib.Version; } catch { }
        try { e.Author = lib.AuthorName; } catch { }

        Guid id;
        try { id = lib.Id; } catch { continue; }
        if (!proxiesByLibrary.TryGetValue(id, out var proxies)) continue;
        foreach (var p in proxies)
        {
          try
          {
            var c = new ComponentInfo { Name = p.Desc.Name, Tab = p.Desc.Category, Panel = p.Desc.SubCategory };
            e.Components.Add(c);
            if (!string.IsNullOrWhiteSpace(c.Tab)) e.Tabs.Add(c.Tab);
          }
          catch { }
        }
        SortComponents(e.Components);
      }
    }

    /// <summary>
    /// User Objects (.ghuser) Grasshopper loads from its user object folders, grouped, with the components they
    /// added in this session. Package .gha entries get the .ghuser of their package (shown as a warning).
    /// </summary>
    public static List<GhaEntry> ScanUserObjects(List<GhaEntry> plugins)
    {
      List<GhaEntry> groups;
      try
      {
        groups = UserObjects.Scan(Folders.DefaultUserObjectFolder, Folders.UserObjectFolders,
          msg => Rhino.RhinoApp.WriteLine("Cigarra: " + msg));
      }
      catch (Exception ex)
      {
        Rhino.RhinoApp.WriteLine("Cigarra: cannot list User Objects: " + ex.Message);
        return new List<GhaEntry>();
      }
      UserObjects.Link(plugins, groups);

      var server = Instances.ComponentServer;
      if (server == null) return groups;
      var byFile = new Dictionary<string, IGH_ObjectProxy>(PathUtil.Comparer);
      foreach (var proxy in server.ObjectProxies)
      {
        try
        {
          if (proxy != null && proxy.Kind == GH_ObjectType.UserObject && !string.IsNullOrEmpty(proxy.Location))
            byFile[PathUtil.Normalize(proxy.Location)] = proxy;
        }
        catch { }
      }
      foreach (var g in groups)
      {
        foreach (var f in g.UserObjectFiles)
        {
          if (!byFile.TryGetValue(f, out var p)) continue;
          g.Loaded = true;
          try
          {
            g.Components.Add(new ComponentInfo { Name = p.Desc.Name, Tab = p.Desc.Category, Panel = p.Desc.SubCategory });
            if (!string.IsNullOrWhiteSpace(p.Desc.Category)) g.Tabs.Add(p.Desc.Category);
          }
          catch { }
        }
        SortComponents(g.Components);
      }
      return groups;
    }

    static void SortComponents(List<ComponentInfo> list) => list.Sort((a, b) =>
    {
      int r = string.Compare(a.Tab, b.Tab, StringComparison.CurrentCultureIgnoreCase);
      if (r == 0) r = string.Compare(a.Panel, b.Panel, StringComparison.CurrentCultureIgnoreCase);
      return r != 0 ? r : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
    });

    /// <summary>Files installed with Rhino itself (Grasshopper's Components folder, Kangaroo2...).</summary>
    static bool IsRhinoOwn(string path)
    {
      try
      {
        var system = Path.GetDirectoryName(typeof(Rhino.RhinoApp).Assembly.Location);   // ...\Rhino 8\System
        var install = Path.GetDirectoryName(system);
        if (!string.IsNullOrEmpty(install) && PathUtil.IsUnder(path, install)) return true;
        var gh = Folders.PluginFolder;
        if (!string.IsNullOrEmpty(gh) && PathUtil.IsUnder(path, gh)) return true;
      }
      catch { }
      return false;
    }

    public static int PendingCount() => Scan().Count(e => e.PendingRestart);
  }
}
