using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Workspace
{
    /// <summary>
    /// Guarda y carga los espacios en %APPDATA%\Workspace\workspaces.json.
    /// El formato es el mismo de siempre, así que los espacios de versiones anteriores se conservan.
    /// </summary>
    public static class Store
    {
        static string AppDataDir => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string Dir => System.IO.Path.Combine(AppDataDir, "Workspace");
        public static string FilePath => System.IO.Path.Combine(Dir, "workspaces.json");
        // Carpeta que usaban las versiones anteriores (cuando el programa tenía otro nombre).
        static string OldDir => System.IO.Path.Combine(AppDataDir, "Workspace" + " Launcher");

        /// <summary>Si quedaron los espacios en la carpeta vieja, se mueven a la nueva (sin borrar nada).</summary>
        static void MoveOldFolder()
        {
            try
            {
                if (!Directory.Exists(OldDir)) return;
                if (!Directory.Exists(Dir)) { Directory.Move(OldDir, Dir); return; }
                // La carpeta nueva ya existe: se copian los archivos que falten y se quita la vieja solo si quedó todo copiado.
                foreach (var f in Directory.GetFiles(OldDir))
                {
                    var dest = System.IO.Path.Combine(Dir, System.IO.Path.GetFileName(f));
                    if (!File.Exists(dest)) File.Copy(f, dest);
                }
                if (Directory.GetFiles(OldDir).All(f => File.Exists(System.IO.Path.Combine(Dir, System.IO.Path.GetFileName(f)))))
                    Directory.Delete(OldDir, true);
            }
            catch { } // si algo falla, la carpeta vieja queda intacta y se intenta de nuevo la próxima vez
        }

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
            MoveOldFolder();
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
            // Lo que ve una persona la primera vez que abre la app (si ya tiene workspaces.json, no se usa).
            // Un solo ejemplo con cosas que trae cualquier Windows, fácil de cambiar o borrar.
            d.Profiles.Add(Make(Loc.T("Mi primer espacio"), "📝", "#4cc2ff", "Ctrl+Alt+1", new List<string>(),
                new WorkspaceItem { Type = "folder", Label = Loc.T("Documentos"), Path = @"%USERPROFILE%\Documents", Layout = "left" },
                new WorkspaceItem { Type = "app", Label = Loc.T("Bloc de notas"), Path = "notepad.exe", Layout = "right" }));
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
        const string OldValueName = "Workspace" + " Launcher"; // nombre que usaban las versiones anteriores

        public static void Apply(bool on)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            key.DeleteValue(OldValueName, false);
            if (on) key.SetValue(ValueName, $"\"{Compat.ExePath}\" --hidden");
            else key.DeleteValue(ValueName, false);
        }
    }
}
