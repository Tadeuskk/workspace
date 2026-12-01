using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Workspace
{
    public sealed class WindowInfo
    {
        public IntPtr Hwnd;
        public uint Pid;
        /// <summary>Hora de inicio del proceso dueño de la ventana (FILETIME, 0 si no se sabe).</summary>
        public long ProcStart;
        public string Proc = "";
        public string Cls = "";
        public string Title = "";
    }

    public sealed class MonitorInfo
    {
        /// <summary>Identificador estable del monitor (ruta del dispositivo); si no se puede leer, el nombre GDI.</summary>
        public string Id;
        /// <summary>Nombre GDI (\.\DISPLAY1): cambia entre reinicios, se usa solo para leer configuraciones viejas.</summary>
        public string GdiName;
        public bool Primary;
        public int Width, Height;
        public Win32.RECT Work;
    }

    /// <summary>Llamadas directas a la API de Windows (user32, dwmapi, kernel32).</summary>
    public static class Win32
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE dd, uint flags);

        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetWindowAttributeInt(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);

        const int SW_RESTORE = 9, SW_MAXIMIZE = 3;
        const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;
        const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;

        // Nombre de cada proceso. La clave incluye la hora de inicio: Windows reutiliza los números de proceso
        // y, sin eso, tras días en la bandeja un número viejo devolvería el nombre de otro programa.
        static readonly Dictionary<(uint Pid, long Start), string> procCache = new();
        static readonly object procLock = new();

        static string ProcName(uint pid, long start)
        {
            lock (procLock)
            {
                if (procCache.TryGetValue((pid, start), out var cached)) return cached;
            }
            string name = "";
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref size)) name = System.IO.Path.GetFileNameWithoutExtension(sb.ToString());
                }
                finally { CloseHandle(h); }
            }
            lock (procLock)
            {
                if (procCache.Count > 1000) procCache.Clear();
                procCache[(pid, start)] = name;
            }
            return name;
        }

        /// <summary>Ventanas principales visibles (sin ventanas de herramientas ni ocultas).</summary>
        public static List<WindowInfo> ListWindows()
        {
            var list = new List<WindowInfo>();
            EnumWindowsProc cb = (h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0) return true;
                if (GetWindow(h, 4) != IntPtr.Zero) return true;                 // GW_OWNER: ventana secundaria
                if ((GetWindowLongPtr(h, -20).ToInt64() & 0x80) != 0) return true; // WS_EX_TOOLWINDOW
                if (DwmGetWindowAttributeInt(h, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == (uint)Compat.ProcessId) return true;              // la propia ventana de Workspace nunca se acomoda
                var title = new StringBuilder(256);
                GetWindowText(h, title, title.Capacity);
                var cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                long start = Processes.StartTime(pid);
                list.Add(new WindowInfo { Hwnd = h, Pid = pid, ProcStart = start, Proc = ProcName(pid, start), Cls = cls.ToString(), Title = title.ToString() });
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        /// <summary>Mueve y redimensiona una ventana. Devuelve "" si salió bien o el motivo del fallo.</summary>
        public static string Place(IntPtr h, RECT target, bool maximize)
        {
            if (IsIconic(h) || IsZoomed(h)) ShowWindow(h, SW_RESTORE);
            int x = target.Left, y = target.Top, w = target.Right - target.Left, hgt = target.Bottom - target.Top;
            const uint flags = SWP_NOZORDER | SWP_NOACTIVATE;
            if (!SetWindowPos(h, IntPtr.Zero, x, y, w, hgt, flags))
            {
                int err = Marshal.GetLastWin32Error();
                return err == 5
                    ? Loc.T("Windows no dejó mover esta ventana: la app se está ejecutando como administrador.")
                    : Loc.F("Windows no dejó mover la ventana (error {0}).", err);
            }
            if (maximize) { ShowWindow(h, SW_MAXIMIZE); return ""; }

            // Windows 10/11 agregan un borde invisible: se compensa para que la ventana quede justo en su lugar.
            if (GetWindowRect(h, out RECT r) && DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) == 0)
            {
                int dl = f.Left - r.Left, dt = f.Top - r.Top, dr = r.Right - f.Right, db = r.Bottom - f.Bottom;
                SetWindowPos(h, IntPtr.Zero, x - dl, y - dt, w + dl + dr, hgt + dt + db, flags);
            }
            return "";
        }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        /// <summary>Rectángulo de la ventana, incluido el borde invisible.</summary>
        public static bool WindowRect(IntPtr h, out RECT r) => GetWindowRect(h, out r);

        /// <summary>Área útil (sin la barra de tareas) del monitor donde está la ventana.</summary>
        public static RECT? WorkAreaOf(IntPtr hwnd)
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            return GetMonitorInfo(MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */), ref mi) ? mi.rcWork : (RECT?)null;
        }

        /// <summary>Rectángulo visible real de la ventana (sin el borde invisible).</summary>
        public static RECT VisibleRect(IntPtr h)
        {
            if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) != 0) GetWindowRect(h, out f);
            return f;
        }

        public static List<MonitorInfo> Monitors()
        {
            var res = new List<MonitorInfo>();
            MonitorEnumProc cb = (IntPtr m, IntPtr dc, ref RECT rc, IntPtr d) =>
            {
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(m, ref mi))
                {
                    res.Add(new MonitorInfo
                    {
                        Id = DevicePath(mi.szDevice) ?? mi.szDevice,
                        GdiName = mi.szDevice,
                        Primary = (mi.dwFlags & 1) != 0,
                        Width = mi.rcMonitor.Right - mi.rcMonitor.Left,
                        Height = mi.rcMonitor.Bottom - mi.rcMonitor.Top,
                        Work = mi.rcWork,
                    });
                }
                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return res;
        }

        /// <summary>
        /// Ruta del dispositivo del monitor (por ejemplo \?\DISPLAY#GSM5B7F#...). A diferencia de \.\DISPLAY2,
        /// no cambia al reiniciar ni al conectar los monitores en otro orden.
        /// </summary>
        static string DevicePath(string gdiName)
        {
            try
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                for (uint i = 0; EnumDisplayDevices(gdiName, i, ref dd, 1 /* EDD_GET_DEVICE_INTERFACE_NAME */); i++)
                {
                    if ((dd.StateFlags & 1) != 0 && !string.IsNullOrEmpty(dd.DeviceID)) return dd.DeviceID; // DISPLAY_DEVICE_ACTIVE
                    dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                }
            }
            catch { }
            return null;
        }

        /// <summary>Monitor guardado en el espacio; si no está conectado, el principal.</summary>
        public static MonitorInfo PickMonitor(string id) => PickMonitor(id, Monitors());

        public static MonitorInfo PickMonitor(string id, List<MonitorInfo> all)
        {
            return all.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(m => string.Equals(m.GdiName, id, StringComparison.OrdinalIgnoreCase)) // configuraciones viejas
                ?? all.FirstOrDefault(m => m.Primary)
                ?? all.FirstOrDefault()
                ?? new MonitorInfo { Id = "primary", Width = 1920, Height = 1080, Work = new RECT { Right = 1920, Bottom = 1040 } };
        }
    }
}
