using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Cigarra.UI;

namespace Cigarra.Gh
{
  /// <summary>Adds the "Cigarra" menu to the Grasshopper editor's menu bar.</summary>
  internal static class MenuInstaller
  {
    const string MenuName = "mnuCigarra";
    static bool _waitingForIdle;
    static int _idleTries;

    public static void Install()
    {
      Instances.CanvasCreated -= OnCanvasCreated;
      Instances.CanvasCreated += OnCanvasCreated;
      // If the editor already exists (e.g. the .gha was loaded later by hand), add the menu now.
      if (Instances.DocumentEditor != null) TryInstallOrWait();
    }

    static void OnCanvasCreated(GH_Canvas canvas) => TryInstallOrWait();

    static void TryInstallOrWait()
    {
      if (TryInstall()) return;
      // The canvas can be created before the editor finished building its menu: retry on idle.
      if (_waitingForIdle) return;
      _waitingForIdle = true;
      _idleTries = 0;
      Rhino.RhinoApp.Idle += OnIdle;
    }

    static void OnIdle(object sender, EventArgs e)
    {
      if (TryInstall() || ++_idleTries > 200)
      {
        Rhino.RhinoApp.Idle -= OnIdle;
        _waitingForIdle = false;
      }
    }

    static bool TryInstall()
    {
      GH_DocumentEditor editor = Instances.DocumentEditor;
      MenuStrip strip = editor?.MainMenuStrip;
      if (strip == null) return false;
      if (strip.Items.Cast<ToolStripItem>().Any(i => i.Name == MenuName)) return true;

      var menu = new ToolStripMenuItem(S.Menu) { Name = MenuName };
      menu.DropDownItems.Add(new ToolStripMenuItem("_placeholder")); // DropDownOpening needs one item
      menu.DropDownOpening += (s, a) => Build(menu);

      // Before "Help" if we can find it, otherwise at the end.
      int index = strip.Items.IndexOfKey("mnuHelp");
      if (index >= 0) strip.Items.Insert(index, menu);
      else strip.Items.Add(menu);
      return true;
    }

    static void Build(ToolStripMenuItem menu)
    {
      menu.DropDownItems.Clear();
      var manage = new ToolStripMenuItem(S.MenuManage) { Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold) };
      manage.Image = Icons.Icon16;
      manage.Click += (s, a) => PluginManagerForm.ShowSingleton();
      menu.DropDownItems.Add(manage);

      var profiles = new ToolStripMenuItem(S.MenuApplyProfile);
      try
      {
        Session.EnsureInitialized();
        foreach (var p in Session.Settings.Profiles)
        {
          var name = p.Name;
          var item = new ToolStripMenuItem(name);
          // Deferred so the menu has closed before the confirmation box opens (it could open behind the editor).
          item.Click += (s, a) =>
          {
            var editor = Grasshopper.Instances.DocumentEditor;
            if (editor != null && editor.IsHandleCreated) editor.BeginInvoke((Action)(() => PluginManagerForm.ApplyProfileFromMenu(name)));
            else PluginManagerForm.ApplyProfileFromMenu(name);
          };
          profiles.DropDownItems.Add(item);
        }
      }
      catch (Exception ex) { Rhino.RhinoApp.WriteLine("Cigarra: " + ex.Message); }
      if (profiles.DropDownItems.Count == 0)
        profiles.DropDownItems.Add(new ToolStripMenuItem(S.MenuNoProfiles) { Enabled = false });
      menu.DropDownItems.Add(profiles);

      menu.DropDownItems.Add(new ToolStripSeparator());
      var libs = new ToolStripMenuItem(S.MenuOpenLibraries);
      libs.Click += (s, a) => OpenFolder(Session.LibrariesFolder);
      menu.DropDownItems.Add(libs);
      var cfg = new ToolStripMenuItem(S.MenuOpenSettings);
      cfg.Click += (s, a) => { Directory.CreateDirectory(Session.SettingsFolder); OpenFolder(Session.SettingsFolder); };
      menu.DropDownItems.Add(cfg);

      menu.DropDownItems.Add(new ToolStripSeparator());
      int pending = 0;
      try { pending = Session.PendingCount(); } catch { }
      var hint = new ToolStripMenuItem(pending > 0 ? S.MenuPending(pending) : S.MenuRestartHint) { Enabled = pending > 0 };
      if (pending > 0) hint.ForeColor = System.Drawing.Color.DarkRed;
      hint.Click += (s, a) => PluginManagerForm.ShowSingleton();
      menu.DropDownItems.Add(hint);

      // Last, out of the way of daily use: what to do before uninstalling.
      menu.DropDownItems.Add(new ToolStripSeparator());
      var uninstall = new ToolStripMenuItem(S.MenuUninstall);
      var restore = new ToolStripMenuItem(S.MenuRestoreAll);
      // Deferred like the profiles, so the menu has closed before the confirmation box opens.
      restore.Click += (s, a) =>
      {
        var editor = Grasshopper.Instances.DocumentEditor;
        if (editor != null && editor.IsHandleCreated) editor.BeginInvoke((Action)PluginManagerForm.RestoreAllFromMenu);
        else PluginManagerForm.RestoreAllFromMenu();
      };
      uninstall.DropDownItems.Add(restore);
      uninstall.DropDownItems.Add(new ToolStripMenuItem(S.MenuUninstallHint) { Enabled = false });
      menu.DropDownItems.Add(uninstall);
    }

    /// <summary>Opens Explorer. UseShellExecute must be explicit: it defaults to false on .NET Core (Rhino 8).</summary>
    public static void OpenFolder(string folder, string selectFile = null)
    {
      try
      {
        var args = selectFile != null ? "/select,\"" + selectFile + "\"" : "\"" + folder + "\"";
        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
      }
      catch (Exception ex) { Rhino.RhinoApp.WriteLine("Cigarra: " + ex.Message); }
    }
  }
}
