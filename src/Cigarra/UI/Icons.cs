using System;
using System.Drawing;

namespace Cigarra.UI
{
  /// <summary>Icons embedded in the .gha (Resources\cigarra-*.png). Not covered by the MIT licence, see NOTICE.</summary>
  internal static class Icons
  {
    static Bitmap _16, _24, _32;
    static Icon _window;

    public static Bitmap Icon16 => _16 ?? (_16 = Load("cigarra-16.png"));
    public static Bitmap Icon24 => _24 ?? (_24 = Load("cigarra-24.png"));
    public static Bitmap Icon32 => _32 ?? (_32 = Load("cigarra-32.png"));

    /// <summary>Window icon (title bar).</summary>
    public static Icon Window
    {
      get
      {
        if (_window == null && Icon32 != null)
          try { _window = Icon.FromHandle(Icon32.GetHicon()); } catch { }
        return _window;
      }
    }

    static Bitmap Load(string name)
    {
      try
      {
        using (var stream = typeof(Icons).Assembly.GetManifestResourceStream("Cigarra.Resources." + name))
        {
          if (stream == null) return null;
          // GDI+ needs the stream alive for the bitmap's lifetime: copy it into an independent bitmap.
          using (var tmp = new Bitmap(stream)) return new Bitmap(tmp);
        }
      }
      catch { return null; }
    }
  }
}
