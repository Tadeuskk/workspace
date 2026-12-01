using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Workspace
{
    /// <summary>Utilidades de procesos de Windows: hora de inicio, árbol de hijos, cerrar y saber si se es administrador.</summary>
    public static class Processes
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint dwSize, cntUsage, th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);

        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        /// <summary>Hora de inicio del proceso (FILETIME) o 0 si no se puede saber (no existe o no hay permiso).</summary>
        public static long StartTime(uint pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return 0;
            try { return GetProcessTimes(h, out long c, out _, out _, out _) ? c : 0; }
            finally { CloseHandle(h); }
        }

        /// <summary>
        /// Procesos hijos, nietos, etc. Windows reutiliza los números de proceso: un "hijo" solo cuenta si empezó
        /// DESPUÉS que su padre. Así nunca se toma por hijo a un programa ajeno que heredó un número viejo.
        /// </summary>
        public static List<int> Descendants(int root)
        {
            var entries = new List<(int Pid, int Parent)>();
            var snap = CreateToolhelp32Snapshot(0x2, 0); // TH32CS_SNAPPROCESS
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return new List<int>();
            try
            {
                var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
                if (Process32FirstW(snap, ref e))
                    do entries.Add(((int)e.th32ProcessID, (int)e.th32ParentProcessID)); while (Process32NextW(snap, ref e));
            }
            finally { CloseHandle(snap); }

            var start = new Dictionary<int, long>();
            long Start(int pid) => start.TryGetValue(pid, out var s) ? s : (start[pid] = StartTime((uint)pid));

            var result = new List<int>();
            var seen = new HashSet<int> { root };
            var queue = new Queue<int>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                long curStart = Start(cur);
                if (curStart == 0) continue; // sin hora de inicio no se puede verificar: no se sigue por esa rama
                foreach (var (child, parent) in entries)
                {
                    if (parent != cur || seen.Contains(child)) continue;
                    long childStart = Start(child);
                    if (childStart == 0 || childStart < curStart) continue; // número reutilizado: no es su hijo
                    seen.Add(child);
                    result.Add(child);
                    queue.Enqueue(child);
                }
            }
            return result;
        }

        /// <summary>
        /// Igual que Process.Kill(true) de .NET moderno: cierra el proceso y sus hijos.
        /// Lanza Win32Exception si no hay permiso para cerrar el proceso principal, o AggregateException si quedó algún hijo.
        /// </summary>
        public static void KillTree(Process p)
        {
            bool childDenied = false;
            int self = Compat.ProcessId;
            foreach (var id in Descendants(p.Id))
            {
                if (id == self) continue;
                try { using (var c = Process.GetProcessById(id)) c.Kill(); }
                catch (Win32Exception) { childDenied = true; }
                catch { }
            }
            p.Kill();
            if (childDenied) throw new AggregateException(new Win32Exception(5));
        }

        static bool? elevated;

        /// <summary>true si Workspace se está ejecutando como administrador.</summary>
        public static bool IsElevated
        {
            get
            {
                if (elevated == null)
                {
                    try { using (var id = WindowsIdentity.GetCurrent()) elevated = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
                    catch { elevated = false; }
                }
                return elevated.Value;
            }
        }
    }
}
