using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cigarra.Core;

static class Program
{
  static int failures, passed;
  static void Check(bool ok, string what) { if (ok) passed++; else { failures++; Console.WriteLine("FAIL: " + what); } }

  static string Touch(string path, string content = "MZ fake")
  {
    Directory.CreateDirectory(Path.GetDirectoryName(path));
    File.WriteAllText(path, content);
    return path;
  }

  static int Main()
  {
    var root = Path.Combine(Path.GetTempPath(), "ps-tests-" + Guid.NewGuid().ToString("N"));
    try { Run(root); }
    finally { try { Directory.Delete(root, true); } catch { } }
    Console.WriteLine($"{passed} passed, {failures} failed");
    return failures == 0 ? 0 : 1;
  }

  static void Run(string root)
  {
    var libs = Path.Combine(root, "Grasshopper", "Libraries");
    var pk7 = Path.Combine(root, "packages", "7.0");
    var pk8 = Path.Combine(root, "packages", "8.0");
    var dev = Path.Combine(root, "dev");

    var a = Touch(Path.Combine(libs, "Alpha.gha"));
    var b = Touch(Path.Combine(libs, "sub", "deeper", "Beta.gha"));
    var self = Touch(Path.Combine(libs, "Cigarra.gha"));
    var notGha = Touch(Path.Combine(libs, "Gamma.ghax"));
    var foreignNo6 = Touch(Path.Combine(libs, "Delta.no6"), "Blocked from within loading UI");
    var d = Touch(Path.Combine(libs, "Delta.gha"));
    var pkg1 = Touch(Path.Combine(pk7, "kiwi", "1.0.0", "Kiwi.gha"));
    var pkg8a = Touch(Path.Combine(pk8, "kiwi", "1.0.0", "net48", "Kiwi.gha"));
    var devA = Touch(Path.Combine(dev, "bin", "Epsilon.gha"));
    var devTop = Touch(Path.Combine(dev, "Zeta.gha"));

    var roots = new List<SearchRoot>
    {
      new SearchRoot(dev, false, PluginSource.DevFolder),
      new SearchRoot(pk7, true, PluginSource.Package, "R7"),
      new SearchRoot(pk8, true, PluginSource.Package, "R8"),
      new SearchRoot(libs, true, PluginSource.Libraries),
    };
    // What a Rhino 7 Grasshopper would look in: Libraries (recursive), the dev folder (recursive),
    // and only the active package version folder (top level).
    var ghRoots = new List<SearchRoot>
    {
      new SearchRoot(libs, true, PluginSource.Libraries),
      new SearchRoot(dev, true, PluginSource.DevFolder),
      new SearchRoot(Path.GetDirectoryName(pkg1), false, PluginSource.Package),
    };

    var settings = new SettingsData();
    var list = Scanner.Scan(roots, ghRoots, new[] { "Cigarra.gha" }, settings.ManagedNo6);
    var names = list.Select(e => e.FileName).ToList();

    Check(names.Contains("Alpha.gha") && names.Contains("Beta.gha"), "Libraries scanned recursively");
    Check(!names.Contains("Cigarra.gha"), "self excluded");
    Check(!names.Any(n => n.EndsWith(".ghax")), "non-gha extension ignored");
    Check(names.Contains("Zeta.gha") && !names.Contains("Epsilon.gha"), "non-recursive root not recursed");
    Check(list.Count(e => e.FileName == "Kiwi.gha") == 2, "both package copies listed");
    Check(list.First(e => e.Path == PathUtil.Normalize(pkg1)).SourceLabel == "R7", "package label");
    Check(!list.First(e => e.Path == PathUtil.Normalize(pkg8a)).SearchedByThisRhino, "R8 package not searched by R7");
    Check(list.First(e => e.Path == PathUtil.Normalize(pkg1)).SearchedByThisRhino, "active package searched");
    var delta = list.First(e => e.FileName == "Delta.gha");
    Check(delta.Disabled && !delta.No6Managed, "foreign .no6 detected");

    var mgr = new No6Manager(settings);
    var alpha = list.First(e => e.FileName == "Alpha.gha");

    // Disable -> creates .no6, never touches the .gha
    var r = mgr.SetEnabled(alpha, false, false);
    Check(r.Status == ChangeStatus.Changed && File.Exists(Path.ChangeExtension(a, ".no6")), "disable creates .no6");
    Check(File.Exists(a) && File.ReadAllText(a) == "MZ fake", ".gha untouched");
    Check(alpha.Disabled && alpha.No6Managed, "entry state updated");
    Check(settings.ManagedNo6.Count == 1 && settings.DesiredDisabled.Contains(".no6|alpha"), "registry updated");
    Check(mgr.SetEnabled(alpha, false, false).Status == ChangeStatus.NoChange, "disable twice is no-op");

    // Recognised by marker even without registry
    Check(No6Manager.IsManaged(Path.ChangeExtension(a, ".no6"), null), "marker recognised");

    // Enable -> deletes .no6
    r = mgr.SetEnabled(alpha, true, false);
    Check(r.Status == ChangeStatus.Changed && !File.Exists(Path.ChangeExtension(a, ".no6")), "enable deletes .no6");
    Check(File.Exists(a), ".gha still there");
    Check(settings.ManagedNo6.Count == 0 && !settings.DesiredDisabled.Contains(".no6|alpha"), "registry cleaned");

    // Foreign .no6 needs confirmation
    r = mgr.SetEnabled(delta, true, false);
    Check(r.Status == ChangeStatus.NeedsForeignConfirmation && File.Exists(foreignNo6), "foreign needs confirmation");
    var results = mgr.Apply(new[] { new KeyValuePair<GhaEntry, bool>(delta, true) }, f => false);
    Check(File.Exists(foreignNo6) && results.Single().Status == ChangeStatus.NoChange, "declined foreign kept");
    results = mgr.Apply(new[] { new KeyValuePair<GhaEntry, bool>(delta, true) }, f => f.Count == 1);
    Check(!File.Exists(foreignNo6) && results.Single().Status == ChangeStatus.Changed, "confirmed foreign deleted");

    // Profiles
    mgr.SetEnabled(list.First(e => e.FileName == "Beta.gha"), false, false);
    var prof = Profile.Capture("Structures", list);
    Check(prof.Disabled.Contains("beta") && prof.Enabled.Contains("alpha") && prof.Enabled.Contains("kiwi"), "capture");
    settings.SaveProfile(prof);
    settings.SaveProfile(new Profile { Name = "structures", Enabled = { "beta" } });
    Check(settings.Profiles.Count == 1 && settings.Profiles[0].Enabled.SequenceEqual(new[] { "beta" }), "save replaces same name (case-insensitive)");

    var fab = new Profile { Name = "Fabrication", Enabled = { "beta" }, Disabled = { "kiwi", "alpha" } };
    mgr.Apply(fab.Plan(list), _ => true);
    Check(!File.Exists(Path.ChangeExtension(b, ".no6")), "profile enabled beta");
    Check(File.Exists(Path.ChangeExtension(pkg1, ".no6")) && !File.Exists(Path.ChangeExtension(pkg8a, ".no6")), "profile disables only the kiwi copy this Rhino loads");
    Check(!File.Exists(Path.ChangeExtension(devTop, ".no6")), "profile leaves unmentioned plug-ins alone");

    // Package update: new version folder, old one removed by the Package Manager
    Directory.Delete(Path.Combine(pk7, "kiwi", "1.0.0"), true);
    var pkg2 = Touch(Path.Combine(pk7, "kiwi", "2.0.0", "Kiwi.gha"));
    list = Scanner.Scan(roots, null, new[] { "Cigarra.gha" }, settings.ManagedNo6);
    var kiwi2 = list.First(e => e.Path == PathUtil.Normalize(pkg2));
    Check(!kiwi2.Disabled, "updated package comes back enabled (Package Manager behaviour)");
    mgr.PruneRegistry();
    Check(!settings.ManagedNo6.Any(p => p.Contains("1.0.0" + Path.DirectorySeparatorChar + "Kiwi")), "prune removes vanished .no6");
    var re = mgr.ReapplyAfterPackageUpdates(list);
    Check(re.Any(e => e.Path == PathUtil.Normalize(pkg2)) && File.Exists(Path.ChangeExtension(pkg2, ".no6")), "re-disabled after update");
    // Libraries are never re-disabled automatically
    File.Delete(Path.ChangeExtension(a, ".no6"));
    list = Scanner.Scan(roots, null, null, settings.ManagedNo6);
    re = mgr.ReapplyAfterPackageUpdates(list);
    Check(re.Count == 0 && !File.Exists(Path.ChangeExtension(a, ".no6")), "Libraries not re-disabled");

    // Snapshot / pending restart
    var snap = Scanner.TakeSnapshot(list);
    var beta = list.First(e => e.FileName == "Beta.gha");
    Scanner.ApplyStartupSnapshot(list, snap);
    Check(!beta.PendingRestart, "no pending at start");
    mgr.SetEnabled(beta, false, false);
    Check(beta.PendingRestart, "pending after change");
    mgr.SetEnabled(beta, true, false);
    Check(!beta.PendingRestart, "back to start state = not pending");

    // Rhino 8: marker is ".no8"; a ".no6" (Rhino 7) does not disable it here, it is only reported.
    No6Manager.Extension = No6Manager.ExtensionForRhino(8);
    Check(No6Manager.Extension == ".no8" && No6Manager.ExtensionForRhino(7) == ".no6", "extension per Rhino");
    var z = Touch(Path.Combine(libs, "Zed.gha"));
    Touch(Path.Combine(libs, "Zed.no6"), "Cigarra: from Rhino 7");
    var l8 = Scanner.Scan(roots, null, null, settings.ManagedNo6);
    var zed = l8.First(e => e.FileName == "Zed.gha");
    Check(!zed.Disabled && zed.DisabledInOtherRhinos.SequenceEqual(new[] { "Rhino 7" }), "no6 ignored by Rhino 8 but reported");
    var m8 = new No6Manager(settings);
    Check(m8.SetEnabled(zed, false, false).Status == ChangeStatus.Changed && File.Exists(Path.ChangeExtension(z, ".no8")), "Rhino 8 writes .no8");
    Check(File.Exists(Path.ChangeExtension(z, ".no6")), "Rhino 7 marker untouched");
    Check(settings.DesiredDisabled.Contains(".no8|zed"), "desired key per Rhino version");
    Check(m8.SetEnabled(zed, true, false).Status == ChangeStatus.Changed && !File.Exists(Path.ChangeExtension(z, ".no8")) && File.Exists(Path.ChangeExtension(z, ".no6")), "Rhino 8 enable deletes only .no8");
    // Re-disable after update: only packages this Rhino loads, only keys disabled in this Rhino.
    var p8 = Touch(Path.Combine(pk8, "kiwi", "3.0.0", "Kiwi.gha"));
    l8 = Scanner.Scan(roots, new List<SearchRoot> { new SearchRoot(Path.GetDirectoryName(p8), false, PluginSource.Package) }, null, settings.ManagedNo6);
    Check(m8.ReapplyAfterPackageUpdates(l8).Count == 0, "kiwi disabled only in Rhino 7: not re-disabled in Rhino 8");
    settings.DesiredDisabled.Add(".no8|kiwi");
    var re8 = m8.ReapplyAfterPackageUpdates(l8);
    Check(re8.Count == 1 && re8[0].Path == PathUtil.Normalize(p8), "re-disable only the package version this Rhino loads");
    No6Manager.Extension = ".no6";

    // Profiles only look at copies this Rhino loads (bug found in Rhino 8 with Telepathy: R7 copy counted as enabled).
    var tR8 = new GhaEntry { Path = PathUtil.Normalize(Path.Combine(pk8, "Telepathy", "1.0.1", "Telepathy.gha")), Disabled = true, SearchedByThisRhino = true };
    var tR7 = new GhaEntry { Path = PathUtil.Normalize(Path.Combine(pk7, "Telepathy", "1.0.1", "Telepathy.gha")), Disabled = false, SearchedByThisRhino = false };
    var cap = Profile.Capture("Fabrication", new[] { tR8, tR7 });
    Check(cap.Disabled.Contains("telepathy") && !cap.Enabled.Contains("telepathy"), "capture ignores copies of the other Rhino");
    var plan = new Profile { Name = "x", Enabled = { "telepathy" } }.Plan(new[] { tR8, tR7 });
    Check(plan.Count == 1 && plan[0].Key == tR8, "plan only touches copies this Rhino loads");

    // Rhino 8.0-8.7 still use .no6 (no NoLoadExtension property).
    Check(No6Manager.ExtensionForRhino(8, perVersionMarkers: false) == ".no6" && No6Manager.ExtensionForRhino(8) == ".no8", "Rhino 8.0-8.7 vs 8.8+");

    // Package layout: manifest.txt (active version) and framework folders, as seen in Rhino 8.
    var pr8 = Path.Combine(root, "pr", "8.0");
    var naut = Path.Combine(pr8, "Nautilus");
    var nOld = Touch(Path.Combine(naut, "2.1.9.0", "Nautilus.gha"));
    var nNew = Touch(Path.Combine(naut, "2.2.0.0", "Nautilus.gha"));
    File.WriteAllText(Path.Combine(naut, "manifest.txt"), "2.2.0.0\r\n");
    var kar = Path.Combine(pr8, "Karamba3D", "3.1.60921");
    var k48 = Touch(Path.Combine(kar, "net48", "Karamba.gha"));
    var k7 = Touch(Path.Combine(kar, "net7.0-windows", "Karamba.gha"));
    var k8 = Touch(Path.Combine(kar, "net8.0-windows", "Karamba.gha"));
    File.WriteAllText(Path.Combine(pr8, "Karamba3D", "manifest.txt"), "3.1.60921");
    var noManifest = Touch(Path.Combine(pr8, "Old", "1.0", "Old.gha"));
    var proots = new List<SearchRoot> { new SearchRoot(pr8, true, PluginSource.Package, "R8") };
    // Grasshopper's own folder list still points at the old Nautilus version (updated during the session).
    var ghR = new List<SearchRoot> { new SearchRoot(Path.GetDirectoryName(nOld), false, PluginSource.Package),
                                     new SearchRoot(Path.GetDirectoryName(k8), false, PluginSource.Package),
                                     new SearchRoot(Path.GetDirectoryName(noManifest), false, PluginSource.Package) };
    No6Manager.Extension = ".no8";
    var pl = Scanner.Scan(proots, ghR, null, settings.ManagedNo6);
    PackageLayout.Resolve(pl, new[] { pr8 }, new PackageContext { ActivePackagesRoot = pr8, CoreRuntime = true, CoreMajor = 8 });
    GhaEntry P(string f) => pl.First(e => e.Path == PathUtil.Normalize(f));
    Check(!P(nOld).SearchedByThisRhino && P(nNew).SearchedByThisRhino, "manifest.txt decides the active version");
    Check(P(k8).SearchedByThisRhino && !P(k7).SearchedByThisRhino && !P(k48).SearchedByThisRhino, ".NET 8 runtime loads the net8.0 copy");
    Check(P(noManifest).SearchedByThisRhino, "no manifest: Grasshopper's folder list decides");
    var plFx = Scanner.Scan(proots, ghR, null, settings.ManagedNo6);
    PackageLayout.Resolve(plFx, new[] { pr8 }, new PackageContext { ActivePackagesRoot = pr8, CoreRuntime = false });
    Check(plFx.First(e => e.Path == PathUtil.Normalize(k48)).SearchedByThisRhino && !plFx.First(e => e.Path == PathUtil.Normalize(k8)).SearchedByThisRhino, ".NET Framework mode loads the net48 copy");
    var sib = PackageLayout.WithSiblings(new[] { new KeyValuePair<GhaEntry, bool>(P(k8), false) }, pl);
    Check(sib.Count == 3 && sib.All(x => !x.Value), "siblings net48/net7/net8 follow");
    var m8b = new No6Manager(settings);
    m8b.Apply(sib, _ => false);
    Check(File.Exists(Path.ChangeExtension(k48, ".no8")) && File.Exists(Path.ChangeExtension(k7, ".no8")) && File.Exists(Path.ChangeExtension(k8, ".no8")), "all framework copies disabled");
    // Updated during the session: re-disable the new active version right away.
    settings.DesiredDisabled.Add(".no8|nautilus");
    var reN = m8b.ReapplyAfterPackageUpdates(pl);
    Check(reN.Count == 1 && reN[0].Path == PathUtil.Normalize(nNew) && File.Exists(Path.ChangeExtension(nNew, ".no8")), "new active version re-disabled immediately");

    // Duplicates: same assembly loaded from two places (real assemblies: copies of this test program).
    var me = typeof(Program).Assembly.Location;
    var d1 = Path.Combine(libs, "Dup", "heteroptera_2.gha"); Directory.CreateDirectory(Path.GetDirectoryName(d1)); File.Copy(me, d1);
    var d2 = Path.Combine(pk7, "Heteroptera", "0.7.3.5", "Heteroptera.gha"); Directory.CreateDirectory(Path.GetDirectoryName(d2)); File.Copy(me, d2);
    var dl = new List<GhaEntry>
    {
      new GhaEntry { Path = PathUtil.Normalize(d1), SearchedByThisRhino = true },
      new GhaEntry { Path = PathUtil.Normalize(d2), SearchedByThisRhino = true },
      new GhaEntry { Path = PathUtil.Normalize(a), SearchedByThisRhino = true },
    };
    Duplicates.Mark(dl);
    Check(dl[0].DuplicateOf.SequenceEqual(new[] { dl[1].Path }) && dl[1].DuplicateOf.Count == 1 && dl[2].DuplicateOf.Count == 0, "duplicates found by assembly name");
    dl[1].SearchedByThisRhino = false; Duplicates.Mark(dl);
    Check(dl[0].DuplicateOf.Count == 0, "a copy this Rhino does not load is not a duplicate");
    No6Manager.Extension = ".no6";

    // JSON round trip + broken file
    var store = new SettingsStore(Path.Combine(root, "cfg", "settings.json"));
    settings.KeepPackagesDisabledAfterUpdate = false;
    store.Save(settings);
    store.Save(settings); // second save goes through File.Replace
    var loaded = store.Load();
    Check(loaded.Profiles.Count == settings.Profiles.Count && loaded.FindProfile("STRUCTURES") != null, "json profiles");
    Check(!loaded.KeepPackagesDisabledAfterUpdate, "json bool");
    Check(loaded.DesiredDisabled.SequenceEqual(settings.DesiredDisabled), "json desired");
    var json = File.ReadAllText(store.FilePath);
    Check(json.Contains("\n  \""), "indented json");
    File.WriteAllText(store.FilePath, "{\"Profiles\": [ {\"Name\": \"x\"}");
    var fresh = new SettingsStore(store.FilePath);
    var broken = fresh.Load();
    Check(broken.Profiles.Count == 0 && fresh.BackupOfBrokenFile != null && File.Exists(fresh.BackupOfBrokenFile), "broken json backed up");
    File.WriteAllText(store.FilePath, "{}");
    var empty = new SettingsStore(store.FilePath).Load();
    Check(empty.KeepPackagesDisabledAfterUpdate && empty.Profiles != null && empty.ManagedNo6 != null, "defaults for missing members");
    // Non-ASCII profile name on purpose: users name profiles in their own language.
    File.WriteAllText(store.FilePath, "{\"Profiles\":[{\"Name\":\"Fabricación\",\"Enabled\":[\"a\"]}]}");
    var uni = new SettingsStore(store.FilePath).Load();
    Check(uni.FindProfile("fabricación")?.Disabled != null, "unicode name + missing list");

    // Restore all (before uninstalling): only Cigarra's markers, every Rhino version
    var rs = new SettingsData();
    var rDir = Path.Combine(root, "restore");
    var r1 = Touch(Path.Combine(rDir, "One.gha"));
    var r2 = Touch(Path.Combine(rDir, "Two.gha"));
    var r3 = Touch(Path.Combine(rDir, "Three.gha"));
    No6Manager.Extension = ".no8";
    var rm = new No6Manager(rs);
    rm.SetEnabled(new GhaEntry { Path = r1 }, false, false);
    No6Manager.Extension = ".no9";
    rm.SetEnabled(new GhaEntry { Path = r2 }, false, false);
    Touch(Path.ChangeExtension(r3, ".no9"), "written by Grasshopper");
    Touch(Path.ChangeExtension(r2, ".no6"), "Cigarra: from an older settings file");   // not in the registry
    var restored = rm.RestoreAll(new[] { r1, r2, r3 });
    Check(restored.Count == 3 && restored.All(x => x.Status == ChangeStatus.Changed), "restore all deletes Cigarra's markers");
    Check(!File.Exists(Path.ChangeExtension(r1, ".no8")) && !File.Exists(Path.ChangeExtension(r2, ".no9")) &&
          !File.Exists(Path.ChangeExtension(r2, ".no6")), "markers of every Rhino version removed");
    Check(File.Exists(Path.ChangeExtension(r3, ".no9")), "foreign marker kept");
    Check(rs.DesiredDisabled.Count == 0 && rs.ManagedNo6.Count == 0, "restore all forgets disabled state");
    No6Manager.Extension = ".no6";

    // User Objects: default folder grouped by first-level subfolder, a package version folder is one group
    var uoDefault = Path.Combine(root, "Grasshopper", "UserObjects");
    Touch(Path.Combine(uoDefault, "Loose.ghuser"));
    Touch(Path.Combine(uoDefault, "Mine", "A.ghuser"));
    Touch(Path.Combine(uoDefault, "Mine", "deep", "B.ghuser"));
    Touch(Path.Combine(uoDefault, "Mine", "notes.txt"));
    var isoVer = Path.Combine(pk8, "isopod", "1.0.4.1");
    var isoGha = Touch(Path.Combine(isoVer, "Isopod.gha"));
    Touch(Path.Combine(isoVer, "Fields", "Gyroid.ghuser"));
    var uo = UserObjects.Scan(uoDefault, new[] { uoDefault, isoVer, uoDefault, Path.Combine(root, "missing") });
    Check(uo.Count == 3 && uo.All(g => g.IsUserObjects && g.Source == PluginSource.UserObjects && !g.Disabled && !g.PendingRestart), "user object groups");
    var mine = uo.FirstOrDefault(g => g.DisplayName == "User Objects\\Mine");
    Check(mine != null && mine.UserObjectFiles.Count == 2, "subfolder group holds nested .ghuser only");
    Check(uo.Any(g => g.DisplayName == "User Objects" && g.UserObjectFiles.Count == 1), "loose .ghuser in the default folder");
    var iso = uo.FirstOrDefault(g => g.DisplayName == "isopod");
    Check(iso != null && iso.Version == "1.0.4.1" && iso.SearchText.Contains("Gyroid"), "package user objects named after the package");
    var isoEntry = new GhaEntry { Path = isoGha, Source = PluginSource.Package, PackageVersionFolder = isoVer };
    var other = new GhaEntry { Path = a, Source = PluginSource.Libraries };
    UserObjects.Link(new[] { isoEntry, other }, uo);
    Check(isoEntry.UserObjectFiles.Count == 1 && other.UserObjectFiles.Count == 0, "package .gha linked to its .ghuser");
  }
}
