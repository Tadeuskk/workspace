using System;
using System.IO;

namespace Workspace
{
    /// <summary>
    /// Registro de errores en %APPDATA%\Workspace\workspace.log (solo en esta PC, nunca se envía a ningún lado).
    /// Sirve para saber qué pasó cuando algo falla. Si pasa de 512 KB, se renombra a workspace.log.old y empieza de nuevo.
    /// </summary>
    public static class Log
    {
        const long MaxBytes = 512 * 1024;
        static readonly object Gate = new object();

        public static string FilePath => Path.Combine(Store.Dir, "workspace.log");

        public static void Error(string where, Exception e) => Write("ERROR", where, e?.ToString() ?? "(sin detalle)");
        public static void Warn(string where, string message) => Write("AVISO", where, message);
        public static void Info(string where, string message) => Write("INFO", where, message);

        static void Write(string level, string where, string message)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Store.Dir);
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        var old = FilePath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(FilePath, old);
                    }
                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {where}: {message}\r\n");
                }
                catch { /* el registro nunca debe hacer fallar la app */ }
            }
        }
    }
}
