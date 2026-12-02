using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Workspace
{
    public sealed record RunResult(List<string> Errors, List<string> Warnings, bool Cancelled);

    /// <summary>Estado de cada paso, tal como lo muestra la ventana de progreso.</summary>
    public enum StepStatus { Pending, Running, Done, Warn, Error, Cancel }

    /// <summary>
    /// Todo lo que el motor necesita de Windows. En la app es <see cref="WindowsDesktop"/>;
    /// en las pruebas automáticas se reemplaza por uno falso para probar el motor sin abrir programas de verdad.
    /// </summary>
    public interface IDesktop
    {
        List<WindowInfo> ListWindows();
        string Place(IntPtr hwnd, Win32.RECT target, bool maximize);
        Win32.RECT VisibleRect(IntPtr hwnd);
        MonitorInfo PickMonitor(string id);
        Check Validate(WorkspaceItem item);
        LaunchHint Start(WorkspaceItem item);
        Dictionary<string, KillResult> KillMany(List<string> exeNames);
        Dictionary<string, string> RecentFiles(List<(string Id, HashSet<string> Exts)> wanted, DateTime sinceUtc);
    }

    /// <summary>La implementación real: llama a la API de Windows.</summary>
    public sealed class WindowsDesktop : IDesktop
    {
        public List<WindowInfo> ListWindows() => Win32.ListWindows();
        public string Place(IntPtr hwnd, Win32.RECT target, bool maximize) => Win32.Place(hwnd, target, maximize);
        public Win32.RECT VisibleRect(IntPtr hwnd) => Win32.VisibleRect(hwnd);
        public MonitorInfo PickMonitor(string id) => Win32.PickMonitor(id);
        public Check Validate(WorkspaceItem item) => Launch.Validate(item);
        public LaunchHint Start(WorkspaceItem item) => Launch.Start(item);
        public Dictionary<string, KillResult> KillMany(List<string> exeNames) => Launch.KillMany(exeNames);
        public Dictionary<string, string> RecentFiles(List<(string Id, HashSet<string> Exts)> wanted, DateTime sinceUtc) => Workspace.RecentFiles.Find(wanted, sinceUtc);
    }

    /// <summary>
    /// Activa un espacio: recuerda archivos, cierra procesos, abre todo a la vez
    /// y acomoda cada ventana en cuanto aparece.
    /// Corre en el hilo de la interfaz; el trabajo que puede tardar va a hilos de fondo con Task.Run.
    /// </summary>
    public sealed class ActivationEngine
    {
        enum Phase { Launching, Waiting, Verifying, Done, Warn, Error, Cancel }

        sealed class State
        {
            public WorkspaceItem Item;
            public Phase Phase = Phase.Launching;
            public LaunchHint Hint = new LaunchHint();
            public IntPtr Hwnd;
            public Win32.RECT? Target;
            public bool Max;
            public DateTime T0, Next;
            public long LaunchedFileTime;
            public int Tries;
            public bool Reused;
        }

        const int PollMs = 100;
        /// <summary>Después de este tiempo se acepta una ventana que no coincide exactamente con la pista (lanzadores como Update.exe).</summary>
        const int LooseMs = 4000;
        /// <summary>Margen para decidir si un proceso empezó "después" de abrir el elemento (relojes y demoras de Windows).</summary>
        const long NewProcessMarginFt = 2 * 10_000_000L; // 2 s en unidades FILETIME

        readonly IDesktop desktop;
        CancellationTokenSource cts;
        readonly HashSet<string> skip = new();

        public ActivationEngine() : this(new WindowsDesktop()) { }
        public ActivationEngine(IDesktop desktop) { this.desktop = desktop; }

        public bool Running { get; private set; }
        public void Skip(string itemId) { if (Running) skip.Add(itemId); }
        public void Cancel() => cts?.Cancel();

        static bool IsLive(State s) => s.Phase == Phase.Launching || s.Phase == Phase.Waiting || s.Phase == Phase.Verifying;

        static bool Near(Win32.RECT a, Win32.RECT b) =>
            Math.Abs(a.Left - b.Left) <= 10 && Math.Abs(a.Top - b.Top) <= 10 &&
            Math.Abs(a.Right - b.Right) <= 10 && Math.Abs(a.Bottom - b.Bottom) <= 10;

        /// <summary>La ventana es de un proceso que arrancó después de abrir el elemento (no de un programa que ya estaba abierto).</summary>
        /// <remarks>
        /// Excepción: las apps de la Tienda (Calculadora, Configuración...) muestran su ventana dentro de ApplicationFrameHost,
        /// un proceso de Windows que ya estaba abierto. Una ventana nueva de ese proceso justo después de abrir el elemento es la nuestra.
        /// </remarks>
        static bool FromNewProcess(WindowInfo w, State st) =>
            (w.ProcStart != 0 && w.ProcStart >= st.LaunchedFileTime - NewProcessMarginFt)
            || string.Equals(w.Proc, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);

        static StepStatus ToStep(Phase p) => p switch
        {
            Phase.Done => StepStatus.Done,
            Phase.Warn => StepStatus.Warn,
            Phase.Error => StepStatus.Error,
            Phase.Cancel => StepStatus.Cancel,
            _ => StepStatus.Running,
        };

        public async Task<RunResult> RunAsync(Profile profile, ProgressVM ui)
        {
            Running = true;
            cts = new CancellationTokenSource();
            skip.Clear();

            var errors = new List<string>();
            var warnings = new List<string>();
            var items = profile.Items.Where(i => i.Enabled).ToList();
            var refused = new List<string>();
            var kill = Launch.NormalizeKill(profile.Kill, refused);
            int timeoutMs = Compat.Clamp(profile.Timeout, 3, 90) * 1000;

            var steps = new List<(string Id, string Label)>();
            if (kill.Count > 0 || refused.Count > 0) steps.Add((Id: "kill", Label: Loc.F("Cerrando procesos ({0})", kill.Count)));
            foreach (var i in items) steps.Add((Id: i.Id, Label: i.DisplayName));
            ui.Begin(profile, steps);

            var states = items.Select(i => new State { Item = i }).ToList();

            void Finish(State s, Phase phase, string detail)
            {
                if (!IsLive(s)) return;
                s.Phase = phase;
                ui.Update(s.Item.Id, ToStep(phase), detail);
                if (phase == Phase.Warn) warnings.Add($"{s.Item.DisplayName}: {detail}");
                else if (phase == Phase.Error) errors.Add($"{s.Item.DisplayName}: {detail}");
            }

            try
            {
                // 1) Recordar los archivos usados desde la última activación
                DateTime since = profile.LastActivated is long last ? DateTimeOffset.FromUnixTimeMilliseconds(last).UtcDateTime : DateTime.MinValue;
                var wanted = items
                    .Where(i => i.Type == ItemTypes.App && i.Remember && !string.IsNullOrWhiteSpace(i.Exts) && !Launch.RestoresOwnSession(i.Path))
                    .Select(i => (Id: i.Id, Exts: Catalog.ParseExts(i.Exts)))
                    .ToList();
                var found = wanted.Count == 0 ? new Dictionary<string, string>() : await Task.Run(() => desktop.RecentFiles(wanted, since));
                profile.LastActivated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (var it in items)
                {
                    if (found.TryGetValue(it.Id, out var recent)) it.LastFile = recent;
                }

                // 2) Cerrar procesos conflictivos (primero se les pide que se cierren, después a la fuerza)
                if (kill.Count > 0 || refused.Count > 0)
                {
                    ui.Update("kill", StepStatus.Running, Loc.T("Liberando memoria…"));
                    var res = kill.Count == 0 ? new Dictionary<string, KillResult>() : await Task.Run(() => desktop.KillMany(kill));
                    var closed = res.Where(r => r.Value == KillResult.Closed || r.Value == KillResult.Partial).Select(r => r.Key).ToList();
                    var denied = res.Where(r => r.Value == KillResult.Denied || r.Value == KillResult.Partial).Select(r => r.Key).ToList();
                    var problems = new List<string>();
                    if (refused.Count > 0) problems.Add(Loc.F("Por seguridad no se cierran programas de Windows: {0}.", string.Join(", ", refused)));
                    if (denied.Count > 0) problems.Add(Loc.F("Sin permiso para cerrar: {0}. Ciérralos a mano (pueden estar abiertos como administrador).", string.Join(", ", denied)));
                    if (problems.Count > 0)
                    {
                        var msg = string.Join(" ", problems);
                        if (closed.Count > 0) msg = Loc.F("Cerrados: {0}", string.Join(", ", closed)) + ". " + msg;
                        warnings.Add(msg);
                        ui.Update("kill", StepStatus.Warn, msg);
                    }
                    else
                    {
                        ui.Update("kill", StepStatus.Done, closed.Count > 0 ? Loc.F("Cerrados: {0}", string.Join(", ", closed)) : Loc.T("Ninguno estaba abierto"));
                    }
                    if (closed.Count > 0) await Task.Delay(400);
                }

                // 3) Preparar destinos según el monitor elegido
                var monitor = await Task.Run(() => desktop.PickMonitor(profile.Monitor));
                foreach (var st in states)
                {
                    var lay = Catalog.Layout(st.Item.Layout);
                    if (!lay.Move) continue;
                    st.Target = Catalog.RectFor(lay, monitor.Work);
                    st.Max = lay.Key == "max";
                }
                var before = await Task.Run(() => new HashSet<IntPtr>(desktop.ListWindows().Select(w => w.Hwnd)));

                // 4) Abrir todo a la vez
                async Task LaunchOne(State st)
                {
                    try
                    {
                        // La validación puede tardar con rutas de red: fuera del hilo de la interfaz.
                        var check = await Task.Run(() => desktop.Validate(st.Item));
                        if (!check.Ok) { Finish(st, Phase.Error, check.Message); return; }
                        if (!IsLive(st)) return;
                        ui.Update(st.Item.Id, StepStatus.Running, Loc.T("Abriendo…"));
                        st.LaunchedFileTime = DateTime.UtcNow.ToFileTimeUtc();
                        st.Hint = await Task.Run(() => desktop.Start(st.Item));
                        if (!IsLive(st)) return;
                        var what = string.IsNullOrEmpty(st.Hint.File) ? "" : System.IO.Path.GetFileName(st.Hint.File);
                        if (st.Target == null) { Finish(st, Phase.Done, what.Length > 0 ? Loc.F("Abierto: {0}", what) : Loc.T("Abierto")); return; }
                        st.Phase = Phase.Waiting;
                        st.T0 = DateTime.UtcNow;
                        ui.Update(st.Item.Id, StepStatus.Running, what.Length > 0 ? Loc.F("Esperando la ventana… ({0})", what) : Loc.T("Esperando la ventana…"));
                    }
                    catch (Exception e) { Finish(st, Phase.Error, Launch.Friendly(e)); }
                }

                async Task PlaceWindow(State st, WindowInfo w, bool reused)
                {
                    st.Hwnd = w.Hwnd;
                    st.Phase = Phase.Verifying;
                    st.Tries = 0;
                    st.Reused = reused;
                    ui.Update(st.Item.Id, StepStatus.Running, Loc.T("Acomodando ventana…"));
                    var target = st.Target.Value;
                    bool max = st.Max;
                    var hwnd = w.Hwnd;
                    var err = await Task.Run(() => desktop.Place(hwnd, target, max));
                    if (!string.IsNullOrEmpty(err)) { Finish(st, Phase.Warn, err); return; }
                    st.Next = DateTime.UtcNow.AddMilliseconds(450);
                }

                static bool Strict(LaunchHint h, WindowInfo w) =>
                    (h.Cls.Length == 0 || w.Cls == h.Cls) &&
                    (h.Proc.Length == 0 || string.Equals(w.Proc, h.Proc, StringComparison.OrdinalIgnoreCase));

                var launches = states.Select(LaunchOne).ToList();

                // 5) Acomodar cada ventana apenas aparece
                while (!cts.IsCancellationRequested)
                {
                    foreach (var st in states)
                    {
                        if (skip.Contains(st.Item.Id)) Finish(st, Phase.Done, Loc.T("Confirmado manualmente"));
                    }
                    if (!states.Any(IsLive)) break;

                    var wins = await Task.Run(() => desktop.ListWindows());
                    var taken = new HashSet<IntPtr>(states.Where(s => s.Hwnd != IntPtr.Zero).Select(s => s.Hwnd));
                    var fresh = wins.Where(w => !before.Contains(w.Hwnd) && !taken.Contains(w.Hwnd)).ToList();
                    var now = DateTime.UtcNow;
                    var waiting = states.Where(s => s.Phase == Phase.Waiting).ToList();
                    var hinted = new HashSet<string>(waiting.Where(s => s.Hint.Proc.Length > 0).Select(s => s.Hint.Proc), StringComparer.OrdinalIgnoreCase);

                    // Elementos con pista de proceso o clase de ventana
                    foreach (var st in waiting.Where(s => s.Hint.Proc.Length > 0 || s.Hint.Cls.Length > 0))
                    {
                        var w = fresh.FirstOrDefault(x => !taken.Contains(x.Hwnd) && Strict(st.Hint, x));
                        // Lanzadores (Update.exe → Discord.exe): pasado un rato se acepta otra ventana nueva,
                        // pero solo de un proceso que arrancó después de abrir el elemento (nunca de un programa que ya estaba abierto).
                        if (w == null && (now - st.T0).TotalMilliseconds > LooseMs)
                            w = fresh.FirstOrDefault(x => !taken.Contains(x.Hwnd) && FromNewProcess(x, st)
                                && !hinted.Contains(x.Proc) && (st.Hint.Cls.Length == 0 || x.Cls == st.Hint.Cls));
                        if (w != null) { taken.Add(w.Hwnd); await PlaceWindow(st, w, false); }
                    }

                    // Elementos sin pista (URI como steam://): primero una ventana nueva de un proceso nuevo;
                    // pasado un rato, cualquier ventana nueva que nadie más espere (el programa ya podía estar abierto).
                    foreach (var st in waiting.Where(s => s.Hint.Proc.Length == 0 && s.Hint.Cls.Length == 0))
                    {
                        if (st.Phase != Phase.Waiting) continue;
                        bool loose = (now - st.T0).TotalMilliseconds > LooseMs;
                        var w = fresh.FirstOrDefault(x => !taken.Contains(x.Hwnd) && !hinted.Contains(x.Proc) && (loose || FromNewProcess(x, st)));
                        if (w != null) { taken.Add(w.Hwnd); await PlaceWindow(st, w, false); }
                    }

                    // Tiempo agotado: reutilizar una ventana existente de la app o avisar
                    foreach (var st in states.Where(s => s.Phase == Phase.Waiting).ToList())
                    {
                        bool hintedItem = st.Hint.Proc.Length > 0 || st.Hint.Cls.Length > 0;
                        int limit = hintedItem ? timeoutMs : Math.Min(timeoutMs, 10000);
                        if ((now - st.T0).TotalMilliseconds < limit) continue;
                        WindowInfo existing = st.Hint.Proc.Length > 0
                            ? wins.FirstOrDefault(x => !taken.Contains(x.Hwnd)
                                && string.Equals(x.Proc, st.Hint.Proc, StringComparison.OrdinalIgnoreCase)
                                && (st.Hint.Cls.Length == 0 || x.Cls == st.Hint.Cls))
                            : null;
                        if (existing != null) { taken.Add(existing.Hwnd); await PlaceWindow(st, existing, true); }
                        else Finish(st, Phase.Warn, Loc.T("Se abrió, pero no apareció una ventana nueva para acomodar (puede haberse abierto en una ventana existente). Usa «Ya abrió» si ya la ves."));
                    }

                    // Verificación breve: algunas apps se reposicionan al terminar de cargar
                    foreach (var st in states.Where(s => s.Phase == Phase.Verifying && DateTime.UtcNow >= s.Next).ToList())
                    {
                        if (st.Max) { Finish(st, Phase.Done, st.Reused ? Loc.T("Ventana existente maximizada") : Loc.T("Maximizada")); continue; }
                        var target = st.Target.Value;
                        var hwnd = st.Hwnd;
                        var current = await Task.Run(() => desktop.VisibleRect(hwnd));
                        if (Near(current, target)) Finish(st, Phase.Done, st.Reused ? Loc.T("Ventana existente acomodada") : Loc.T("Acomodada"));
                        else if (st.Tries >= 4) Finish(st, Phase.Warn, Loc.T("La app no respetó la posición exacta (tiene un tamaño mínimo propio)."));
                        else
                        {
                            st.Tries++;
                            st.Next = DateTime.UtcNow.AddMilliseconds(500);
                            await Task.Run(() => desktop.Place(hwnd, target, false));
                        }
                    }

                    try { await Task.Delay(PollMs, cts.Token); } catch (OperationCanceledException) { }
                }

                await Task.WhenAll(launches);
            }
            catch (Exception e)
            {
                Log.Error("ActivationEngine.RunAsync", e);
                errors.Add(Launch.Friendly(e));
                foreach (var st in states) Finish(st, Phase.Error, Loc.T("No se pudo completar."));
            }

            bool cancelled = cts.IsCancellationRequested;
            foreach (var st in states)
            {
                if (!IsLive(st)) continue;
                st.Phase = Phase.Cancel;
                ui.Update(st.Item.Id, StepStatus.Cancel, Loc.T("Cancelado"));
            }
            Running = false;
            ui.Finish(cancelled, errors, warnings);
            return new RunResult(errors, warnings, cancelled);
        }
    }
}
