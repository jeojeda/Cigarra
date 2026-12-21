using System;
using System.Drawing;
using Grasshopper.Kernel;

namespace Cigarra.Gh
{
  public sealed class CigarraInfo : GH_AssemblyInfo
  {
    public override string Name => "Cigarra";
    public override string Description =>
      "Enable and disable other Grasshopper plug-ins (.gha) with Grasshopper's own .no6/.no8/.no9 marker files, with named profiles. Adds a 'Cigarra' menu to the Grasshopper editor.";
    public override Guid Id => new Guid("6b0f2a39-3c5e-4d8e-9a55-1f6a3b7c2e41");
    public override string AuthorName => "Juan Ojeda";
    public override string AuthorContact => "https://github.com/jeojeda/Cigarra";
    public override string Version => typeof(CigarraInfo).Assembly.GetName().Version.ToString(3);
    public override Bitmap Icon => UI.Icons.Icon24;
    public override Bitmap AssemblyIcon => UI.Icons.Icon24;
    public override GH_LibraryLicense License => GH_LibraryLicense.opensource;
  }
}
