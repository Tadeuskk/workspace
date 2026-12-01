using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

// Piezas que el C# moderno usa y que .NET Framework 4.8 no trae de fábrica.
// Permiten usar "record" y otras comodidades del lenguaje sin cambiar el resto del código.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace Workspace
{
    /// <summary>Equivalentes de funciones de .NET moderno que no existen en .NET Framework 4.8.</summary>
    public static class Compat
    {
        static string exePath;
        static int? pid;

        /// <summary>Ruta del .exe en ejecución.</summary>
        public static string ExePath
        {
            get
            {
                if (exePath == null) using (var p = Process.GetCurrentProcess()) exePath = p.MainModule.FileName;
                return exePath;
            }
        }

        /// <summary>Identificador del proceso actual.</summary>
        public static int ProcessId
        {
            get
            {
                if (pid == null) using (var p = Process.GetCurrentProcess()) pid = p.Id;
                return pid.Value;
            }
        }

        public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        /// <summary>
        /// Libera la memoria que ya no se usa y le pide a Windows que saque de la RAM las páginas ociosas.
        /// Ojo: esto baja el "conjunto de trabajo" (lo que muestra el Administrador de tareas), no la memoria privada real;
        /// lo que haga falta después, Windows lo trae de vuelta solo. Se llama cuando la app queda en la bandeja.
        /// </summary>
        public static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                using (var p = Process.GetCurrentProcess())
                    SetProcessWorkingSetSize(p.Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch (Exception e) { Log.Error("Compat.TrimMemory", e); }
        }

        // ---------------- Selector de carpetas moderno de Windows ----------------

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogCom { }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdn, out IntPtr name);
            void GetAttributes(uint mask, out uint attribs);
            void Compare(IShellItem psi, uint hint, out int order);
        }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr specs);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint fos);
            void GetOptions(out uint fos);
            void SetDefaultFolder(IShellItem si);
            void SetFolder(IShellItem si);
            void GetFolder(out IShellItem si);
            void GetCurrentSelection(out IShellItem si);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem si);
        }

        /// <summary>Muestra el selector de carpetas de Windows. Devuelve la ruta elegida o null si se cancela.</summary>
        public static string PickFolder(IntPtr owner, string title)
        {
            var dlg = (IFileDialog)new FileOpenDialogCom();
            try
            {
                dlg.GetOptions(out uint fos);
                dlg.SetOptions(fos | 0x20 | 0x40); // FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM
                if (!string.IsNullOrEmpty(title)) dlg.SetTitle(title);
                if (dlg.Show(owner) != 0) return null; // cancelado
                dlg.GetResult(out IShellItem item);
                try
                {
                    item.GetDisplayName(0x80058000, out IntPtr name); // SIGDN_FILESYSPATH
                    try { return Marshal.PtrToStringUni(name); }
                    finally { Marshal.FreeCoTaskMem(name); }
                }
                finally { Marshal.ReleaseComObject(item); }
            }
            finally { Marshal.ReleaseComObject(dlg); }
        }
    }
}
