using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Workspace;
using Xunit;

namespace Workspace.Tests
{
    /// <summary>Escritorio falso: simula ventanas y programas para probar el motor sin abrir nada de verdad.</summary>
    sealed class FakeDesktop : IDesktop
    {
        readonly object gate = new object();
        readonly List<WindowInfo> windows = new List<WindowInfo>();
        readonly Dictionary<IntPtr, Win32.RECT> rects = new Dictionary<IntPtr, Win32.RECT>();
        int nextHwnd = 100;

        public Win32.RECT Work = new Win32.RECT { Left = 0, Top = 0, Right = 1000, Bottom = 800 };
        public Func<WorkspaceItem, Check> OnValidate = it => new Check(true, "ok");
        /// <summary>Qué ventana aparece al abrir cada elemento (null = ninguna).</summary>
        public Func<WorkspaceItem, (string Proc, bool NewProcess)?> OnStart = it => ("fakeapp", true);
        public List<string> KillRequests = new List<string>();
        public List<(IntPtr Hwnd, Win32.RECT Target)> Placed = new List<(IntPtr, Win32.RECT)>();

        public IntPtr AddWindow(string proc, long procStart)
        {
            lock (gate)
            {
                var h = new IntPtr(nextHwnd++);
                windows.Add(new WindowInfo { Hwnd = h, Proc = proc, ProcStart = procStart, Cls = "FakeClass", Title = proc });
                return h;
            }
        }

        public List<WindowInfo> ListWindows() { lock (gate) return windows.ToList(); }

        public string Place(IntPtr hwnd, Win32.RECT target, bool maximize)
        {
            lock (gate) { Placed.Add((hwnd, target)); rects[hwnd] = target; }
            return "";
        }

        public Win32.RECT VisibleRect(IntPtr hwnd) { lock (gate) return rects.TryGetValue(hwnd, out var r) ? r : default; }
        public MonitorInfo PickMonitor(string id) => new MonitorInfo { Id = "fake", Primary = true, Work = Work };
        public Check Validate(WorkspaceItem item) => OnValidate(item);

        public LaunchHint Start(WorkspaceItem item)
        {
            var w = OnStart(item);
            if (w is (string proc, bool isNew))
            {
                // Proceso nuevo: empieza ahora. Proceso viejo: empezó hace una hora.
                long start = isNew ? DateTime.UtcNow.ToFileTimeUtc() : DateTime.UtcNow.AddHours(-1).ToFileTimeUtc();
                AddWindow(proc, start);
            }
            return new LaunchHint { Proc = item.Path };
        }

        public Dictionary<string, KillResult> KillMany(List<string> exeNames)
        {
            lock (gate) KillRequests.AddRange(exeNames);
            return exeNames.ToDictionary(n => n, n => KillResult.Absent);
        }

        /// <summary>Elementos para los que el motor buscó el último archivo. Si hay respuesta, se da a todos.</summary>
        public List<string> RecentRequests = new List<string>();
        public string RecentAnswer;

        public Dictionary<string, string> RecentFiles(List<(string Id, HashSet<string> Exts)> wanted, DateTime sinceUtc)
        {
            lock (gate) RecentRequests.AddRange(wanted.Select(w => w.Id));
            return RecentAnswer == null ? new Dictionary<string, string>() : wanted.ToDictionary(w => w.Id, w => RecentAnswer);
        }
    }

    public class EngineTests
    {
        public EngineTests() { Loc.SetLanguage("es"); }

        /// <summary>
        /// Corre el motor en un solo hilo, como en la app (donde todo vuelve al hilo de la ventana).
        /// </summary>
        static T OnOneThread<T>(Func<Task<T>> work)
        {
            T result = default;
            Exception error = null;
            var t = new Thread(() =>
            {
                var ctx = new QueueContext();
                SynchronizationContext.SetSynchronizationContext(ctx);
                var task = work();
                task.ContinueWith(_ => ctx.Complete(), TaskScheduler.Default);
                ctx.Run();
                try { result = task.GetAwaiter().GetResult(); } catch (Exception e) { error = e; }
            });
            t.Start();
            Assert.True(t.Join(TimeSpan.FromSeconds(60)), "El motor no terminó.");
            if (error != null) throw error;
            return result;
        }

        sealed class QueueContext : SynchronizationContext
        {
            readonly BlockingCollection<(SendOrPostCallback, object)> queue = new BlockingCollection<(SendOrPostCallback, object)>();
            public override void Post(SendOrPostCallback d, object state) => queue.Add((d, state));
            public void Run() { foreach (var (d, s) in queue.GetConsumingEnumerable()) d(s); }
            public void Complete() => queue.CompleteAdding();
        }

        static Profile MakeProfile(params WorkspaceItem[] items)
        {
            var p = new Profile { Name = "Prueba", Timeout = 3 };
            foreach (var i in items) p.Items.Add(i);
            return p;
        }

        static StepVM Step(ProgressVM ui, WorkspaceItem it) => ui.Steps.Single(s => s.Id == it.Id);

        [Fact]
        public void AbreYAcomodaLaVentanaEnSuLugar()
        {
            var desk = new FakeDesktop();
            var item = new WorkspaceItem { Type = ItemTypes.App, Path = "fakeapp", Layout = "left" };
            var ui = new ProgressVM { Quiet = true };
            var result = OnOneThread(() => new ActivationEngine(desk).RunAsync(MakeProfile(item), ui));

            Assert.Empty(result.Errors);
            Assert.Empty(result.Warnings);
            Assert.Equal(StepStatus.Done, Step(ui, item).Status);
            var (_, target) = desk.Placed.First();
            Assert.Equal(0, target.Left);
            Assert.Equal(500, target.Right);
            Assert.Equal(800, target.Bottom);
        }

        [Fact]
        public void NoMueveVentanasDeProgramasQueYaEstabanAbiertos()
        {
            // Al abrir el elemento, aparece una ventana de OTRO programa que ya estaba abierto (por ejemplo un chat):
            // no debe acomodarla aunque pase el tiempo de espera "suelta".
            var desk = new FakeDesktop { OnStart = it => ("otroprograma", false) };
            var item = new WorkspaceItem { Type = ItemTypes.App, Path = "fakeapp", Layout = "right" };
            var ui = new ProgressVM { Quiet = true };
            var result = OnOneThread(() => new ActivationEngine(desk).RunAsync(MakeProfile(item), ui));

            Assert.Empty(desk.Placed);
            Assert.Equal(StepStatus.Warn, Step(ui, item).Status);
            Assert.Single(result.Warnings);
        }

        [Fact]
        public void LanzadorQueAbreOtroProceso_SeAcomodaPasadoUnRato()
        {
            // Como Discord: se abre Update.exe y la ventana es de Discord.exe, un proceso nuevo.
            var desk = new FakeDesktop { OnStart = it => ("Discord", true) };
            var item = new WorkspaceItem { Type = ItemTypes.App, Path = "Update", Layout = "max" };
            var ui = new ProgressVM { Quiet = true };
            var profile = MakeProfile(item);
            profile.Timeout = 10;
            var result = OnOneThread(() => new ActivationEngine(desk).RunAsync(profile, ui));

            Assert.Single(desk.Placed);
            Assert.Equal(StepStatus.Done, Step(ui, item).Status);
        }

        [Fact]
        public void AppDeLaTienda_SeAcomodaAunqueSuVentanaSeaDeUnProcesoDeWindows()
        {
            // calc.exe abre la Calculadora, cuya ventana es de ApplicationFrameHost (un proceso que ya estaba abierto).
            var desk = new FakeDesktop { OnStart = it => ("ApplicationFrameHost", false) };
            var item = new WorkspaceItem { Type = ItemTypes.App, Path = "calc", Layout = "right" };
            var ui = new ProgressVM { Quiet = true };
            var profile = MakeProfile(item);
            profile.Timeout = 10;
            OnOneThread(() => new ActivationEngine(desk).RunAsync(profile, ui));

            Assert.Single(desk.Placed);
            Assert.Equal(StepStatus.Done, Step(ui, item).Status);
        }

        [Fact]
        public void RutaInvalida_EsErrorYNoSeAbre()
        {
            var opened = 0;
            var desk = new FakeDesktop
            {
                OnValidate = it => new Check(false, "no existe"),
                OnStart = it => { opened++; return null; },
            };
            var item = new WorkspaceItem { Type = ItemTypes.App, Path = "C:\\no\\existe.exe" };
            var ui = new ProgressVM { Quiet = true };
            var result = OnOneThread(() => new ActivationEngine(desk).RunAsync(MakeProfile(item), ui));

            Assert.Equal(0, opened);
            Assert.Equal(StepStatus.Error, Step(ui, item).Status);
            Assert.Single(result.Errors);
        }

        [Fact]
        public void NuncaPideCerrarProcesosDeWindows()
        {
            var desk = new FakeDesktop();
            var profile = MakeProfile();
            profile.Kill = new List<string> { "explorer.exe", "chrome.exe", "csrss" };
            var ui = new ProgressVM { Quiet = true };
            var result = OnOneThread(() => new ActivationEngine(desk).RunAsync(profile, ui));

            Assert.Equal(new[] { "chrome.exe" }, desk.KillRequests);
            Assert.Contains(result.Warnings, w => w.Contains("explorer.exe") && w.Contains("csrss.exe"));
        }

        [Fact]
        public void VSCode_NoRecuerdaElUltimoArchivo_LasDemasAppsSi()
        {
            // VS Code recupera solo su carpeta y sus archivos: no se le busca ni se le cambia el «último archivo».
            var desk = new FakeDesktop { RecentAnswer = @"C:\apuntes\tema1.pdf" };
            var code = new WorkspaceItem { Type = ItemTypes.App, Path = @"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe", Layout = "none", Remember = true, Exts = "py,md", LastFile = @"C:\viejo\README.md" };
            var lector = new WorkspaceItem { Type = ItemTypes.App, Path = "fakeapp", Layout = "none", Remember = true, Exts = "pdf" };
            var ui = new ProgressVM { Quiet = true };
            OnOneThread(() => new ActivationEngine(desk).RunAsync(MakeProfile(code, lector), ui));
            Assert.Equal(new[] { lector.Id }, desk.RecentRequests);
            Assert.Equal(@"C:\viejo\README.md", code.LastFile);
            Assert.Equal(@"C:\apuntes\tema1.pdf", lector.LastFile);
        }

        [Fact]
        public void SinPosicion_SoloAbre()
        {
            var desk = new FakeDesktop();
            var item = new WorkspaceItem { Type = ItemTypes.App, Path = "fakeapp", Layout = "none" };
            var ui = new ProgressVM { Quiet = true };
            OnOneThread(() => new ActivationEngine(desk).RunAsync(MakeProfile(item), ui));
            Assert.Empty(desk.Placed);
            Assert.Equal(StepStatus.Done, Step(ui, item).Status);
        }
    }

    public class ProcessesTests
    {
        [Fact]
        public void EncuentraLosHijosYLosCierraConElPadre()
        {
            // cmd.exe abre un ping que dura unos segundos: ping es hijo de cmd.
            var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 > nul") { UseShellExecute = false, CreateNoWindow = true };
            using (var parent = Process.Start(psi))
            {
                List<int> kids = new List<int>();
                for (int i = 0; i < 50 && kids.Count == 0; i++) { Thread.Sleep(100); kids = Processes.Descendants(parent.Id); }
                Assert.NotEmpty(kids);
                Assert.DoesNotContain(Process.GetCurrentProcess().Id, kids);

                Processes.KillTree(parent);
                Assert.True(parent.WaitForExit(5000));
                foreach (var k in kids)
                {
                    try { using (var p = Process.GetProcessById(k)) Assert.True(p.WaitForExit(5000)); }
                    catch (ArgumentException) { } // ya no existe: bien
                }
            }
        }

        [Fact]
        public void HoraDeInicioDeUnProcesoInexistenteEsCero() => Assert.Equal(0, Processes.StartTime(0xFFFFFFF0));
    }
}
