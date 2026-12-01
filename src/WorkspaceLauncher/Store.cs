using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace WorkspaceLauncher
{
    /// <summary>
    /// Guarda y carga los espacios en %APPDATA%\Workspace Launcher\workspaces.json.
    /// La carpeta conserva el nombre antiguo a propósito: así cualquier versión encuentra los mismos espacios.
    /// Es la misma ruta y el mismo formato que la versión 1 (Electron), así que los espacios se conservan.
    /// </summary>
    public static class Store
    {
        public static string Dir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Workspace Launcher");
        public static string FilePath => System.IO.Path.Combine(Dir, "workspaces.json");

        static readonly JsonSerializerOptions Options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        public static AppData Load()
        {
            if (File.Exists(FilePath))
            {
                try
                {
                    var data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(FilePath), Options);
                    if (data?.Profiles == null) throw new InvalidDataException("Formato desconocido");
                    Normalize(data);
                    return data;
                }
                catch
                {
                    // Se guarda una copia del archivo dañado para no perder nada y se empieza con los ejemplos.
                    try { File.Copy(FilePath, FilePath + ".corrupto", true); } catch { }
                }
            }
            var def = Defaults();
            Normalize(def);
            try { Save(def); } catch { }
            return def;
        }

        public static void Save(AppData data)
        {
            Directory.CreateDirectory(Dir);
            data.Version = 3;
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, Options));
            Compat.MoveOverwrite(tmp, FilePath);
        }

        /// <summary>Texto JSON de un espacio (sirve para copiarlo y para saber si cambió).</summary>
        public static string Serialize(Profile p) => JsonSerializer.Serialize(p, Options);

        /// <summary>Copia independiente de un espacio: el editor trabaja sobre la copia hasta «Guardar cambios».</summary>
        public static Profile Clone(Profile p)
        {
            var copy = JsonSerializer.Deserialize<Profile>(Serialize(p), Options);
            copy.Kill ??= new List<string>();
            copy.Attach();
            return copy;
        }

        /// <summary>Guarda una copia de seguridad de todos los espacios en el archivo elegido.</summary>
        public static void Export(AppData data, string path)
        {
            data.Version = 3;
            File.WriteAllText(path, JsonSerializer.Serialize(data, Options));
        }

        /// <summary>Lee los espacios de una copia de seguridad (también sirve un workspaces.json de cualquier versión).</summary>
        public static List<Profile> ReadProfiles(string path)
        {
            var data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(path), Options);
            if (data?.Profiles == null) throw new InvalidDataException(Loc.T("El archivo no tiene espacios de Workspace."));
            Normalize(data);
            return data.Profiles.ToList();
        }

        static void Normalize(AppData d)
        {
            d.Settings ??= new AppSettings();
            foreach (var p in d.Profiles)
            {
                p.Kill ??= new List<string>();
                p.Attach();
            }
        }

        static AppData Defaults()
        {
            var d = new AppData();
            // Espacios que ve una persona la primera vez que abre la app (si ya tiene workspaces.json, no se usan).
            d.Profiles.Add(Make(Loc.T("Estudio"), "📚", "#7ee787", "Ctrl+Alt+1", new List<string>(),
                new WorkspaceItem { Type = "app", Label = "VS Code", Path = @"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe", Args = "{ultimo}", Layout = "left", Remember = true, Exts = Catalog.CodeExts },
                new WorkspaceItem { Type = "app", Label = Loc.T("PDF en Edge"), Path = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", Args = "--new-window {ultimo}", Layout = "right", Remember = true, Exts = "pdf" }));
            d.Profiles.Add(Make(Loc.T("Modo Gaming"), "🎮", "#ff7b72", "Ctrl+Alt+2", new List<string> { "chrome.exe", "msedge.exe" },
                new WorkspaceItem { Type = "uri", Label = "Steam", Path = "steam://open/main", Layout = "max" },
                new WorkspaceItem { Type = "uri", Label = "Spotify", Path = "spotify:", Layout = "none" }));
            return d;
        }

        static Profile Make(string name, string icon, string color, string shortcut, List<string> kill, params WorkspaceItem[] items)
        {
            var p = new Profile { Name = name, Icon = icon, Color = color, Shortcut = shortcut, Kill = kill };
            foreach (var i in items) p.Items.Add(i);
            return p;
        }
    }

    /// <summary>Opción "Iniciar con Windows" (registro del usuario, no requiere administrador).</summary>
    public static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "Workspace";
        const string OldValueName = "Workspace Launcher"; // nombre que usaban las versiones anteriores

        public static void Apply(bool on)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            key.DeleteValue(OldValueName, false);
            if (on) key.SetValue(ValueName, $"\"{Compat.ExePath}\" --hidden");
            else key.DeleteValue(ValueName, false);
        }
    }
}
