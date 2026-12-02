using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Workspace
{
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
        }

        public void Raise([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public static class Ids
    {
        public static string New() => Guid.NewGuid().ToString("N").Substring(0, 8);
    }

    /// <summary>Tipos de elemento (se guardan como texto en workspaces.json).</summary>
    public static class ItemTypes
    {
        public const string App = "app", Folder = "folder", Url = "url", Uri = "uri";
    }

    /// <summary>Un elemento a abrir dentro de un espacio: app, carpeta, URL o URI.</summary>
    public sealed class WorkspaceItem : Observable
    {
        string id = Ids.New(), type = ItemTypes.App, label = "", path = "", args = "", layout = "left", browser = "default", exts = "", fallback = "", lastFile;
        bool enabled = true, remember, restoreTabs, argsOpen;
        int index;
        string statusText = "", statusKind = "hint";
        bool live;        // true cuando el elemento está en el editor: solo ahí se comprueba la ruta
        int validation;   // cuenta de comprobaciones, para descartar resultados viejos

        public string Id { get => id; set => Set(ref id, string.IsNullOrEmpty(value) ? Ids.New() : value); }
        public bool Enabled { get => enabled; set => Set(ref enabled, value); }

        public string Type
        {
            get => type;
            set
            {
                if (!Set(ref type, value ?? ItemTypes.App)) return;
                Raise(nameof(IsApp)); Raise(nameof(IsUrl)); Raise(nameof(CanBrowse)); Raise(nameof(ShowRememberDetails)); Raise(nameof(PathHint));
                Raise(nameof(ShowArgs)); Raise(nameof(ShowAddArgs)); RaiseSession(); Raise(nameof(CanRestoreTabs));
                if (live) Revalidate();
            }
        }

        public string Label { get => label; set { if (Set(ref label, value ?? "")) Raise(nameof(DisplayName)); } }
        public string Path { get => path; set { if (Set(ref path, value ?? "")) { Raise(nameof(DisplayName)); RaiseSession(); if (live) Revalidate(debounce: true); } } }
        public string Args { get => args; set { if (Set(ref args, value ?? "")) { Raise(nameof(ShowArgs)); Raise(nameof(ShowAddArgs)); } } }
        public string Layout { get => layout; set { if (Set(ref layout, value ?? "none")) Raise(nameof(LayoutLabel)); } }
        public string Browser { get => browser; set { if (Set(ref browser, value ?? "default")) Raise(nameof(CanRestoreTabs)); } }
        public bool Remember { get => remember; set { if (Set(ref remember, value)) Raise(nameof(ShowRememberDetails)); } }
        public string Exts { get => exts; set => Set(ref exts, value ?? ""); }
        public string Fallback { get => fallback; set => Set(ref fallback, value ?? ""); }
        /// <summary>Solo URL: si el navegador está cerrado, recuperar las pestañas de la última vez (ver <see cref="Launch.BrowserArgs"/>).</summary>
        public bool RestoreTabs { get => restoreTabs; set => Set(ref restoreTabs, value); }

        public string LastFile
        {
            get => lastFile;
            set { if (Set(ref lastFile, string.IsNullOrEmpty(value) ? null : value)) { Raise(nameof(LastFileText)); Raise(nameof(HasLastFile)); } }
        }

        // ---- Solo para la interfaz (no se guardan) ----
        public int Index { get => index; set { if (Set(ref index, value)) { Raise(nameof(Num)); Raise(nameof(TileBrush)); } } }
        public int Num => index + 1;
        public Brush TileBrush => Palette.Tile(index);
        public bool IsApp => type == ItemTypes.App;
        public bool IsUrl => type == ItemTypes.Url;
        public bool CanBrowse => type == ItemTypes.App || type == ItemTypes.Folder;
        /// <summary>VS Code o una variante: recupera sola su carpeta y sus archivos, así que no se le ofrece «el último archivo».</summary>
        public bool IsSessionEditor => IsApp && Launch.RestoresOwnSession(path);
        public bool ShowRemember => IsApp && !IsSessionEditor;
        public bool ShowRememberDetails => ShowRemember && remember;
        /// <summary>Firefox no permite pedirle que recupere la sesión desde afuera.</summary>
        public bool CanRestoreTabs => IsUrl && (browser == "default" || Launch.BrowserCanRestore(browser));
        /// <summary>
        /// El campo «Argumentos» se ve siempre que tenga algo (nunca se ejecuta nada que no se vea)
        /// o cuando el usuario lo abre con «+ Argumentos».
        /// </summary>
        public bool ShowArgs => IsApp && (args.Length > 0 || argsOpen);
        public bool ShowAddArgs => IsApp && !ShowArgs;
        public bool ArgsOpen { get => argsOpen; set { if (Set(ref argsOpen, value)) { Raise(nameof(ShowArgs)); Raise(nameof(ShowAddArgs)); } } }
        public string PathHint => Catalog.Help(type);
        public string LayoutLabel => Catalog.Layout(layout).Label;
        public string DisplayName => !string.IsNullOrWhiteSpace(label) ? label : (!string.IsNullOrWhiteSpace(path) ? path : Loc.T("Sin nombre"));
        public bool HasLastFile => lastFile != null;
        public string LastFileText => lastFile != null ? Loc.T("Último recordado: ") + lastFile : Loc.T("Todavía no hay ningún archivo recordado.");
        public string StatusText { get => statusText; private set => Set(ref statusText, value); }
        public Brush StatusBrush => statusKind == "ok" ? Palette.Ok : statusKind == "bad" ? Palette.Err : Palette.Muted;

        /// <summary>
        /// Comprueba la ruta en segundo plano (una ruta de red apagada puede tardar muchos segundos y no debe congelar la ventana).
        /// Con <paramref name="debounce"/> espera a que se deje de escribir.
        /// </summary>
        public async void Revalidate(bool debounce = false)
        {
            live = true;
            int v = ++validation;
            string t = type, p = path;
            if (string.IsNullOrWhiteSpace(p))
            {
                Apply("hint", Catalog.Help(t));
                return;
            }
            try
            {
                if (debounce) await System.Threading.Tasks.Task.Delay(300);
                if (v != validation) return;
                var r = await System.Threading.Tasks.Task.Run(() => Launch.Validate(t, p));
                if (v != validation) return;
                Apply(r.Ok ? "ok" : "bad", (r.Ok ? "✔ " : "✖ ") + r.Message);
            }
            catch (Exception e) { Log.Error("WorkspaceItem.Revalidate", e); }
        }

        void RaiseSession()
        {
            Raise(nameof(IsSessionEditor)); Raise(nameof(ShowRemember)); Raise(nameof(ShowRememberDetails));
        }

        void Apply(string kind, string text)
        {
            statusKind = kind;
            StatusText = text;
            Raise(nameof(StatusBrush));
        }
    }

    /// <summary>Un espacio de trabajo (perfil).</summary>
    public sealed class Profile : Observable
    {
        static readonly HashSet<string> UiOnly = new()
        {
            nameof(WorkspaceItem.StatusText), nameof(WorkspaceItem.StatusBrush), nameof(WorkspaceItem.Index),
            nameof(WorkspaceItem.Num), nameof(WorkspaceItem.TileBrush),
            // Textos que se recalculan al cambiar el idioma: no son cambios del usuario.
            nameof(WorkspaceItem.PathHint), nameof(WorkspaceItem.LayoutLabel),
            nameof(WorkspaceItem.LastFileText), nameof(WorkspaceItem.DisplayName),
            nameof(WorkspaceItem.ArgsOpen), nameof(WorkspaceItem.ShowArgs), nameof(WorkspaceItem.ShowAddArgs),
            nameof(WorkspaceItem.IsSessionEditor), nameof(WorkspaceItem.ShowRemember), nameof(WorkspaceItem.ShowRememberDetails),
            nameof(WorkspaceItem.CanRestoreTabs),
        };

        string id = Ids.New(), name = "Nuevo espacio", icon = "🚀", color = "#4cc2ff", shortcut = "", monitor = "primary", shortcutError;
        int timeout = 15, revision;
        long? lastActivated;
        List<string> kill = new();
        ObservableCollection<WorkspaceItem> items = new();

        public Profile() { Attach(); }

        public string Id { get => id; set => Set(ref id, string.IsNullOrEmpty(value) ? Ids.New() : value); }
        public string Name { get => name; set => Set(ref name, value ?? ""); }
        public string Icon { get => icon; set => Set(ref icon, string.IsNullOrEmpty(value) ? "🚀" : value); }

        public string Color
        {
            get => color;
            set { if (Set(ref color, string.IsNullOrEmpty(value) ? "#4cc2ff" : value)) { Raise(nameof(AccentBrush)); Raise(nameof(AccentSoft)); Raise(nameof(AccentText)); Raise(nameof(IsCustomColor)); Bump(); } }
        }

        public string Shortcut { get => shortcut; set { if (Set(ref shortcut, value ?? "")) Raise(nameof(ShortcutDisplay)); } }
        public string Monitor { get => monitor; set => Set(ref monitor, string.IsNullOrEmpty(value) ? "primary" : value); }
        public int Timeout { get => timeout; set => Set(ref timeout, Compat.Clamp(value, 3, 90)); }
        public long? LastActivated { get => lastActivated; set => Set(ref lastActivated, value); }

        public List<string> Kill
        {
            get => kill;
            set { kill = value ?? new List<string>(); Raise(); Raise(nameof(KillText)); Bump(); }
        }

        public ObservableCollection<WorkspaceItem> Items
        {
            get => items;
            set
            {
                if (items != null) items.CollectionChanged -= OnItemsChanged;
                items = value ?? new ObservableCollection<WorkspaceItem>();
                Attach();
                Raise();
            }
        }

        // ---- Solo para la interfaz (no se guardan) ----
        public int Revision { get => revision; private set => Set(ref revision, value); }

        public string ShortcutError
        {
            get => shortcutError;
            set { if (Set(ref shortcutError, value)) { Raise(nameof(HasShortcutError)); Raise(nameof(ShortcutHint)); Raise(nameof(ShortcutHintBrush)); } }
        }

        public bool HasShortcutError => !string.IsNullOrEmpty(shortcutError);
        public string ShortcutHint => HasShortcutError ? shortcutError : Loc.T("Haz clic en el campo y pulsa la combinación (ej. Ctrl+Alt+1). Escape o Retroceso la borran.");
        public Brush ShortcutHintBrush => HasShortcutError ? Palette.Err : Palette.Muted;
        public string ShortcutDisplay => string.IsNullOrEmpty(shortcut) ? Loc.T("Sin atajo") : shortcut;
        public Brush AccentBrush => Palette.FromHex(color);
        public Brush AccentSoft => Palette.FromHex(color, 0x3A);
        /// <summary>Color del espacio para textos (más oscuro en modo claro).</summary>
        public Brush AccentText => Palette.AccentText(color);
        /// <summary>El color no es uno de los predefinidos (lo eligió el usuario con «Otro color»).</summary>
        public bool IsCustomColor => !Catalog.Colors.Any(c => string.Equals(c, color, StringComparison.OrdinalIgnoreCase));
        public List<WorkspaceItem> EnabledItems => items.Where(i => i.Enabled).ToList();
        public bool HasNoItems => items.Count == 0;

        public string KillText
        {
            get => string.Join(Environment.NewLine, kill);
            set => Kill = (value ?? "").Split(new[] { '\n', '\r', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        public string Summary
        {
            get
            {
                int n = items.Count(i => i.Enabled);
                var s = Loc.F(n == 1 ? "{0} elemento" : "{0} elementos", n);
                // Solo cuenta los que de verdad se cierran (los programas de Windows protegidos no).
                int k = Launch.NormalizeKill(kill).Count;
                if (k > 0) s += Loc.F(k == 1 ? " · cierra {0} proceso" : " · cierra {0} procesos", k);
                return s;
            }
        }

        /// <summary>Conecta los avisos de cambios de los elementos. Se llama tras cargar desde JSON.</summary>
        public void Attach()
        {
            items.CollectionChanged -= OnItemsChanged;
            items.CollectionChanged += OnItemsChanged;
            foreach (var i in items)
            {
                i.PropertyChanged -= OnItemChanged;
                i.PropertyChanged += OnItemChanged;
            }
            Renumber();
            Bump();
        }

        void OnItemsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null) foreach (WorkspaceItem i in e.OldItems) i.PropertyChanged -= OnItemChanged;
            if (e.NewItems != null) foreach (WorkspaceItem i in e.NewItems) { i.PropertyChanged -= OnItemChanged; i.PropertyChanged += OnItemChanged; }
            if (e.Action == NotifyCollectionChangedAction.Reset) Attach();
            Renumber();
            Bump();
        }

        void OnItemChanged(object sender, PropertyChangedEventArgs e)
        {
            if (UiOnly.Contains(e.PropertyName)) return;
            Bump();
        }

        void Renumber()
        {
            for (int k = 0; k < items.Count; k++) items[k].Index = k;
        }

        void Bump()
        {
            Revision = revision + 1;
            Raise(nameof(Summary));
            Raise(nameof(EnabledItems));
            Raise(nameof(HasNoItems));
        }
    }

    public sealed class AppSettings : Observable
    {
        bool autostart, closeToTray = true, notifications = true;
        string theme = "system", language = "";
        /// <summary>"system" (igual que Windows), "dark" o "light".</summary>
        public string Theme { get => theme; set => Set(ref theme, string.IsNullOrEmpty(value) ? "system" : value); }
        /// <summary>"" (el del instalador o el de Windows), "es" o "en".</summary>
        public string Language { get => language; set => Set(ref language, value ?? ""); }
        public bool Autostart { get => autostart; set => Set(ref autostart, value); }
        /// <summary>Al cerrar la ventana, la app sigue en la bandeja (si es false, se cierra del todo).</summary>
        public bool CloseToTray { get => closeToTray; set => Set(ref closeToTray, value); }
        /// <summary>Mostrar un aviso al terminar una activación hecha con la ventana cerrada.</summary>
        public bool Notifications { get => notifications; set => Set(ref notifications, value); }
    }

    public sealed class AppData
    {
        public int Version { get; set; } = 3;
        public AppSettings Settings { get; set; } = new AppSettings();
        public ObservableCollection<Profile> Profiles { get; set; } = new ObservableCollection<Profile>();
    }
}
