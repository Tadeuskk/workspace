using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Workspace
{
    /// <summary>
    /// Modo oscuro y modo claro, con la estética de Windows 11 (Fluent) y el color de acento que el usuario
    /// eligió en Windows. Los colores son recursos con nombre (BgBrush, TextBrush, ...) que la interfaz usa con
    /// DynamicResource: al cambiar de tema se reemplazan y todo se redibuja solo.
    /// </summary>
    public static class Theme
    {
        // nombre → (oscuro, claro)
        static readonly Dictionary<string, (string Dark, string Light)> Colors = new Dictionary<string, (string, string)>
        {
            ["BgBrush"]          = ("#202020", "#F3F3F3"),   // fondo de la ventana
            ["SurfaceBrush"]     = ("#2B2B2B", "#FBFBFB"),   // paneles y filas de configuración
            ["CardBrush"]        = ("#2B2B2B", "#E9E9EC"),   // tarjetas de los espacios (gris claro en modo claro)
            ["ItemBrush"]        = ("#323232", "#F4F4F6"),   // elementos dentro del editor
            ["Surface2Brush"]    = ("#373737", "#FFFFFF"),   // botones
            ["InputBrush"]       = ("#2D2D2D", "#FFFFFF"),   // campos de texto y listas
            ["InputLineBrush"]   = ("#9A9A9A", "#8A8A8A"),   // línea inferior de los campos
            ["LineBrush"]        = ("#3D3D3D", "#E0E0E0"),   // bordes de controles y separadores
            ["CardLineBrush"]    = ("#1C1C1C", "#E3E3E3"),   // borde de tarjetas y paneles
            ["LineHoverBrush"]   = ("#5C5C5C", "#BDBDBD"),
            ["TextBrush"]        = ("#FFFFFF", "#1B1B1B"),
            ["MutedBrush"]       = ("#BDBDBD", "#5E5E5E"),
            ["ErrBrush"]         = ("#FF99A4", "#C42B1C"),
            ["OkBrush"]          = ("#6CCB5F", "#0F7B0F"),
            ["WarnBrush"]        = ("#FCE100", "#9D5D00"),
            ["HoverBrush"]       = ("#0FFFFFFF", "#0A000000"),
            ["PressBrush"]       = ("#08FFFFFF", "#12000000"),
            ["CheckBorderBrush"] = ("#9A9A9A", "#8A8A8A"),
            ["ThumbBrush"]       = ("#5A5A5A", "#C2C2C2"),
            ["OverlayBrush"]     = ("#99000000", "#66000000"), // fondo detrás del progreso
            ["OnSpaceBrush"]     = ("#111111", "#111111"),     // texto sobre el color de un espacio
        };

        public static bool IsDark { get; private set; } = true;

        /// <summary>Se avisa justo antes de cambiar los colores (la ventana guarda cómo se veía para pasar suave al tema nuevo).</summary>
        public static event Action Changing;

        /// <summary>Se avisa después de cambiar el tema.</summary>
        public static event Action Changed;

        public static void Apply(bool dark)
        {
            Changing?.Invoke();
            IsDark = dark;
            var res = Application.Current.Resources;
            foreach (var kv in Colors)
                res[kv.Key] = Frozen((Color)ColorConverter.ConvertFromString(dark ? kv.Value.Dark : kv.Value.Light));

            // Color de acento de Windows: la variante clara en modo oscuro y la oscura en modo claro (como Windows 11).
            var accent = SystemAccent(dark);
            res["AccentBrush"] = Frozen(accent);
            res["AccentSoftBrush"] = Frozen(Color.FromArgb(0x40, accent.R, accent.G, accent.B));
            res["OnAccentBrush"] = Frozen(dark ? Color.FromRgb(0, 0, 0) : Color.FromRgb(255, 255, 255));
            Changed?.Invoke();
        }

        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        /// <summary>Lee la paleta de acento de Windows (si no existe, usa el azul de Windows).</summary>
        static Color SystemAccent(bool dark)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (k?.GetValue("AccentPalette") is byte[] p && p.Length >= 32)
                    {
                        int i = dark ? 1 : 4;   // 1 = "claro 2", 4 = "oscuro 1"
                        return Color.FromRgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]);
                    }
                }
            }
            catch { }
            return dark ? Color.FromRgb(0x4C, 0xC2, 0xFF) : Color.FromRgb(0x00, 0x67, 0xC0);
        }

        public static Brush Get(string key) => Application.Current?.Resources[key] as Brush ?? Brushes.Gray;

        /// <summary>true si Windows usa el modo oscuro para las apps.</summary>
        public static bool SystemIsDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("AppsUseLightTheme") is int v ? v == 0 : true;
            }
            catch { return true; }
        }

        /// <summary>"dark", "light" o "system" (igual que Windows).</summary>
        public static bool Resolve(string setting) =>
            setting == "dark" ? true : setting == "light" ? false : SystemIsDark();
    }
}
