using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace WorkspaceLauncher
{
    public sealed class StepVM : Observable
    {
        string status = "pending", detail = Loc.T("En espera");
        bool skipped;

        public StepVM(string id, string label) { Id = id; Label = label; }

        public string Id { get; }
        public string Label { get; }

        public string Status
        {
            get => status;
            set { if (Set(ref status, value)) { Raise(nameof(Glyph)); Raise(nameof(GlyphBrush)); Raise(nameof(DetailBrush)); Raise(nameof(CanSkip)); } }
        }

        public string Detail { get => detail; set => Set(ref detail, value ?? ""); }
        public bool Skipped { get => skipped; set { if (Set(ref skipped, value)) Raise(nameof(CanSkip)); } }
        public bool CanSkip => status == "running" && Id != "kill" && !skipped;

        public string Glyph => status switch { "done" => "✓", "warn" => "!", "error" => "✕", "cancel" => "–", _ => "" };

        public Brush GlyphBrush => status switch
        {
            "done" => Palette.GlyphOk,
            "warn" => Palette.GlyphWarn,
            "error" => Palette.GlyphErr,
            "running" => Palette.Accent,
            "cancel" => Palette.Muted,
            _ => Palette.Line,
        };

        public Brush DetailBrush => status switch { "error" => Palette.Err, "warn" => Palette.Warn, _ => Palette.Muted };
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

        public void Update(string id, string status, string detail)
        {
            var step = Steps.FirstOrDefault(x => x.Id == id);
            if (step == null) return;
            step.Status = status;
            step.Detail = detail;
            int finished = Steps.Count(x => x.Status == "done" || x.Status == "warn" || x.Status == "error" || x.Status == "cancel");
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
        readonly DispatcherTimer saveTimer;
        readonly DispatcherTimer toastTimer;

        public MainVM()
        {
            Data = Store.Load();
            MonitorOptions = BuildMonitorOptions();
            foreach (var p in Data.Profiles)
            {
                if (!MonitorOptions.Any(m => m.Id == p.Monitor)) p.Monitor = "primary";
            }

            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            saveTimer.Tick += (s, e) => SaveNow();
            toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); ToastVisible = false; };

            Data.Profiles.CollectionChanged += OnProfilesChanged;
            foreach (var p in Data.Profiles) p.PropertyChanged += OnProfileChanged;
            Data.Settings.PropertyChanged += (s, e) => SaveSoon();
            RebuildGrid();

            ThemeOptions = new List<Option> { new Option("system", "Igual que Windows"), new Option("dark", "Oscuro"), new Option("light", "Claro") };
            LanguageOptions = new List<Option> { new Option("es", "Español"), new Option("en", "English") };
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

            // Si la app se movió de carpeta al actualizar, se vuelve a registrar la ruta de inicio.
            if (Data.Settings.Autostart) { try { AutoStart.Apply(true); } catch { } }
        }

        public AppData Data { get; }
        public ActivationEngine Engine { get; } = new ActivationEngine();
        public ProgressVM Progress { get; } = new ProgressVM();
        public ObservableCollection<object> GridItems { get; } = new();
        public List<MonitorOption> MonitorOptions { get; }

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
                    foreach (var i in value.Items) i.Revalidate();
                }
                RefreshChanges();
                RaiseScreens();
            }
        }

        public List<Option> ThemeOptions { get; }
        public List<Option> LanguageOptions { get; }

        /// <summary>Tema elegido en Configuración: "system", "dark" o "light".</summary>
        public string ThemeChoice
        {
            get => Data.Settings.Theme;
            set
            {
                if (Data.Settings.Theme == value || value == null) return;
                Data.Settings.Theme = value;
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
                Data.Settings.Language = value;
                Loc.SetLanguage(value);
                Raise();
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
                    i.Revalidate();
                    i.Raise(nameof(WorkspaceItem.PathHint));
                    i.Raise(nameof(WorkspaceItem.LayoutLabel));
                    i.Raise(nameof(WorkspaceItem.LastFileText));
                    i.Raise(nameof(WorkspaceItem.DisplayName));
                }
            }
            Raise(nameof(SaveButtonText));
            Raise(nameof(LanguageChoice));
            Saved?.Invoke(); // vuelve a registrar atajos (mensajes de error en el idioma nuevo) y rehace el menú de la bandeja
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
            Raise(nameof(IsDark));
            Raise(nameof(ThemeChoice));
        }

        /// <summary>Pide mostrar la ventana (una activación silenciosa terminó con problemas).</summary>
        public event Action RequestShow;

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

        void OnDraftChanged(object sender, PropertyChangedEventArgs e) => RefreshChanges();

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
            SaveNow();                  // también vuelve a registrar los atajos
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

        public bool CloseToTray
        {
            get => Data.Settings.CloseToTray;
            set { if (Data.Settings.CloseToTray == value) return; Data.Settings.CloseToTray = value; Raise(); }
        }

        public bool Notifications
        {
            get => Data.Settings.Notifications;
            set { if (Data.Settings.Notifications == value) return; Data.Settings.Notifications = value; Raise(); }
        }

        /// <summary>Agrega los espacios de una copia de seguridad, sin tocar los que ya existen.</summary>
        public int ImportProfiles(string path)
        {
            var list = Store.ReadProfiles(path);
            foreach (var p in list)
            {
                p.Id = Ids.New();                 // ids nuevos para no chocar con los existentes
                foreach (var i in p.Items) i.Id = Ids.New();
                Data.Profiles.Add(p);
            }
            SaveNow();
            return list.Count;
        }

        public void ExportProfiles(string path)
        {
            SaveNow();
            Store.Export(Data, path);
        }

        public bool Autostart
        {
            get => Data.Settings.Autostart;
            set
            {
                if (Data.Settings.Autostart == value) return;
                try
                {
                    AutoStart.Apply(value);
                    Data.Settings.Autostart = value;
                }
                catch (Exception ex) { ShowToast(Loc.T("No se pudo cambiar el inicio con Windows: ") + ex.Message); }
                Raise();
            }
        }

        public string ToastText { get => toastText; private set => Set(ref toastText, value); }
        public bool ToastVisible { get => toastVisible; private set => Set(ref toastVisible, value); }

        /// <summary>Después de cada guardado: la ventana re-registra los atajos y la bandeja rehace su menú.</summary>
        public event Action Saved;

        /// <summary>Al terminar una activación (perfil, cantidad de errores, cancelado).</summary>
        public event Action<Profile, int, bool> Activated;

        public void ShowToast(string text)
        {
            ToastText = text;
            ToastVisible = true;
            toastTimer.Stop();
            toastTimer.Start();
        }

        public void SaveSoon()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        public void SaveNow()
        {
            saveTimer.Stop();
            try { Store.Save(Data); }
            catch (Exception ex) { ShowToast(Loc.T("No se pudo guardar la configuración: ") + ex.Message); }
            Saved?.Invoke();
        }

        /// <summary>
        /// Activa un espacio. Con quiet = true (atajo de teclado o menú de la bandeja) no se muestra el progreso:
        /// solo aparece si algo no se abrió o no se acomodó bien.
        /// </summary>
        public async Task Activate(Profile p, bool quiet = false)
        {
            if (p == null) return;
            if (Engine.Running) { ShowToast(Loc.T("Ya hay un espacio de trabajo activándose.")); return; }
            SaveNow();
            Progress.Quiet = quiet;
            var result = await Engine.RunAsync(p, Progress);
            SaveNow();
            if (quiet && (result.Errors.Count > 0 || result.Warnings.Count > 0))
            {
                Progress.Visible = true;
                RequestShow?.Invoke();
            }
            Activated?.Invoke(p, result.Errors.Count, result.Cancelled);
            if (result.Errors.Count == 0 && result.Warnings.Count == 0 && !result.Cancelled)
            {
                int runId = Progress.RunId;
                await Task.Delay(2500);
                if (Progress.RunId == runId && Progress.Done) Progress.Visible = false;
            }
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

        /// <summary>Abre el editor con un espacio nuevo. Se agrega a la lista recién al pulsar «Guardar cambios».</summary>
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

        static List<MonitorOption> BuildMonitorOptions()
        {
            var list = new List<MonitorOption> { new MonitorOption("primary", () => Loc.T("Pantalla principal")) };
            try
            {
                var all = Win32.Monitors();
                for (int i = 0; i < all.Count; i++)
                {
                    var m = all[i];
                    int n = i + 1;
                    list.Add(new MonitorOption(m.Id, () => Loc.F("Pantalla {0}", n) + (m.Primary ? Loc.T(" (principal)") : "") + $" · {m.Width}×{m.Height}"));
                }
            }
            catch { }
            return list;
        }
    }
}
