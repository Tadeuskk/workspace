using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace WorkspaceLauncher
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
            vm.Saved += RegisterHotkeys;
            vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainVM.Editing)) { EditorScroll.ScrollToTop(); GridScroll.ScrollToTop(); }
            };
        }

        /// <summary>Crea la ventana sin mostrarla (para los atajos globales) y aplica la barra de título oscura.</summary>
        public void Init()
        {
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            int dark = 1;
            Win32.DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            hotkeys = new HotkeyManager(hwnd);
            RegisterHotkeys();
        }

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
                    if (!seen.Add(p.Shortcut)) err = "Este atajo ya lo usa otro espacio.";
                    else
                    {
                        var profile = p;
                        err = hotkeys.Register(p.Shortcut, () => _ = vm.Activate(profile));
                    }
                }
                p.ShortcutError = err;
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Cerrar la ventana la deja en la bandeja: los atajos siguen funcionando.
            if (!App.Quitting)
            {
                e.Cancel = true;
                vm.SaveNow();
                Hide();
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
            if (Ctx<Profile>(sender) is Profile p) vm.Editing = p;
        }

        void NewProfile_Click(object sender, RoutedEventArgs e) => vm.NewProfile();

        void DataFolder_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start("explorer.exe", $"/select,\"{Store.FilePath}\"")?.Dispose(); }
            catch (Exception ex) { vm.ShowToast("No se pudo abrir la carpeta: " + ex.Message); }
        }

        // ---------------- Editor ----------------

        void Back_Click(object sender, RoutedEventArgs e)
        {
            vm.SaveNow();
            vm.Editing = null;
        }

        void Delete_Click(object sender, RoutedEventArgs e)
        {
            var p = vm.Editing;
            if (p == null) return;
            var answer = MessageBox.Show(this, $"¿Eliminar «{p.Name}»? Esta acción no se puede deshacer.", "Eliminar espacio",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer == MessageBoxResult.Yes) vm.DeleteProfile(p);
        }

        async void ActivateEditing_Click(object sender, RoutedEventArgs e)
        {
            if (vm.Editing != null) await vm.Activate(vm.Editing);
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

        void AddItem_Click(object sender, RoutedEventArgs e)
        {
            var p = vm.Editing;
            if (p == null) return;
            var item = new WorkspaceItem { Type = "app", Layout = "left" };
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
            if (it.Type == "folder")
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Elige una carpeta" };
                if (dlg.ShowDialog(this) == true)
                {
                    it.Path = dlg.FolderName;
                    if (string.IsNullOrWhiteSpace(it.Label)) it.Label = System.IO.Path.GetFileName(dlg.FolderName.TrimEnd('\\'));
                }
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Elige un programa o acceso directo",
                    Filter = "Programas y accesos directos|*.exe;*.lnk;*.bat;*.cmd|Todos los archivos|*.*",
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
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Elige el archivo por defecto", Filter = "Todos los archivos|*.*" };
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

        void Remember_Click(object sender, RoutedEventArgs e)
        {
            if (!(Ctx<WorkspaceItem>(sender) is WorkspaceItem it)) return;
            var a = it.Args ?? "";
            it.Args = it.Remember
                ? (a.Contains("{ultimo}") ? a : (a + " {ultimo}").Trim())
                : a.Replace("{ultimo}", "").Trim();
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
