using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Cigarra.Core;
using Cigarra.Gh;

namespace Cigarra.UI
{
  /// <summary>The "Manage plug-ins" window.</summary>
  internal sealed class PluginManagerForm : Form
  {
    static PluginManagerForm _instance;
    static bool _brokenSettingsShown;

    static readonly Color PendingBack = Color.FromArgb(255, 236, 179);
    static readonly Color BannerBack = Color.FromArgb(255, 248, 220);

    readonly Label _bannerText = new Label();
    readonly Label _bannerPending = new Label();
    readonly TextBox _search = new TextBox();
    readonly ComboBox _sourceFilter = new ComboBox();
    readonly ComboBox _stateFilter = new ComboBox();
    readonly ComboBox _profiles = new ComboBox();
    readonly ListView _list = new BufferedListView();
    readonly TextBox _details = new TextBox();
    readonly CheckBox _keepDisabled = new CheckBox();
    readonly CheckBox _showOthers = new CheckBox();
    readonly Label _status = new Label();
    readonly ToolTip _tips = new ToolTip();
    readonly Timer _searchDelay = new Timer { Interval = 200 };

    List<GhaEntry> _entries = new List<GhaEntry>();
    /// <summary>User Object groups: shown in the list for information, kept out of every change and profile.</summary>
    List<GhaEntry> _userObjects = new List<GhaEntry>();
    bool _suppressCheck;
    int _sortColumn;
    bool _sortDescending;

    // ------------------------------------------------------------------ entry points

    public static void ShowSingleton()
    {
      try
      {
        if (_instance == null || _instance.IsDisposed)
        {
          _instance = new PluginManagerForm();
          _instance.FormClosed += (s, a) => _instance = null;
          var owner = Grasshopper.Instances.DocumentEditor;
          if (owner != null) { _instance.Show(owner); _instance.FollowOwner(owner); }
          else _instance.Show();
        }
        else
        {
          if (!_instance.Visible) { _instance._hiddenWithOwner = false; _instance.Show(); }
          if (_instance.WindowState == FormWindowState.Minimized) _instance.WindowState = FormWindowState.Normal;
          _instance.RefreshEntries();
          _instance.Activate();
        }
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
    }

    public static void ApplyProfileFromMenu(string name)
    {
      try
      {
        var entries = Session.Scan();
        // The window may have been closed (disposed) or hidden with the editor: only use it while it is on screen.
        bool windowOpen = _instance != null && !_instance.IsDisposed && _instance.Visible;
        IWin32Window owner = windowOpen ? (IWin32Window)_instance : Grasshopper.Instances.DocumentEditor;
        ApplyProfile(owner, name, entries);
        if (_instance != null && !_instance.IsDisposed) _instance.RefreshEntries();
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
    }

    public static void RestoreAllFromMenu()
    {
      try
      {
        bool windowOpen = _instance != null && !_instance.IsDisposed && _instance.Visible;
        IWin32Window owner = windowOpen ? (IWin32Window)_instance : Grasshopper.Instances.DocumentEditor;
        if (Box(owner, S.ConfirmRestoreAll, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        var results = Session.Manager.RestoreAll(Session.Scan().Select(e => e.Path));
        Session.SaveSettings();
        var failed = results.Where(r => r.Status == ChangeStatus.Failed).ToList();
        var text = S.RestoredAll(results.Count - failed.Count);
        if (failed.Count > 0)
          text += "\n\n" + string.Join("\n", failed.Take(20).Select(r => r.Entry.FileName + ": " + r.Error));
        Box(owner, text, MessageBoxButtons.OK, failed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        if (_instance != null && !_instance.IsDisposed) _instance.RefreshEntries();
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
    }

    // ------------------------------------------------------------------ construction

    PluginManagerForm()
    {
      Text = S.Title;
      if (Icons.Window != null) { Icon = Icons.Window; ShowIcon = true; }
      AutoScaleMode = AutoScaleMode.Dpi;
      AutoScaleDimensions = new SizeF(96F, 96F);
      Size = new Size(1150, 720);
      MinimumSize = new Size(760, 420);
      StartPosition = FormStartPosition.CenterParent;
      ShowInTaskbar = false;
      KeyPreview = true;
      Font = SystemFonts.MessageBoxFont;

      BuildLayout();

      _searchDelay.Tick += (s, a) => { _searchDelay.Stop(); Populate(); };
      Shown += (s, a) => FirstShow();
      KeyDown += (s, a) =>
      {
        if (a.KeyCode == Keys.F5) RefreshEntries();
        else if (a.Control && a.KeyCode == Keys.F) { _search.Focus(); _search.SelectAll(); }
        else if (a.KeyCode == Keys.Escape && !_search.Focused) Close();
      };
    }

    void BuildLayout()
    {
      // --- banner (restart warning)
      var banner = new TableLayoutPanel
      {
        Dock = DockStyle.Top, AutoSize = true, BackColor = BannerBack, Padding = new Padding(10, 8, 10, 8),
        ColumnCount = 1, RowCount = 2,
      };
      _bannerText.Text = "⚠ " + S.Banner;
      _bannerText.AutoSize = true;
      _bannerText.MaximumSize = new Size(1000, 0); // updated in Layout
      _bannerPending.AutoSize = true;
      _bannerPending.Font = new Font(Font, FontStyle.Bold);
      _bannerPending.Margin = new Padding(3, 4, 3, 0);
      banner.Controls.Add(_bannerText, 0, 0);
      banner.Controls.Add(_bannerPending, 0, 1);
      banner.Layout += (s, a) => _bannerText.MaximumSize = new Size(Math.Max(200, banner.ClientSize.Width - 30), 0);

      // --- filters
      var filters = Row();
      _search.Width = 260;
      _search.TextChanged += (s, a) => { _searchDelay.Stop(); _searchDelay.Start(); };
      _sourceFilter.DropDownStyle = ComboBoxStyle.DropDownList;
      _sourceFilter.Items.AddRange(new object[]
      {
        S.All, S.SourceName(PluginSource.Libraries), S.SourceName(PluginSource.Package),
        S.SourceName(PluginSource.DevFolder), S.SourceName(PluginSource.Other), S.SourceName(PluginSource.UserObjects),
      });
      _sourceFilter.SelectedIndex = 0;
      _sourceFilter.Width = 170;
      _sourceFilter.SelectedIndexChanged += (s, a) => Populate();
      _stateFilter.DropDownStyle = ComboBoxStyle.DropDownList;
      _stateFilter.Items.AddRange(new object[] { S.All, S.Enabled, S.Disabled, S.LoadedNow, S.NotLoadedNow, S.PendingOnly });
      _stateFilter.SelectedIndex = 0;
      _stateFilter.Width = 170;
      _stateFilter.SelectedIndexChanged += (s, a) => Populate();
      var refresh = new Button { Text = S.Refresh, AutoSize = true };
      refresh.Click += (s, a) => RefreshEntries();
      // Hidden by default: the other Rhino's packages and old package versions (grey rows that only add noise).
      _showOthers.Text = S.ShowOthers;
      _showOthers.AutoSize = true;
      _showOthers.Margin = new Padding(12, 7, 3, 3);
      _showOthers.CheckedChanged += (s, a) => Populate();
      filters.Controls.AddRange(new Control[]
      {
        Caption(S.Search), _search, Caption(S.SourceFilter), _sourceFilter, Caption(S.StateFilter), _stateFilter, refresh, _showOthers,
      });

      // --- profiles and bulk actions
      var profiles = Row();
      _profiles.DropDownStyle = ComboBoxStyle.DropDownList;
      _profiles.Width = 220;
      var apply = new Button { Text = S.Apply, AutoSize = true };
      apply.Click += (s, a) => { if (_profiles.SelectedItem is string n) { ApplyProfile(this, n, _entries); RefreshEntries(); } };
      var saveAs = new Button { Text = S.SaveAs, AutoSize = true };
      saveAs.Click += (s, a) => SaveProfileAs();
      var overwrite = new Button { Text = S.Overwrite, AutoSize = true };
      overwrite.Click += (s, a) => OverwriteProfile();
      var delete = new Button { Text = S.Delete, AutoSize = true };
      delete.Click += (s, a) => DeleteProfile();
      var enableAll = new Button { Text = S.EnableAll, AutoSize = true, Margin = new Padding(24, 3, 3, 3) };
      enableAll.Click += (s, a) => SetAllShown(true);
      var disableAll = new Button { Text = S.DisableAll, AutoSize = true };
      disableAll.Click += (s, a) => SetAllShown(false);
      _tips.SetToolTip(enableAll, S.AllTip);
      _tips.SetToolTip(disableAll, S.AllTip);
      profiles.Controls.AddRange(new Control[] { Caption(S.Profile), _profiles, apply, saveAs, overwrite, delete, enableAll, disableAll });

      // --- list and details
      _list.Dock = DockStyle.Fill;
      _list.View = View.Details;
      _list.CheckBoxes = true;
      _list.FullRowSelect = true;
      _list.HideSelection = false;
      _list.MultiSelect = true;
      _list.Columns.Add(S.ColPlugin, 230);
      _list.Columns.Add(S.ColSource, 150);
      _list.Columns.Add(S.ColSession, 200);
      _list.Columns.Add(S.ColNext, 110);
      _list.Columns.Add(S.ColComponents, 90, HorizontalAlignment.Right);
      _list.Columns.Add(S.ColTabs, 160);
      _list.Columns.Add(S.ColPath, 500);
      _list.ItemCheck += OnItemCheck;
      _list.SelectedIndexChanged += (s, a) => ShowDetails();
      _list.ColumnClick += (s, a) =>
      {
        _sortDescending = a.Column == _sortColumn && !_sortDescending;
        _sortColumn = a.Column;
        _list.ListViewItemSorter = new ItemComparer(_sortColumn, _sortDescending);
      };
      _list.ContextMenuStrip = BuildContextMenu();

      _details.Dock = DockStyle.Fill;
      _details.Multiline = true;
      _details.ReadOnly = true;
      _details.ScrollBars = ScrollBars.Both;
      _details.WordWrap = false;
      _details.Font = new Font(FontFamily.GenericMonospace, Font.SizeInPoints);
      _details.BackColor = SystemColors.Window;

      var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
      split.Panel1.Controls.Add(_list);
      split.Panel2.Controls.Add(_details);
      Shown += (s, a) => { try { split.SplitterDistance = (int)(split.Height * 0.66); } catch { } };

      // --- bottom bar
      var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, Padding = new Padding(6, 2, 6, 4) };
      bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
      bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      _keepDisabled.Text = S.KeepDisabled;
      _keepDisabled.AutoSize = true;
      _keepDisabled.Anchor = AnchorStyles.Left;
      _tips.SetToolTip(_keepDisabled, S.KeepDisabledTip);
      _tips.AutoPopDelay = 30000;
      _keepDisabled.CheckedChanged += (s, a) =>
      {
        if (Session.Settings == null) return;
        Session.Settings.KeepPackagesDisabledAfterUpdate = _keepDisabled.Checked;
        Session.SaveSettings();
      };
      _status.AutoSize = true;
      _status.Anchor = AnchorStyles.Left;
      _status.ForeColor = SystemColors.GrayText;
      _status.Margin = new Padding(16, 3, 3, 3);
      var close = new Button { Text = S.Close, AutoSize = true, Anchor = AnchorStyles.Right };
      close.Click += (s, a) => Close();
      CancelButton = close;
      bottom.Controls.Add(_keepDisabled, 0, 0);
      bottom.Controls.Add(_status, 1, 0);
      bottom.Controls.Add(close, 2, 0);

      // Dock order: the last control added is docked first (outermost).
      Controls.Add(split);
      Controls.Add(bottom);
      Controls.Add(profiles);
      Controls.Add(filters);
      Controls.Add(banner);
    }

    static FlowLayoutPanel Row() => new FlowLayoutPanel
    {
      Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6, 4, 6, 0),
    };

    static Label Caption(string text) => new Label
    {
      Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 8, 2, 3),
    };

    ContextMenuStrip BuildContextMenu()
    {
      var menu = new ContextMenuStrip();
      var open = new ToolStripMenuItem(S.CtxOpenFolder);
      open.Click += (s, a) => { var e = Selected().FirstOrDefault(); if (e != null) MenuInstaller.OpenFolder(Path.GetDirectoryName(e.Path), e.Path); };
      var copy = new ToolStripMenuItem(S.CtxCopyPath);
      copy.Click += (s, a) =>
      {
        var paths = string.Join(Environment.NewLine, Selected().Select(e => e.Path));
        if (paths.Length > 0) Clipboard.SetText(paths);
      };
      var enable = new ToolStripMenuItem(S.CtxEnableSelected);
      enable.Click += (s, a) => SetSelected(true);
      var disable = new ToolStripMenuItem(S.CtxDisableSelected);
      disable.Click += (s, a) => SetSelected(false);
      var keepThis = new ToolStripMenuItem(S.CtxKeepThis);
      keepThis.Click += (s, a) => KeepThisDisableDuplicates();
      menu.Items.AddRange(new ToolStripItem[] { enable, disable, keepThis, new ToolStripSeparator(), open, copy });
      menu.Opening += (s, a) =>
      {
        a.Cancel = _list.SelectedItems.Count == 0;
        var first = Selected().FirstOrDefault();
        keepThis.Visible = first != null && first.DuplicateOf.Count > 0;
      };
      return menu;
    }

    bool _hiddenWithOwner;

    /// <summary>
    /// Minimizing Rhino hides the Grasshopper editor, but a window owned by it stays on screen. Hide this window
    /// together with the editor and show it again when the editor comes back.
    /// </summary>
    void FollowOwner(Form owner)
    {
      EventHandler sync = (s, a) =>
      {
        if (IsDisposed) return;
        bool ownerGone = !owner.Visible || owner.WindowState == FormWindowState.Minimized;
        if (ownerGone && Visible) { _hiddenWithOwner = true; Hide(); }
        else if (!ownerGone && _hiddenWithOwner) { _hiddenWithOwner = false; Show(); }
      };
      owner.VisibleChanged += sync;
      owner.Resize += sync;
      FormClosed += (s, a) => { owner.VisibleChanged -= sync; owner.Resize -= sync; };
    }

    IEnumerable<GhaEntry> Selected() => _list.SelectedItems.Cast<ListViewItem>().Select(i => (GhaEntry)i.Tag);

    // ------------------------------------------------------------------ data

    void FirstShow()
    {
      Session.EnsureInitialized();
      _keepDisabled.Checked = Session.Settings.KeepPackagesDisabledAfterUpdate;
      RefreshEntries();

      if (!_brokenSettingsShown && Session.Store.BackupOfBrokenFile != null)
      {
        _brokenSettingsShown = true;
        MessageBox.Show(this, S.BrokenSettings(Session.Store.BackupOfBrokenFile), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Warning);
      }
    }

    void RefreshEntries()
    {
      try
      {
        Cursor = Cursors.WaitCursor;
        _entries = Session.Scan();
        _userObjects = Session.ScanUserObjects(_entries);
        RefreshProfiles();
        Populate();
      }
      catch (Exception ex)
      {
        MessageBox.Show(this, ex.ToString(), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Error);
      }
      finally { Cursor = Cursors.Default; }
    }

    void RefreshProfiles(string select = null)
    {
      select = select ?? _profiles.SelectedItem as string;
      _profiles.Items.Clear();
      foreach (var p in Session.Settings.Profiles) _profiles.Items.Add(p.Name);
      if (select != null)
      {
        int i = _profiles.Items.Cast<string>().ToList().FindIndex(n => string.Equals(n, select, StringComparison.CurrentCultureIgnoreCase));
        if (i >= 0) _profiles.SelectedIndex = i;
      }
      if (_profiles.SelectedIndex < 0 && _profiles.Items.Count > 0) _profiles.SelectedIndex = 0;
    }

    IEnumerable<GhaEntry> Filtered()
    {
      var words = _search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
      int src = _sourceFilter.SelectedIndex;
      int st = _stateFilter.SelectedIndex;
      foreach (var e in _entries.Concat(_userObjects))
      {
        if (!_showOthers.Checked && !e.SearchedByThisRhino && !e.Loaded) continue;
        if (src > 0 && (int)e.Source != src - 1) continue;
        switch (st)
        {
          case 1: if (e.Disabled) continue; break;
          case 2: if (!e.Disabled) continue; break;
          case 3: if (!e.Loaded) continue; break;
          case 4: if (e.Loaded) continue; break;
          case 5: if (!e.PendingRestart) continue; break;
        }
        if (words.Length > 0)
        {
          var text = e.SearchText;
          if (!words.All(w => text.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0)) continue;
        }
        yield return e;
      }
    }

    void Populate()
    {
      var selectedPaths = new HashSet<string>(Selected().Select(e => e.Path), PathUtil.Comparer);
      _list.BeginUpdate();
      _suppressCheck = true;
      try
      {
        _list.ListViewItemSorter = null;
        _list.Items.Clear();
        foreach (var e in Filtered())
        {
          var item = new ListViewItem(new string[7]) { Tag = e };
          UpdateItem(item);
          _list.Items.Add(item);
          if (selectedPaths.Contains(e.Path)) item.Selected = true;
        }
        _list.ListViewItemSorter = new ItemComparer(_sortColumn, _sortDescending);
      }
      finally
      {
        _suppressCheck = false;
        _list.EndUpdate();
      }
      UpdateStatus();
      ShowDetails();
    }

    void UpdateItem(ListViewItem item)
    {
      var e = (GhaEntry)item.Tag;
      bool old = _suppressCheck;
      _suppressCheck = true;
      item.Checked = !e.Disabled && e.SearchedByThisRhino;   // a file this Rhino never loads is shown unchecked
      _suppressCheck = old;

      var source = S.SourceName(e.Source) + (string.IsNullOrEmpty(e.SourceLabel) ? "" : " " + e.SourceLabel);
      string session;
      if (e.Loaded) session = S.StLoaded;
      else if (!e.SearchedByThisRhino) session = S.StNotSearched;
      else if (e.DisabledAtStartup == true) session = S.StDisabled;
      else if (e.DisabledAtStartup == null) session = S.StNew;
      else session = S.StNotLoaded;

      string next = e.IsUserObjects ? S.UoNext : !e.SearchedByThisRhino ? S.NextNA : e.Disabled ? S.NextSkipped : S.NextLoads;
      if (e.Disabled && e.UserObjectFiles.Count > 0) next += "  · " + S.UoStillLoad(e.UserObjectFiles.Count);
      if (e.Disabled && !e.No6Managed) next += S.ForeignNo6;
      if (e.PendingRestart) next = "● " + next;
      if (e.DisabledInOtherRhinos.Count > 0)
        next += "  · " + S.OffIn(string.Join(", ", e.DisabledInOtherRhinos.Select(ShortRhino)));

      item.SubItems[0].Text = (e.DuplicateOf.Count > 0 ? "⚠ " : "") + e.DisplayName +
                              (string.IsNullOrEmpty(e.Version) ? "" : "  " + e.Version) +
                              (e.DuplicateOf.Count > 0 ? "  (" + S.DuplicateTag + ")" : "") +
                              (e.IsUserObjects ? "  (" + S.UoFiles(e.UserObjectFiles.Count) + ")" : "");
      item.SubItems[1].Text = source;
      item.SubItems[2].Text = session;
      item.SubItems[3].Text = next;
      item.SubItems[4].Text = e.Loaded ? e.Components.Count.ToString() : "";
      item.SubItems[5].Text = e.Loaded ? string.Join(", ", e.Tabs) : "";
      item.SubItems[6].Text = e.Path;

      item.BackColor = e.PendingRestart ? PendingBack : SystemColors.Window;
      item.ForeColor = e.Disabled || !e.SearchedByThisRhino ? SystemColors.GrayText : SystemColors.WindowText;
      item.ToolTipText = e.Path;
    }

    void UpdateStatus()
    {
      int pending = _entries.Count(e => e.PendingRestart);
      _bannerPending.Text = pending > 0 ? S.BannerPending(pending) : S.BannerNoPending;
      _bannerPending.ForeColor = pending > 0 ? Color.DarkRed : Color.DarkGreen;
      if (Session.Reapplied.Count > 0)
        _bannerPending.Text += "  " + S.Reapplied(Session.Reapplied.Count,
          string.Join(", ", Session.Reapplied.Select(e => e.FileName).Distinct()) + ".").Replace("\n", " ");
      _status.Text = S.Selected(_list.Items.Count, _entries.Count + _userObjects.Count) + "   ·   " + S.SettingsAt(Session.Store.FilePath);
    }

    void ShowDetails()
    {
      var e = Selected().FirstOrDefault();
      if (e == null) { _details.Text = ""; return; }

      var sb = new StringBuilder();
      sb.AppendLine(e.DisplayName + (string.IsNullOrEmpty(e.Version) ? "" : "  " + e.Version));
      sb.AppendLine(S.DetFile + ": " + e.Path);
      sb.AppendLine(S.ColSource + ": " + S.SourceName(e.Source) + " " + e.SourceLabel);
      if (e.IsUserObjects)
      {
        sb.AppendLine(S.DetUo);
        sb.AppendLine(S.DetUoFiles + " (" + e.UserObjectFiles.Count + "):");
        foreach (var f in e.UserObjectFiles) sb.AppendLine("  " + f.Substring(e.Path.Length).TrimStart('\\', '/'));
        sb.AppendLine();
      }
      else
        sb.AppendLine(S.DetNo6 + ": " + (!e.Disabled ? S.DetNo6None : e.No6Path + "  (" + (e.No6Managed ? S.DetNo6Ours : S.DetNo6Foreign) + ")"));
      if (e.LoadedFromElsewhere) sb.AppendLine(S.DetElsewhere);
      if (!e.IsUserObjects && e.UserObjectFiles.Count > 0)
      {
        sb.AppendLine(S.DetPackageUo(e.UserObjectFiles.Count));
        foreach (var f in e.UserObjectFiles) sb.AppendLine("  " + Path.GetFileName(f));
      }
      if (e.DisabledInOtherRhinos.Count > 0) sb.AppendLine(S.DetOtherRhinos + ": " + string.Join(", ", e.DisabledInOtherRhinos));
      if (e.DuplicateOf.Count > 0)
      {
        sb.AppendLine(S.DetDuplicates);
        foreach (var d in e.DuplicateOf) sb.AppendLine("  " + d);
      }
      if (!string.IsNullOrWhiteSpace(e.Author)) sb.AppendLine(S.DetAuthor + ": " + e.Author);
      sb.AppendLine();

      if (!e.Loaded) sb.AppendLine(S.DetNotLoaded);
      else if (e.Components.Count == 0) sb.AppendLine(S.ColComponents + ": " + S.DetNoComponents);
      else
      {
        sb.AppendLine(S.ColComponents + " (" + e.Components.Count + "):");
        foreach (var tab in e.Components.GroupBy(c => c.Tab ?? ""))
        {
          sb.AppendLine("  [" + tab.Key + "]");
          foreach (var panel in tab.GroupBy(c => c.Panel ?? ""))
            sb.AppendLine("    " + panel.Key + ": " + string.Join(", ", panel.Select(c => c.Name)));
        }
      }
      _details.Text = sb.ToString();
    }

    // ------------------------------------------------------------------ changes

    void OnItemCheck(object sender, ItemCheckEventArgs args)
    {
      if (_suppressCheck) return;
      var item = _list.Items[args.Index];
      var entry = (GhaEntry)item.Tag;
      bool enable = args.NewValue == CheckState.Checked;
      // User Objects always load; a marker next to a file this Rhino never loads would do nothing (it only
      // removes a stray one of its own).
      if (entry.IsUserObjects || !CanChange(entry, enable))
      {
        args.NewValue = args.CurrentValue;
        var msg = entry.IsUserObjects ? S.UoCannotDisable : S.NotSearchedCannotChange;
        BeginInvoke((Action)(() => MessageBox.Show(this, msg, "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Information)));
        return;
      }

      // Copies of the same package for other frameworks (net48 / net7.0 / net8.0) follow the checkbox.
      var plan = PackageLayout.WithSiblings(new[] { new KeyValuePair<GhaEntry, bool>(entry, enable) }, _entries);
      var results = Session.Manager.Apply(plan, f => ConfirmForeign(this, f));
      Session.SaveSettings();
      var r = results.First(x => ReferenceEquals(x.Entry, entry));
      if (r.Status == ChangeStatus.Failed)
        MessageBox.Show(this, S.CannotChange(entry.FileName, r.Error), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Error);

      // Keep the checkbox in line with the disk (e.g. failure, or a declined foreign .no6).
      if (entry.Disabled == enable) args.NewValue = args.CurrentValue;

      bool siblings = plan.Count > 1;
      BeginInvoke((Action)(() =>
      {
        if (siblings) { Populate(); return; }
        if (item.ListView == null) return;
        UpdateItem(item);
        UpdateStatus();
        ShowDetails();
      }));
    }

    void SetAllShown(bool enable)
    {
      // Plug-ins this Rhino does not load (the other Rhino's packages, old versions) are left alone.
      var shown = _list.Items.Cast<ListViewItem>().Select(i => (GhaEntry)i.Tag).Where(e => e.SearchedByThisRhino && !e.IsUserObjects).ToList();
      if (shown.Count == 0) return;
      if (MessageBox.Show(this, S.ConfirmAll(enable, shown.Count), "Cigarra", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        return;
      Run(this, shown.Select(e => new KeyValuePair<GhaEntry, bool>(e, enable)).ToList(), _entries);
      RefreshEntries();
    }

    void SetSelected(bool enable)
    {
      var sel = Selected().Where(e => !e.IsUserObjects && CanChange(e, enable)).ToList();
      if (sel.Count == 0) return;
      Run(this, sel.Select(e => new KeyValuePair<GhaEntry, bool>(e, enable)).ToList(), _entries);
      RefreshEntries();
    }

    /// <summary>Duplicate install: keep the selected copy and disable the others (nothing is deleted).</summary>
    void KeepThisDisableDuplicates()
    {
      var keep = Selected().FirstOrDefault();
      if (keep == null || keep.DuplicateOf.Count == 0) return;
      var others = _entries.Where(x => keep.DuplicateOf.Contains(x.Path, PathUtil.Comparer)).ToList();
      if (MessageBox.Show(this, S.ConfirmKeepThis(keep.Path, string.Join("\n", others.Select(o => "  • " + o.Path))),
            "Cigarra", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        return;
      Run(this, others.Select(o => new KeyValuePair<GhaEntry, bool>(o, false)).ToList(), _entries);
      RefreshEntries();
    }

    /// <summary>A file this Rhino does not load can only lose a marker of this Rhino, never get one.</summary>
    static bool CanChange(GhaEntry e, bool enable) => e.SearchedByThisRhino || (enable && e.Disabled);

    static string ShortRhino(string longName) => longName.Replace("Rhino ", "R");

    static void ApplyProfile(IWin32Window owner, string name, List<GhaEntry> entries)
    {
      var profile = Session.Settings.FindProfile(name);
      if (profile == null) return;
      var plan = profile.Plan(entries);
      // Count real changes only, not plug-ins already in the wanted state.
      int on = plan.Count(p => p.Value && p.Key.Disabled), off = plan.Count(p => !p.Value && !p.Key.Disabled);
      if (Box(owner, S.ProfileApply(profile.Name, on, off), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        return;
      Run(owner, plan, entries);
    }

    /// <summary>Applies a plan, saves the settings and reports the result.</summary>
    static void Run(IWin32Window owner, List<KeyValuePair<GhaEntry, bool>> plan, IEnumerable<GhaEntry> all)
    {
      // Copies of the same package for other frameworks (net48 / net7.0 / net8.0) follow the same state.
      plan = PackageLayout.WithSiblings(plan, all);
      var results = Session.Manager.Apply(plan, f => ConfirmForeign(owner, f));
      Session.SaveSettings();
      int changed = results.Count(r => r.Status == ChangeStatus.Changed);
      var failed = results.Where(r => r.Status == ChangeStatus.Failed).ToList();
      var text = S.Result(changed, failed.Count);
      if (failed.Count > 0)
        text += "\n\n" + string.Join("\n", failed.Take(20).Select(r => r.Entry.FileName + ": " + r.Error));
      // In the window the banner already shows the pending changes: one modal box less, unless something failed.
      if (failed.Count == 0 && owner is PluginManagerForm) return;
      Box(owner, text, MessageBoxButtons.OK, failed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    /// <summary>Brings the owner to the front first, so a modal box never opens hidden behind another window
    /// (Rhino then ignores clicks while the mouse still moves, which looks like a freeze).</summary>
    static DialogResult Box(IWin32Window owner, string text, MessageBoxButtons buttons, MessageBoxIcon icon,
      MessageBoxDefaultButton def = MessageBoxDefaultButton.Button1)
    {
      if (owner is Form f && !f.IsDisposed && f.Visible)
      {
        if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
        f.Activate();
      }
      return MessageBox.Show(owner, text, "Cigarra", buttons, icon, def);
    }

    static bool ConfirmForeign(IWin32Window owner, IList<GhaEntry> foreign)
    {
      var names = string.Join("", foreign.Take(15).Select(e => "  • " + e.FileName + "\n")) + (foreign.Count > 15 ? "  …\n" : "");
      return Box(owner, S.ConfirmForeign(foreign.Count, names),
        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    // ------------------------------------------------------------------ profiles

    void SaveProfileAs()
    {
      var name = InputBox.Ask(this, S.ProfileNew, S.ProfileName, "");
      if (string.IsNullOrWhiteSpace(name)) return;
      name = name.Trim();
      if (Session.Settings.FindProfile(name) != null &&
          MessageBox.Show(this, S.ProfileExists(name), "Cigarra", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        return;
      SaveProfile(name);
    }

    void OverwriteProfile()
    {
      if (!(_profiles.SelectedItem is string name)) return;
      if (MessageBox.Show(this, S.ProfileOverwrite(name), "Cigarra", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        return;
      SaveProfile(name);
    }

    void SaveProfile(string name)
    {
      var p = Profile.Capture(name, _entries);
      Session.Settings.SaveProfile(p);
      Session.SaveSettings();
      RefreshProfiles(name);
      MessageBox.Show(this, S.ProfileSaved(name, p.Enabled.Count, p.Disabled.Count), "Cigarra", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void DeleteProfile()
    {
      if (!(_profiles.SelectedItem is string name)) return;
      if (MessageBox.Show(this, S.ProfileDelete(name), "Cigarra", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        return;
      Session.Settings.Profiles.RemoveAll(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
      Session.SaveSettings();
      RefreshProfiles();
    }

    protected override void Dispose(bool disposing)
    {
      if (disposing) { _searchDelay.Dispose(); _tips.Dispose(); }
      base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ helpers

    sealed class BufferedListView : ListView
    {
      public BufferedListView() { DoubleBuffered = true; ShowItemToolTips = true; }
    }

    sealed class ItemComparer : IComparer
    {
      readonly int _col; readonly bool _desc;
      public ItemComparer(int col, bool desc) { _col = col; _desc = desc; }
      public int Compare(object x, object y)
      {
        var a = (ListViewItem)x; var b = (ListViewItem)y;
        int r;
        if (_col == 4)
          r = ((GhaEntry)a.Tag).Components.Count.CompareTo(((GhaEntry)b.Tag).Components.Count);
        else
          r = string.Compare(a.SubItems[_col].Text, b.SubItems[_col].Text, StringComparison.CurrentCultureIgnoreCase);
        if (r == 0 && _col != 0) r = string.Compare(a.SubItems[0].Text, b.SubItems[0].Text, StringComparison.CurrentCultureIgnoreCase);
        return _desc ? -r : r;
      }
    }
  }

  internal static class InputBox
  {
    public static string Ask(IWin32Window owner, string title, string prompt, string value)
    {
      using (var f = new Form
      {
        Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
        StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12), Font = SystemFonts.MessageBoxFont,
      })
      {
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        var label = new Label { Text = prompt, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
        var box = new TextBox { Text = value, Width = 320 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = S.Spanish ? "Cancelar" : "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        layout.Controls.Add(label, 0, 0);
        layout.SetColumnSpan(label, 2);
        layout.Controls.Add(box, 0, 1);
        layout.SetColumnSpan(box, 2);
        layout.Controls.Add(buttons, 0, 2);
        layout.SetColumnSpan(buttons, 2);
        f.Controls.Add(layout);
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        return f.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
      }
    }
  }
}
