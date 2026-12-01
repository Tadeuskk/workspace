using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace WorkspaceLauncher
{
    public partial class App : Application
    {
        const string MutexName = @"Local\WorkspaceLauncher.Instance";
        const string ShowEventName = @"Local\WorkspaceLauncher.Show";

        Mutex mutex;
        EventWaitHandle showEvent;
        System.Windows.Forms.NotifyIcon tray;
        MainWindow main;
        MainVM vm;

        public static bool Quitting { get; private set; }

        // Las DLL de las que depende el programa (System.Text.Json y compañía) van dentro del .exe
        // como recursos "lib.<nombre>.dll". Cuando .NET las pide, se cargan desde ahí: así se distribuye un único archivo.
        static readonly System.Collections.Generic.Dictionary<string, System.Reflection.Assembly> Embedded =
            new System.Collections.Generic.Dictionary<string, System.Reflection.Assembly>(StringComparer.OrdinalIgnoreCase);

        static App()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, args) =>
            {
                var name = new System.Reflection.AssemblyName(args.Name).Name;
                lock (Embedded)
                {
                    if (Embedded.TryGetValue(name, out var loaded)) return loaded;
                    using (var stream = typeof(App).Assembly.GetManifestResourceStream("lib." + name + ".dll"))
                    {
                        if (stream == null) return null;
                        var bytes = new byte[stream.Length];
                        int read = 0;
                        while (read < bytes.Length) read += stream.Read(bytes, read, bytes.Length - read);
                        var asm = System.Reflection.Assembly.Load(bytes);
                        Embedded[name] = asm;
                        return asm;
                    }
                }
            };
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            // Dibujar sin la tarjeta gráfica: la interfaz es simple y así se ahorran unos 15-25 MB de RAM
            // (no se cargan los controladores de Direct3D).
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

            // Una sola instancia: si ya está abierta, se le pide que se muestre.
            mutex = new Mutex(true, MutexName, out bool created);
            if (!created)
            {
                try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown();
                return;
            }
            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var listener = new Thread(() =>
            {
                while (true)
                {
                    showEvent.WaitOne();
                    if (Quitting) return;
                    Dispatcher.BeginInvoke(new Action(ShowMain));
                }
            }) { IsBackground = true, Name = "ShowListener" };
            listener.Start();

            DispatcherUnhandledException += (s, ex) =>
            {
                MessageBox.Show(Loc.T("Ocurrió un error inesperado:") + "\n\n" + ex.Exception.Message, "Workspace",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

            // Idioma inicial (el del instalador o el de Windows), por si hay que crear los espacios de ejemplo.
            Loc.SetLanguage(Loc.Resolve(""));
            vm = new MainVM();
            main = new MainWindow(vm);
            main.Init();
            CreateTray();
            vm.Saved += RebuildTrayMenu;
            vm.Activated += OnActivated;
            vm.RequestShow += ShowMain; // una activación silenciosa salió mal: mostrar el detalle

            bool hidden = e.Args.Any(a => a.Equals("--hidden", StringComparison.OrdinalIgnoreCase));
            if (!hidden) main.Show();
            else TrimWhenIdle();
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

        void RebuildTrayMenu()
        {
            if (tray == null) return;
            var menu = new System.Windows.Forms.ContextMenuStrip();
            foreach (var p in vm.Data.Profiles)
            {
                var profile = p;
                menu.Items.Add($"{p.Icon} {p.Name}".Trim(), null, (s, a) => _ = vm.Activate(profile, quiet: true));
            }
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(Loc.T("Abrir Workspace"), null, (s, a) => ShowMain());
            menu.Items.Add(Loc.T("Salir"), null, (s, a) => Quit());
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            old?.Dispose();
        }

        void OnActivated(Profile p, int errors, bool cancelled)
        {
            if (tray == null || main.IsVisible) return;
            if (vm.Notifications)
            {
                var text = cancelled ? Loc.T("Activación cancelada.")
                    : errors > 0 ? Loc.T("Se activó con errores. Abre la app para ver el detalle.")
                    : Loc.T("Espacio de trabajo listo.");
                tray.ShowBalloonTip(3000, p.Name, text, errors > 0 ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info);
            }
            TrimWhenIdle();
        }

        void ShowMain()
        {
            if (main == null || Quitting) return;
            main.Show();
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            main.Activate();
        }

        public void Quit()
        {
            // Si hay cambios sin guardar en el editor, mostrar la ventana y preguntar antes de cerrar.
            if (vm != null && main != null && vm.HasChanges && !vm.IsNewProfile)
            {
                ShowMain();
                if (!main.ConfirmLeaveEditor()) return;
            }
            Quitting = true;
            try { vm?.SaveNow(); } catch { }
            main?.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            try { showEvent?.Set(); } catch { }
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
