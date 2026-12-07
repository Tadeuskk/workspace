using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Workspace
{
    /// <summary>Mini monitor que dibuja dónde quedará cada ventana del espacio.</summary>
    public sealed class MonitorPreview : FrameworkElement
    {
        public static readonly DependencyProperty ProfileProperty = DependencyProperty.Register(
            nameof(Profile), typeof(Profile), typeof(MonitorPreview),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
            nameof(Revision), typeof(int), typeof(MonitorPreview),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ShowNumbersProperty = DependencyProperty.Register(
            nameof(ShowNumbers), typeof(bool), typeof(MonitorPreview),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public Profile Profile { get => (Profile)GetValue(ProfileProperty); set => SetValue(ProfileProperty, value); }
        public int Revision { get => (int)GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
        public bool ShowNumbers { get => (bool)GetValue(ShowNumbersProperty); set => SetValue(ShowNumbersProperty, value); }

        static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
        static readonly Brush ScreenBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x13, 0x13, 0x16)));
        static readonly Brush TaskbarBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x23, 0x23, 0x29)));
        static readonly Brush TaskbarLineBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x42)));   // borde de arriba de la barra
        static readonly Brush StartBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF)));       // logo de Inicio
        static readonly Brush SearchBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x40)));      // cuadro de búsqueda
        static readonly Brush TrayBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA4)));        // hora e íconos de la bandeja
        static readonly Pen FramePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x55)), 2));
        static readonly Pen TilePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF)), 1));
        static readonly Typeface NumberFace = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 280 : available.Width;
            return new Size(w, Math.Round(w / 1.74));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            if (W <= 6 || H <= 6) return;

            var outer = new Rect(1, 1, W - 2, H - 2);
            dc.DrawRoundedRectangle(ScreenBrush, FramePen, outer, 6, 6);
            double taskbar = Math.Max(6, Math.Round(outer.Height * 0.085));
            var inner = new Rect(outer.X + 2, outer.Y + 2, outer.Width - 4, outer.Height - 4 - taskbar);

            var profile = Profile;
            DrawTaskbar(dc, new Rect(outer.X + 1, outer.Bottom - taskbar - 1, outer.Width - 2, taskbar), outer, profile);
            if (profile == null) return;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            foreach (var it in profile.Items)
            {
                if (!it.Enabled) continue;
                var l = Catalog.Layout(it.Layout);
                if (!l.Move) continue;
                var r = new Rect(inner.X + l.X * inner.Width + 1.5, inner.Y + l.Y * inner.Height + 1.5, l.W * inner.Width - 3, l.H * inner.Height - 3);
                if (r.Width <= 0 || r.Height <= 0) continue;

                var c = ShowNumbers ? Palette.TileColor(it.Index) : Palette.ColorOf(profile.Color);
                c.A = 0xB8;
                var fill = new SolidColorBrush(c);
                fill.Freeze();
                dc.DrawRoundedRectangle(fill, TilePen, r, 4, 4);

                if (ShowNumbers)
                {
                    var text = new FormattedText(it.Num.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight, NumberFace, 12, Brushes.Black, dpi);
                    dc.DrawText(text, new Point(r.X + (r.Width - text.Width) / 2, r.Y + (r.Height - text.Height) / 2));
                }
            }
        }

        /// <summary>
        /// Barra de tareas en miniatura, como la de Windows 11: al centro Inicio, la búsqueda y un ícono por cada app
        /// del espacio (con la rayita de "abierta" debajo); a la derecha la bandeja y la hora.
        /// </summary>
        void DrawTaskbar(DrawingContext dc, Rect bar, Rect screen, Profile profile)
        {
            dc.PushClip(new RectangleGeometry(screen, 6, 6));   // que no se salga de las esquinas redondeadas de la pantalla
            dc.DrawRectangle(TaskbarBrush, null, bar);
            dc.DrawRectangle(TaskbarLineBrush, null, new Rect(bar.X, bar.Y, bar.Width, 1));

            double s = Math.Round(bar.Height * 0.5);            // tamaño de cada ícono
            double gap = Math.Max(2, Math.Round(s * 0.5));
            double y = Math.Round(bar.Y + (bar.Height - s) / 2);

            // Apps del espacio (las que están incluidas), con su color; las que no entren se omiten.
            var apps = new List<WorkspaceItem>();
            if (profile != null) foreach (var it in profile.Items) if (it.Enabled) apps.Add(it);
            double searchW = Math.Round(s * 2.6);
            int fit = (int)Math.Max(0, (bar.Width * 0.62 - (s + gap + searchW)) / (s + gap));
            int n = Math.Min(apps.Count, fit);

            double total = s + gap + searchW + n * (gap + s);
            double x = Math.Round(bar.X + (bar.Width - total) / 2);

            // Inicio: el logo de cuatro cuadraditos
            double half = (s - 1) / 2;
            dc.DrawRectangle(StartBrush, null, new Rect(x, y, half, half));
            dc.DrawRectangle(StartBrush, null, new Rect(x + half + 1, y, half, half));
            dc.DrawRectangle(StartBrush, null, new Rect(x, y + half + 1, half, half));
            dc.DrawRectangle(StartBrush, null, new Rect(x + half + 1, y + half + 1, half, half));
            x += s + gap;

            // Búsqueda: cuadro redondeado con una lupa chiquita
            dc.DrawRoundedRectangle(SearchBrush, null, new Rect(x, y, searchW, s), s / 2, s / 2);
            dc.DrawEllipse(null, Frozen(new Pen(TrayBrush, Math.Max(0.8, s * 0.12))), new Point(x + s * 0.55, y + s / 2), s * 0.2, s * 0.2);
            x += searchW;

            for (int i = 0; i < n; i++)
            {
                x += gap;
                var c = ShowNumbers ? Palette.TileColor(apps[i].Index) : Palette.ColorOf(profile.Color);
                var fill = Frozen(new SolidColorBrush(c));
                dc.DrawRoundedRectangle(fill, null, new Rect(x, y, s, s), Math.Max(1, s * 0.25), Math.Max(1, s * 0.25));
                // Rayita de "app abierta" debajo del ícono
                double dot = Math.Max(3, Math.Round(s * 0.55));
                dc.DrawRoundedRectangle(TrayBrush, null, new Rect(x + (s - dot) / 2, bar.Bottom - Math.Max(1.5, bar.Height * 0.12), dot, Math.Max(1, bar.Height * 0.08)), 0.5, 0.5);
                x += s;
            }

            // Bandeja: dos íconos (red y volumen) y la hora con la fecha debajo
            double right = bar.Right - Math.Round(bar.Height * 0.6);
            double lineH = Math.Max(1, Math.Round(bar.Height * 0.1));
            double clockW = Math.Round(bar.Height * 1.3);
            double midY = bar.Y + bar.Height / 2;
            dc.DrawRectangle(TrayBrush, null, new Rect(right - clockW, midY - lineH - 1, clockW, lineH));
            dc.DrawRectangle(TrayBrush, null, new Rect(right - clockW * 0.8, midY + 1, clockW * 0.8, lineH));
            double r = Math.Max(1, s * 0.18);
            double trayX = right - clockW - gap - r;
            dc.DrawEllipse(TrayBrush, null, new Point(trayX, midY), r, r);
            dc.DrawEllipse(TrayBrush, null, new Point(trayX - r * 2 - gap / 2, midY), r, r);
            dc.Pop();
        }
    }

    /// <summary>Icono chico de cada opción de disposición (mitad, cuadrante, etc.).</summary>
    public sealed class LayoutGlyph : FrameworkElement
    {
        public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
            nameof(Layout), typeof(string), typeof(LayoutGlyph),
            new FrameworkPropertyMetadata("none", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
            nameof(Selected), typeof(bool), typeof(LayoutGlyph),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public string Layout { get => (string)GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }
        public bool Selected { get => (bool)GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }

        public LayoutGlyph()
        {
            // Redibujar al cambiar entre modo claro y oscuro.
            Loaded += (s, e) => Theme.Changed += InvalidateVisual;
            Unloaded += (s, e) => Theme.Changed -= InvalidateVisual;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            if (W < 6 || H < 6) return;
            var Idle = Palette.LineHover;
            var border = Selected ? Palette.Accent : Idle;
            var pen = new Pen(border, 1.5);
            pen.Freeze();
            var outer = new Rect(0.75, 0.75, W - 1.5, H - 1.5);
            dc.DrawRoundedRectangle(null, pen, outer, 3, 3);

            var l = Catalog.Layout(Layout);
            if (l.Move)
            {
                var area = new Rect(outer.X + 2, outer.Y + 2, outer.Width - 4, outer.Height - 4);
                var r = new Rect(area.X + l.X * area.Width, area.Y + l.Y * area.Height, l.W * area.Width, l.H * area.Height);
                dc.DrawRoundedRectangle(Selected ? Palette.Accent : Idle, null, r, 2, 2);
            }
            else
            {
                dc.DrawLine(pen, new Point(W * 0.35, H / 2), new Point(W * 0.65, H / 2));
            }
        }
    }

    /// <summary>
    /// Dibuja un emoji centrado según su dibujo real, no según la línea de texto.
    /// Así los iconos "bajitos" (como 🎮) no quedan caídos dentro de su recuadro.
    /// </summary>
    public sealed class EmojiIcon : FrameworkElement
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(EmojiIcon),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
            nameof(IconSize), typeof(double), typeof(EmojiIcon),
            new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
            nameof(Foreground), typeof(Brush), typeof(EmojiIcon),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
        public double IconSize { get => (double)GetValue(IconSizeProperty); set => SetValue(IconSizeProperty, value); }
        public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

        static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI Emoji"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        protected override Size MeasureOverride(Size available) => new Size(IconSize * 1.25, IconSize * 1.25);

        protected override void OnRender(DrawingContext dc)
        {
            if (string.IsNullOrEmpty(Text)) return;
            var ft = new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, IconSize,
                Foreground ?? Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var ink = ft.BuildGeometry(new Point(0, 0)).Bounds;   // caja del dibujo real
            if (ink.IsEmpty) ink = new Rect(0, 0, ft.Width, ft.Height);
            var origin = new Point((ActualWidth - ink.Width) / 2 - ink.X, (ActualHeight - ink.Height) / 2 - ink.Y);
            dc.DrawText(ft, new Point(Math.Round(origin.X), Math.Round(origin.Y)));
        }
    }

    /// <summary>Compara dos valores como texto (para marcar el icono y el color elegidos).</summary>
    public sealed class EqualsConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values != null && values.Length == 2 && string.Equals(values[0]?.ToString(), values[1]?.ToString(), StringComparison.OrdinalIgnoreCase);

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
