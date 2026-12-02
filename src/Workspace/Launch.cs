using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Workspace
{
    public readonly record struct Check(bool Ok, string Message);

    /// <summary>Pistas para reconocer la ventana que abre cada elemento.</summary>
    public sealed class LaunchHint
    {
        public string Proc = "";
        public string Cls = "";
        public string File = "";
    }

    public sealed class LaunchException : Exception
    {
        public LaunchException(string message) : base(message) { }
    }

    /// <summary>Resultado de cerrar los procesos con un nombre.</summary>
    public enum KillResult { Absent, Closed, Partial, Denied }

    /// <summary>Validar y abrir elementos, cerrar procesos.</summary>
    public static class Launch
    {
        static readonly Regex SchemeRx = new(@"^[a-z][a-z0-9+.\-]*:", RegexOptions.IgnoreCase);
        static readonly Regex DriveRx = new(@"^[a-z]:[\\/]", RegexOptions.IgnoreCase);
        static readonly Regex KillNameRx = new(@"^[\w .\-]+\.exe$", RegexOptions.IgnoreCase);

        /// <summary>
        /// Esquemas que nunca se abren como «Juego / URI»: ejecutan archivos o programas del sistema
        /// y se han usado para ataques (file:, ms-msdt:, search-ms:...). Para abrir un programa está el tipo «Aplicación», que se ve.
        /// </summary>
        public static readonly HashSet<string> BlockedSchemes = new(StringComparer.OrdinalIgnoreCase)
        {
            "file", "ms-msdt", "search-ms", "search", "ms-officecmd", "ms-appinstaller", "ms-cxh", "ms-cxh-full",
            "javascript", "vbscript", "shell", "res", "mk", "its", "ms-its", "hcp", "ms-help", "ldap", "ms-excel", "ms-word", "ms-powerpoint",
        };

        /// <summary>
        /// Procesos que nunca se cierran desde «Cerrar programas antes de empezar»:
        /// son parte de Windows (cerrarlos cuelga la sesión o provoca una pantalla azul) o el antivirus.
        /// </summary>
        public static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
        {
            "explorer.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "lsass.exe", "lsaiso.exe", "services.exe", "smss.exe",
            "svchost.exe", "dwm.exe", "system.exe", "registry.exe", "sihost.exe", "fontdrvhost.exe", "ctfmon.exe", "taskhostw.exe",
            "runtimebroker.exe", "startmenuexperiencehost.exe", "shellexperiencehost.exe", "searchhost.exe", "textinputhost.exe",
            "msmpeng.exe", "nissrv.exe", "securityhealthservice.exe", "securityhealthsystray.exe", "audiodg.exe", "conhost.exe",
            "spoolsv.exe", "logonui.exe", "userinit.exe", "dllhost.exe", "workspace.exe",
        };

        /// <param name="CanRestore">Entiende --restore-last-session (los navegadores basados en Chromium; Firefox no).</param>
        sealed record BrowserDef(string Exe, string Flag, string Proc, bool CanRestore);

        static readonly Dictionary<string, BrowserDef> Browsers = new()
        {
            ["msedge"] = new BrowserDef("msedge.exe", "--new-window", "msedge", true),
            ["chrome"] = new BrowserDef("chrome.exe", "--new-window", "chrome", true),
            ["firefox"] = new BrowserDef("firefox.exe", "-new-window", "firefox", false),
            ["brave"] = new BrowserDef("brave.exe", "--new-window", "brave", true),
        };

        /// <summary>
        /// Editores que vuelven a abrir solos la carpeta y los archivos de la última vez (VS Code y sus variantes).
        /// Si al arrancar reciben un archivo, abren solo ese archivo sin la carpeta y la sesión anterior se pierde:
        /// por eso nunca se les pasa el «último archivo».
        /// </summary>
        static readonly HashSet<string> SessionEditors = new(StringComparer.OrdinalIgnoreCase) { "Code", "Code - Insiders", "VSCodium" };

        static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["wt"] = "WindowsTerminal",
            ["code"] = "Code",
        };

        static string defaultBrowser;
        static bool browserChecked;

        public static string Expand(string s) => Environment.ExpandEnvironmentVariables(s ?? "").Trim();
        static bool HasSep(string s) => s.IndexOfAny(new[] { '\\', '/' }) >= 0 || (s.Length > 1 && s[1] == ':');
        public static string NormalizeUrl(string p) => SchemeRx.IsMatch(p) ? p : "https://" + p;
        static string Quote(string s) => "\"" + s + "\"";

        public static Check Validate(WorkspaceItem it) => Validate(it.Type, it.Path);

        /// <summary>Comprueba la ruta de un elemento. Puede tardar con rutas de red: llamar desde un hilo de fondo.</summary>
        public static Check Validate(string type, string path)
        {
            var raw = (path ?? "").Trim();
            if (raw.Length == 0) return new Check(false, Loc.T("Falta la ruta o comando."));
            var p = Expand(raw);
            switch (type)
            {
                case ItemTypes.Url:
                    return Uri.TryCreate(NormalizeUrl(p), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps)
                        ? new Check(true, Loc.T("URL válida"))
                        : new Check(false, Loc.T("La URL no es válida. Debe empezar con http:// o https://"));
                case ItemTypes.Uri:
                {
                    var m = SchemeRx.Match(p);
                    if (!m.Success || DriveRx.IsMatch(p) || p.StartsWith("\\\\"))
                        return new Check(false, Loc.T("Debe tener formato esquema:..., por ejemplo steam://rungameid/252950"));
                    var scheme = m.Value.TrimEnd(':');
                    if (BlockedSchemes.Contains(scheme))
                        return new Check(false, Loc.F("Por seguridad no se abren enlaces «{0}:». Para abrir un programa usa el tipo «Aplicación».", scheme));
                    return new Check(true, Loc.T("URI válida"));
                }
                case ItemTypes.Folder:
                    if (Directory.Exists(p)) return new Check(true, Loc.T("Carpeta encontrada"));
                    return new Check(false, File.Exists(p) ? Loc.T("La ruta es un archivo, no una carpeta.") : Loc.T("La carpeta no existe."));
                case ItemTypes.App:
                    if (!HasSep(p)) return new Check(true, Loc.T("Se buscará entre las apps registradas de Windows"));
                    return File.Exists(p) ? new Check(true, Loc.T("Archivo encontrado")) : new Check(false, Loc.T("El archivo no existe."));
                default:
                    return new Check(false, Loc.T("Tipo desconocido."));
            }
        }

        /// <summary>
        /// Expande las variables de los argumentos y después reemplaza {ultimo} por el último archivo recordado
        /// (en ese orden: así un archivo con «%» en el nombre no se toma como variable).
        /// </summary>
        /// <remarks>
        /// VS Code (y sus variantes) no recibe el último archivo: así recupera solo su carpeta y sus archivos abiertos.
        /// Si no queda ningún argumento se le pasa --reuse-window: si ya estaba abierto usa esa ventana en lugar de abrir otra vacía
        /// (y si estaba cerrado, recupera la sesión igual).
        /// </remarks>
        public static (string Args, string File) ResolveArgs(WorkspaceItem it)
        {
            string a = Expand(it.Args), file = "";
            bool session = RestoresOwnSession(it.Path);
            if (it.Remember && !session)
            {
                var fallback = string.IsNullOrWhiteSpace(it.Fallback) ? "" : Expand(it.Fallback);
                if (!string.IsNullOrEmpty(it.LastFile) && File.Exists(it.LastFile)) file = it.LastFile;
                else if (fallback.Length > 0 && File.Exists(fallback)) file = fallback;
            }
            var q = file.Length > 0 ? Quote(file) : "";
            if (a.Contains("{ultimo}")) a = a.Replace("{ultimo}", q);
            else if (q.Length > 0) a = a.Length > 0 ? a + " " + q : q;
            a = a.Trim();
            if (session && a.Length == 0) a = "--reuse-window";
            return (a, file);
        }

        /// <summary>El programa es VS Code o una variante, que recupera sola su sesión (ver <see cref="SessionEditors"/>).</summary>
        public static bool RestoresOwnSession(string path)
        {
            try
            {
                var p = Expand(path);
                if (p.Length == 0) return false;
                var ext = Path.GetExtension(p);
                if (ext.Length > 0 && !ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)) return false;
                return SessionEditors.Contains(Path.GetFileNameWithoutExtension(p));
            }
            catch (ArgumentException) { return false; } // caracteres no válidos mientras se escribe la ruta
        }

        /// <summary>
        /// Argumentos para abrir una URL en un navegador conocido (null si no se conoce: se abre con el predeterminado de Windows).
        /// Con <paramref name="restoreTabs"/> y el navegador cerrado del todo, se recuperan las pestañas de la última vez
        /// (aunque el navegador esté configurado para abrir una pestaña nueva al iniciar) y la dirección no se agrega,
        /// para que no se acumule una copia en cada activación y quede a la vista la pestaña que estaba activa.
        /// Si el navegador ya está abierto (con ventanas o en segundo plano), --restore-last-session no hace nada: se abre la dirección.
        /// </summary>
        public static string BrowserArgs(string key, string url, bool restoreTabs, bool browserRunning)
        {
            if (key == null || !Browsers.TryGetValue(key, out var b)) return null;
            if (restoreTabs && b.CanRestore && !browserRunning) return "--restore-last-session";
            return $"{b.Flag} {Quote(url)}";
        }

        public static bool BrowserCanRestore(string key) => key != null && Browsers.TryGetValue(key, out var b) && b.CanRestore;

        static bool IsRunning(string proc)
        {
            var ps = Process.GetProcessesByName(proc);
            foreach (var p in ps) p.Dispose();
            return ps.Length > 0;
        }

        static string ProcHint(string p, string args)
        {
            var b = Path.GetFileNameWithoutExtension(p);
            var m = Regex.Match(args ?? "", @"--processStart\s+""?([^""\s]+?)(?:\.exe)?""?(\s|$)", RegexOptions.IgnoreCase);
            if (b.Equals("update", StringComparison.OrdinalIgnoreCase) && m.Success) b = m.Groups[1].Value;
            return Aliases.TryGetValue(b, out var alias) ? alias : b;
        }

        static void Run(ProcessStartInfo psi)
        {
            var proc = Process.Start(psi);
            proc?.Dispose();
        }

        /// <summary>Argumento para explorer.exe: sin la barra final (dentro de comillas, «\"» se leería como comilla escapada).</summary>
        public static string FolderArg(string p)
        {
            var t = p.TrimEnd('\\', '/');
            if (t.Length == 2 && t[1] == ':') return t + "\\";   // raíz de una unidad: C:\ sin comillas (no tiene espacios)
            return Quote(t);
        }

        /// <summary>Abre el elemento. Se llama desde un hilo de fondo.</summary>
        public static LaunchHint Start(WorkspaceItem it)
        {
            // Se vuelve a validar aquí: nada se abre sin pasar por las mismas reglas que muestra el editor.
            var check = Validate(it.Type, it.Path);
            if (!check.Ok) throw new LaunchException(check.Message);

            var p = Expand(it.Path);
            var hint = new LaunchHint();
            switch (it.Type)
            {
                case ItemTypes.Folder:
                    Run(new ProcessStartInfo("explorer.exe", FolderArg(p)) { UseShellExecute = true });
                    hint.Cls = "CabinetWClass";
                    hint.Proc = "explorer";
                    break;

                case ItemTypes.Url:
                {
                    var url = new Uri(NormalizeUrl(p)).AbsoluteUri; // AbsoluteUri escapa espacios y comillas: no se pueden colar argumentos
                    var key = it.Browser != "default" ? it.Browser : DefaultBrowser();
                    if (key != null && Browsers.TryGetValue(key, out var b))
                    {
                        // Ventana nueva del navegador (para poder acomodarla), o las pestañas de la última vez si se pidió y estaba cerrado.
                        bool running = it.RestoreTabs && b.CanRestore && IsRunning(b.Proc);
                        Run(new ProcessStartInfo(b.Exe, BrowserArgs(key, url, it.RestoreTabs, running)) { UseShellExecute = true });
                        hint.Proc = b.Proc;
                    }
                    else Run(new ProcessStartInfo(url) { UseShellExecute = true });
                    break;
                }

                case ItemTypes.Uri:
                    Run(new ProcessStartInfo(p) { UseShellExecute = true });
                    break;

                case ItemTypes.App:
                {
                    var ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext.Length > 0 && ext != ".exe")
                    {
                        if (ext == ".lnk") hint.Proc = Path.GetFileNameWithoutExtension(Shortcuts.Resolve(p));
                        Run(new ProcessStartInfo(p, Expand(it.Args)) { UseShellExecute = true });
                        break;
                    }
                    var (args, file) = ResolveArgs(it);
                    hint.File = file;
                    hint.Proc = ProcHint(p, args);
                    if (HasSep(p))
                    {
                        if (!File.Exists(p)) throw new LaunchException(Loc.T("No se encontró el programa. Revisa la ruta."));
                        try
                        {
                            Run(new ProcessStartInfo(p, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(p) ?? "" });
                        }
                        catch (Win32Exception e) when (e.NativeErrorCode == 740)
                        {
                            // El programa pide administrador: se abre con el aviso normal de Windows.
                            Run(new ProcessStartInfo(p, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(p) ?? "" });
                        }
                    }
                    else Run(new ProcessStartInfo(p, args) { UseShellExecute = true });
                    break;
                }

                default:
                    throw new LaunchException(Loc.T("Tipo desconocido."));
            }
            return hint;
        }

        // ---------------- Cerrar procesos ----------------

        /// <summary>
        /// Limpia la lista «Cerrar programas»: agrega .exe, quita repetidos y nombres raros.
        /// Los procesos de Windows protegidos van a <paramref name="refused"/> y nunca se cierran.
        /// </summary>
        public static List<string> NormalizeKill(IEnumerable<string> raw, List<string> refused = null)
        {
            var result = new List<string>();
            foreach (var s0 in raw ?? Enumerable.Empty<string>())
            {
                var s = (s0 ?? "").Trim();
                if (s.Length == 0) continue;
                if (!s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s += ".exe";
                if (!KillNameRx.IsMatch(s)) continue;
                if (ProtectedProcesses.Contains(s)) { refused?.Add(s); continue; }
                if (!result.Contains(s, StringComparer.OrdinalIgnoreCase)) result.Add(s);
            }
            return result;
        }

        /// <summary>
        /// Cierra los procesos con esos nombres. Primero les pide que se cierren (como al tocar la X, para que puedan guardar),
        /// espera hasta <paramref name="graceMs"/> y recién entonces cierra a la fuerza los que siguen abiertos, con sus procesos hijos.
        /// </summary>
        public static Dictionary<string, KillResult> KillMany(IEnumerable<string> exeNames, int graceMs = 3000)
        {
            int self = Compat.ProcessId;
            var res = new Dictionary<string, KillResult>(StringComparer.OrdinalIgnoreCase);
            var all = new List<(string Name, Process Proc)>();
            foreach (var exe in exeNames)
            {
                if (ProtectedProcesses.Contains(exe)) { res[exe] = KillResult.Absent; continue; }
                var procs = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Where(p => p.Id != self).ToList();
                res[exe] = KillResult.Absent;
                foreach (var p in procs) all.Add((exe, p));
            }

            // 1) Pedir que se cierren
            foreach (var (_, p) in all)
            {
                try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
            }

            // 2) Esperar un poco
            var deadline = DateTime.UtcNow.AddMilliseconds(graceMs);
            foreach (var (_, p) in all)
            {
                int left = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
                try { p.WaitForExit(left); } catch { }
            }

            // 3) A la fuerza los que quedaron
            var anyOk = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var anyDenied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, p) in all)
            {
                try
                {
                    bool exited;
                    try { exited = p.HasExited; } catch (Win32Exception) { anyDenied.Add(name); continue; }
                    if (!exited) Processes.KillTree(p);
                    anyOk.Add(name);
                }
                catch (Win32Exception) { anyDenied.Add(name); }
                catch (AggregateException) { anyOk.Add(name); anyDenied.Add(name); }
                catch (InvalidOperationException) { anyOk.Add(name); } // ya se había cerrado
                catch (Exception e) { Log.Error("Launch.KillMany " + name, e); anyDenied.Add(name); }
                finally { p.Dispose(); }
            }
            foreach (var name in res.Keys.ToList())
            {
                bool ok = anyOk.Contains(name), denied = anyDenied.Contains(name);
                if (ok || denied) res[name] = denied ? (ok ? KillResult.Partial : KillResult.Denied) : KillResult.Closed;
            }
            return res;
        }

        // ---------------- Mensajes ----------------

        public static string Friendly(Exception e)
        {
            switch (e)
            {
                case LaunchException _: return e.Message;
                case Win32Exception w:
                    return w.NativeErrorCode switch
                    {
                        2 or 3 => Loc.T("No se encontró el programa o el archivo. Revisa la ruta."),
                        5 => Loc.T("Permiso denegado al abrir el programa."),
                        1155 => Loc.T("No hay ninguna app asociada a este enlace o tipo de archivo."),
                        1223 => Loc.T("Se canceló la apertura."),
                        _ => Loc.F("Windows no pudo abrirlo (error {0}).", w.NativeErrorCode),
                    };
                case UnauthorizedAccessException _: return Loc.T("No hay permiso para usar ese archivo o carpeta.");
                case FileNotFoundException _:
                case DirectoryNotFoundException _: return Loc.T("No se encontró el programa o el archivo. Revisa la ruta.");
                case PathTooLongException _: return Loc.T("La ruta es demasiado larga.");
                case IOException _: return Loc.T("El archivo está en uso o no se pudo leer. Prueba de nuevo en unos segundos.");
                case UriFormatException _: return Loc.T("La URL no es válida. Debe empezar con http:// o https://");
                default:
                    Log.Error("Launch.Friendly (sin traducir)", e);
                    return Loc.T("Ocurrió un error inesperado. El detalle quedó en el registro (workspace.log).");
            }
        }

        static string DefaultBrowser()
        {
            if (browserChecked) return defaultBrowser;
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
                var id = ((k?.GetValue("ProgId") as string) ?? "").ToLowerInvariant();
                defaultBrowser = id.Contains("edge") ? "msedge"
                    : id.Contains("chrome") ? "chrome"
                    : id.Contains("firefox") ? "firefox"
                    : id.Contains("brave") ? "brave"
                    : null;
            }
            catch (Exception e) { Log.Error("Launch.DefaultBrowser", e); defaultBrowser = null; }
            browserChecked = true;
            return defaultBrowser;
        }
    }

    /// <summary>
    /// Lee el destino de accesos directos (.lnk) con la interfaz IShellLink de Windows.
    /// (Antes se usaba WScript.Shell, que algunas empresas bloquean y que necesitaba "dynamic").
    /// </summary>
    public sealed class Shortcuts : IDisposable
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLinkCom { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, uint flags);
            // El resto de los métodos de la interfaz no se usan, pero deben existir en el mismo orden.
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCmd);
            void SetShowCmd(int showCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int icon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string rel, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        object link;

        public Shortcuts() { link = new ShellLinkCom(); }

        /// <summary>Destino del acceso directo, o "" si no se puede leer.</summary>
        public string Target(string lnk)
        {
            try
            {
                ((IPersistFile)link).Load(lnk, 0); // STGM_READ
                var sb = new StringBuilder(1024);
                ((IShellLinkW)link).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return sb.ToString();
            }
            catch { return ""; }
        }

        public void Dispose()
        {
            if (link != null) { Marshal.FinalReleaseComObject(link); link = null; }
        }

        public static string Resolve(string lnk)
        {
            try { using (var s = new Shortcuts()) return s.Target(lnk); }
            catch (Exception e) { Log.Error("Shortcuts.Resolve", e); return ""; }
        }
    }

    /// <summary>Busca en "Recientes" de Windows el último archivo abierto de ciertos tipos.</summary>
    public static class RecentFiles
    {
        public static Dictionary<string, string> Find(List<(string Id, HashSet<string> Exts)> wanted, DateTime sinceUtc)
        {
            var res = new Dictionary<string, string>();
            if (wanted.Count == 0) return res;

            List<FileInfo> files;
            try
            {
                var dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
                files = new DirectoryInfo(dir).GetFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(500).ToList();
            }
            catch (Exception e) { Log.Error("RecentFiles.Find", e); return res; }

            using (var reader = new Shortcuts())
            {
                foreach (var (id, exts) in wanted)
                {
                    foreach (var f in files)
                    {
                        if (f.LastWriteTimeUtc <= sinceUtc) break;
                        var inner = Path.GetFileNameWithoutExtension(f.Name);          // "apunte.pdf"
                        var ext = Path.GetExtension(inner).TrimStart('.').ToLowerInvariant();
                        if (!exts.Contains(ext)) continue;
                        var target = reader.Target(f.FullName);
                        if (target.Length > 0 && File.Exists(target)) { res[id] = target; break; }
                    }
                }
            }
            return res;
        }
    }
}
