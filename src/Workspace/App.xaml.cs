using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Workspace
{
    public partial class App : Application
    {
        // "Workspace" es un nombre muy común: se agrega el AppId del instalador para no chocar con otros programas.
        const string Id = "Workspace-6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14";
        const string MutexName = @"Local\" + Id + ".Instance";
        const string ShowEventName = @"Local\" + Id + ".Show";
        /// <summary>El instalador y el desinstalador activan este evento para que la app guarde y se cierre sola (sin taskkill).</summary>
        const string QuitEventName = @"Local\" + Id + ".Quit";

        Mutex mutex;
        EventWaitHandle showEvent, quitEvent;
        System.Windows.Forms.NotifyIcon tray;
        MainWindow main;
        MainVM vm;

        public static bool Quitting { get; private set; }

        /// <summary>Clic en un interruptor (estilo Toggle de App.xaml): la bolita se desliza en vez de saltar.</summary>
        void Toggle_Click(object sender, RoutedEventArgs e) => Motion.SlideKnob((System.Windows.Controls.Primitives.ToggleButton)sender);

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            // Dibujar sin la tarjeta gráfica: la interfaz es simple y así se ahorran unos 15-25 MB de RAM
            // (no se cargan los controladores de Direct3D).
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

            // Errores que no se atraparon en ningún lado: quedan en workspace.log.
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Log.Error("AppDomain.UnhandledException", a.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (s, a) => { Log.Error("TaskScheduler.UnobservedTaskException", a.Exception); a.SetObserved(); };
            DispatcherUnhandledException += (s, ex) =>
            {
                Log.Error("DispatcherUnhandledException", ex.Exception);
                MessageBox.Show(Loc.T("Ocurrió un error inesperado:") + "\n\n" + Launch.Friendly(ex.Exception), "Workspace",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

#if DEBUG
            // Solo al desarrollar: WORKSPACE_DATA_DIR usa otra carpeta de datos, para probar sin tocar los espacios reales.
            // (No existe en la versión que se distribuye.)
            var devDir = Environment.GetEnvironmentVariable("WORKSPACE_DATA_DIR");
            if (!string.IsNullOrEmpty(devDir)) Store.UseDirectory(devDir);
#endif

            // Una sola instancia: si ya está abierta, se le pide que se muestre.
            mutex = new Mutex(true, MutexName, out bool created);
            if (!created)
            {
                try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                mutex.Dispose();
                mutex = null;
                Shutdown();
                return;
            }
            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            // AutoReset: el pedido de cierre se "consume" al atenderlo. Y si quedó uno viejo activado (por ejemplo, el instalador
            // todavía tiene el evento abierto mientras arranca la versión nueva), se descarta: si no, la app nueva se cerraría sola.
            quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
            quitEvent.Reset();
            var listener = new Thread(() =>
            {
                var handles = new WaitHandle[] { showEvent, quitEvent };
                while (true)
                {
                    int which = WaitHandle.WaitAny(handles);
                    if (Quitting) return;
                    if (which == 1) { Dispatcher.BeginInvoke(new Action(() => Quit(force: true))); return; }
                    Dispatcher.BeginInvoke(new Action(ShowMain));
                }
            }) { IsBackground = true, Name = "ShowListener" };
            listener.Start();

            // Idioma inicial (el del instalador o el de Windows), por si hay que crear el espacio de ejemplo.
            Loc.SetLanguage(Loc.Resolve(""));
            vm = new MainVM();
            main = new MainWindow(vm);
            main.Init();
            CreateTray();
            vm.ProfilesChanged += () => Dispatcher.BeginInvoke(new Action(RebuildTrayMenu), System.Windows.Threading.DispatcherPriority.Background);
            vm.Activated += OnActivated;
            vm.RequestShow += ShowMain; // una activación silenciosa salió mal: mostrar el detalle
            vm.Notice += OnNotice;

            bool hidden = e.Args.Any(a => a.Equals("--hidden", StringComparison.OrdinalIgnoreCase));
            if (!hidden) main.Show();
            else TrimWhenIdle();

            if (vm.StartupWarning != null)
            {
                Log.Warn("Inicio", vm.StartupWarning);
                ShowMain();
                MessageBox.Show(main, vm.StartupWarning, "Workspace", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>Cuando la app queda solo en la bandeja, devuelve a Windows la memoria ociosa (al terminar lo pendiente).</summary>
        public static void TrimWhenIdle() =>
            Current?.Dispatcher.BeginInvoke(new Action(Compat.TrimMemory), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        void CreateTray()
        {
            tray = new System.Windows.Forms.NotifyIcon { Text = "Workspace" };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Compat.ExePath); }
            catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            tray.MouseClick += (s, a) => { if (a.Button == System.Windows.Forms.MouseButtons.Left) ShowMain(); };
            RebuildTrayMenu();
            tray.Visible = true;
        }

        /// <summary>
        /// Rehace el menú de la bandeja. Se llama "en diferido" (prioridad baja) y nunca desde el propio clic del menú:
        /// así no se destruye un menú que todavía se está usando.
        /// </summary>
        void RebuildTrayMenu()
        {
            if (tray == null || Quitting) return;
            // Menú compacto: sin la columna vacía de íconos de la izquierda y con un relleno moderado,
            // así el recuadro mide lo justo para el texto más largo.
            var menu = new System.Windows.Forms.ContextMenuStrip
            {
                ShowImageMargin = false,
                ShowCheckMargin = false,
                Font = System.Drawing.SystemFonts.MenuFont,
                Padding = new System.Windows.Forms.Padding(2, 4, 2, 4),
            };
            System.Windows.Forms.ToolStripMenuItem Item(string text, Action click)
            {
                var item = new System.Windows.Forms.ToolStripMenuItem(text) { Padding = new System.Windows.Forms.Padding(4, 3, 4, 3) };
                item.Click += (s, a) => click();
                return item;
            }
            foreach (var p in vm.Data.Profiles)
            {
                var profile = p;
                menu.Items.Add(Item($"{p.Icon}  {p.Name}".Trim(), () =>
                    Dispatcher.BeginInvoke(new Action(() => _ = vm.Activate(profile, quiet: true)))));
            }
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(Item(Loc.T("Abrir Workspace"), ShowMain));
            menu.Items.Add(Item(Loc.T("Salir"), () => Dispatcher.BeginInvoke(new Action(() => Quit()))));
            menu.Opening += (s, a) => FitTrayMenu(menu);
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            old?.Dispose();
        }

        /// <summary>
        /// WinForms siempre reserva a la derecha lugar para atajos de teclado y flechas de submenú (aunque no haya ninguno),
        /// y eso deja el menú muy ancho. Se mide el texto más largo y se fija el ancho con el mismo margen a los dos lados.
        /// </summary>
        static void FitTrayMenu(System.Windows.Forms.ContextMenuStrip menu)
        {
            menu.AutoSize = true; // primero el tamaño "natural", para tener la altura correcta
            var natural = menu.PreferredSize;
            int text = 0;
            foreach (System.Windows.Forms.ToolStripItem it in menu.Items)
            {
                if (it is System.Windows.Forms.ToolStripMenuItem mi)
                    text = Math.Max(text, System.Windows.Forms.TextRenderer.MeasureText(mi.Text, mi.Font,
                        new System.Drawing.Size(int.MaxValue, int.MaxValue), System.Windows.Forms.TextFormatFlags.NoPadding).Width);
            }
            // El texto empieza a unos 10 px del borde izquierdo; con 16 px extra queda el mismo margen a la derecha.
            int width = Math.Min(natural.Width, text + menu.LogicalToDeviceUnits(16));
            menu.AutoSize = false;
            menu.Size = new System.Drawing.Size(width, natural.Height);
        }

        void OnActivated(Profile p, int errors, bool cancelled)
        {
            if (tray == null || main.IsVisible) return;
            if (vm.Settings.Notifications)
            {
                var text = cancelled ? Loc.T("Activación cancelada.")
                    : errors > 0 ? Loc.T("Se activó con errores. Abre la app para ver el detalle.")
                    : Loc.T("Espacio de trabajo listo.");
                tray.ShowBalloonTip(3000, p.Name, text, errors > 0 ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info);
            }
            TrimWhenIdle();
        }

        /// <summary>Con la ventana oculta, los avisos (por ejemplo «ya hay un espacio activándose») se muestran en la bandeja.</summary>
        void OnNotice(string text)
        {
            if (tray == null || main == null || main.IsVisible || string.IsNullOrEmpty(text)) return;
            tray.ShowBalloonTip(3000, "Workspace", text, System.Windows.Forms.ToolTipIcon.Info);
        }

        void ShowMain()
        {
            if (main == null || Quitting) return;
            main.Show();
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            main.Activate();
        }

        /// <summary>Cierra la app. Con <paramref name="force"/> (lo pide el instalador) no pregunta por cambios del editor.</summary>
        public void Quit(bool force = false)
        {
            if (Quitting) return;
            // Si hay cambios sin guardar en el editor, mostrar la ventana y preguntar antes de cerrar.
            if (!force && vm != null && main != null && vm.HasChanges && !vm.IsNewProfile)
            {
                ShowMain();
                if (!main.ConfirmLeaveEditor()) return;
            }
            Quitting = true;
            try { vm?.SaveNow(); } catch (Exception e) { Log.Error("App.Quit", e); }
            main?.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            try { showEvent?.Set(); } catch { }
            if (force)
            {
                // Si hay un aviso abierto (por ejemplo, una pregunta de Workspace), Shutdown espera a que se responda.
                // Lo pide el instalador: los datos ya se guardaron, así que si en 3 segundos no terminó, se termina igual.
                new Thread(() => { Thread.Sleep(3000); Environment.Exit(0); }) { IsBackground = true }.Start();
            }
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            try { mutex?.ReleaseMutex(); } catch { }
            base.OnExit(e);
        }
    }
}
