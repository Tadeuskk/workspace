using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;

namespace WorkspaceLauncher
{
    /// <summary>Atajos de teclado globales con RegisterHotKey (funcionan aunque la ventana esté oculta).</summary>
    public sealed class HotkeyManager
    {
        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

        readonly IntPtr hwnd;
        readonly Dictionary<int, Action> actions = new();
        int nextId = 1;

        public HotkeyManager(IntPtr hwnd)
        {
            this.hwnd = hwnd;
            HwndSource.FromHwnd(hwnd)?.AddHook(Hook);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && actions.TryGetValue(wParam.ToInt32(), out var action))
            {
                handled = true;
                action();
            }
            return IntPtr.Zero;
        }

        public void Clear()
        {
            foreach (var id in actions.Keys) Win32.UnregisterHotKey(hwnd, id);
            actions.Clear();
        }

        /// <summary>Devuelve null si se registró o el motivo si no se pudo.</summary>
        public string Register(string accelerator, Action action)
        {
            if (!TryParse(accelerator, out uint mods, out uint vk)) return Loc.T("Atajo no válido.");
            int id = nextId++;
            if (nextId > 0xBFFF) nextId = 1;
            if (!Win32.RegisterHotKey(hwnd, id, mods | MOD_NOREPEAT, vk))
                return Loc.T("Windows no permitió usar este atajo: ya lo usa otra app o el sistema.");
            actions[id] = action;
            return null;
        }

        static readonly Dictionary<string, uint> Named = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Up"] = 0x26, ["Down"] = 0x28, ["Left"] = 0x25, ["Right"] = 0x27,
            ["Space"] = 0x20, ["Return"] = 0x0D, ["Enter"] = 0x0D,
            ["Home"] = 0x24, ["End"] = 0x23, ["PageUp"] = 0x21, ["PageDown"] = 0x22,
            ["Insert"] = 0x2D, ["Delete"] = 0x2E,
            ["-"] = 0xBD, ["="] = 0xBB, ["Plus"] = 0xBB, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF,
        };

        /// <summary>Interpreta textos como "Ctrl+Alt+1" (mismo formato que la versión 1).</summary>
        public static bool TryParse(string accelerator, out uint mods, out uint vk)
        {
            mods = 0;
            vk = 0;
            if (string.IsNullOrWhiteSpace(accelerator)) return false;
            foreach (var raw in accelerator.Split('+'))
            {
                var part = raw.Trim();
                if (part.Length == 0) return false;
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": case "control": case "commandorcontrol": case "cmdorctrl": mods |= MOD_CONTROL; continue;
                    case "alt": case "option": mods |= MOD_ALT; continue;
                    case "shift": mods |= MOD_SHIFT; continue;
                    case "super": case "win": case "meta": case "cmd": case "command": mods |= MOD_WIN; continue;
                }
                if (vk != 0) return false;
                vk = KeyCode(part);
                if (vk == 0) return false;
            }
            return mods != 0 && vk != 0;
        }

        static uint KeyCode(string p)
        {
            if (p.Length == 1)
            {
                char c = char.ToUpperInvariant(p[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c;
            }
            if (p.Length == 4 && p.StartsWith("num", StringComparison.OrdinalIgnoreCase) && char.IsDigit(p[3]))
                return (uint)(0x60 + (p[3] - '0'));
            if ((p[0] == 'F' || p[0] == 'f') && int.TryParse(p.Substring(1), out int n) && n >= 1 && n <= 24)
                return (uint)(0x70 + n - 1);
            return Named.TryGetValue(p, out var v) ? v : 0;
        }

        /// <summary>Convierte la tecla pulsada en el editor a texto como "Ctrl+Alt+1". Exige al menos un modificador.</summary>
        public static string FromKey(Key key, ModifierKeys mods)
        {
            var name = KeyName(key);
            if (name == null) return null;
            var parts = new List<string>();
            if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Super");
            if (parts.Count == 0) return null;
            parts.Add(name);
            return string.Join("+", parts);
        }

        static string KeyName(Key k)
        {
            if (k >= Key.A && k <= Key.Z) return ((char)('A' + (k - Key.A))).ToString();
            if (k >= Key.D0 && k <= Key.D9) return ((char)('0' + (k - Key.D0))).ToString();
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "num" + (k - Key.NumPad0);
            if (k >= Key.F1 && k <= Key.F24) return "F" + (k - Key.F1 + 1);
            switch (k)
            {
                case Key.Up: return "Up";
                case Key.Down: return "Down";
                case Key.Left: return "Left";
                case Key.Right: return "Right";
                case Key.Space: return "Space";
                case Key.Return: return "Return";
                case Key.Home: return "Home";
                case Key.End: return "End";
                case Key.PageUp: return "PageUp";
                case Key.PageDown: return "PageDown";
                case Key.Insert: return "Insert";
                case Key.Delete: return "Delete";
                case Key.OemMinus: return "-";
                case Key.OemPlus: return "=";
                case Key.OemComma: return ",";
                case Key.OemPeriod: return ".";
                case Key.OemQuestion: return "/";
                default: return null;
            }
        }
    }
}
