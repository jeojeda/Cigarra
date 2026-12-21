using System;
using System.Globalization;

namespace Cigarra.UI
{
  /// <summary>UI texts in Spanish or English, following Rhino's language (English otherwise).</summary>
  internal static class S
  {
    static bool? _es;

    public static bool Spanish
    {
      get
      {
        if (_es == null)
        {
          try
          {
            int lcid = Rhino.ApplicationSettings.AppearanceSettings.LanguageIdentifier;
            _es = (lcid & 0x3FF) == 0x0A; // LANG_SPANISH, any region
          }
          catch
          {
            _es = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";
          }
        }
        return _es.Value;
      }
    }

    static string T(string es, string en) => Spanish ? es : en;

    /// <summary>".no6" in Rhino 7, ".no8" in Rhino 8.</summary>
    static string X => Core.No6Manager.Extension;

    // Menu
    public static string Menu => "Cigarra";
    public static string MenuManage => T("Gestionar plugins…", "Manage plug-ins…");
    public static string MenuApplyProfile => T("Aplicar perfil", "Apply profile");
    public static string MenuNoProfiles => T("(no hay perfiles guardados)", "(no saved profiles)");
    public static string MenuUninstall => T("Desinstalar Cigarra", "Uninstall Cigarra");
    public static string MenuRestoreAll => T("1. Restaurar todos los plugins", "1. Restore all plug-ins");
    public static string MenuUninstallHint => T("2. Luego desinstala Cigarra en el Package Manager", "2. Then uninstall Cigarra in the Package Manager");
    public static string ConfirmRestoreAll => T(
      "Se borrarán todos los archivos de desactivación que creó Cigarra, en todas las versiones de Rhino, para que todos los plugins se vuelvan a cargar al reiniciar. Los que creó Grasshopper u otra herramienta no se tocan, y los perfiles se conservan.\n\n¿Continuar?",
      "This deletes every marker file Cigarra created, for every Rhino version, so all plug-ins load again after restarting Rhino. Markers created by Grasshopper or other tools are left alone, and profiles are kept.\n\nContinue?");
    public static string RestoredAll(int n) => T(
      $"{n} plugin(s) se volverán a cargar al reiniciar Rhino. Ya puedes desinstalar Cigarra.",
      $"{n} plug-in(s) will load again after restarting Rhino. You can now uninstall Cigarra.");
    public static string MenuOpenLibraries => T("Abrir la carpeta Libraries", "Open the Libraries folder");
    public static string MenuOpenSettings => T("Abrir la carpeta de configuración", "Open the settings folder");
    public static string MenuRestartHint => T("Los cambios se aplican al reiniciar Rhino", "Changes take effect when Rhino restarts");
    public static string MenuPending(int n) => T($"{n} cambio(s) pendiente(s): reinicia Rhino", $"{n} pending change(s): restart Rhino");

    // Window
    public static string Title => T("Cigarra: plugins de Grasshopper", "Cigarra: Grasshopper plug-ins");
    public static string Banner => T(
      "Los cambios se aplican al REINICIAR RHINO. .NET no puede descargar un plugin que ya está cargado: " +
      $"desactivar uno crea un archivo {X} junto al .gha y Grasshopper lo ignorará en el próximo inicio. " +
      Scope + "Los .gha nunca se mueven ni se borran.",
      "Changes take effect when you RESTART RHINO. .NET cannot unload a plug-in that is already loaded: " +
      $"disabling one creates a {X} file next to the .gha and Grasshopper will skip it the next time it starts. " +
      Scope + ".gha files are never moved or deleted.");

    /// <summary>.no8 (Rhino 8.8+) only affects this Rhino; .no6 is shared by Rhino 7 and Rhino 8.0-8.7.</summary>
    static string Scope => X == ".no6"
      ? T("Rhino 7 y Rhino 8 anteriores a 8.8 comparten este archivo. ", "Rhino 7 and Rhino 8 before 8.8 share this file. ")
      : T("Solo afecta a esta versión de Rhino. ", "It only affects this Rhino version. ");
    public static string BannerPending(int n) => T(
      $"Hay {n} cambio(s) pendiente(s) (filas resaltadas). Reinicia Rhino para aplicarlos.",
      $"There are {n} pending change(s) (highlighted rows). Restart Rhino to apply them.");
    public static string BannerNoPending => T("No hay cambios pendientes.", "No pending changes.");
    public static string Search => T("Buscar:", "Search:");
    public static string SourceFilter => T("Origen:", "Source:");
    public static string StateFilter => T("Mostrar:", "Show:");
    public static string Refresh => T("Actualizar", "Refresh");
    public static string Profile => T("Perfil:", "Profile:");
    public static string Apply => T("Aplicar", "Apply");
    public static string SaveAs => T("Guardar como…", "Save as…");
    public static string Overwrite => T("Sobrescribir", "Overwrite");
    public static string Delete => T("Eliminar", "Delete");
    public static string EnableAll => T("Activar todo", "Enable all");
    public static string DisableAll => T("Desactivar todo", "Disable all");
    public static string AllTip => T("Afecta a los plugins que se ven en la lista con la búsqueda y los filtros actuales, salvo los que esta versión de Rhino no carga.",
                                      "Affects the plug-ins shown in the list with the current search and filters, except those this Rhino does not load.");
    public static string KeepDisabled => T("Mantener desactivados los paquetes al actualizarlos", "Keep packages disabled when they are updated");
    public static string KeepDisabledTip => T(
      $"El Package Manager instala cada versión nueva en otra carpeta, sin el {X} de la anterior, así que un paquete " +
      $"actualizado vuelve activado. Con esta opción, al iniciar Grasshopper se vuelve a crear el {X} de los paquetes " +
      "que desactivaste aquí (efectivo desde el siguiente reinicio).",
      $"The Package Manager installs each new version in another folder, without the previous {X}, so an updated " +
      $"package comes back enabled. With this option, when Grasshopper starts it re-creates the {X} of packages you " +
      "disabled here (effective from the next restart).");
    public static string Close => T("Cerrar", "Close");
    public static string ElsewhereLabel => T("(cargado desde otra carpeta)", "(loaded from elsewhere)");
    public static string DetElsewhere => T(
      "Grasshopper cargó este archivo desde una carpeta que Cigarra no recorre (por ejemplo, la de un instalador o la de otro plugin). Desactivarlo crea el archivo de desactivación junto a él; si al reiniciar sigue cargándose, es que se carga por otro mecanismo y hay que desinstalarlo con su propio instalador.",
      "Grasshopper loaded this file from a folder Cigarra does not scan (for example an installer's or another plug-in's folder). Disabling it creates the marker file next to it; if it still loads after a restart, it is loaded by another mechanism and must be removed with its own installer.");
    // User Objects (.ghuser): listed for information, never changed
    public static string UoNext => T("Siempre se carga (no se puede desactivar)", "Always loads (cannot be disabled)");
    public static string UoFiles(int n) => n + " .ghuser";
    public static string UoStillLoad(int n) => T($"⚠ {n} .ghuser se siguen cargando", $"⚠ {n} .ghuser still load");
    public static string DetUo => T(
      "User Objects (.ghuser). Grasshopper carga todos los .ghuser de esta carpeta (y de sus subcarpetas) en cada inicio, sin mirar ningún archivo de desactivación: esos archivos solo sirven para .gha. Cigarra los muestra para que se entienda de dónde sale cada pestaña, pero no los cambia. Para dejar de cargarlos hay que mover o borrar los .ghuser a mano (o desinstalar el paquete).",
      "User Objects (.ghuser). Grasshopper loads every .ghuser in this folder (and its subfolders) at each start, without checking any marker file: markers only work for .gha files. Cigarra lists them so you can tell where each tab comes from, but never changes them. To stop loading them, move or delete the .ghuser files yourself (or uninstall the package).");
    public static string DetUoFiles => T("Archivos", "Files");
    public static string DetPackageUo(int n) => T(
      $"⚠ Este paquete también trae {n} User Object(s) (.ghuser). Grasshopper los carga aunque el .gha esté desactivado, así que su pestaña puede seguir apareciendo:",
      $"⚠ This package also has {n} User Object(s) (.ghuser). Grasshopper loads them even when the .gha is disabled, so its tab may still show up:");
    public static string UoCannotDisable => T(
      "Los User Objects (.ghuser) no se pueden desactivar con Cigarra: Grasshopper los carga siempre. Están en la lista solo como información.",
      "User Objects (.ghuser) cannot be disabled with Cigarra: Grasshopper always loads them. They are listed for information only.");
    public static string NotSearchedCannotChange => T(
      $"Este Rhino no carga este archivo (es de otra versión de Rhino, o una versión antigua del paquete), así que un {X} aquí no haría nada. Desactívalo desde el Rhino que lo carga.",
      $"This Rhino does not load this file (it belongs to another Rhino version, or is an old package version), so a {X} here would do nothing. Disable it from the Rhino that loads it.");
    public static string ShowOthers => T("Mostrar también los que este Rhino no carga", "Also show plug-ins this Rhino does not load");
    public static string OffIn(string rhinos) => T("desactivado en " + rhinos, "off in " + rhinos);
    public static string DuplicateTag => T("duplicado", "duplicate");
    public static string DetDuplicates => T(
      "Duplicado: este Rhino también carga el mismo ensamblado desde (Grasshopper avisará de conflictos de ID):",
      "Duplicate: this Rhino also loads the same assembly from (Grasshopper will report ID conflicts):");
    public static string CtxKeepThis => T("Conservar esta copia y desactivar las duplicadas", "Keep this copy, disable the duplicates");
    public static string ConfirmKeepThis(string keep, string others) => T(
      $"Conservar:\n  {keep}\n\nDesactivar (no se borra nada):\n{others}\n\n¿Continuar?",
      $"Keep:\n  {keep}\n\nDisable (nothing is deleted):\n{others}\n\nContinue?");

    // Filters
    public static string All => T("Todos", "All");
    public static string Enabled => T("Activados", "Enabled");
    public static string Disabled => T("Desactivados", "Disabled");
    public static string LoadedNow => T("Cargados ahora", "Loaded now");
    public static string NotLoadedNow => T("No cargados ahora", "Not loaded now");
    public static string PendingOnly => T("Con cambio pendiente", "With pending change");

    public static string SourceName(Core.PluginSource s)
    {
      switch (s)
      {
        case Core.PluginSource.Libraries: return "Libraries";
        case Core.PluginSource.Package: return T("Paquete", "Package");
        case Core.PluginSource.DevFolder: return T("Carpeta de desarrollo", "Developer folder");
        case Core.PluginSource.UserObjects: return "User Objects";
        default: return T("Otra (instalador)", "Other (installer)");
      }
    }

    // Columns
    public static string ColPlugin => "Plugin";
    public static string ColSource => T("Origen", "Source");
    public static string ColSession => T("En esta sesión", "This session");
    public static string ColNext => T("Al reiniciar", "After restart");
    public static string ColComponents => T("Componentes", "Components");
    public static string ColTabs => T("Pestañas", "Tabs");
    public static string ColPath => T("Ruta", "Path");

    // Cell values
    public static string StLoaded => T("Cargado", "Loaded");
    public static string StDisabled => T("No cargado (desactivado)", "Not loaded (disabled)");
    public static string StNotSearched => T("No lo busca esta versión de Rhino", "Not looked at by this Rhino");
    public static string StNew => T("No cargado (archivo nuevo)", "Not loaded (new file)");
    public static string StNotLoaded => T("No cargado (duplicado o error)", "Not loaded (duplicate or error)");
    public static string NextLoads => T("Se cargará", "Will load");
    public static string NextSkipped => T("No se cargará", "Will not load");
    public static string NextNA => "—";
    public static string ForeignNo6 => T($" ({X} externo)", $" (external {X})");
    public static string Unknown => T("(se sabe al cargarlo)", "(known once loaded)");

    // Details
    public static string DetFile => T("Archivo", "File");
    public static string DetNo6 => T($"Archivo {X}", $"{X} file");
    public static string DetOtherRhinos => T("Desactivado en otro Rhino", "Disabled in another Rhino");
    public static string DetNo6None => T("no existe", "none");
    public static string DetNo6Ours => T("creado por Cigarra", "created by Cigarra");
    public static string DetNo6Foreign => T("creado por Grasshopper u otra herramienta", "created by Grasshopper or another tool");
    public static string DetVersion => T("Versión", "Version");
    public static string DetAuthor => T("Autor", "Author");
    public static string DetNotLoaded => T(
      "Este plugin no está cargado en esta sesión, así que no se pueden listar sus componentes.",
      "This plug-in is not loaded in this session, so its components cannot be listed.");
    public static string DetNoComponents => T("(no aporta componentes)", "(contributes no components)");
    public static string Selected(int shown, int total) => T($"{shown} de {total} plugins", $"{shown} of {total} plug-ins");
    public static string SettingsAt(string p) => T("Configuración: " + p, "Settings: " + p);

    // Context menu
    public static string CtxOpenFolder => T("Abrir carpeta", "Open folder");
    public static string CtxEnableSelected => T("Activar seleccionados", "Enable selected");
    public static string CtxDisableSelected => T("Desactivar seleccionados", "Disable selected");
    public static string CtxCopyPath => T("Copiar ruta", "Copy path");

    // Dialogs
    public static string ConfirmAll(bool enable, int n) => enable
      ? T($"¿Activar los {n} plugins mostrados?", $"Enable the {n} plug-ins shown?")
      : T($"¿Desactivar los {n} plugins mostrados?", $"Disable the {n} plug-ins shown?");
    public static string ConfirmForeign(int n, string list) => T(
      $"{n} plugin(s) están desactivados por un {X} que no creó Cigarra (por ejemplo, desde el diálogo de carga de Grasshopper o GrasshopperIgnorePlugin):\n\n{list}\n¿Borrar también esos {X} para activarlos?",
      $"{n} plug-in(s) are disabled by a {X} that Cigarra did not create (for example from Grasshopper's loading dialog or GrasshopperIgnorePlugin):\n\n{list}\nDelete those {X} files too, to enable them?");
    public static string ProfileName => T("Nombre del perfil:", "Profile name:");
    public static string ProfileNew => T("Nuevo perfil", "New profile");
    public static string ProfileExists(string n) => T($"Ya existe un perfil «{n}». ¿Reemplazarlo?", $"A profile \"{n}\" already exists. Replace it?");
    public static string ProfileOverwrite(string n) => T($"¿Guardar el estado actual en el perfil «{n}»?", $"Save the current state into profile \"{n}\"?");
    public static string ProfileDelete(string n) => T($"¿Eliminar el perfil «{n}»? (no cambia ningún plugin)", $"Delete profile \"{n}\"? (no plug-in is changed)");
    public static string ProfileApply(string n, int on, int off) => T(
      $"Aplicar el perfil «{n}»: se activarán {on} plugin(s) y se desactivarán {off}. Los que ya están así, los que no están en el perfil y los que esta versión de Rhino no carga no se tocan.\n\n¿Continuar?",
      $"Apply profile \"{n}\": {on} plug-in(s) will be enabled and {off} disabled. Plug-ins already in that state, not in the profile, or not loaded by this Rhino are left alone.\n\nContinue?");
    public static string ProfileSaved(string n, int on, int off) => T(
      $"Perfil «{n}» guardado: {on} activados, {off} desactivados.", $"Profile \"{n}\" saved: {on} enabled, {off} disabled.");
    public static string Result(int changed, int failed) => failed == 0
      ? T($"{changed} cambio(s) hechos. Reinicia Rhino para aplicarlos.", $"{changed} change(s) made. Restart Rhino to apply them.")
      : T($"{changed} cambio(s) hechos, {failed} con error:", $"{changed} change(s) made, {failed} failed:");
    public static string Error => T("Error", "Error");
    public static string CannotChange(string file, string err) => T($"No se pudo cambiar {file}:\n{err}", $"Could not change {file}:\n{err}");
    public static string BrokenSettings(string p) => T(
      $"El archivo de configuración estaba dañado. Se guardó una copia en:\n{p}",
      $"The settings file was damaged. A copy was kept at:\n{p}");
    public static string Reapplied(int n, string list) => T(
      $"Se volvieron a desactivar {n} archivo(s) de paquetes actualizados que tenías desactivados:\n{list}\nSi ya estaban cargados, siguen así hasta que reinicies Rhino.",
      $"{n} file(s) of updated packages you had disabled were disabled again:\n{list}\nIf they were already loaded, they stay loaded until you restart Rhino.");
  }
}
