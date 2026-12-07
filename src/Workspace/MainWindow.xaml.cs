using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace Workspace
{
    public partial class MainWindow : Window
    {
        readonly MainVM vm;
        HotkeyManager hotkeys;

        public MainWindow(MainVM vm)
        {
            InitializeComponent();
            this.vm = vm;
            DataContext = vm;
            vm.ProfilesChanged += RegisterHotkeys;
            vm.ConfirmElevated = ConfirmElevated;
            vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainVM.Editing)) { EditorScroll.ScrollToTop(); GridScroll.ScrollToTop(); }
            };
            Theme.Changing += () => Motion.BeginCrossFade(WindowRoot, ThemeCover);
            Theme.Changed += UpdateChrome;
            Loc.Changed += UpdateChrome;
            StateChanged += (s, e) => UpdateChrome();
        }

        /// <summary>Botón «atrás» del mouse (el lateral): vuelve del editor o de Configuración a la pantalla principal.</summary>
        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (e.ChangedButton != MouseButton.XButton1 || vm.Progress.Visible) return;
            if (vm.IsEditing) { e.Handled = true; Back_Click(this, null); }
            else if (vm.IsSettings) { e.Handled = true; vm.CloseSettings(); }
        }

        /// <summary>Crea la ventana sin mostrarla (para los atajos globales) y prepara la barra de título propia.</summary>
        public void Init()
        {
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            int round = 2;
            Win32.DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE: esquinas redondeadas (Windows 11)
            hotkeys = new HotkeyManager(hwnd);
            HwndSource.FromHwnd(hwnd)?.AddHook(SettingsHook);
            RegisterHotkeys();
            UpdateChrome();
        }

        // ---------------- Barra de título propia ----------------

        /// <summary>Íconos y textos de la barra de título según el tema, el idioma y si la ventana está maximizada.</summary>
        void UpdateChrome()
        {
            ThemeButton.Content = Theme.IsDark ? "\uE706" : "\uE708";   // sol = pasar a claro, luna = pasar a oscuro
            ThemeButton.ToolTip = Loc.T(Theme.IsDark ? "Cambiar a modo claro" : "Cambiar a modo oscuro");
            bool max = WindowState == WindowState.Maximized;
            MaxButton.Content = max ? "\uE923" : "\uE922";
            MaxButton.ToolTip = Loc.T(max ? "Restaurar" : "Maximizar");
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int dark = Theme.IsDark ? 1 : 0;
                Win32.DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE (borde y vista previa de Alt+Tab)
            }
            // Con barra de título propia, Windows maximiza la ventana un poco más grande que la pantalla
            // (unos 8 px por lado). Se calcula cuánto sobra y se deja ese margen por dentro.
            if (max) Dispatcher.BeginInvoke(new Action(FitMaximized), System.Windows.Threading.DispatcherPriority.Loaded);
            else RootPanel.Margin = new Thickness(0);
        }

        void FitMaximized()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || WindowState != WindowState.Maximized) return;
            if (!Win32.WindowRect(hwnd, out Win32.RECT rc) || !(Win32.WorkAreaOf(hwnd) is Win32.RECT work)) return;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            double l = Math.Max(0, work.Left - rc.Left) / dpi.DpiScaleX;
            double t = Math.Max(0, work.Top - rc.Top) / dpi.DpiScaleY;
            double r = Math.Max(0, rc.Right - work.Right) / dpi.DpiScaleX;
            double b = Math.Max(0, rc.Bottom - work.Bottom) / dpi.DpiScaleY;
            RootPanel.Margin = new Thickness(l, t, r, b);
        }

        /// <summary>Windows avisa que cambiaron las variables de entorno (por ejemplo, al instalar un programa que agrega algo al PATH).</summary>
        IntPtr SettingsHook(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_SETTINGCHANGE = 0x001A;
            if (msg == WM_SETTINGCHANGE && lParam != IntPtr.Zero && Marshal.PtrToStringUni(lParam) == "Environment")
                System.Threading.Tasks.Task.Run(() => Env.Refresh());
            return IntPtr.Zero;
        }

        void ToggleTheme_Click(object sender, RoutedEventArgs e) => vm.Settings.ToggleTheme();
        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Maximize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        void Close_Click(object sender, RoutedEventArgs e) => Close();

        public void Dispose() => hotkeys?.Clear();

        void RegisterHotkeys()
        {
            if (hotkeys == null) return;
            hotkeys.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in vm.Data.Profiles)
            {
                string err = null;
                if (!string.IsNullOrEmpty(p.Shortcut))
                {
                    if (!seen.Add(p.Shortcut)) err = Loc.T("Este atajo ya lo usa otro espacio.");
                    else
                    {
                        var profile = p;
                        err = hotkeys.Register(p.Shortcut, () => _ = vm.Activate(profile, quiet: true)); // sin ventana de progreso salvo que algo falle
                    }
                }
                p.ShortcutError = err;
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Cerrar la ventana la deja en la bandeja: los atajos siguen funcionando.
            // (Si en Configuración se desactivó "seguir en la bandeja", se cierra el programa.)
            if (!App.Quitting)
            {
                e.Cancel = true;
                if (!vm.Settings.CloseToTray)
                {
                    if (ConfirmLeaveEditor()) ((App)Application.Current).Quit();
                    return;
                }
                vm.SaveNow();
                Hide();
                App.TrimWhenIdle();
            }
            base.OnClosing(e);
        }

        static T Ctx<T>(object sender) where T : class => (sender as FrameworkElement)?.DataContext as T;

        // ---------------- Pantalla principal ----------------

        async void Card_Click(object sender, RoutedEventArgs e)
        {
            if (Ctx<Profile>(sender) is Profile p) await vm.Activate(p);
        }

        void EditCard_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true; // que no active la tarjeta
            if (Ctx<Profile>(sender) is Profile p) vm.BeginEdit(p);
        }

        void NewProfile_Click(object sender, RoutedEventArgs e) => vm.NewProfile();

        void OpenSettings_Click(object sender, RoutedEventArgs e) => vm.OpenSettings();

        // ---------------- Editor ----------------

        /// <summary>
        /// Si hay cambios sin guardar, pregunta qué hacer. Devuelve true si se puede salir del editor
        /// (ya sea porque se guardó o porque se eligió descartar).
        /// </summary>
        public bool ConfirmLeaveEditor()
        {
            if (!vm.HasChanges) return true;
            if (vm.IsNewProfile) { vm.CloseEditor(); return true; } // un espacio nuevo sin crear se descarta sin preguntar
            var answer = MessageBox.Show(this, Loc.F("¿Guardar los cambios de «{0}» antes de salir?", vm.Editing.Name), Loc.T("Cambios sin guardar"),
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (answer == MessageBoxResult.Cancel) return false;
            if (answer == MessageBoxResult.Yes) vm.SaveEditing();
            else vm.CloseEditor();   // «No»: se descartan los cambios
            return true;
        }

        void Back_Click(object sender, RoutedEventArgs e)
        {
            if (ConfirmLeaveEditor()) vm.CloseEditor();
        }

        void SaveEditing_Click(object sender, RoutedEventArgs e) => vm.SaveEditing();

        void Delete_Click(object sender, RoutedEventArgs e)
        {
            var p = vm.Editing;
            if (p == null) return;
            var answer = MessageBox.Show(this, Loc.F("¿Eliminar «{0}»? Esta acción no se puede deshacer.", p.Name), Loc.T("Eliminar espacio"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer == MessageBoxResult.Yes) vm.DeleteEditing();
        }

        async void ActivateEditing_Click(object sender, RoutedEventArgs e)
        {
            if (vm.Editing == null) return;
            if (vm.HasChanges)
            {
                var answer = MessageBox.Show(this, Loc.T("Hay cambios sin guardar. ¿Guardarlos y activar el espacio?"), Loc.T("Cambios sin guardar"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
                if (answer != MessageBoxResult.Yes) return;
                vm.SaveEditing();
            }
            if (vm.EditingOriginal != null) await vm.Activate(vm.EditingOriginal);
        }

        void Shortcut_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var p = vm.Editing;
            if (p == null) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) return;
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.None && (key == Key.Escape || key == Key.Back || key == Key.Delete))
            {
                p.Shortcut = "";
                return;
            }
            var accel = HotkeyManager.FromKey(key, Keyboard.Modifiers);
            if (accel != null) p.Shortcut = accel;
        }

        void Emoji_Click(object sender, RoutedEventArgs e)
        {
            if (vm.Editing != null && Ctx<string>(sender) is string icon) vm.Editing.Icon = icon;
        }

        void Color_Click(object sender, RoutedEventArgs e)
        {
            if (vm.Editing != null && Ctx<string>(sender) is string color) vm.Editing.Color = color;
        }

        /// <summary>Abre el selector de color de la app para elegir cualquier color.</summary>
        void CustomColor_Click(object sender, RoutedEventArgs e)
        {
            var p = vm.Editing;
            if (p == null) return;
            ColorPicker.Show(CustomColorButton, Palette.ColorOf(p.Color), c => p.Color = $"#{c.R:x2}{c.G:x2}{c.B:x2}");
        }

        // ---------------- Configuración ----------------

        void CloseSettings_Click(object sender, RoutedEventArgs e) => vm.CloseSettings();

        void Export_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = Loc.T("Guardar copia de seguridad de tus espacios"),
                FileName = Loc.F("Workspace-espacios-{0}.json", DateTime.Now.ToString("yyyy-MM-dd")),
                Filter = Loc.T("Copia de Workspace") + " (*.json)|*.json",
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                vm.ExportProfiles(dlg.FileName);
                vm.ShowToast(Loc.T("Copia de seguridad guardada."));
            }
            catch (Exception ex) { Log.Error("Export", ex); vm.ShowToast(Loc.T("No se pudo guardar la copia: ") + Launch.Friendly(ex)); }
        }

        void Import_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Loc.T("Elegir una copia de seguridad de espacios"),
                Filter = Loc.T("Copia de Workspace") + " (*.json)|*.json|" + Loc.T("Todos los archivos") + "|*.*",
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var (list, summary) = vm.PreviewImport(dlg.FileName);
                if (list.Count == 0) { vm.ShowToast(Loc.T("El archivo no tiene espacios de Workspace.")); return; }
                // Un archivo de otra persona puede abrir cualquier programa: se muestra todo antes de agregarlo.
                var answer = MessageBox.Show(this,
                    Loc.T("Revisa lo que van a abrir y cerrar estos espacios. Importa solo archivos de personas en las que confíes.") + "\n\n" + summary,
                    Loc.T("¿Importar estos espacios?"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes) return;
                int n = vm.AddImported(list);
                vm.ShowToast(n == 1 ? Loc.T("Se agregó 1 espacio.") : Loc.F("Se agregaron {0} espacios.", n));
            }
            catch (Exception ex) { Log.Error("Import", ex); vm.ShowToast(Loc.T("No se pudo importar: ") + (ex is System.IO.InvalidDataException ? ex.Message : Launch.Friendly(ex))); }
        }

        void Quit_Click(object sender, RoutedEventArgs e) => ((App)Application.Current).Quit();

        void Link_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.Tag is string url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { Log.Error("Link", ex); vm.ShowToast(Loc.T("No se pudo abrir el enlace: ") + Launch.Friendly(ex)); }
        }

        void AddItem_Click(object sender, RoutedEventArgs e)
        {
            var p = vm.Editing;
            if (p == null) return;
            var item = new WorkspaceItem { Type = ItemTypes.App, Layout = "left" };
            p.Items.Add(item);
            item.Revalidate();
        }

        void MoveItem(object sender, int delta)
        {
            var p = vm.Editing;
            if (p == null || !(Ctx<WorkspaceItem>(sender) is WorkspaceItem it)) return;
            int from = p.Items.IndexOf(it), to = from + delta;
            if (from < 0 || to < 0 || to >= p.Items.Count) return;
            p.Items.Move(from, to);
        }

        void Up_Click(object sender, RoutedEventArgs e) => MoveItem(sender, -1);
        void Down_Click(object sender, RoutedEventArgs e) => MoveItem(sender, 1);

        void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (vm.Editing != null && Ctx<WorkspaceItem>(sender) is WorkspaceItem it) vm.Editing.Items.Remove(it);
        }

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            if (!(Ctx<WorkspaceItem>(sender) is WorkspaceItem it)) return;
            if (it.Type == ItemTypes.Folder)
            {
                var folder = Compat.PickFolder(new WindowInteropHelper(this).Handle, Loc.T("Elige una carpeta"));
                if (folder != null)
                {
                    it.Path = folder;
                    if (string.IsNullOrWhiteSpace(it.Label)) it.Label = System.IO.Path.GetFileName(folder.TrimEnd('\\'));
                }
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = Loc.T("Elige un programa o acceso directo"),
                    Filter = Loc.T("Programas y accesos directos") + "|*.exe;*.lnk;*.bat;*.cmd|" + Loc.T("Todos los archivos") + "|*.*",
                };
                if (dlg.ShowDialog(this) == true)
                {
                    it.Path = dlg.FileName;
                    if (string.IsNullOrWhiteSpace(it.Label)) it.Label = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                }
            }
        }

        void BrowseFallback_Click(object sender, RoutedEventArgs e)
        {
            if (!(Ctx<WorkspaceItem>(sender) is WorkspaceItem it)) return;
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = Loc.T("Elige el archivo por defecto"), Filter = Loc.T("Todos los archivos") + "|*.*" };
            if (dlg.ShowDialog(this) == true) it.Fallback = dlg.FileName;
        }

        void Examples_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.DataContext is WorkspaceItem it)) return;
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var example in Catalog.Examples(it.Type))
            {
                var ex = example;
                var mi = new MenuItem { Header = ex.Label };
                mi.Click += (s, a) =>
                {
                    it.Path = ex.Path;
                    it.Args = ex.Args;
                    if (string.IsNullOrWhiteSpace(it.Label)) it.Label = ex.Short;
                };
                menu.Items.Add(mi);
            }
            menu.IsOpen = true;
        }

        void ExtPresets_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button button) || !(button.DataContext is WorkspaceItem it)) return;
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var preset in Catalog.ExtPresets)
            {
                var pr = preset;
                var mi = new MenuItem { Header = pr.Label };
                mi.Click += (s, a) => it.Exts = pr.Key;
                menu.Items.Add(mi);
            }
            menu.IsOpen = true;
        }

        void AddArgs_Click(object sender, RoutedEventArgs e)
        {
            if (Ctx<WorkspaceItem>(sender) is WorkspaceItem it) it.ArgsOpen = true;
        }

        /// <summary>Workspace se está ejecutando como administrador: se pregunta antes de abrir nada, mostrando qué se va a abrir.</summary>
        bool ConfirmElevated(Profile p)
        {
            var text = Loc.T("Workspace se está ejecutando como administrador: todo lo que abra también tendrá permisos de administrador. No hace falta para usarlo; es mejor abrirlo normalmente.")
                + "\n\n" + ProfileReview.Describe(new[] { p }) + "\n\n" + Loc.T("¿Activar de todos modos?");
            var owner = IsVisible ? this : null;
            var answer = owner != null
                ? MessageBox.Show(owner, text, "Workspace", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                : MessageBox.Show(text, "Workspace", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            return answer == MessageBoxResult.Yes;
        }

        void Forget_Click(object sender, RoutedEventArgs e)
        {
            if (Ctx<WorkspaceItem>(sender) is WorkspaceItem it) it.LastFile = null;
        }

        // ---------------- Progreso ----------------

        void Skip_Click(object sender, RoutedEventArgs e)
        {
            if (Ctx<StepVM>(sender) is StepVM step) vm.SkipStep(step);
        }

        void Cancel_Click(object sender, RoutedEventArgs e) => vm.CancelRun();

        void CloseProgress_Click(object sender, RoutedEventArgs e) => vm.Progress.Visible = false;
    }
}
