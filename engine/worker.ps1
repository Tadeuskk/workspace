# Motor residente de Workspace Launcher (Win32: user32.dll / dwmapi.dll).
# Se inicia una vez con la app, compila una sola vez y atiende comandos JSON por stdin.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public class WL {
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int c, uint f);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
  [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmRect(IntPtr h, int a, out RECT r, int s);
  [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmInt(IntPtr h, int a, out int v, int s);

  static Dictionary<uint, string> cache = new Dictionary<uint, string>();

  public static void DpiAware() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } }

  public static string Esc(string s) {
    if (s == null) return "";
    var b = new StringBuilder();
    foreach (char c in s) {
      if (c == '\\') b.Append("\\\\");
      else if (c == '"') b.Append("\\\"");
      else if (c < 32) b.Append(' ');
      else b.Append(c);
    }
    return b.ToString();
  }

  static string ProcName(uint pid) {
    string n;
    if (cache.TryGetValue(pid, out n)) return n;
    try { n = Process.GetProcessById((int)pid).ProcessName; } catch { n = ""; }
    if (cache.Count > 600) cache.Clear();
    cache[pid] = n;
    return n;
  }

  // Lista de ventanas visibles como JSON: [{"h":123,"p":"proc","c":"clase","t":"titulo"}]
  public static string ListJson() {
    var sb = new StringBuilder("[");
    bool first = true;
    EnumWindows((h, p) => {
      if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0) return true;
      if (GetWindow(h, 4) != IntPtr.Zero) return true;
      if ((GetWindowLong(h, -20) & 0x80) != 0) return true;
      int cloaked; DwmInt(h, 14, out cloaked, 4); if (cloaked != 0) return true;
      uint pid; GetWindowThreadProcessId(h, out pid);
      var t = new StringBuilder(256); GetWindowText(h, t, 256);
      var c = new StringBuilder(256); GetClassName(h, c, 256);
      if (!first) sb.Append(',');
      first = false;
      sb.Append("{\"h\":").Append(h.ToInt64()).Append(",\"p\":\"").Append(Esc(ProcName(pid)))
        .Append("\",\"c\":\"").Append(Esc(c.ToString())).Append("\",\"t\":\"").Append(Esc(t.ToString())).Append("\"}");
      return true;
    }, IntPtr.Zero);
    return sb.Append("]").ToString();
  }

  public static string Place(long hwnd, int x, int y, int w, int h, bool maximize) {
    var hh = new IntPtr(hwnd);
    ShowWindow(hh, 9);
    if (!SetWindowPos(hh, IntPtr.Zero, x, y, w, h, 0x0014))
      return "Windows rechazó mover la ventana (acceso denegado: puede ser una app ejecutada como administrador).";
    if (maximize) { ShowWindow(hh, 3); return ""; }
    RECT r, f;
    GetWindowRect(hh, out r);
    if (DwmRect(hh, 9, out f, 16) == 0) {
      int dl = f.L - r.L, dt = f.T - r.T;
      int dw = (r.R - r.L) - (f.R - f.L), dhh = (r.B - r.T) - (f.B - f.T);
      SetWindowPos(hh, IntPtr.Zero, x - dl, y - dt, w + dw, h + dhh, 0x0014);
    }
    return "";
  }

  // Límites visibles de la ventana: "L,T,R,B"
  public static string Rect(long hwnd) {
    var hh = new IntPtr(hwnd);
    RECT f;
    if (DwmRect(hh, 9, out f, 16) != 0) GetWindowRect(hh, out f);
    return f.L + "," + f.T + "," + f.R + "," + f.B;
  }
}
"@

[WL]::DpiAware()
[Console]::Out.WriteLine('{"ready":true}')

while ($true) {
  $line = [Console]::In.ReadLine()
  if ($null -eq $line) { break }
  if (-not $line.Trim()) { continue }
  $id = 0
  try {
    $req = $line | ConvertFrom-Json
    $id = $req.id
    switch ($req.cmd) {
      'list'  { $data = [WL]::ListJson() }
      'place' { $data = '"' + [WL]::Esc([WL]::Place([long]$req.hwnd, [int]$req.x, [int]$req.y, [int]$req.w, [int]$req.h, [bool]$req.max)) + '"' }
      'rect'  { $data = '"' + [WL]::Rect([long]$req.hwnd) + '"' }
      default { throw 'Comando desconocido' }
    }
    [Console]::Out.WriteLine('{"id":' + $id + ',"ok":true,"data":' + $data + '}')
  } catch {
    [Console]::Out.WriteLine('{"id":' + $id + ',"ok":false,"error":"' + [WL]::Esc($_.Exception.Message) + '"}')
  }
}
