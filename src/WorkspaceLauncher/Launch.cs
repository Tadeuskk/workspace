using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WorkspaceLauncher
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

    /// <summary>Validar y abrir elementos, cerrar procesos.</summary>
    public static class Launch
    {
        static readonly Regex SchemeRx = new(@"^[a-z][a-z0-9+.\-]*:", RegexOptions.IgnoreCase);
        static readonly Regex DriveRx = new(@"^[a-z]:[\\/]", RegexOptions.IgnoreCase);

        sealed record BrowserDef(string Exe, string Flag, string Proc);

        static readonly Dictionary<string, BrowserDef> Browsers = new()
        {
            ["msedge"] = new BrowserDef("msedge.exe", "--new-window", "msedge"),
            ["chrome"] = new BrowserDef("chrome.exe", "--new-window", "chrome"),
            ["firefox"] = new BrowserDef("firefox.exe", "-new-window", "firefox"),
            ["brave"] = new BrowserDef("brave.exe", "--new-window", "brave"),
        };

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

        public static Check Validate(WorkspaceItem it)
        {
            var raw = (it.Path ?? "").Trim();
            if (raw.Length == 0) return new Check(false, Loc.T("Falta la ruta o comando."));
            var p = Expand(raw);
            switch (it.Type)
            {
                case "url":
                    return Uri.TryCreate(NormalizeUrl(p), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps)
                        ? new Check(true, Loc.T("URL válida"))
                        : new Check(false, Loc.T("La URL no es válida. Debe empezar con http:// o https://"));
                case "uri":
                    return SchemeRx.IsMatch(p) && !DriveRx.IsMatch(p)
                        ? new Check(true, Loc.T("URI válida"))
                        : new Check(false, Loc.T("Debe tener formato esquema:..., por ejemplo steam://rungameid/252950"));
                case "folder":
                    if (Directory.Exists(p)) return new Check(true, Loc.T("Carpeta encontrada"));
                    return new Check(false, File.Exists(p) ? Loc.T("La ruta es un archivo, no una carpeta.") : Loc.T("La carpeta no existe."));
                case "app":
                    if (!HasSep(p)) return new Check(true, Loc.T("Se buscará entre las apps registradas de Windows"));
                    return File.Exists(p) ? new Check(true, Loc.T("Archivo encontrado")) : new Check(false, Loc.T("El archivo no existe."));
                default:
                    return new Check(false, Loc.T("Tipo desconocido."));
            }
        }

        /// <summary>Reemplaza {ultimo} por el último archivo recordado (o el archivo por defecto).</summary>
        public static (string Args, string File) ResolveArgs(WorkspaceItem it)
        {
            string a = it.Args ?? "", file = "";
            if (it.Remember)
            {
                var fallback = string.IsNullOrWhiteSpace(it.Fallback) ? "" : Expand(it.Fallback);
                if (!string.IsNullOrEmpty(it.LastFile) && File.Exists(it.LastFile)) file = it.LastFile;
                else if (fallback.Length > 0 && File.Exists(fallback)) file = fallback;
            }
            var q = file.Length > 0 ? Quote(file) : "";
            a = a.Contains("{ultimo}") ? a.Replace("{ultimo}", q) : (a + " " + q);
            return (Expand(a), file);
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

        /// <summary>Abre el elemento. Se llama desde un hilo de fondo.</summary>
        public static LaunchHint Start(WorkspaceItem it)
        {
            var p = Expand(it.Path);
            var hint = new LaunchHint();
            switch (it.Type)
            {
                case "folder":
                    Run(new ProcessStartInfo("explorer.exe", Quote(p)) { UseShellExecute = true });
                    hint.Cls = "CabinetWClass";
                    hint.Proc = "explorer";
                    break;

                case "url":
                {
                    var url = new Uri(NormalizeUrl(p)).AbsoluteUri;
                    var key = it.Browser != "default" ? it.Browser : DefaultBrowser();
                    if (key != null && Browsers.TryGetValue(key, out var b))
                    {
                        // Ventana nueva del navegador, para poder acomodarla.
                        Run(new ProcessStartInfo(b.Exe, $"{b.Flag} {Quote(url)}") { UseShellExecute = true });
                        hint.Proc = b.Proc;
                    }
                    else Run(new ProcessStartInfo(url) { UseShellExecute = true });
                    break;
                }

                case "uri":
                    Run(new ProcessStartInfo(p) { UseShellExecute = true });
                    break;

                case "app":
                {
                    var ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext.Length > 0 && ext != ".exe")
                    {
                        if (ext == ".lnk") hint.Proc = Path.GetFileNameWithoutExtension(Shortcuts.Resolve(p));
                        Run(new ProcessStartInfo(p) { UseShellExecute = true });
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

        /// <summary>Cierra todos los procesos con ese nombre. Devuelve killed, partial, denied o absent.</summary>
        public static string KillAll(string exeName)
        {
            var name = Path.GetFileNameWithoutExtension(exeName);
            using (var self = Process.GetCurrentProcess())
            {
                if (name.Equals(self.ProcessName, StringComparison.OrdinalIgnoreCase)) return "absent";
            }
            var procs = Process.GetProcessesByName(name);
            if (procs.Length == 0) return "absent";
            bool any = false, denied = false;
            foreach (var p in procs)
            {
                try { p.KillTree(); any = true; }
                catch (Win32Exception) { denied = true; }
                catch (AggregateException) { any = true; denied = true; }
                catch (InvalidOperationException) { }
                catch (NotSupportedException) { }
                finally { p.Dispose(); }
            }
            return denied ? (any ? "partial" : "denied") : "killed";
        }

        public static string Friendly(Exception e)
        {
            if (e is LaunchException) return e.Message;
            if (e is Win32Exception w)
            {
                return w.NativeErrorCode switch
                {
                    2 or 3 => Loc.T("No se encontró el programa o el archivo. Revisa la ruta."),
                    5 => Loc.T("Permiso denegado al abrir el programa."),
                    1155 => Loc.T("No hay ninguna app asociada a este enlace o tipo de archivo."),
                    1223 => Loc.T("Se canceló la apertura."),
                    _ => w.Message,
                };
            }
            return e.Message;
        }

        static string DefaultBrowser()
        {
            if (browserChecked) return defaultBrowser;
            browserChecked = true;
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
            catch { defaultBrowser = null; }
            return defaultBrowser;
        }
    }

    /// <summary>Lee el destino de accesos directos (.lnk).</summary>
    public static class Shortcuts
    {
        public static string Resolve(string lnk)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return "";
                object shell = Activator.CreateInstance(t);
                try { return ResolveWith(shell, lnk); }
                finally { Marshal.FinalReleaseComObject(shell); }
            }
            catch { return ""; }
        }

        public static string ResolveWith(object shell, string lnk)
        {
            try
            {
                dynamic sh = shell;
                dynamic sc = sh.CreateShortcut(lnk);
                string target = sc.TargetPath;
                Marshal.FinalReleaseComObject((object)sc);
                return target ?? "";
            }
            catch { return ""; }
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
            catch { return res; }

            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return res;
            object shell = Activator.CreateInstance(t);
            try
            {
                foreach (var (id, exts) in wanted)
                {
                    foreach (var f in files)
                    {
                        if (f.LastWriteTimeUtc <= sinceUtc) break;
                        var inner = Path.GetFileNameWithoutExtension(f.Name);          // "apunte.pdf"
                        var ext = Path.GetExtension(inner).TrimStart('.').ToLowerInvariant();
                        if (!exts.Contains(ext)) continue;
                        var target = Shortcuts.ResolveWith(shell, f.FullName);
                        if (target.Length > 0 && File.Exists(target)) { res[id] = target; break; }
                    }
                }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
            return res;
        }
    }
}
