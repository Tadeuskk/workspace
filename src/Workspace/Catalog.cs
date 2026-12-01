using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;

namespace Workspace
{
    /// <summary>Opción de una lista (clave + texto). El texto se traduce y se actualiza al cambiar el idioma.</summary>
    public sealed class Option : INotifyPropertyChanged
    {
        readonly string label;
        public Option(string key, string label)
        {
            Key = key; this.label = label;
            Loc.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
        }
        public string Key { get; }
        public string Label => Loc.T(label);
        public event PropertyChangedEventHandler PropertyChanged;
        public override string ToString() => Label;
    }

    /// <summary>Una pantalla en la lista «Pantalla de destino». Si no está conectada, se sigue mostrando para no perder la elección.</summary>
    public sealed class MonitorOption : INotifyPropertyChanged
    {
        int number, width, height;
        bool primary, connected = true;

        public MonitorOption(string id)
        {
            Id = id;
            Loc.Changed += Refresh;
        }

        public string Id { get; }
        public bool Connected => connected;

        /// <summary>El texto se arma en el idioma actual (por ejemplo "Pantalla 2 (principal) · 1920×1080").</summary>
        public string Label =>
            Id == "primary" ? Loc.T("Pantalla principal")
            : !connected ? Loc.T("Pantalla no conectada")
            : Loc.F("Pantalla {0}", number) + (primary ? Loc.T(" (principal)") : "") + $" · {width}×{height}";

        public void Update(int number, bool primary, int width, int height, bool connected)
        {
            this.number = number; this.primary = primary; this.width = width; this.height = height; this.connected = connected;
            Refresh();
        }

        public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
        public event PropertyChangedEventHandler PropertyChanged;
        public override string ToString() => Label;
    }

    public sealed class LayoutDef : INotifyPropertyChanged
    {
        readonly string label;
        public LayoutDef(string key, string label, double x, double y, double w, double h, bool move = true)
        {
            Key = key; this.label = label; X = x; Y = y; W = w; H = h; Move = move;
            Loc.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
        }
        public event PropertyChangedEventHandler PropertyChanged;
        public string Key { get; }
        public string Label => Loc.T(label);
        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }
        public bool Move { get; }
        public override string ToString() => Label;
    }

    public sealed class Example
    {
        readonly string label;
        public Example(string label, string path, string args = "") { this.label = label; Path = path; Args = args; }
        public string Label => Loc.T(label);
        public string Path { get; }
        public string Args { get; }
        public string Short => Label.Split(new[] { " (", ":" }, StringSplitOptions.None)[0];
    }

    public sealed class NewCard
    {
        public static readonly NewCard Instance = new NewCard();
    }

    /// <summary>Listas fijas que usa la interfaz: tipos, disposiciones, ejemplos, iconos y colores.</summary>
    public static class Catalog
    {
        public const string CodeExts = "py,js,ts,jsx,tsx,html,css,java,c,cpp,cs,php,go,rs,json,md,sql";

        public static readonly Option[] Types =
        {
            new Option("app", "Aplicación (.exe / acceso directo)"),
            new Option("folder", "Carpeta local"),
            new Option("url", "URL web"),
            new Option("uri", "Juego / URI"),
        };

        public static readonly Option[] Browsers =
        {
            new Option("default", "Predeterminado"),
            new Option("msedge", "Microsoft Edge"),
            new Option("chrome", "Google Chrome"),
            new Option("firefox", "Firefox"),
            new Option("brave", "Brave"),
        };

        public static readonly LayoutDef[] Layouts =
        {
            new LayoutDef("max", "Pantalla completa", 0, 0, 1, 1),
            new LayoutDef("left", "Mitad izquierda", 0, 0, .5, 1),
            new LayoutDef("right", "Mitad derecha", .5, 0, .5, 1),
            new LayoutDef("tl", "Superior izquierdo", 0, 0, .5, .5),
            new LayoutDef("tr", "Superior derecho", .5, 0, .5, .5),
            new LayoutDef("bl", "Inferior izquierdo", 0, .5, .5, .5),
            new LayoutDef("br", "Inferior derecho", .5, .5, .5, .5),
            new LayoutDef("none", "No mover", 0, 0, 0, 0, false),
        };

        public static readonly string[] Emojis = { "📚", "💻", "🎮", "🎧", "🎨", "📊", "✉️", "🛠️", "🎬", "🏋️", "🧠", "🚀", "📝", "🌐", "☕", "📷" };
        public static readonly string[] Colors = { "#4cc2ff", "#7ee787", "#ff7b72", "#d2a8ff", "#f2cc60", "#ffa657", "#79c0ff", "#ff9ec7" };

        public static readonly Option[] ExtPresets =
        {
            new Option("pdf", "PDF"),
            new Option(CodeExts, "Código"),
            new Option("doc,docx", "Word"),
            new Option("xls,xlsx,csv", "Excel"),
            new Option("png,jpg,jpeg,gif,webp", "Imágenes"),
        };

        static readonly Dictionary<string, Example[]> ExamplesByType = new()
        {
            ["app"] = new[]
            {
                new Example("Bloc de notas", "notepad.exe"),
                new Example("Calculadora", "calc.exe"),
                new Example("Windows Terminal", "wt.exe"),
                new Example("Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
                new Example("Microsoft Edge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"),
                new Example("VS Code (instalación de usuario)", @"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe"),
                new Example("Discord", @"%LOCALAPPDATA%\Discord\Update.exe", "--processStart Discord.exe"),
            },
            ["folder"] = new[]
            {
                new Example("Documentos", @"%USERPROFILE%\Documents"),
                new Example("Descargas", @"%USERPROFILE%\Downloads"),
                new Example("Escritorio", @"%USERPROFILE%\Desktop"),
                new Example("Imágenes", @"%USERPROFILE%\Pictures"),
            },
            ["url"] = new[]
            {
                new Example("Google Classroom", "https://classroom.google.com"),
                new Example("GitHub", "https://github.com"),
                new Example("YouTube", "https://www.youtube.com"),
                new Example("Gmail", "https://mail.google.com"),
            },
            ["uri"] = new[]
            {
                new Example("Steam (abrir)", "steam://open/main"),
                new Example("Steam: juego por ID (ej. Rocket League)", "steam://rungameid/252950"),
                new Example("Spotify (abrir)", "spotify:"),
                new Example("Spotify: lista de reproducción", "spotify:playlist:ID_DE_LA_LISTA"),
                new Example("Epic Games", "com.epicgames.launcher://apps"),
            },
        };

        public static IReadOnlyList<Example> Examples(string type) =>
            type != null && ExamplesByType.TryGetValue(type, out var list) ? list : Array.Empty<Example>();

        public static string Help(string type) => type switch
        {
            "app" => Loc.T("Ruta a un .exe o .lnk, o un nombre como notepad.exe. Admite variables como %USERPROFILE%."),
            "folder" => Loc.T("Ruta de una carpeta existente. Se abre en el Explorador."),
            "url" => Loc.T("Dirección que empieza con https://."),
            "uri" => Loc.T("Un enlace de protocolo, como steam://rungameid/ID o spotify:playlist:ID."),
            _ => "",
        };

        public static LayoutDef Layout(string key) => Layouts.FirstOrDefault(l => l.Key == key) ?? Layouts[Layouts.Length - 1];

        /// <summary>Calcula el rectángulo en píxeles reales dentro del área útil del monitor (sin la barra de tareas).</summary>
        public static Win32.RECT RectFor(LayoutDef l, Win32.RECT wa)
        {
            int W = wa.Right - wa.Left, H = wa.Bottom - wa.Top;
            int hw = W / 2, hh = H / 2;
            int x = wa.Left + (l.X > 0 ? hw : 0);
            int y = wa.Top + (l.Y > 0 ? hh : 0);
            int w = l.W >= 1 ? W : (l.X > 0 ? W - hw : hw);
            int h = l.H >= 1 ? H : (l.Y > 0 ? H - hh : hh);
            return new Win32.RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
        }

        public static HashSet<string> ParseExts(string s) =>
            new HashSet<string>(
                (s ?? "").Split(new[] { ',', ';', ' ', '.', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToLowerInvariant()),
                StringComparer.OrdinalIgnoreCase);
    }

    public static class Palette
    {
        static readonly string[] TileHex = { "#4cc2ff", "#7ee787", "#ffa657", "#d2a8ff", "#f2cc60", "#ff9ec7", "#79c0ff", "#ff7b72" };

        // Colores de texto y bordes: dependen del tema (oscuro o claro).
        public static Brush Ok => Theme.Get("OkBrush");
        public static Brush Warn => Theme.Get("WarnBrush");
        public static Brush Err => Theme.Get("ErrBrush");
        public static Brush Muted => Theme.Get("MutedBrush");
        public static Brush Accent => Theme.Get("AccentBrush");
        public static Brush Line => Theme.Get("LineBrush");
        public static Brush LineHover => Theme.Get("LineHoverBrush");

        // Círculos de estado del progreso: colores vivos que se ven bien en los dos temas.
        public static readonly SolidColorBrush GlyphOk = FromHex("#7ee787");
        public static readonly SolidColorBrush GlyphWarn = FromHex("#f2cc60");
        public static readonly SolidColorBrush GlyphErr = FromHex("#ff7b72");

        public static Color ColorOf(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Color.FromRgb(0x4c, 0xc2, 0xff); }
        }

        public static SolidColorBrush FromHex(string hex, byte alpha = 255)
        {
            var c = ColorOf(hex);
            if (alpha != 255) c.A = alpha;
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>
        /// Color de un espacio usado como texto: en modo claro se oscurece para que se lea bien sobre fondo blanco.
        /// </summary>
        public static SolidColorBrush AccentText(string hex)
        {
            if (Theme.IsDark) return FromHex(hex);
            var c = ColorOf(hex);
            var d = Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55));
            var b = new SolidColorBrush(d);
            b.Freeze();
            return b;
        }

        static string TileHexAt(int i) => TileHex[((i % TileHex.Length) + TileHex.Length) % TileHex.Length];
        public static Color TileColor(int i) => ColorOf(TileHexAt(i));
        public static SolidColorBrush Tile(int i) => FromHex(TileHexAt(i));
    }
}
