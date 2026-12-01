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
        string status = "pending", detail = "En espera";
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
            "done" => Palette.Ok,
            "warn" => Palette.Warn,
            "error" => Palette.Err,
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
            Visible = true;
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
            SummaryTitle = cancelled ? "Activación cancelada. Lo que ya se abrió sigue abierto."
                : errors.Count > 0 ? "Terminó con problemas"
                : warnings.Count > 0 ? "Listo, con avisos"
                : "Espacio de trabajo listo.";
            Done = true;
        }
    }

    public sealed class MainVM : Observable
    {
        static readonly HashSet<string> UiOnlyProfileProps = new()
        {
            nameof(Profile.ShortcutError), nameof(Profile.HasShortcutError), nameof(Profile.ShortcutHint), nameof(Profile.ShortcutHintBrush),
        };

        Profile editing;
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
                var v = typeof(MainVM).Assembly.GetName().Version;
                return v == null ? "" : $"Workspace Launcher v{v.Major}.{v.Minor}.{v.Build}";
            }
        }

        public Profile Editing
        {
            get => editing;
            set
            {
                if (!Set(ref editing, value)) return;
                Raise(nameof(IsEditing));
                Raise(nameof(IsGrid));
                if (value != null) foreach (var i in value.Items) i.Revalidate();
            }
        }

        public bool IsEditing => editing != null;
        public bool IsGrid => editing == null;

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
                catch (Exception ex) { ShowToast("No se pudo cambiar el inicio con Windows: " + ex.Message); }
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
            catch (Exception ex) { ShowToast("No se pudo guardar la configuración: " + ex.Message); }
            Saved?.Invoke();
        }

        public async Task Activate(Profile p)
        {
            if (p == null) return;
            if (Engine.Running) { ShowToast("Ya hay un espacio de trabajo activándose."); return; }
            SaveNow();
            var result = await Engine.RunAsync(p, Progress);
            SaveNow();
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

        public Profile NewProfile()
        {
            var p = new Profile
            {
                Name = "Nuevo espacio",
                Icon = "🚀",
                Color = Catalog.Colors[Data.Profiles.Count % Catalog.Colors.Length],
            };
            Data.Profiles.Add(p);
            Editing = p;
            return p;
        }

        public void DeleteProfile(Profile p)
        {
            Editing = null;
            Data.Profiles.Remove(p);
            SaveNow();
        }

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
            var list = new List<MonitorOption> { new MonitorOption("primary", "Pantalla principal") };
            try
            {
                foreach (var m in Win32.Monitors()) list.Add(new MonitorOption(m.Id, $"{m.Name} · {m.Width}×{m.Height}"));
            }
            catch { }
            return list;
        }
    }
}
