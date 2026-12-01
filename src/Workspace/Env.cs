using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Workspace
{
    /// <summary>
    /// Mantiene al día las variables de entorno (PATH y compañía).
    /// Workspace queda abierto días en la bandeja y cada programa que abre hereda SUS variables:
    /// sin esto, si instalas Node o Python, VS Code abierto desde Workspace no los encontraría.
    /// Windows avisa con WM_SETTINGCHANGE ("Environment") y aquí se releen del registro, igual que hace el Explorador.
    /// </summary>
    public static class Env
    {
        const string MachineKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
        const string UserKey = "Environment";

        public static void Refresh()
        {
            try
            {
                var machine = Read(Registry.LocalMachine, MachineKey);
                var user = Read(Registry.CurrentUser, UserKey);

                var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in machine) merged[kv.Key] = kv.Value;
                foreach (var kv in user)
                {
                    // PATH del usuario se suma al del sistema (como hace Windows); el resto, el del usuario gana.
                    if (kv.Key.Equals("Path", StringComparison.OrdinalIgnoreCase) && merged.TryGetValue("Path", out var mp))
                        merged["Path"] = mp.TrimEnd(';') + ";" + kv.Value;
                    else merged[kv.Key] = kv.Value;
                }

                foreach (var kv in merged)
                {
                    if (kv.Key.Equals("USERNAME", StringComparison.OrdinalIgnoreCase)) continue; // no tocar las variables propias de la sesión
                    Environment.SetEnvironmentVariable(kv.Key, kv.Value);
                }
                Log.Info("Env", "Variables de entorno actualizadas.");
            }
            catch (Exception e) { Log.Error("Env.Refresh", e); }
        }

        static Dictionary<string, string> Read(RegistryKey root, string path)
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var k = root.OpenSubKey(path))
            {
                if (k == null) return res;
                // Primero los valores simples, después los que usan otras variables (%SystemRoot%...)
                var expandable = new List<string>();
                foreach (var name in k.GetValueNames())
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    if (k.GetValueKind(name) == RegistryValueKind.ExpandString) { expandable.Add(name); continue; }
                    if (k.GetValue(name) is string s) res[name] = s;
                }
                foreach (var name in expandable)
                {
                    var raw = k.GetValue(name, "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                    res[name] = Environment.ExpandEnvironmentVariables(raw);
                }
            }
            return res;
        }
    }
}
