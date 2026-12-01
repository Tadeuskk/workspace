using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WorkspaceLauncher
{
    /// <summary>
    /// Selector de color propio de la app (reemplaza al selector antiguo de Windows).
    /// Se abre como un panel flotante debajo del botón: cuadro de saturación/brillo, barra de tono,
    /// código hexadecimal y vista previa. Usa los colores del tema actual.
    /// </summary>
    public static class ColorPicker
    {
        public static void Show(FrameworkElement anchor, Color initial, Action<Color> onPick)
        {
            const double W = 290, H = 160;
            RgbToHsv(initial, out double hue, out double sat, out double val);

            var popup = new Popup
            {
                PlacementTarget = anchor,
                Placement = PlacementMode.Bottom,
                VerticalOffset = 6,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
            };

            // --- Cuadro de saturación (horizontal) y brillo (vertical) ---
            var hueFill = new Rectangle { Width = W, Height = H };
            var white = new Rectangle
            {
                Width = W, Height = H,
                Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0),
            };
            var black = new Rectangle
            {
                Width = W, Height = H,
                Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90),
            };
            var svThumb = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Opacity = 0.8 } };
            var sv = new Canvas { Width = W, Height = H, ClipToBounds = true, Cursor = Cursors.Cross, Background = Brushes.Transparent };
            sv.Children.Add(hueFill); sv.Children.Add(white); sv.Children.Add(black); sv.Children.Add(svThumb);
            var svBox = new Border { CornerRadius = new CornerRadius(6), Child = sv, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left,
                BorderBrush = Theme.Get("LineBrush"), BorderThickness = new Thickness(1) };

            // --- Barra de tono ---
            var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(HsvToRgb(i * 60, 1, 1), i / 6.0)); // rojo → ... → rojo
            var hueBar = new Rectangle { Width = W, Height = 14, RadiusX = 7, RadiusY = 7, Fill = rainbow };
            var hueThumb = new Border { Width = 8, Height = 20, CornerRadius = new CornerRadius(4), BorderBrush = Brushes.White,
                BorderThickness = new Thickness(2), IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Opacity = 0.8 } };
            var hueCanvas = new Canvas { Width = W, Height = 20, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 12, 0, 0) };
            Canvas.SetTop(hueBar, 3);
            hueCanvas.Children.Add(hueBar); hueCanvas.Children.Add(hueThumb);

            // --- Vista previa, código hexadecimal y botones ---
            var preview = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16),
                BorderBrush = Theme.Get("LineBrush"), BorderThickness = new Thickness(1) };
            var hex = new TextBox { Width = 100, Margin = new Thickness(10, 0, 0, 0), FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                VerticalAlignment = VerticalAlignment.Center, MaxLength = 7 };
            var cancel = new Button { Content = Loc.T("Cancelar"), Margin = new Thickness(0, 0, 8, 0), MinWidth = 96 };
            var apply = new Button { Content = Loc.T("Aplicar"), Style = (Style)Application.Current.Resources["PrimaryButton"], MinWidth = 96 };
            // Muestra y código en una fila; los botones en otra, a la derecha (así no se pisan en ningún idioma).
            var valueRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            valueRow.Children.Add(preview); valueRow.Children.Add(hex);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            buttons.Children.Add(cancel); buttons.Children.Add(apply);
            var bottom = new StackPanel();
            bottom.Children.Add(valueRow); bottom.Children.Add(buttons);

            var title = new TextBlock { Text = Loc.T("Elegir otro color"), FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 0, 0, 12),
                Foreground = Theme.Get("TextBrush") };
            var root = new StackPanel { Width = W + 2 }; // mismo ancho que el cuadro de color (más su borde)
            root.Children.Add(title); root.Children.Add(svBox); root.Children.Add(hueCanvas); root.Children.Add(bottom);
            popup.Child = new Border
            {
                Background = Theme.Get("SurfaceBrush"),
                BorderBrush = Theme.Get("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16),
                Margin = new Thickness(8),   // espacio para la sombra
                Child = root,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.35 },
            };

            bool updatingHex = false;
            Color current = initial;
            void Refresh(bool fromHex = false)
            {
                current = HsvToRgb(hue, sat, val);
                hueFill.Fill = new SolidColorBrush(HsvToRgb(hue, 1, 1));
                Canvas.SetLeft(svThumb, sat * W - 7);
                Canvas.SetTop(svThumb, (1 - val) * H - 7);
                Canvas.SetLeft(hueThumb, hue / 360 * (W - 8));
                preview.Background = new SolidColorBrush(current);
                if (!fromHex)
                {
                    updatingHex = true;
                    hex.Text = $"#{current.R:x2}{current.G:x2}{current.B:x2}";
                    updatingHex = false;
                }
            }

            void PickSv(Point p)
            {
                sat = Math.Max(0, Math.Min(1, p.X / W));
                val = Math.Max(0, Math.Min(1, 1 - p.Y / H));
                Refresh();
            }
            void PickHue(Point p)
            {
                hue = Math.Max(0, Math.Min(359.9, p.X / W * 360));
                Refresh();
            }

            sv.MouseLeftButtonDown += (s, e) => { sv.CaptureMouse(); PickSv(e.GetPosition(sv)); };
            sv.MouseMove += (s, e) => { if (sv.IsMouseCaptured) PickSv(e.GetPosition(sv)); };
            sv.MouseLeftButtonUp += (s, e) => sv.ReleaseMouseCapture();
            hueCanvas.MouseLeftButtonDown += (s, e) => { hueCanvas.CaptureMouse(); PickHue(e.GetPosition(hueCanvas)); };
            hueCanvas.MouseMove += (s, e) => { if (hueCanvas.IsMouseCaptured) PickHue(e.GetPosition(hueCanvas)); };
            hueCanvas.MouseLeftButtonUp += (s, e) => hueCanvas.ReleaseMouseCapture();

            hex.TextChanged += (s, e) =>
            {
                if (updatingHex) return;
                var t = hex.Text.Trim().TrimStart('#');
                if (t.Length == 6 && int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                {
                    RgbToHsv(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), out hue, out sat, out val);
                    Refresh(fromHex: true);
                }
            };
            hex.KeyDown += (s, e) => { if (e.Key == Key.Enter) { onPick(current); popup.IsOpen = false; } };
            cancel.Click += (s, e) => popup.IsOpen = false;
            apply.Click += (s, e) => { onPick(current); popup.IsOpen = false; };

            Refresh();
            popup.IsOpen = true;
        }

        public static Color HsvToRgb(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
            double r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

        public static void RgbToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
            s = max == 0 ? 0 : d / max;
            v = max;
        }
    }
}
