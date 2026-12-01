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

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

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
                MessageBox.Show("Ocurrió un error inesperado:\n\n" + ex.Exception.Message, "Workspace Launcher",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

            vm = new MainVM();
            main = new MainWindow(vm);
            main.Init();
            CreateTray();
            vm.Saved += RebuildTrayMenu;
            vm.Activated += OnActivated;

            bool hidden = e.Args.Any(a => a.Equals("--hidden", StringComparison.OrdinalIgnoreCase));
            if (!hidden) main.Show();
        }

        void CreateTray()
        {
            tray = new System.Windows.Forms.NotifyIcon { Text = "Workspace Launcher" };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath); }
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
                menu.Items.Add($"{p.Icon} {p.Name}".Trim(), null, (s, a) => _ = vm.Activate(profile));
            }
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Abrir Workspace Launcher", null, (s, a) => ShowMain());
            menu.Items.Add("Salir", null, (s, a) => Quit());
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            old?.Dispose();
        }

        void OnActivated(Profile p, int errors, bool cancelled)
        {
            if (tray == null || main.IsVisible) return;
            var text = cancelled ? "Activación cancelada."
                : errors > 0 ? "Se activó con errores. Abre la app para ver el detalle."
                : "Espacio de trabajo listo.";
            tray.ShowBalloonTip(3000, p.Name, text, errors > 0 ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info);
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
