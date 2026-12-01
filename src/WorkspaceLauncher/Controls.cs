using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace WorkspaceLauncher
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
        static readonly Brush TaskbarBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x31)));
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
            double taskbar = Math.Max(4, outer.Height * 0.06);
            dc.DrawRectangle(TaskbarBrush, null, new Rect(outer.X + 1, outer.Bottom - taskbar - 1, outer.Width - 2, taskbar));
            var inner = new Rect(outer.X + 2, outer.Y + 2, outer.Width - 4, outer.Height - 4 - taskbar);

            var profile = Profile;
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
