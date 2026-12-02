using System;
using Grasshopper;
using Grasshopper.Kernel;

namespace Cigarra.Gh
{
  /// <summary>
  /// Runs while Grasshopper parses this .gha, after it has already decided which files to load.
  /// It never aborts loading: any error is written to the Rhino command line.
  /// </summary>
  public sealed class CigarraPriority : GH_AssemblyPriority
  {
    public override GH_LoadingInstruction PriorityLoad()
    {
      try { Session.Initialize(); }
      catch (Exception ex) { Rhino.RhinoApp.WriteLine("Cigarra: startup error: " + ex.Message); }

      try { MenuInstaller.Install(); }
      catch (Exception ex) { Rhino.RhinoApp.WriteLine("Cigarra: cannot add the Cigarra menu: " + ex.Message); }

      return GH_LoadingInstruction.Proceed;
    }
  }
}
