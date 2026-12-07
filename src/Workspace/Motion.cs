using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Workspace
{
    /// <summary>
    /// Duraciones de las animaciones de la interfaz (se usan desde XAML con {x:Static local:Motion.Enter}).
    /// Si en Windows están apagadas las animaciones (Accesibilidad → Efectos visuales), todas duran 0
    /// y los cambios se ven al instante. Se lee al abrir la app.
    /// </summary>
    public static class Motion
    {
        /// <summary>false si en Windows están apagadas las animaciones.</summary>
        public static bool On => SystemParameters.ClientAreaAnimation;
        static TimeSpan Ms(int ms) => On ? TimeSpan.FromMilliseconds(ms) : TimeSpan.Zero;

        /// <summary>Al presionar una tarjeta.</summary>
        public static Duration Press => new Duration(Ms(100));
        /// <summary>Al aparecer un aviso o la ventana de progreso.</summary>
        public static Duration Enter => new Duration(Ms(200));
        /// <summary>Al desaparecer: más corto y suave que al aparecer.</summary>
        public static Duration Exit => new Duration(Ms(150));
        /// <summary>Momento en que termina <see cref="Exit"/> (para esconder el elemento al final).</summary>
        public static KeyTime ExitEnd => KeyTime.FromTimeSpan(Ms(150));
        /// <summary>Al pasar de modo oscuro a claro o al revés.</summary>
        public static Duration ThemeFade => new Duration(Ms(300));

        /// <summary>
        /// Cambio de tema suave: se saca una "foto" de cómo se ve la ventana, se pone encima y, ya con los colores nuevos debajo,
        /// se desvanece. La foto se suelta al terminar (ocupa memoria solo esos 300 ms).
        /// </summary>
        public static void BeginCrossFade(FrameworkElement root, Image cover)
        {
            if (!On || !root.IsVisible || root.ActualWidth < 1 || root.ActualHeight < 1) return;
            var dpi = VisualTreeHelper.GetDpi(root);
            var shot = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            shot.Render(root);
            shot.Freeze();
            cover.Source = shot;
            cover.Visibility = Visibility.Visible;
            var fade = new DoubleAnimation(1, 0, ThemeFade) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            fade.Completed += (s, e) =>
            {
                // Si mientras tanto empezó otro cambio de tema, ese sigue usando la imagen.
                if (cover.Source != shot) return;
                cover.BeginAnimation(UIElement.OpacityProperty, null);
                cover.Visibility = Visibility.Collapsed;
                cover.Source = null;
                // Cada foto ocupa varios MB fuera de .NET y el recolector no se apura a soltarlos:
                // sin esto, 6 cambios de tema dejaban unos 25 MB ocupados. Se libera en cuanto la ventana queda tranquila.
                cover.Dispatcher.BeginInvoke(new Action(() =>
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
            cover.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        /// <summary>
        /// Interruptor: la bolita ya cambió de lado (lo hace el estilo Toggle), así que se la deja visualmente donde estaba
        /// y se la desliza hasta su lugar nuevo. Empieza desde donde está, así un segundo clic a mitad de camino la hace volver suave.
        /// Solo corre al hacer clic o con la barra espaciadora: al abrir la pantalla la bolita ya aparece en su lugar.
        /// </summary>
        public static void SlideKnob(ToggleButton toggle)
        {
            if (!On || toggle.Template == null) return;
            var knob = toggle.Template.FindName("Knob", toggle) as FrameworkElement;
            var track = toggle.Template.FindName("Track", toggle) as FrameworkElement;
            if (knob == null || track == null || !knob.IsLoaded) return;

            if (!(knob.RenderTransform is TranslateTransform move) || move.IsFrozen)
                knob.RenderTransform = move = new TranslateTransform();

            double before = knob.TranslatePoint(new Point(), track).X;  // todavía con la posición anterior
            track.UpdateLayout();
            double after = knob.TranslatePoint(new Point(), track).X;   // ya en el lado nuevo
            double from = move.X + before - after;

            var slide = new DoubleAnimationUsingKeyFrames();
            slide.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            slide.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(Ms(150)), new KeySpline(0.2, 0, 0, 1)));
            move.BeginAnimation(TranslateTransform.XProperty, slide);
        }
    }
}
