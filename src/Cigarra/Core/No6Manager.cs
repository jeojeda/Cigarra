using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cigarra.Core
{
  public enum ChangeStatus
  {
    /// <summary>Already in the requested state.</summary>
    NoChange,
    /// <summary>A .no6 was created or deleted.</summary>
    Changed,
    /// <summary>Enabling needs to delete a .no6 that this plug-in did not create; the caller must confirm.</summary>
    NeedsForeignConfirmation,
    /// <summary>Disk error (read-only folder, permissions, ...).</summary>
    Failed,
  }

  public sealed class ChangeResult
  {
    public ChangeResult(GhaEntry entry, ChangeStatus status, string error = null)
    {
      Entry = entry; Status = status; Error = error;
    }
    public GhaEntry Entry { get; }
    public ChangeStatus Status { get; }
    public string Error { get; }
  }

  /// <summary>
  /// The only class that writes to the plug-in folders. It creates and deletes "&lt;name&gt;.noN" files and
  /// nothing else: it never moves, renames or deletes a .gha.
  /// Grasshopper's rule (GH_ComponentServer.ExternalFiles) only checks that the file exists:
  ///   Grasshopper in Rhino 7:  Path.ChangeExtension(gha, ".no6")
  ///   Grasshopper in Rhino 8+: Path.ChangeExtension(gha, ".no" + RhinoApp.ExeVersion)  (".no8"),
  ///                            or ".no8-&lt;scheme&gt;" for a single Rhino scheme.
  /// So each Rhino version has its own marker, even for a shared folder such as Libraries.
  /// Historical names (No6Manager, "no6") are kept in the code; they mean "the marker file".
  /// </summary>
  public sealed class No6Manager
  {
    /// <summary>First line of every .no6 this plug-in writes. Lets us recognise our files even if the
    /// settings JSON is lost.</summary>
    public const string Marker = "Cigarra:";

    readonly SettingsData _settings;

    public No6Manager(SettingsData settings)
    {
      _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>Marker extension used by the running Rhino. Set once at startup (see <see cref="ExtensionForRhino"/>).</summary>
    public static string Extension { get; set; } = ".no6";

    /// <summary>
    /// Grasshopper in Rhino 6, 7 and 8.0–8.7 checks ".no6". From Rhino 8.8 it checks ".no" + Rhino major version
    /// (".no8"); that version introduced GH_ComponentServer.NoLoadExtension, so its presence is the reliable test
    /// (<paramref name="perVersionMarkers"/>). Verified by decompiling Grasshopper 8.0, 8.5–8.10, 8.15, 8.25, 8.30, 8.36.
    /// </summary>
    public static string ExtensionForRhino(int exeVersion, bool perVersionMarkers = true) =>
      exeVersion <= 7 || !perVersionMarkers ? ".no6" : ".no" + exeVersion;

    /// <summary>Markers of every Rhino version we know about, to show "disabled in another Rhino".</summary>
    public static readonly string[] KnownExtensions = { ".no6", ".no8", ".no9", ".no10" };

    public static string RhinoNameForExtension(string ext) =>
      ext == ".no6" ? "Rhino 7" : "Rhino " + ext.Substring(3);

    public static string No6PathFor(string ghaPath) => Path.ChangeExtension(ghaPath, Extension);

    /// <summary>Desired-disabled keys are stored per Rhino version: ".no8|kiwi". Old keys without a prefix were
    /// written by Cigarra 1.0.0/1.0.1 and are treated as ".no6".</summary>
    static string DesiredKey(string key) => Extension + "|" + key;

    bool IsDesired(string key) =>
      _settings.DesiredDisabled.Any(k => PathUtil.Comparer.Equals(k, DesiredKey(key)) ||
                                         (Extension == ".no6" && PathUtil.Comparer.Equals(k, key)));

    public static bool IsManaged(string no6Path, IEnumerable<string> registry)
    {
      if (registry != null && registry.Contains(no6Path, PathUtil.Comparer)) return true;
      try
      {
        using (var r = new StreamReader(no6Path))
        {
          var buffer = new char[Marker.Length];
          var n = r.ReadBlock(buffer, 0, buffer.Length);
          return n == Marker.Length && new string(buffer) == Marker;
        }
      }
      catch { return false; }
    }

    /// <summary>Enables (deletes the .no6) or disables (creates the .no6) one plug-in.</summary>
    /// <param name="allowForeign">Allow deleting a .no6 that was not created by this plug-in
    /// (e.g. one written by Grasshopper's "do not load" dialog or GrasshopperIgnorePlugin).</param>
    public ChangeResult SetEnabled(GhaEntry entry, bool enabled, bool allowForeign)
    {
      var gha = entry.Path;
      var no6 = No6PathFor(gha);

      // Defensive checks: we only ever operate on "<x>.noN" right next to an existing "<x>.gha".
      if (!gha.EndsWith(".gha", StringComparison.OrdinalIgnoreCase) ||
          !no6.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ||
          !PathUtil.SameFolder(Path.GetDirectoryName(gha), Path.GetDirectoryName(no6)))
        return new ChangeResult(entry, ChangeStatus.Failed, "Unexpected path: " + gha);

      try
      {
        var exists = File.Exists(no6);
        if (enabled)
        {
          if (exists && !IsManaged(no6, _settings.ManagedNo6) && !allowForeign)
            return new ChangeResult(entry, ChangeStatus.NeedsForeignConfirmation);

          _settings.DesiredDisabled.RemoveAll(k => PathUtil.Comparer.Equals(k, DesiredKey(entry.Key)) ||
                                                  (Extension == ".no6" && PathUtil.Comparer.Equals(k, entry.Key)));
          if (!exists) return Done(entry, ChangeStatus.NoChange, disabled: false, managed: false);

          File.Delete(no6);
          _settings.ManagedNo6.RemoveAll(p => PathUtil.Comparer.Equals(p, no6));
          return Done(entry, ChangeStatus.Changed, disabled: false, managed: false);
        }
        else
        {
          if (!_settings.DesiredDisabled.Contains(DesiredKey(entry.Key), PathUtil.Comparer))
            _settings.DesiredDisabled.Add(DesiredKey(entry.Key));
          if (exists) return Done(entry, ChangeStatus.NoChange, disabled: true, managed: IsManaged(no6, _settings.ManagedNo6));

          if (!File.Exists(gha))
            return new ChangeResult(entry, ChangeStatus.Failed, "File not found: " + gha);

          File.WriteAllText(no6,
            Marker + " Grasshopper will not load \"" + Path.GetFileName(gha) + "\" while this file exists.\r\n" +
            "Created " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ". Delete this file, or use the Cigarra menu " +
            "in Grasshopper, to load it again after restarting Rhino.\r\n");
          if (!_settings.ManagedNo6.Contains(no6, PathUtil.Comparer)) _settings.ManagedNo6.Add(no6);
          return Done(entry, ChangeStatus.Changed, disabled: true, managed: true);
        }
      }
      catch (Exception ex)
      {
        return new ChangeResult(entry, ChangeStatus.Failed, ex.Message);
      }
    }

    static ChangeResult Done(GhaEntry e, ChangeStatus s, bool disabled, bool managed)
    {
      e.Disabled = disabled;
      e.No6Managed = managed;
      return new ChangeResult(e, s);
    }

    /// <summary>
    /// Applies a desired state to many entries. Entries whose .no6 is foreign are collected first, so the
    /// UI can ask once: <paramref name="confirmForeign"/> receives them and returns true to delete them too.
    /// </summary>
    public List<ChangeResult> Apply(IEnumerable<KeyValuePair<GhaEntry, bool>> wanted, Func<IList<GhaEntry>, bool> confirmForeign)
    {
      var results = new List<ChangeResult>();
      var foreign = new List<GhaEntry>();
      foreach (var kv in wanted)
      {
        var r = SetEnabled(kv.Key, kv.Value, allowForeign: false);
        if (r.Status == ChangeStatus.NeedsForeignConfirmation) foreign.Add(kv.Key);
        else results.Add(r);
      }

      if (foreign.Count > 0)
      {
        var ok = confirmForeign != null && confirmForeign(foreign);
        foreach (var e in foreign)
          results.Add(ok ? SetEnabled(e, true, allowForeign: true) : new ChangeResult(e, ChangeStatus.NoChange));
      }
      return results;
    }

    /// <summary>
    /// Before uninstalling: deletes every marker Cigarra created, for every Rhino version (.no6, .no8, .no9...), and
    /// forgets what was disabled, so all plug-ins load again and updated packages are not disabled again. Markers
    /// written by Grasshopper or other tools are left alone. Profiles are kept.
    /// </summary>
    /// <param name="ghaPaths">Every .gha on disk, to find markers missing from the registry (e.g. an older settings file).</param>
    public List<ChangeResult> RestoreAll(IEnumerable<string> ghaPaths)
    {
      var candidates = new HashSet<string>(_settings.ManagedNo6, PathUtil.Comparer);
      foreach (var gha in ghaPaths)
        foreach (var ext in KnownExtensions)
          candidates.Add(Path.ChangeExtension(gha, ext));

      var results = new List<ChangeResult>();
      foreach (var marker in candidates)
      {
        if (!KnownExtensions.Contains(Path.GetExtension(marker), PathUtil.Comparer) || !File.Exists(marker) ||
            !IsManaged(marker, _settings.ManagedNo6)) continue;
        var entry = new GhaEntry { Path = Path.ChangeExtension(marker, ".gha") };
        try
        {
          File.Delete(marker);
          _settings.ManagedNo6.RemoveAll(p => PathUtil.Comparer.Equals(p, marker));
          results.Add(new ChangeResult(entry, ChangeStatus.Changed));
        }
        catch (Exception ex) { results.Add(new ChangeResult(entry, ChangeStatus.Failed, ex.Message)); }
      }
      _settings.DesiredDisabled.Clear();
      PruneRegistry();
      return results;
    }

    /// <summary>Forgets registry entries whose .no6 no longer exists (deleted by hand, package removed...).</summary>
    public void PruneRegistry()
    {
      _settings.ManagedNo6.RemoveAll(p => !File.Exists(p));
    }

    /// <summary>
    /// The Package Manager installs every new version in a new folder (packages\&lt;ver&gt;\&lt;name&gt;\&lt;version&gt;),
    /// so the .no6 of the old version does not carry over and an updated package comes back enabled.
    /// This re-creates the .no6 for package files whose name the user disabled with this plug-in.
    /// Only package folders are touched; Libraries and developer folders are left alone.
    /// </summary>
    public List<GhaEntry> ReapplyAfterPackageUpdates(IEnumerable<GhaEntry> entries)
    {
      var all = entries.ToList();
      var redisabled = new List<GhaEntry>();
      // Only the package versions this Rhino actually loads (not old versions, not the other Rhino's)...
      var plan = all.Where(e => e.Source == PluginSource.Package && !e.Disabled && e.SearchedByThisRhino && IsDesired(e.Key))
                    .Select(e => new KeyValuePair<GhaEntry, bool>(e, false));
      // ...plus their copies for other frameworks (net48 / net7.0 / net8.0) in the same version folder.
      foreach (var p in PackageLayout.WithSiblings(plan, all))
      {
        if (p.Key.Disabled) continue;
        var r = SetEnabled(p.Key, false, allowForeign: false);
        if (r.Status == ChangeStatus.Changed) redisabled.Add(p.Key);
      }
      return redisabled;
    }
  }
}
