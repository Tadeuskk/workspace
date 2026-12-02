using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Workspace
{
    /// <summary>
    /// Guarda y carga los espacios en %APPDATA%\Workspace\workspaces.json.
    /// El formato es el mismo de siempre, así que los espacios de versiones anteriores se conservan.
    /// Reglas de seguridad: nunca se pisa el archivo del usuario sin dejar una copia, y si no se puede leer
    /// por un problema pasajero (archivo en uso, sin permiso) NO se reemplaza por los ejemplos.
    /// </summary>
    public static class Store
    {
        /// <summary>Versión del formato de workspaces.json que escribe esta app.</summary>
        public const int CurrentVersion = 3;

        static string dirOverride;
        static string AppDataDir => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string Dir => dirOverride ?? Path.Combine(AppDataDir, "Workspace");
        public static string FilePath => Path.Combine(Dir, "workspaces.json");
        public static string BackupPath => FilePath + ".bak";
        // Carpeta que usaban las versiones anteriores (cuando el programa tenía otro nombre).
        static string OldDir => dirOverride != null ? Path.Combine(dirOverride, "..", "Workspace" + " Launcher") : Path.Combine(AppDataDir, "Workspace" + " Launcher");

        /// <summary>
        /// true si no se debe escribir el archivo: no se pudo leer (en uso o sin permiso) o lo escribió una versión más nueva.
        /// Así nunca se pierden datos por guardar encima.
        /// </summary>
        public static bool ReadOnly { get; private set; }

        /// <summary>Solo para pruebas: usar otra carpeta en lugar de %APPDATA%\Workspace.</summary>
        public static void UseDirectory(string dir) { dirOverride = dir; ReadOnly = false; }

        // ---------------- Migración de la carpeta anterior ----------------

        /// <summary>
        /// Si quedaron los espacios en la carpeta vieja, se pasan a la nueva sin borrar nada:
        /// lo que falta se copia y la carpeta vieja completa se guarda dentro de la nueva como «version-anterior-fecha».
        /// Devuelve un aviso si la carpeta vieja tenía espacios distintos a los actuales.
        /// </summary>
        static string MoveOldFolder()
        {
            try
            {
                var old = Path.GetFullPath(OldDir);
                if (!Directory.Exists(old)) return null;
                if (!Directory.Exists(Dir)) { Directory.Move(old, Dir); Log.Info("Store", "Carpeta anterior movida a la nueva."); return null; }

                string warning = null;
                foreach (var f in Directory.GetFiles(old))
                {
                    var dest = Path.Combine(Dir, Path.GetFileName(f));
                    if (!File.Exists(dest)) File.Copy(f, dest);
                    else if (string.Equals(Path.GetFileName(f), "workspaces.json", StringComparison.OrdinalIgnoreCase) && !SameContent(f, dest))
                        warning = "differs";
                }
                var keep = Path.Combine(Dir, "version-anterior-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.Move(old, keep);
                Log.Info("Store", "Carpeta anterior guardada en " + keep);
                return warning == null ? null : Loc.F("Había espacios de una versión anterior distintos a los actuales. No se borró nada: están en {0}", keep);
            }
            catch (Exception e)
            {
                Log.Error("Store.MoveOldFolder", e); // la carpeta vieja queda intacta y se intenta de nuevo la próxima vez
                return null;
            }
        }

        static bool SameContent(string a, string b)
        {
            try { return File.ReadAllText(a) == File.ReadAllText(b); }
            catch { return false; }
        }

        // ---------------- Cargar y guardar ----------------

        /// <summary>
        /// Carga los espacios. Si algo salió mal, <paramref name="warning"/> trae el mensaje para mostrarle al usuario.
        /// </summary>
        public static AppData Load(out string warning)
        {
            ReadOnly = false;
            warning = MoveOldFolder();
            if (!File.Exists(FilePath)) return SaveDefaults();

            string text = null;
            Exception readError = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try { text = File.ReadAllText(FilePath, Encoding.UTF8); readError = null; break; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    readError = e;
                    Thread.Sleep(200); // antivirus, OneDrive o el arranque de Windows pueden bloquearlo un momento
                }
            }
            if (readError != null)
            {
                // No se pudo leer, pero el archivo puede estar perfecto: no se toca.
                Log.Error("Store.Load (lectura)", readError);
                ReadOnly = true;
                warning = Loc.T("No se pudieron leer tus espacios porque el archivo está en uso o sin permiso. Para no perder nada, no se guardarán cambios hasta que cierres y vuelvas a abrir Workspace.");
                var empty = new AppData();
                Normalize(empty);
                return empty;
            }

            try
            {
                var data = FromJson(text);
                if (data.Version > CurrentVersion)
                {
                    ReadOnly = true;
                    warning = Loc.T("Tus espacios los guardó una versión más nueva de Workspace. Se pueden usar, pero no se guardarán cambios para no estropear el archivo. Instala la última versión.");
                }
                Normalize(data);
                return data;
            }
            catch (Exception e)
            {
                // El archivo de verdad está dañado: se guarda una copia con fecha (nunca se pisa una anterior) y se empieza de nuevo.
                Log.Error("Store.Load (formato)", e);
                var copy = FilePath + ".corrupto-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Copy(FilePath, copy, false); }
                catch (Exception ce)
                {
                    Log.Error("Store.Load (copia)", ce);
                    ReadOnly = true; // sin copia no se pisa el original
                    warning = Loc.T("Tus espacios no se pudieron leer y tampoco se pudo hacer una copia. No se guardarán cambios para no perder nada.");
                    var empty = new AppData();
                    Normalize(empty);
                    return empty;
                }
                var def = SaveDefaults();
                warning = Loc.F("Tus espacios no se pudieron leer (el archivo está dañado). Se guardó una copia en {0} y se empezó con un ejemplo.", copy);
                return def;
            }
        }

        static AppData SaveDefaults()
        {
            var def = Defaults();
            Normalize(def);
            try { Save(def); } catch (Exception e) { Log.Error("Store.SaveDefaults", e); }
            return def;
        }

        public static void Save(AppData data)
        {
            if (ReadOnly) return;
            Directory.CreateDirectory(Dir);
            data.Version = CurrentVersion;
            var tmp = FilePath + ".tmp";
            WriteDurable(tmp, ToJson(data));
            if (File.Exists(FilePath))
            {
                try { File.Replace(tmp, FilePath, BackupPath, true); }
                catch (Exception e) when (e is IOException || e is PlatformNotSupportedException || e is UnauthorizedAccessException)
                {
                    // Algunos discos (red, FAT) no permiten Replace: se hace a mano, siempre dejando la copia .bak.
                    Log.Warn("Store.Save", "File.Replace falló, se usa copia manual: " + e.Message);
                    File.Copy(FilePath, BackupPath, true);
                    File.Copy(tmp, FilePath, true);
                    File.Delete(tmp);
                }
            }
            else File.Move(tmp, FilePath);
        }

        /// <summary>Escribe el archivo y espera a que llegue al disco (si se corta la luz no queda un archivo vacío).</summary>
        static void WriteDurable(string path, string text)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                w.Write(text);
                w.Flush();
                fs.Flush(true);
            }
        }

        /// <summary>Texto JSON de un espacio (sirve para copiarlo y para saber si cambió).</summary>
        public static string Serialize(Profile p)
        {
            var w = new Json.Writer();
            WriteProfile(w, p);
            return w.ToString();
        }

        /// <summary>Copia independiente de un espacio: el editor trabaja sobre la copia hasta «Guardar cambios».</summary>
        public static Profile Clone(Profile p)
        {
            var copy = ReadProfile((Dictionary<string, object>)Json.Parse(Serialize(p)));
            copy.Attach();
            return copy;
        }

        /// <summary>Guarda una copia de seguridad de todos los espacios en el archivo elegido.</summary>
        public static void Export(AppData data, string path)
        {
            data.Version = CurrentVersion;
            WriteDurable(path, ToJson(data));
        }

        /// <summary>Lee los espacios de una copia de seguridad (también sirve un workspaces.json de cualquier versión).</summary>
        public static List<Profile> ReadProfiles(string path)
        {
            AppData data;
            try { data = FromJson(File.ReadAllText(path, Encoding.UTF8)); }
            catch (Json.ParseException) { throw new InvalidDataException(Loc.T("El archivo no tiene espacios de Workspace.")); }
            catch (InvalidDataException) { throw new InvalidDataException(Loc.T("El archivo no tiene espacios de Workspace.")); }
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

        // ---------------- JSON ↔ objetos ----------------

        public static string ToJson(AppData d)
        {
            var w = new Json.Writer();
            w.BeginObject();
            w.Prop("version", d.Version);
            w.Name("settings").BeginObject()
                .Prop("theme", d.Settings.Theme)
                .Prop("language", d.Settings.Language)
                .Prop("autostart", d.Settings.Autostart)
                .Prop("closeToTray", d.Settings.CloseToTray)
                .Prop("notifications", d.Settings.Notifications)
                .EndObject();
            w.Name("profiles").BeginArray();
            foreach (var p in d.Profiles) WriteProfile(w, p);
            w.EndArray();
            w.EndObject();
            return w.ToString();
        }

        static void WriteProfile(Json.Writer w, Profile p)
        {
            w.BeginObject()
                .Prop("id", p.Id)
                .Prop("name", p.Name)
                .Prop("icon", p.Icon)
                .Prop("color", p.Color)
                .Prop("shortcut", p.Shortcut)
                .Prop("monitor", p.Monitor)
                .Prop("timeout", p.Timeout);
            if (p.LastActivated is long last) w.Prop("lastActivated", last);
            w.Name("kill").BeginArray();
            foreach (var k in p.Kill ?? new List<string>()) w.Value(k);
            w.EndArray();
            w.Name("items").BeginArray();
            foreach (var i in p.Items)
            {
                w.BeginObject()
                    .Prop("id", i.Id)
                    .Prop("enabled", i.Enabled)
                    .Prop("type", i.Type)
                    .Prop("label", i.Label)
                    .Prop("path", i.Path)
                    .Prop("args", i.Args)
                    .Prop("layout", i.Layout)
                    .Prop("browser", i.Browser)
                    .Prop("remember", i.Remember)
                    .Prop("exts", i.Exts)
                    .Prop("fallback", i.Fallback)
                    .PropIfNotNull("lastFile", i.LastFile);
                // Campo opcional: solo se escribe si está activado, así el archivo queda igual que antes para quien no lo usa.
                if (i.RestoreTabs) w.Prop("restoreTabs", true);
                w.EndObject();
            }
            w.EndArray();
            w.EndObject();
        }

        public static AppData FromJson(string text)
        {
            if (!(Json.Parse(text) is Dictionary<string, object> root) || !(root.Arr("profiles") is List<object> profiles))
                throw new InvalidDataException("Formato desconocido");
            var d = new AppData { Version = (int)(root.Num("version") ?? CurrentVersion) };
            var s = root.Obj("settings");
            if (s != null)
            {
                var st = d.Settings;
                if (s.Has("theme")) st.Theme = s.Str("theme");
                if (s.Has("language")) st.Language = s.Str("language");
                if (s.Bool("autostart") is bool a) st.Autostart = a;
                if (s.Bool("closeToTray") is bool c) st.CloseToTray = c;
                if (s.Bool("notifications") is bool n) st.Notifications = n;
            }
            foreach (var entry in profiles)
            {
                if (entry is Dictionary<string, object> po) d.Profiles.Add(ReadProfile(po)); // las entradas vacías o raras se ignoran
            }
            return d;
        }

        static Profile ReadProfile(Dictionary<string, object> o)
        {
            var p = new Profile();
            if (o.Has("id")) p.Id = o.Str("id");
            if (o.Has("name")) p.Name = o.Str("name");
            if (o.Has("icon")) p.Icon = o.Str("icon");
            if (o.Has("color")) p.Color = o.Str("color");
            if (o.Has("shortcut")) p.Shortcut = o.Str("shortcut");
            if (o.Has("monitor")) p.Monitor = o.Str("monitor");
            if (o.Num("timeout") is double t) p.Timeout = (int)t;
            if (o.Num("lastActivated") is double la) p.LastActivated = (long)la;
            p.Kill = (o.Arr("kill") ?? new List<object>()).OfType<string>().ToList();
            var items = new ObservableCollection<WorkspaceItem>();
            foreach (var entry in o.Arr("items") ?? new List<object>())
            {
                if (!(entry is Dictionary<string, object> io)) continue;
                var i = new WorkspaceItem();
                if (io.Has("id")) i.Id = io.Str("id");
                if (io.Bool("enabled") is bool en) i.Enabled = en;
                if (io.Has("type")) i.Type = io.Str("type");
                if (io.Has("label")) i.Label = io.Str("label");
                if (io.Has("path")) i.Path = io.Str("path");
                if (io.Has("args")) i.Args = io.Str("args");
                if (io.Has("layout")) i.Layout = io.Str("layout");
                if (io.Has("browser")) i.Browser = io.Str("browser");
                if (io.Bool("remember") is bool r) i.Remember = r;
                if (io.Has("exts")) i.Exts = io.Str("exts");
                if (io.Has("fallback")) i.Fallback = io.Str("fallback");
                if (io.Has("lastFile")) i.LastFile = io.Str("lastFile");
                if (io.Bool("restoreTabs") is bool rt) i.RestoreTabs = rt;
                // VS Code ya no recibe el último archivo (ver Launch.ResolveArgs): el «{ultimo}» que quedó de antes no sirve
                // y solo haría aparecer el apartado «Argumentos». Se quita; el resto de los argumentos no se toca.
                if (i.Args.Contains("{ultimo}") && Launch.RestoresOwnSession(i.Path))
                    i.Args = System.Text.RegularExpressions.Regex.Replace(i.Args.Replace("{ultimo}", ""), @"\s{2,}", " ").Trim();
                items.Add(i);
            }
            p.Items = items;
            return p;
        }

        // ---------------- Espacio de ejemplo ----------------

        static AppData Defaults()
        {
            var d = new AppData();
            // Lo que ve una persona la primera vez que abre la app (si ya tiene workspaces.json, no se usa).
            // Un solo ejemplo con cosas que trae cualquier Windows, fácil de cambiar o borrar.
            d.Profiles.Add(Make(Loc.T("Mi primer espacio"), "📝", "#4cc2ff", "Ctrl+Alt+1", new List<string>(),
                new WorkspaceItem { Type = ItemTypes.Folder, Label = Loc.T("Documentos"), Path = @"%USERPROFILE%\Documents", Layout = "left" },
                new WorkspaceItem { Type = ItemTypes.App, Label = Loc.T("Bloc de notas"), Path = "notepad.exe", Layout = "right" }));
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

        /// <summary>
        /// Activa o desactiva el inicio con Windows. Solo escribe en el registro si hace falta:
        /// reescribir la clave Run en cada arranque es algo que los antivirus miran con sospecha.
        /// </summary>
        public static void Apply(bool on)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key.GetValue(OldValueName) != null) key.DeleteValue(OldValueName, false);
            var expected = $"\"{Compat.ExePath}\" --hidden";
            if (on)
            {
                if (!string.Equals(key.GetValue(ValueName) as string, expected, StringComparison.OrdinalIgnoreCase))
                    key.SetValue(ValueName, expected);
            }
            else if (key.GetValue(ValueName) != null) key.DeleteValue(ValueName, false);
        }
    }
}
