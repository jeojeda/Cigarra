using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Cigarra.Core
{
  /// <summary>A named set of plug-ins to enable and disable. Plug-ins are identified by file name
  /// (without .gha), so a profile keeps working after a package is updated to a new version folder.
  /// Plug-ins that are in neither list are left as they are when the profile is applied.</summary>
  [DataContract]
  public sealed class Profile
  {
    [DataMember(Order = 0)] public string Name { get; set; }
    [DataMember(Order = 1)] public List<string> Enabled { get; set; } = new List<string>();
    [DataMember(Order = 2)] public List<string> Disabled { get; set; } = new List<string>();

    [OnDeserialized]
    void Fix(StreamingContext _)
    {
      Enabled = Enabled ?? new List<string>();
      Disabled = Disabled ?? new List<string>();
    }

    public static Profile Capture(string name, IEnumerable<GhaEntry> entries)
    {
      var p = new Profile { Name = name };
      // Only the copies this Rhino loads count: in Rhino 8 the Rhino 7 copy of a package (or an old version) has
      // no .no8 and would otherwise make a disabled plug-in look enabled.
      // Group by key: if any loaded copy of a name is enabled, the name counts as enabled.
      foreach (var g in entries.Where(e => e.SearchedByThisRhino)
                               .GroupBy(e => e.Key, PathUtil.Comparer).OrderBy(g => g.Key, PathUtil.Comparer))
        (g.Any(e => !e.Disabled) ? p.Enabled : p.Disabled).Add(g.Key);
      return p;
    }

    /// <summary>The wanted state (true = enabled) for every entry this profile mentions.</summary>
    public List<KeyValuePair<GhaEntry, bool>> Plan(IEnumerable<GhaEntry> entries)
    {
      var on = new HashSet<string>(Enabled, PathUtil.Comparer);
      var off = new HashSet<string>(Disabled, PathUtil.Comparer);
      var plan = new List<KeyValuePair<GhaEntry, bool>>();
      foreach (var e in entries.Where(x => x.SearchedByThisRhino))
      {
        if (on.Contains(e.Key)) plan.Add(new KeyValuePair<GhaEntry, bool>(e, true));
        else if (off.Contains(e.Key)) plan.Add(new KeyValuePair<GhaEntry, bool>(e, false));
      }
      return plan;
    }
  }

  [DataContract]
  public sealed class SettingsData
  {
    [DataMember(Order = 0)] public int FormatVersion { get; set; } = 1;
    [DataMember(Order = 1)] public List<Profile> Profiles { get; set; } = new List<Profile>();

    /// <summary>Full paths of the .no6 files this plug-in created.</summary>
    [DataMember(Order = 2)] public List<string> ManagedNo6 { get; set; } = new List<string>();

    /// <summary>File-name keys the user disabled with this plug-in (used to re-disable updated packages).</summary>
    [DataMember(Order = 3)] public List<string> DesiredDisabled { get; set; } = new List<string>();

    [DataMember(Order = 4, Name = "KeepPackagesDisabledAfterUpdate")]
    bool? _keepDisabled;

    /// <summary>On by default.</summary>
    public bool KeepPackagesDisabledAfterUpdate
    {
      get => _keepDisabled ?? true;
      set => _keepDisabled = value;
    }

    [OnDeserialized]
    void Fix(StreamingContext _)
    {
      Profiles = (Profiles ?? new List<Profile>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name)).ToList();
      ManagedNo6 = ManagedNo6 ?? new List<string>();
      DesiredDisabled = DesiredDisabled ?? new List<string>();
    }

    public Profile FindProfile(string name) =>
      Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Adds the profile, replacing one with the same name.</summary>
    public void SaveProfile(Profile profile)
    {
      Profiles.RemoveAll(p => string.Equals(p.Name, profile.Name, StringComparison.CurrentCultureIgnoreCase));
      Profiles.Add(profile);
      Profiles.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }
  }

  /// <summary>Loads and saves <see cref="SettingsData"/> as indented JSON. Writes are atomic.</summary>
  public sealed class SettingsStore
  {
    public SettingsStore(string filePath) { FilePath = filePath; }

    public string FilePath { get; }

    /// <summary>Set when the file existed but could not be read; it was renamed to this path.</summary>
    public string BackupOfBrokenFile { get; private set; }

    static readonly DataContractJsonSerializer Serializer =
      new DataContractJsonSerializer(typeof(SettingsData), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

    public SettingsData Load()
    {
      if (!File.Exists(FilePath)) return new SettingsData();
      try
      {
        using (var s = File.OpenRead(FilePath))
          return (SettingsData)Serializer.ReadObject(s) ?? new SettingsData();
      }
      catch (Exception)
      {
        // Never lose the user's file silently: keep it next to the new one.
        try
        {
          BackupOfBrokenFile = FilePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
          File.Move(FilePath, BackupOfBrokenFile);
        }
        catch { BackupOfBrokenFile = null; }
        return new SettingsData();
      }
    }

    public void Save(SettingsData data)
    {
      var dir = Path.GetDirectoryName(FilePath);
      if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

      var tmp = FilePath + ".tmp";
      using (var stream = File.Create(tmp))
      using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, new UTF8Encoding(false), ownsStream: false, indent: true, indentChars: "  "))
      {
        Serializer.WriteObject(writer, data);
        writer.Flush();
      }

      if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
      else File.Move(tmp, FilePath);
    }
  }
}
