using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorkspaceLauncher
{
    public sealed record RunResult(List<string> Errors, List<string> Warnings, bool Cancelled);

    /// <summary>
    /// Activa un espacio: recuerda archivos, cierra procesos, abre todo a la vez
    /// y acomoda cada ventana en cuanto aparece.
    /// Corre en el hilo de la interfaz; el trabajo pesado va a hilos de fondo con Task.Run.
    /// </summary>
    public sealed class ActivationEngine
    {
        sealed class State
        {
            public WorkspaceItem Item;
            public string Status = "launching";   // launching, waiting, verifying, done, warn, error, cancel
            public LaunchHint Hint = new LaunchHint();
            public IntPtr Hwnd;
            public Win32.RECT? Target;
            public bool Max;
            public DateTime T0, Next;
            public int Tries;
            public bool Reused;
        }

        const int PollMs = 100;
        const int LooseMs = 4000;

        CancellationTokenSource cts;
        readonly HashSet<string> skip = new();

        public bool Running { get; private set; }
        public void Skip(string itemId) { if (Running) skip.Add(itemId); }
        public void Cancel() => cts?.Cancel();

        static bool IsLive(State s) => s.Status == "launching" || s.Status == "waiting" || s.Status == "verifying";

        static bool Near(Win32.RECT a, Win32.RECT b) =>
            Math.Abs(a.Left - b.Left) <= 10 && Math.Abs(a.Top - b.Top) <= 10 &&
            Math.Abs(a.Right - b.Right) <= 10 && Math.Abs(a.Bottom - b.Bottom) <= 10;

        static List<string> NormalizeKill(IEnumerable<string> raw) =>
            (raw ?? Enumerable.Empty<string>())
                .Select(s => (s ?? "").Trim())
                .Where(s => s.Length > 0)
                .Select(s => s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s : s + ".exe")
                .Where(s => Regex.IsMatch(s, @"^[\w .\-]+\.exe$"))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        public async Task<RunResult> RunAsync(Profile profile, ProgressVM ui)
        {
            Running = true;
            cts = new CancellationTokenSource();
            skip.Clear();

            var errors = new List<string>();
            var warnings = new List<string>();
            var items = profile.Items.Where(i => i.Enabled).ToList();
            var kill = NormalizeKill(profile.Kill);
            int timeoutMs = Compat.Clamp(profile.Timeout, 3, 90) * 1000;

            var steps = new List<(string Id, string Label)>();
            if (kill.Count > 0) steps.Add((Id: "kill", Label: Loc.F("Cerrando procesos ({0})", kill.Count)));
            foreach (var i in items) steps.Add((Id: i.Id, Label: i.DisplayName));
            ui.Begin(profile, steps);

            var states = items.Select(i => new State { Item = i }).ToList();

            void Finish(State s, string status, string detail)
            {
                if (!IsLive(s)) return;
                s.Status = status;
                ui.Update(s.Item.Id, status, detail);
                if (status == "warn") warnings.Add($"{s.Item.DisplayName}: {detail}");
                else if (status == "error") errors.Add($"{s.Item.DisplayName}: {detail}");
            }

            try
            {
                // 1) Recordar los archivos usados desde la última activación
                DateTime since = profile.LastActivated is long last ? DateTimeOffset.FromUnixTimeMilliseconds(last).UtcDateTime : DateTime.MinValue;
                var wanted = items
                    .Where(i => i.Type == "app" && i.Remember && !string.IsNullOrWhiteSpace(i.Exts))
                    .Select(i => (Id: i.Id, Exts: Catalog.ParseExts(i.Exts)))
                    .ToList();
                var found = await Task.Run(() => RecentFiles.Find(wanted, since));
                profile.LastActivated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (var it in items)
                {
                    if (found.TryGetValue(it.Id, out var recent)) it.LastFile = recent;
                }

                // 2) Cerrar procesos conflictivos
                if (kill.Count > 0)
                {
                    ui.Update("kill", "running", Loc.T("Liberando memoria…"));
                    var res = await Task.Run(() => kill.Select(k => (Name: k, State: Launch.KillAll(k))).ToList());
                    var killed = res.Where(r => r.State == "killed" || r.State == "partial").Select(r => r.Name).ToList();
                    var denied = res.Where(r => r.State == "denied" || r.State == "partial").Select(r => r.Name).ToList();
                    if (denied.Count > 0)
                    {
                        var msg = Loc.F("Sin permiso para cerrar: {0}. Ejecuta Workspace como administrador.", string.Join(", ", denied));
                        warnings.Add(msg);
                        ui.Update("kill", "warn", msg);
                    }
                    else
                    {
                        ui.Update("kill", "done", killed.Count > 0 ? Loc.F("Cerrados: {0}", string.Join(", ", killed)) : Loc.T("Ninguno estaba abierto"));
                    }
                    if (killed.Count > 0) await Task.Delay(400);
                }

                // 3) Preparar destinos según el monitor elegido
                var monitor = Win32.PickMonitor(profile.Monitor);
                foreach (var st in states)
                {
                    var lay = Catalog.Layout(st.Item.Layout);
                    if (!lay.Move) continue;
                    st.Target = Catalog.RectFor(lay, monitor.Work);
                    st.Max = lay.Key == "max";
                }
                var before = await Task.Run(() => new HashSet<IntPtr>(Win32.ListWindows().Select(w => w.Hwnd)));

                // 4) Abrir todo a la vez
                async Task LaunchOne(State st)
                {
                    var check = Launch.Validate(st.Item);
                    if (!check.Ok) { Finish(st, "error", check.Message); return; }
                    ui.Update(st.Item.Id, "running", Loc.T("Abriendo…"));
                    try
                    {
                        st.Hint = await Task.Run(() => Launch.Start(st.Item));
                        if (!IsLive(st)) return;
                        var what = string.IsNullOrEmpty(st.Hint.File) ? "" : System.IO.Path.GetFileName(st.Hint.File);
                        if (st.Target == null) { Finish(st, "done", what.Length > 0 ? Loc.F("Abierto: {0}", what) : Loc.T("Abierto")); return; }
                        st.Status = "waiting";
                        st.T0 = DateTime.UtcNow;
                        ui.Update(st.Item.Id, "running", what.Length > 0 ? Loc.F("Esperando la ventana… ({0})", what) : Loc.T("Esperando la ventana…"));
                    }
                    catch (Exception e) { Finish(st, "error", Launch.Friendly(e)); }
                }

                async Task PlaceWindow(State st, WindowInfo w, bool reused)
                {
                    st.Hwnd = w.Hwnd;
                    st.Status = "verifying";
                    st.Tries = 0;
                    st.Reused = reused;
                    ui.Update(st.Item.Id, "running", Loc.T("Acomodando ventana…"));
                    var target = st.Target.Value;
                    bool max = st.Max;
                    var hwnd = w.Hwnd;
                    var err = await Task.Run(() => Win32.Place(hwnd, target, max));
                    if (!string.IsNullOrEmpty(err)) { Finish(st, "warn", err); return; }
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
                        if (skip.Contains(st.Item.Id)) Finish(st, "done", Loc.T("Confirmado manualmente"));
                    }
                    if (!states.Any(IsLive)) break;

                    var wins = await Task.Run(() => Win32.ListWindows());
                    var taken = new HashSet<IntPtr>(states.Where(s => s.Hwnd != IntPtr.Zero).Select(s => s.Hwnd));
                    var fresh = wins.Where(w => !before.Contains(w.Hwnd) && !taken.Contains(w.Hwnd)).ToList();
                    var now = DateTime.UtcNow;
                    var waiting = states.Where(s => s.Status == "waiting").ToList();
                    var hinted = new HashSet<string>(waiting.Where(s => s.Hint.Proc.Length > 0).Select(s => s.Hint.Proc), StringComparer.OrdinalIgnoreCase);

                    // Elementos con pista de proceso o clase de ventana
                    foreach (var st in waiting.Where(s => s.Hint.Proc.Length > 0 || s.Hint.Cls.Length > 0))
                    {
                        var w = fresh.FirstOrDefault(x => !taken.Contains(x.Hwnd) && Strict(st.Hint, x));
                        if (w == null && (now - st.T0).TotalMilliseconds > LooseMs)
                            w = fresh.FirstOrDefault(x => !taken.Contains(x.Hwnd) && (st.Hint.Cls.Length == 0 || x.Cls == st.Hint.Cls));
                        if (w != null) { taken.Add(w.Hwnd); await PlaceWindow(st, w, false); }
                    }

                    // Elementos sin pista (URI como steam://): toman una ventana nueva que nadie más espera
                    foreach (var st in waiting.Where(s => s.Hint.Proc.Length == 0 && s.Hint.Cls.Length == 0))
                    {
                        if (st.Status != "waiting") continue;
                        var w = fresh.FirstOrDefault(x => !taken.Contains(x.Hwnd) && !hinted.Contains(x.Proc));
                        if (w != null) { taken.Add(w.Hwnd); await PlaceWindow(st, w, false); }
                    }

                    // Tiempo agotado: reutilizar una ventana existente de la app o avisar
                    foreach (var st in states.Where(s => s.Status == "waiting").ToList())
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
                        else Finish(st, "warn", Loc.T("Se abrió, pero no apareció una ventana nueva para acomodar (puede haberse abierto en una ventana existente). Usa «Ya abrió» si ya la ves."));
                    }

                    // Verificación breve: algunas apps se reposicionan al terminar de cargar
                    foreach (var st in states.Where(s => s.Status == "verifying" && DateTime.UtcNow >= s.Next).ToList())
                    {
                        if (st.Max) { Finish(st, "done", st.Reused ? Loc.T("Ventana existente maximizada") : Loc.T("Maximizada")); continue; }
                        var target = st.Target.Value;
                        var hwnd = st.Hwnd;
                        var current = await Task.Run(() => Win32.VisibleRect(hwnd));
                        if (Near(current, target)) Finish(st, "done", st.Reused ? Loc.T("Ventana existente acomodada") : Loc.T("Acomodada"));
                        else if (st.Tries >= 4) Finish(st, "warn", Loc.T("La app no respetó la posición exacta (tiene un tamaño mínimo propio)."));
                        else
                        {
                            st.Tries++;
                            st.Next = DateTime.UtcNow.AddMilliseconds(500);
                            await Task.Run(() => Win32.Place(hwnd, target, false));
                        }
                    }

                    try { await Task.Delay(PollMs, cts.Token); } catch (OperationCanceledException) { }
                }

                await Task.WhenAll(launches);
            }
            catch (Exception e)
            {
                errors.Add(Launch.Friendly(e));
                foreach (var st in states) Finish(st, "error", Loc.T("No se pudo completar."));
            }

            bool cancelled = cts.IsCancellationRequested;
            foreach (var st in states)
            {
                if (!IsLive(st)) continue;
                st.Status = "cancel";
                ui.Update(st.Item.Id, "cancel", Loc.T("Cancelado"));
            }
            Running = false;
            ui.Finish(cancelled, errors, warnings);
            return new RunResult(errors, warnings, cancelled);
        }
    }
}
