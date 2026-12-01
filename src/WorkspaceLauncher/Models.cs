using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace WorkspaceLauncher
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

    /// <summary>Un elemento a abrir dentro de un espacio: app, carpeta, URL o URI.</summary>
    public sealed class WorkspaceItem : Observable
    {
        string id = Ids.New(), type = "app", label = "", path = "", args = "", layout = "left", browser = "default", exts = "", fallback = "", lastFile;
        bool enabled = true, remember;
        int index;
        string statusText = "", statusKind = "hint";

        public string Id { get => id; set => Set(ref id, string.IsNullOrEmpty(value) ? Ids.New() : value); }
        public bool Enabled { get => enabled; set => Set(ref enabled, value); }

        public string Type
        {
            get => type;
            set
            {
                if (!Set(ref type, value ?? "app")) return;
                Raise(nameof(IsApp)); Raise(nameof(IsUrl)); Raise(nameof(CanBrowse)); Raise(nameof(ShowRememberDetails)); Raise(nameof(PathHint));
                Revalidate();
            }
        }

        public string Label { get => label; set { if (Set(ref label, value ?? "")) Raise(nameof(DisplayName)); } }
        public string Path { get => path; set { if (Set(ref path, value ?? "")) { Raise(nameof(DisplayName)); Revalidate(); } } }
        public string Args { get => args; set => Set(ref args, value ?? ""); }
        public string Layout { get => layout; set { if (Set(ref layout, value ?? "none")) Raise(nameof(LayoutLabel)); } }
        public string Browser { get => browser; set => Set(ref browser, value ?? "default"); }
        public bool Remember { get => remember; set { if (Set(ref remember, value)) Raise(nameof(ShowRememberDetails)); } }
        public string Exts { get => exts; set => Set(ref exts, value ?? ""); }
        public string Fallback { get => fallback; set => Set(ref fallback, value ?? ""); }

        public string LastFile
        {
            get => lastFile;
            set { if (Set(ref lastFile, string.IsNullOrEmpty(value) ? null : value)) { Raise(nameof(LastFileText)); Raise(nameof(HasLastFile)); } }
        }

        // ---- Solo para la interfaz (no se guardan) ----
        [JsonIgnore] public int Index { get => index; set { if (Set(ref index, value)) { Raise(nameof(Num)); Raise(nameof(TileBrush)); } } }
        [JsonIgnore] public int Num => index + 1;
        [JsonIgnore] public Brush TileBrush => Palette.Tile(index);
        [JsonIgnore] public bool IsApp => type == "app";
        [JsonIgnore] public bool IsUrl => type == "url";
        [JsonIgnore] public bool CanBrowse => type == "app" || type == "folder";
        [JsonIgnore] public bool ShowRememberDetails => IsApp && remember;
        [JsonIgnore] public string PathHint => Catalog.Help(type);
        [JsonIgnore] public string LayoutLabel => Catalog.Layout(layout).Label;
        [JsonIgnore] public string DisplayName => !string.IsNullOrWhiteSpace(label) ? label : (!string.IsNullOrWhiteSpace(path) ? path : "Sin nombre");
        [JsonIgnore] public bool HasLastFile => lastFile != null;
        [JsonIgnore] public string LastFileText => lastFile != null ? "Último recordado: " + lastFile : "Todavía no hay ningún archivo recordado.";
        [JsonIgnore] public string StatusText { get => statusText; private set => Set(ref statusText, value); }
        [JsonIgnore] public Brush StatusBrush => statusKind == "ok" ? Palette.Ok : statusKind == "bad" ? Palette.Err : Palette.Muted;

        public void Revalidate()
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                statusKind = "hint";
                StatusText = Catalog.Help(type);
            }
            else
            {
                var r = Launch.Validate(this);
                statusKind = r.Ok ? "ok" : "bad";
                StatusText = (r.Ok ? "✔ " : "✖ ") + r.Message;
            }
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
            set { if (Set(ref color, string.IsNullOrEmpty(value) ? "#4cc2ff" : value)) { Raise(nameof(AccentBrush)); Raise(nameof(AccentSoft)); Bump(); } }
        }

        public string Shortcut { get => shortcut; set { if (Set(ref shortcut, value ?? "")) Raise(nameof(ShortcutDisplay)); } }
        public string Monitor { get => monitor; set => Set(ref monitor, string.IsNullOrEmpty(value) ? "primary" : value); }
        public int Timeout { get => timeout; set => Set(ref timeout, Math.Clamp(value, 3, 90)); }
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
        [JsonIgnore] public int Revision { get => revision; private set => Set(ref revision, value); }

        [JsonIgnore]
        public string ShortcutError
        {
            get => shortcutError;
            set { if (Set(ref shortcutError, value)) { Raise(nameof(HasShortcutError)); Raise(nameof(ShortcutHint)); Raise(nameof(ShortcutHintBrush)); } }
        }

        [JsonIgnore] public bool HasShortcutError => !string.IsNullOrEmpty(shortcutError);
        [JsonIgnore] public string ShortcutHint => HasShortcutError ? shortcutError : "Haz clic en el campo y pulsa la combinación (ej. Ctrl+Alt+1). Escape o Retroceso la borran.";
        [JsonIgnore] public Brush ShortcutHintBrush => HasShortcutError ? Palette.Err : Palette.Muted;
        [JsonIgnore] public string ShortcutDisplay => string.IsNullOrEmpty(shortcut) ? "Sin atajo" : shortcut;
        [JsonIgnore] public Brush AccentBrush => Palette.FromHex(color);
        [JsonIgnore] public Brush AccentSoft => Palette.FromHex(color, 0x3A);
        [JsonIgnore] public List<WorkspaceItem> EnabledItems => items.Where(i => i.Enabled).ToList();
        [JsonIgnore] public bool HasNoItems => items.Count == 0;

        [JsonIgnore]
        public string KillText
        {
            get => string.Join(Environment.NewLine, kill);
            set => Kill = (value ?? "").Split(new[] { '\n', '\r', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        [JsonIgnore]
        public string Summary
        {
            get
            {
                int n = items.Count(i => i.Enabled);
                var s = $"{n} {(n == 1 ? "elemento" : "elementos")}";
                if (kill.Count > 0) s += $" · cierra {kill.Count} proceso{(kill.Count > 1 ? "s" : "")}";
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
        bool autostart;
        public bool Autostart { get => autostart; set => Set(ref autostart, value); }
    }

    public sealed class AppData
    {
        public int Version { get; set; } = 3;
        public AppSettings Settings { get; set; } = new AppSettings();
        public ObservableCollection<Profile> Profiles { get; set; } = new ObservableCollection<Profile>();
    }
}
