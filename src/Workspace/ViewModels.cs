using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace Workspace
{
    public sealed class StepVM : Observable
    {
        StepStatus status = StepStatus.Pending;
        string detail = Loc.T("En espera");
        bool skipped;

        public StepVM(string id, string label) { Id = id; Label = label; }

        public string Id { get; }
        public string Label { get; }

        public StepStatus Status
        {
            get => status;
            set { if (Set(ref status, value)) { Raise(nameof(Glyph)); Raise(nameof(GlyphBrush)); Raise(nameof(DetailBrush)); Raise(nameof(CanSkip)); } }
        }

        public string Detail { get => detail; set => Set(ref detail, value ?? ""); }
        public bool Skipped { get => skipped; set { if (Set(ref skipped, value)) Raise(nameof(CanSkip)); } }
        public bool CanSkip => status == StepStatus.Running && Id != "kill" && !skipped;
        public bool IsFinished => status == StepStatus.Done || status == StepStatus.Warn || status == StepStatus.Error || status == StepStatus.Cancel;

        public string Glyph => status switch { StepStatus.Done => "✓", StepStatus.Warn => "!", StepStatus.Error => "✕", StepStatus.Cancel => "–", _ => "" };

        public Brush GlyphBrush => status switch
        {
            StepStatus.Done => Palette.GlyphOk,
            StepStatus.Warn => Palette.GlyphWarn,
            StepStatus.Error => Palette.GlyphErr,
            StepStatus.Running => Palette.Accent,
            StepStatus.Cancel => Palette.Muted,
            _ => Palette.Line,
        };

        public Brush DetailBrush => status switch { StepStatus.Error => Palette.Err, StepStatus.Warn => Palette.Warn, _ => Palette.Muted };
    }

    public sealed class ProgressVM : Observable
    {
        bool visible, done = true, cancelling;
        string title = "", icon = "", summaryTitle = "";
        Brush accent = Palette.Accent;
        double percent;

        public ObservableCollection<StepVM> Steps { get; } = new();
        public ObservableCollection<string> SummaryLines { get; } = new();
        public int RunId { get; private set; }

        public bool Visible { get => visible; set => Set(ref visible, value); }

        /// <summary>Activación silenciosa (atajo o bandeja): el progreso no se muestra salvo que algo salga mal.</summary>
        public bool Quiet { get; set; }
        public bool Done { get => done; private set { if (Set(ref done, value)) Raise(nameof(Running)); } }
        public bool Running => !done;
        public bool Cancelling { get => cancelling; set { if (Set(ref cancelling, value)) Raise(nameof(CanCancel)); } }
        public bool CanCancel => !cancelling;
        public string Title { get => title; private set => Set(ref title, value); }
        public string Icon { get => icon; private set => Set(ref icon, value); }
        public Brush Accent { get => accent; private set => Set(ref accent, value); }
        public double Percent { get => percent; private set => Set(ref percent, value); }
        public string SummaryTitle { get => summaryTitle; private set => Set(ref summaryTitle, value); }

        public void Begin(Profile p, IEnumerable<(string Id, string Label)> steps)
        {
            RunId++;
            Title = p.Name;
            Icon = p.Icon;
            Accent = p.AccentBrush;
            Steps.Clear();
            foreach (var s in steps) Steps.Add(new StepVM(s.Id, s.Label));
            SummaryLines.Clear();
            SummaryTitle = "";
            Percent = 0;
            Cancelling = false;
            Done = false;
            Visible = !Quiet;
        }

        public void Update(string id, StepStatus status, string detail)
        {
            var step = Steps.FirstOrDefault(x => x.Id == id);
            if (step == null) return;
            step.Status = status;
            step.Detail = detail;
            int finished = Steps.Count(x => x.IsFinished);
            Percent = Steps.Count == 0 ? 100 : 100.0 * finished / Steps.Count;
        }

        public void Finish(bool cancelled, List<string> errors, List<string> warnings)
        {
            Percent = 100;
            SummaryLines.Clear();
            foreach (var e in errors) SummaryLines.Add(e);
            foreach (var w in warnings) SummaryLines.Add(w);
            SummaryTitle = cancelled ? Loc.T("Activación cancelada. Lo que ya se abrió sigue abierto.")
                : errors.Count > 0 ? Loc.T("Terminó con problemas")
                : warnings.Count > 0 ? Loc.T("Listo, con avisos")
                : Loc.T("Espacio de trabajo listo.");
            Done = true;
        }
    }

    /// <summary>Pantalla de Configuración: tema, idioma, inicio con Windows, bandeja y avisos.</summary>
    public sealed class SettingsVM : Observable
    {
        readonly AppSettings s;
        readonly Action<string> toast;

        public SettingsVM(AppSettings settings, Action<string> toast)
        {
            s = settings;
            this.toast = toast;
            ThemeOptions = new List<Option> { new Option("system", "Igual que Windows"), new Option("dark", "Oscuro"), new Option("light", "Claro") };
            LanguageOptions = new List<Option> { new Option("es", "Español"), new Option("en", "English") };
        }

        public List<Option> ThemeOptions { get; }
        public List<Option> LanguageOptions { get; }

        /// <summary>Tema elegido: "system", "dark" o "light".</summary>
        public string ThemeChoice
        {
            get => s.Theme;
            set
            {
                if (s.Theme == value || value == null) return;
                s.Theme = value;
                Theme.Apply(Theme.Resolve(value));
                Raise();
            }
        }

        public bool IsDark => Theme.IsDark;

        /// <summary>Botón de la barra de título: pasa al tema contrario y lo deja elegido.</summary>
        public void ToggleTheme() => ThemeChoice = Theme.IsDark ? "light" : "dark";

        /// <summary>Idioma elegido: "es" o "en".</summary>
        public string LanguageChoice
        {
            get => Loc.Lang;
            set
            {
                if (value == null) return;
                s.Language = value;
                Loc.SetLanguage(value);
                Raise();
            }
        }

        public bool Autostart
        {
            get => s.Autostart;
            set
            {
                if (s.Autostart == value) return;
                try
                {
                    AutoStart.Apply(value);
                    s.Autostart = value;
                }
                catch (Exception ex)
                {
                    Log.Error("SettingsVM.Autostart", ex);
                    toast(Loc.T("No se pudo cambiar el inicio con Windows: ") + Launch.Friendly(ex));
                }
                Raise();
            }
        }

        public bool CloseToTray
        {
            get => s.CloseToTray;
            set { if (s.CloseToTray == value) return; s.CloseToTray = value; Raise(); }
        }

        public bool Notifications
        {
            get => s.Notifications;
            set { if (s.Notifications == value) return; s.Notifications = value; Raise(); }
        }

        /// <summary>Se llama al cambiar el tema o el idioma: los textos y colores calculados se vuelven a leer.</summary>
        public void Refresh()
        {
            Raise(nameof(IsDark));
            Raise(nameof(ThemeChoice));
            Raise(nameof(LanguageChoice));
        }
    }

    /// <summary>Texto que resume qué abre y qué cierra cada espacio (para revisar antes de importar o de activar como administrador).</summary>
    public static class ProfileReview
    {
        public static string Describe(IEnumerable<Profile> profiles, int maxLines = 40)
        {
            var sb = new StringBuilder();
            int lines = 0;
            void Line(string text)
            {
                if (lines == maxLines) sb.AppendLine("…");
                if (lines++ >= maxLines) return;
                sb.AppendLine(text);
            }
            foreach (var p in profiles)
            {
                Line($"{p.Icon} {p.Name}".Trim());
                foreach (var i in p.Items.Where(x => x.Enabled))
                {
                    var args = string.IsNullOrWhiteSpace(i.Args) ? "" : "  " + i.Args.Trim();
                    if (i.IsUrl && i.RestoreTabs) args += "  " + Loc.T("(recupera las pestañas de la última vez)");
                    Line($"   • {i.Path}{args}");
                }
                var kill = Launch.NormalizeKill(p.Kill);
                if (kill.Count > 0) Line("   ✕ " + Loc.F("Cierra: {0}", string.Join(", ", kill)));
            }
            return sb.ToString().TrimEnd();
        }
    }

    public sealed class MainVM : Observable
    {
        static readonly HashSet<string> UiOnlyProfileProps = new()
        {
            nameof(Profile.ShortcutError), nameof(Profile.HasShortcutError), nameof(Profile.ShortcutHint), nameof(Profile.ShortcutHintBrush),
            nameof(Profile.Summary), nameof(Profile.ShortcutDisplay), nameof(Profile.AccentText),
        };

        Profile editing;          // copia que se está editando (borrador)
        Profile editingOriginal;  // espacio guardado al que corresponde el borrador (null si es nuevo)
        string editingSnapshot;   // cómo estaba el espacio al empezar a editar, para saber si hubo cambios
        bool hasChanges, settingsOpen;
        string toastText = "";
        bool toastVisible;
        string profilesSignature; // nombre, ícono y atajo de cada espacio: si cambia, se rehacen la bandeja y los atajos
        readonly DispatcherTimer saveTimer;
        readonly DispatcherTimer toastTimer;

        public MainVM()
        {
            Data = Store.Load(out var warning);
            StartupWarning = warning;
            Settings = new SettingsVM(Data.Settings, ShowToast);

            // Monitores: los espacios guardan el suyo aunque hoy no esté conectado (por ejemplo, una notebook sin el dock).
            var monitors = SafeMonitors();
            foreach (var p in Data.Profiles)
            {
                // Configuraciones viejas guardaban \\.\DISPLAY2, que cambia entre reinicios: se pasa al identificador estable.
                var legacy = monitors.FirstOrDefault(m => m.GdiName != m.Id && string.Equals(m.GdiName, p.Monitor, StringComparison.OrdinalIgnoreCase));
                if (legacy != null) p.Monitor = legacy.Id;
            }
            RefreshMonitors(monitors);

            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            saveTimer.Tick += (s, e) => SaveNow();
            toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); ToastVisible = false; };

            Data.Profiles.CollectionChanged += OnProfilesChanged;
            foreach (var p in Data.Profiles) p.PropertyChanged += OnProfileChanged;
            Data.Settings.PropertyChanged += (s, e) => SaveSoon();
            RebuildGrid();

            Loc.SetLanguage(Loc.Resolve(Data.Settings.Language));
            Theme.Apply(Theme.Resolve(Data.Settings.Theme));
            Loc.Changed += RefreshTexts;
            Theme.Changed += RefreshColors;
            // Si el tema es "Igual que Windows", seguir los cambios de Windows en vivo.
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                // Cambió algo de la apariencia de Windows (modo claro/oscuro o color de acento): volver a aplicar el tema.
                if (e.Category == Microsoft.Win32.UserPreferenceCategory.General)
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => Theme.Apply(Theme.Resolve(Data.Settings.Theme))));
            };
            // Se conectó o desconectó un monitor: actualizar la lista de pantallas.
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) =>
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => RefreshMonitors(SafeMonitors())));

            // Si la app se movió de carpeta al actualizar, se vuelve a registrar la ruta de inicio (solo escribe si cambió).
            if (Data.Settings.Autostart) { try { AutoStart.Apply(true); } catch (Exception e) { Log.Error("MainVM.AutoStart", e); } }
        }

        public AppData Data { get; }
        public SettingsVM Settings { get; }
        public ActivationEngine Engine { get; } = new ActivationEngine();
        public ProgressVM Progress { get; } = new ProgressVM();
        public ObservableCollection<object> GridItems { get; } = new();
        public ObservableCollection<MonitorOption> MonitorOptions { get; } = new();

        /// <summary>Aviso para mostrar al abrir (por ejemplo, si workspaces.json no se pudo leer). null si todo salió bien.</summary>
        public string StartupWarning { get; }

        /// <summary>
        /// Si Workspace corre como administrador, se pregunta antes de activar: todo lo que abra también tendría permisos de administrador.
        /// La ventana lo conecta con un cuadro de diálogo; devuelve true para continuar.
        /// </summary>
        public Func<Profile, bool> ConfirmElevated { get; set; }

        public string VersionText
        {
            get
            {
                // "2.1" en vez de "2.1.0": el tercer número solo se muestra si no es 0 (por ejemplo "2.1.3").
                var v = typeof(MainVM).Assembly.GetName().Version;
                if (v == null) return "";
                var text = v.Build > 0 ? $"{v.Major}.{v.Minor}.{v.Build}" : $"{v.Major}.{v.Minor}";
                return "Workspace " + text;
            }
        }

        /// <summary>Borrador del espacio que se edita. Los cambios se aplican solo con «Guardar cambios».</summary>
        public Profile Editing
        {
            get => editing;
            private set
            {
                if (editing != null) editing.PropertyChanged -= OnDraftChanged;
                if (!Set(ref editing, value)) return;
                if (value != null)
                {
                    value.PropertyChanged += OnDraftChanged;
                    EnsureMonitorOption(value.Monitor);
                    foreach (var i in value.Items) i.Revalidate();
                }
                RefreshChanges();
                RaiseScreens();
            }
        }

        /// <summary>Se está creando un espacio que todavía no existe en la lista.</summary>
        public bool IsNewProfile => editing != null && editingOriginal == null;
        public bool IsExistingProfile => editing != null && editingOriginal != null;
        public string SaveButtonText => IsNewProfile ? Loc.T("Crear") : Loc.T("Guardar cambios");

        /// <summary>Textos calculados en código: se rehacen al cambiar el idioma.</summary>
        void RefreshTexts()
        {
            var profiles = Data.Profiles.ToList();
            if (editing != null) profiles.Add(editing);
            foreach (var p in profiles)
            {
                p.Raise(nameof(Profile.Summary));
                p.Raise(nameof(Profile.ShortcutDisplay));
                p.Raise(nameof(Profile.ShortcutHint));
                foreach (var i in p.Items)
                {
                    i.Raise(nameof(WorkspaceItem.PathHint));
                    i.Raise(nameof(WorkspaceItem.LayoutLabel));
                    i.Raise(nameof(WorkspaceItem.LastFileText));
                    i.Raise(nameof(WorkspaceItem.DisplayName));
                }
            }
            // Solo el borrador muestra el resultado de comprobar la ruta: no hace falta revisar los demás.
            if (editing != null) foreach (var i in editing.Items) i.Revalidate();
            foreach (var m in MonitorOptions) m.Refresh();
            Raise(nameof(SaveButtonText));
            Settings.Refresh();
            profilesSignature = null;
            RaiseProfilesChangedIfNeeded(); // vuelve a registrar atajos (mensajes en el idioma nuevo) y rehace el menú de la bandeja
        }

        /// <summary>Colores calculados en código: se rehacen al cambiar el tema.</summary>
        void RefreshColors()
        {
            var profiles = Data.Profiles.ToList();
            if (editing != null) profiles.Add(editing);
            foreach (var p in profiles)
            {
                p.Raise(nameof(Profile.ShortcutHintBrush));
                p.Raise(nameof(Profile.AccentText));
                foreach (var i in p.Items) i.Raise(nameof(WorkspaceItem.StatusBrush));
            }
            foreach (var st in Progress.Steps) { st.Raise(nameof(StepVM.GlyphBrush)); st.Raise(nameof(StepVM.DetailBrush)); }
            Settings.Refresh();
        }

        /// <summary>Pide mostrar la ventana (una activación silenciosa terminó con problemas).</summary>
        public event Action RequestShow;

        /// <summary>
        /// Aviso corto para el usuario. Con la ventana abierta se muestra abajo; con la app en la bandeja, como globo de la bandeja.
        /// </summary>
        public event Action<string> Notice;

        public bool IsEditing => editing != null;
        public bool IsSettings => editing == null && settingsOpen;
        public bool IsGrid => editing == null && !settingsOpen;

        /// <summary>Hay cambios en el editor que todavía no se guardaron.</summary>
        public bool HasChanges { get => hasChanges; private set => Set(ref hasChanges, value); }

        void RaiseScreens()
        {
            Raise(nameof(IsEditing));
            Raise(nameof(IsSettings));
            Raise(nameof(IsGrid));
            Raise(nameof(IsNewProfile));
            Raise(nameof(IsExistingProfile));
            Raise(nameof(SaveButtonText));
        }

        void OnDraftChanged(object sender, PropertyChangedEventArgs e)
        {
            if (UiOnlyProfileProps.Contains(e.PropertyName)) return;
            RefreshChanges();
        }

        void RefreshChanges() =>
            HasChanges = editing != null && (editingOriginal == null || Store.Serialize(editing) != editingSnapshot);

        /// <summary>Abre el editor con una copia del espacio.</summary>
        public void BeginEdit(Profile original)
        {
            settingsOpen = false;
            editingOriginal = original;
            editingSnapshot = Store.Serialize(original);
            var draft = Store.Clone(original);
            draft.ShortcutError = original.ShortcutError;
            Editing = draft;
        }

        /// <summary>Aplica el borrador al espacio guardado (o agrega el espacio nuevo) y lo guarda en disco.</summary>
        public void SaveEditing()
        {
            var draft = editing;
            if (draft == null) return;
            bool wasNew = editingOriginal == null;
            int index = wasNew ? -1 : Data.Profiles.IndexOf(editingOriginal);
            if (index >= 0) Data.Profiles[index] = draft;
            else Data.Profiles.Add(draft);
            SaveNow();                  // también vuelve a registrar los atajos si cambiaron
            if (wasNew)
            {
                CloseEditor();          // «Crear»: el espacio nuevo aparece en la lista
                ShowToast(Loc.T("Espacio creado."));
                return;
            }
            BeginEdit(draft);           // se sigue editando sobre una copia nueva del espacio ya guardado
            ShowToast(Loc.T("Cambios guardados."));
        }

        /// <summary>Sale del editor. Lo que no se guardó se descarta.</summary>
        public void CloseEditor()
        {
            editingOriginal = null;
            editingSnapshot = null;
            Editing = null;
        }

        public void OpenSettings()
        {
            settingsOpen = true;
            if (editing != null) CloseEditor(); else RaiseScreens();
        }

        public void CloseSettings()
        {
            settingsOpen = false;
            RaiseScreens();
        }

        // ---------------- Importar y exportar ----------------

        /// <summary>Lee una copia de seguridad y devuelve los espacios con un resumen para revisar antes de agregarlos.</summary>
        public (List<Profile> Profiles, string Summary) PreviewImport(string path)
        {
            var list = Store.ReadProfiles(path);
            return (list, ProfileReview.Describe(list));
        }

        /// <summary>Agrega los espacios importados, sin tocar los que ya existen.</summary>
        public int AddImported(List<Profile> list)
        {
            foreach (var p in list)
            {
                p.Id = Ids.New();                 // ids nuevos para no chocar con los existentes
                foreach (var i in p.Items) i.Id = Ids.New();
                p.Kill = Launch.NormalizeKill(p.Kill); // los procesos de Windows protegidos se quitan
                Data.Profiles.Add(p);
            }
            RefreshMonitors(SafeMonitors());
            SaveNow();
            return list.Count;
        }

        public void ExportProfiles(string path)
        {
            SaveNow();
            Store.Export(Data, path);
        }

        public string ToastText { get => toastText; private set => Set(ref toastText, value); }
        public bool ToastVisible { get => toastVisible; private set => Set(ref toastVisible, value); }

        /// <summary>Cambiaron nombre, ícono, atajo o la lista de espacios: la ventana re-registra los atajos y la bandeja rehace su menú.</summary>
        public event Action ProfilesChanged;

        /// <summary>Al terminar una activación (perfil, cantidad de errores, cancelado).</summary>
        public event Action<Profile, int, bool> Activated;

        public void ShowToast(string text)
        {
            ToastText = text;
            ToastVisible = true;
            toastTimer.Stop();
            toastTimer.Start();
            Notice?.Invoke(text);
        }

        public void SaveSoon()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        bool readOnlyWarned;

        public void SaveNow()
        {
            saveTimer.Stop();
            if (Store.ReadOnly)
            {
                if (!readOnlyWarned) { readOnlyWarned = true; ShowToast(Loc.T("Los cambios no se guardan: el archivo de espacios está en modo solo lectura.")); }
            }
            else
            {
                try { Store.Save(Data); }
                catch (Exception ex)
                {
                    Log.Error("MainVM.SaveNow", ex);
                    ShowToast(Loc.T("No se pudo guardar la configuración: ") + Launch.Friendly(ex));
                }
            }
            RaiseProfilesChangedIfNeeded();
        }

        void RaiseProfilesChangedIfNeeded()
        {
            var sig = string.Join("\n", Data.Profiles.Select(p => p.Id + "\t" + p.Name + "\t" + p.Icon + "\t" + p.Shortcut));
            if (sig == profilesSignature) return;
            profilesSignature = sig;
            ProfilesChanged?.Invoke();
        }

        /// <summary>
        /// Activa un espacio. El progreso solo aparece si algo no se abrió o no se acomodó bien, o (desde la ventana,
        /// quiet = false) si tarda más de 4 segundos. Con quiet = true (atajo de teclado o menú de la bandeja) no aparece aunque tarde.
        /// </summary>
        public async Task Activate(Profile p, bool quiet = false)
        {
            if (p == null) return;
            // "starting" cubre el momento en que se pregunta (como administrador): otro atajo no debe abrir un segundo aviso.
            if (Engine.Running || starting) { ShowToast(Loc.T("Ya hay un espacio de trabajo activándose.")); return; }
            starting = true;
            try
            {
                bool go;
                try { go = !Processes.IsElevated || ConfirmElevated == null || ConfirmElevated(p); }
                finally { starting = false; }
                if (!go) return;
                SaveNow();
                // El progreso no se muestra de entrada: si todo sale bien no aparece nada.
                Progress.Quiet = true;
                var run = Engine.RunAsync(p, Progress);
                if (!quiet) _ = ShowProgressIfSlow(run);
                var result = await run;
                SaveNow();
                bool problems = result.Errors.Count > 0 || result.Warnings.Count > 0;
                if (problems)
                {
                    Progress.Visible = true;
                    if (quiet) RequestShow?.Invoke();
                }
                Activated?.Invoke(p, result.Errors.Count, result.Cancelled);
                if (!problems && !result.Cancelled && Progress.Visible)
                {
                    // Apareció porque tardaba: terminó bien, así que se cierra sola tras un momento.
                    int runId = Progress.RunId;
                    await Task.Delay(1200);
                    if (Progress.RunId == runId && Progress.Done) Progress.Visible = false;
                }
            }
            catch (Exception e)
            {
                // Las activaciones desde atajos o la bandeja no esperan el resultado: si algo falla, que quede registrado y se vea.
                Log.Error("MainVM.Activate", e);
                ShowToast(Launch.Friendly(e));
            }
        }

        bool starting;

        /// <summary>
        /// Activación desde la ventana: si a los 4 segundos sigue esperando alguna app, aparece el progreso
        /// para poder cancelar o dejar de esperar («Ya abrió»).
        /// </summary>
        async Task ShowProgressIfSlow(Task run)
        {
            await Task.Delay(4000);
            if (!run.IsCompleted) Progress.Visible = true;
        }

        public void CancelRun()
        {
            Progress.Cancelling = true;
            Engine.Cancel();
        }

        public void SkipStep(StepVM step)
        {
            step.Skipped = true;
            Engine.Skip(step.Id);
        }

        /// <summary>Abre el editor con un espacio nuevo. Se agrega a la lista recién al pulsar «Crear».</summary>
        public void NewProfile()
        {
            settingsOpen = false;
            editingOriginal = null;
            editingSnapshot = null;
            Editing = new Profile
            {
                Name = Loc.T("Nuevo espacio"),
                Icon = "🚀",
                Color = Catalog.Colors[Data.Profiles.Count % Catalog.Colors.Length],
            };
        }

        /// <summary>Elimina el espacio que se está editando (si era nuevo y sin guardar, solo se descarta).</summary>
        public void DeleteEditing()
        {
            var original = editingOriginal;
            CloseEditor();
            if (original != null)
            {
                Data.Profiles.Remove(original);
                SaveNow();
            }
        }

        /// <summary>El espacio guardado que corresponde al borrador (null si todavía no se guardó).</summary>
        public Profile EditingOriginal => editingOriginal;

        void OnProfilesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null) foreach (Profile p in e.OldItems) p.PropertyChanged -= OnProfileChanged;
            if (e.NewItems != null) foreach (Profile p in e.NewItems) p.PropertyChanged += OnProfileChanged;
            RebuildGrid();
            SaveSoon();
        }

        void OnProfileChanged(object sender, PropertyChangedEventArgs e)
        {
            if (UiOnlyProfileProps.Contains(e.PropertyName)) return;
            SaveSoon();
        }

        void RebuildGrid()
        {
            GridItems.Clear();
            foreach (var p in Data.Profiles) GridItems.Add(p);
            GridItems.Add(NewCard.Instance);
        }

        // ---------------- Monitores ----------------

        static List<MonitorInfo> SafeMonitors()
        {
            try { return Win32.Monitors(); }
            catch (Exception e) { Log.Error("MainVM.Monitors", e); return new List<MonitorInfo>(); }
        }

        /// <summary>
        /// Actualiza la lista de pantallas sin quitar ninguna opción (quitar la elegida haría que la lista borrara la elección del espacio).
        /// Las pantallas que se usan en algún espacio pero no están conectadas se muestran como «no conectada».
        /// </summary>
        void RefreshMonitors(List<MonitorInfo> monitors)
        {
            if (!MonitorOptions.Any(o => o.Id == "primary")) MonitorOptions.Insert(0, new MonitorOption("primary"));
            for (int i = 0; i < monitors.Count; i++)
            {
                var m = monitors[i];
                var opt = MonitorOptions.FirstOrDefault(o => string.Equals(o.Id, m.Id, StringComparison.OrdinalIgnoreCase));
                if (opt == null) MonitorOptions.Add(opt = new MonitorOption(m.Id));
                opt.Update(i + 1, m.Primary, m.Width, m.Height, connected: true);
            }
            foreach (var opt in MonitorOptions)
            {
                if (opt.Id == "primary") continue;
                if (!monitors.Any(m => string.Equals(m.Id, opt.Id, StringComparison.OrdinalIgnoreCase))) opt.Update(0, false, 0, 0, connected: false);
            }
            foreach (var p in Data.Profiles) EnsureMonitorOption(p.Monitor);
            if (editing != null) EnsureMonitorOption(editing.Monitor);
        }

        void EnsureMonitorOption(string id)
        {
            if (string.IsNullOrEmpty(id) || MonitorOptions.Any(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase))) return;
            var opt = new MonitorOption(id);
            opt.Update(0, false, 0, 0, connected: false);
            MonitorOptions.Add(opt);
        }
    }
}
