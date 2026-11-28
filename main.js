const {
  app, BrowserWindow, ipcMain, globalShortcut, Tray, Menu, dialog, shell, screen, Notification, nativeImage,
} = require('electron');
const path = require('path');
const fs = require('fs');
const readline = require('readline');
const { spawn, execFile } = require('child_process');

const IS_WIN = process.platform === 'win32';
const APP_ID = 'com.workspacelauncher.app';
const LOGIN_NAME = 'Workspace Launcher'; // nombre de la entrada "Iniciar con Windows" en el registro
const LEGACY_LOGIN_NAME = 'electron.app.Electron'; // nombre que usaban las versiones anteriores
const RUN_KEY = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run';
const DATA_FILE = () => path.join(app.getPath('userData'), 'workspaces.json');
const ICON = path.join(__dirname, 'build', 'icon.png');
const WORKER = () => (app.isPackaged
  ? path.join(process.resourcesPath, 'engine', 'worker.ps1')
  : path.join(__dirname, 'engine', 'worker.ps1'));

const uid = () => Math.random().toString(36).slice(2, 10);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

let win = null;
let tray = null;
let data = null;
let run = null; // ejecución en curso
let quitting = false;

/* ---------------------------------------------------------------- datos */

const newItem = (o) => ({
  id: uid(), enabled: true, type: 'app', label: '', path: '', args: '', layout: 'left',
  browser: 'default', remember: false, exts: '', fallback: '', ...o,
});
const CODE_EXTS = 'py,js,ts,jsx,tsx,html,css,java,c,cpp,cs,php,go,rs,json,md,sql';

function defaults() {
  return {
    version: 2,
    settings: { autostart: false },
    profiles: [
      {
        id: uid(), name: 'Estudio / Facultad', icon: '📚', color: '#4cc2ff', shortcut: 'Ctrl+Alt+1',
        monitor: 'primary', timeout: 15, kill: [],
        items: [
          newItem({ type: 'url', label: 'Aula virtual', path: 'https://classroom.google.com', layout: 'left' }),
          newItem({ type: 'folder', label: 'Documentos', path: '%USERPROFILE%\\Documents', layout: 'tr' }),
          newItem({ type: 'app', label: 'Bloc de notas', path: 'notepad.exe', layout: 'br' }),
        ],
      },
      {
        id: uid(), name: 'Programación', icon: '💻', color: '#7ee787', shortcut: 'Ctrl+Alt+2',
        monitor: 'primary', timeout: 15, kill: [],
        items: [
          newItem({ label: 'VS Code', path: '%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\Code.exe', args: '{ultimo}', layout: 'left', remember: true, exts: CODE_EXTS }),
          newItem({ label: 'PDF en Edge', path: 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe', args: '--new-window {ultimo}', layout: 'right', remember: true, exts: 'pdf' }),
        ],
      },
      {
        id: uid(), name: 'Modo Gaming', icon: '🎮', color: '#ff7b72', shortcut: 'Ctrl+Alt+3',
        monitor: 'primary', timeout: 15, kill: ['chrome.exe', 'msedge.exe'],
        items: [
          newItem({ type: 'uri', label: 'Steam', path: 'steam://open/main', layout: 'max' }),
          newItem({ type: 'uri', label: 'Spotify', path: 'spotify:', layout: 'none' }),
        ],
      },
    ],
  };
}

function loadData() {
  try {
    const parsed = JSON.parse(fs.readFileSync(DATA_FILE(), 'utf8'));
    if (!parsed || !Array.isArray(parsed.profiles)) throw new Error('formato');
    parsed.settings = parsed.settings || { autostart: false };
    parsed.profiles.forEach((p) => { p.items = (p.items || []).map((i) => newItem(i)); });
    data = parsed;
  } catch (e) {
    if (fs.existsSync(DATA_FILE())) {
      try { fs.copyFileSync(DATA_FILE(), `${DATA_FILE()}.corrupto`); } catch (_) { /* nada */ }
    }
    data = defaults();
    persist();
  }
}

function persist() {
  fs.mkdirSync(path.dirname(DATA_FILE()), { recursive: true });
  const tmp = `${DATA_FILE()}.tmp`;
  fs.writeFileSync(tmp, JSON.stringify(data, null, 2), 'utf8');
  fs.renameSync(tmp, DATA_FILE());
}

/* -------------------------------------------------------------- atajos */

function registerShortcuts() {
  globalShortcut.unregisterAll();
  const result = {};
  const seen = new Set();
  for (const p of data.profiles) {
    if (!p.shortcut) continue;
    if (seen.has(p.shortcut)) { result[p.id] = 'Atajo repetido en otro espacio.'; continue; }
    seen.add(p.shortcut);
    try {
      if (!globalShortcut.register(p.shortcut, () => runWorkspace(p.id))) result[p.id] = 'Windows no permitió usar este atajo (ya lo usa otra app).';
    } catch (e) { result[p.id] = 'Atajo no válido.'; }
  }
  return result;
}

/* ------------------------------------------------- motor de ventanas (PS) */

class Engine {
  constructor() { this.proc = null; this.ready = null; this.pending = new Map(); this.seq = 0; this.err = ''; }

  start() {
    if (this.ready) return this.ready;
    this.ready = new Promise((resolve, reject) => {
      const proc = spawn('powershell.exe',
        ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', WORKER()],
        { windowsHide: true, stdio: ['pipe', 'pipe', 'pipe'] });
      this.proc = proc; let up = false;
      proc.stdin.on('error', () => {});
      readline.createInterface({ input: proc.stdout }).on('line', (line) => {
        let m; try { m = JSON.parse(line); } catch (_) { return; }
        if (m.ready) { up = true; resolve(); return; }
        const p = this.pending.get(m.id); if (!p) return;
        this.pending.delete(m.id); clearTimeout(p.t);
        if (m.ok) p.res(m.data); else p.rej(new Error(m.error || 'Error del motor de ventanas'));
      });
      proc.stderr.on('data', (d) => { this.err = (this.err + d.toString()).slice(-2000); });
      proc.on('error', (e) => { this.reset(); reject(e); });
      proc.on('exit', () => {
        const msg = (this.err.trim().split('\n')[0]) || 'PowerShell se cerró al iniciar el motor de ventanas.';
        this.reset(); if (!up) reject(new Error(msg));
      });
    });
    this.ready.catch(() => {});
    return this.ready;
  }

  reset() {
    for (const p of this.pending.values()) { clearTimeout(p.t); p.rej(new Error('El motor de ventanas se detuvo.')); }
    this.pending.clear(); this.proc = null; this.ready = null;
  }

  async call(cmd, payload = {}, timeout = 8000) {
    await this.start();
    return new Promise((res, rej) => {
      const id = ++this.seq;
      const t = setTimeout(() => { this.pending.delete(id); rej(new Error('El motor de ventanas tardó demasiado en responder.')); }, timeout);
      this.pending.set(id, { res, rej, t });
      this.proc.stdin.write(`${JSON.stringify({ id, cmd, ...payload })}\n`);
    });
  }

  stop() { try { if (this.proc) this.proc.kill(); } catch (_) { /* nada */ } }
}
const engine = new Engine();

/* ------------------------------------------------------------ utilidades */

const expandEnv = (s) => String(s || '').replace(/%([^%]+)%/g, (m, k) => process.env[k] ?? process.env[k.toUpperCase()] ?? m);
const hasPathSep = (s) => /[\\/]/.test(s) || /^[a-zA-Z]:/.test(s);

function validateItem(item) {
  const raw = String(item.path || '').trim();
  if (!raw) return { ok: false, msg: 'Falta la ruta o comando.' };
  const p = expandEnv(raw);
  switch (item.type) {
    case 'url':
      try {
        const u = new URL(/^[a-z][a-z0-9+.-]*:/i.test(p) ? p : `https://${p}`);
        return /^https?:$/.test(u.protocol) ? { ok: true, msg: 'URL válida' } : { ok: false, msg: 'La URL debe empezar con http:// o https://' };
      } catch (_) { return { ok: false, msg: 'La URL no es válida.' }; }
    case 'uri':
      return /^[a-z][a-z0-9+.-]+:/i.test(p) && !/^[a-z]:[\\/]/i.test(p)
        ? { ok: true, msg: 'URI válida' }
        : { ok: false, msg: 'Debe tener formato esquema:..., por ejemplo steam://rungameid/252950' };
    case 'folder':
      if (!fs.existsSync(p)) return { ok: false, msg: 'La carpeta no existe.' };
      return fs.statSync(p).isDirectory() ? { ok: true, msg: 'Carpeta encontrada' } : { ok: false, msg: 'La ruta no es una carpeta.' };
    case 'app':
      if (!hasPathSep(p)) return { ok: true, msg: 'Se buscará en el PATH de Windows' };
      return fs.existsSync(p) ? { ok: true, msg: 'Archivo encontrado' } : { ok: false, msg: 'El archivo no existe.' };
    default:
      return { ok: false, msg: 'Tipo desconocido.' };
  }
}

function pickDisplay(monitor) {
  const all = screen.getAllDisplays();
  if (monitor && monitor !== 'primary') {
    const d = all.find((x) => String(x.id) === String(monitor));
    if (d) return d;
  }
  return screen.getPrimaryDisplay();
}

function layoutRect(layout, wa) {
  const hw = Math.floor(wa.width / 2); const hh = Math.floor(wa.height / 2);
  const L = wa.x; const T = wa.y;
  switch (layout) {
    case 'max': return { x: L, y: T, width: wa.width, height: wa.height };
    case 'left': return { x: L, y: T, width: hw, height: wa.height };
    case 'right': return { x: L + hw, y: T, width: wa.width - hw, height: wa.height };
    case 'tl': return { x: L, y: T, width: hw, height: hh };
    case 'tr': return { x: L + hw, y: T, width: wa.width - hw, height: hh };
    case 'bl': return { x: L, y: T + hh, width: hw, height: wa.height - hh };
    case 'br': return { x: L + hw, y: T + hh, width: wa.width - hw, height: wa.height - hh };
    default: return null;
  }
}

/* ------------------------------------------- recordar el último archivo */

// Busca en "Recientes" de Windows los archivos abiertos desde la última activación.
function captureLastFiles(profile) {
  const since = profile.lastActivated || 0;
  profile.lastActivated = Date.now();
  const rem = profile.items.filter((i) => i.enabled !== false && i.type === 'app' && i.remember && String(i.exts || '').trim());
  if (!rem.length) return {};
  const dir = path.join(process.env.APPDATA || '', 'Microsoft', 'Windows', 'Recent');
  let files = [];
  try {
    files = fs.readdirSync(dir).filter((f) => f.toLowerCase().endsWith('.lnk')).map((f) => {
      const full = path.join(dir, f);
      try { return { full, name: f, m: fs.statSync(full).mtimeMs }; } catch (_) { return null; }
    }).filter(Boolean).sort((a, b) => b.m - a.m).slice(0, 500);
  } catch (_) { return {}; }
  const found = {};
  for (const it of rem) {
    const exts = new Set(String(it.exts).split(/[\s,;.]+/).map((s) => s.toLowerCase()).filter(Boolean));
    for (const f of files) {
      if (f.m <= since) break;
      const ext = path.extname(f.name.slice(0, -4)).slice(1).toLowerCase();
      if (!exts.has(ext)) continue;
      let target = '';
      try { target = shell.readShortcutLink(f.full).target; } catch (_) { continue; }
      if (target && fs.existsSync(target)) { it.lastFile = target; found[it.id] = target; break; }
    }
  }
  return found;
}

function resolveArgs(item) {
  let a = String(item.args || '');
  let file = '';
  if (item.remember) {
    const fb = item.fallback ? expandEnv(item.fallback) : '';
    if (item.lastFile && fs.existsSync(item.lastFile)) file = item.lastFile;
    else if (fb && fs.existsSync(fb)) file = fb;
  }
  const q = file ? `"${file}"` : '';
  a = a.includes('{ultimo}') ? a.split('{ultimo}').join(q) : `${a} ${q}`;
  return { args: expandEnv(a).trim(), file };
}

/* -------------------------------------------------------------- lanzado */

const BROWSERS = {
  msedge: { exe: 'msedge', flag: '--new-window', proc: 'msedge' },
  chrome: { exe: 'chrome', flag: '--new-window', proc: 'chrome' },
  firefox: { exe: 'firefox', flag: '-new-window', proc: 'firefox' },
  brave: { exe: 'brave', flag: '--new-window', proc: 'brave' },
};
const ALIAS = { wt: 'WindowsTerminal', code: 'Code' };

let browserP = null;
function defaultBrowser() {
  if (!browserP) {
    browserP = new Promise((resolve) => {
      if (!IS_WIN) return resolve(null);
      execFile('reg', ['query', 'HKCU\\Software\\Microsoft\\Windows\\Shell\\Associations\\UrlAssociations\\https\\UserChoice', '/v', 'ProgId'],
        { windowsHide: true, encoding: 'utf8', timeout: 4000 }, (err, out) => {
          const id = err ? '' : String(out);
          if (/edge/i.test(id)) resolve('msedge'); else if (/chrome/i.test(id)) resolve('chrome');
          else if (/firefox/i.test(id)) resolve('firefox'); else if (/brave/i.test(id)) resolve('brave'); else resolve(null);
        });
    });
  }
  return browserP;
}

function spawnDetached(cmd, args, opts = {}) {
  return new Promise((resolve, reject) => {
    let child;
    try { child = spawn(cmd, args, { detached: true, stdio: 'ignore', windowsHide: false, ...opts }); } catch (e) { return reject(e); }
    child.once('error', reject);
    child.once('spawn', () => { child.unref(); resolve(); });
  });
}
// "start" resuelve nombres registrados en Windows (msedge, chrome, wt...) aunque no estén en el PATH.
const startViaCmd = (exe, argLine) => spawnDetached('cmd.exe', ['/c', `start "" ${exe} ${argLine}`.trim()],
  { windowsVerbatimArguments: true, windowsHide: true });

function splitArgs(str) {
  const out = []; const re = /"([^"]*)"|(\S+)/g; let m;
  while ((m = re.exec(str || ''))) out.push(m[1] !== undefined ? m[1] : m[2]);
  return out;
}

function procHint(p, args) {
  let base = path.basename(p, path.extname(p));
  const ps = /--processStart\s+"?([^"\s]+?)(?:\.exe)?"?(\s|$)/i.exec(args || '');
  if (base.toLowerCase() === 'update' && ps) base = ps[1];
  return ALIAS[base.toLowerCase()] || base;
}

async function launchItem(item) {
  const p = expandEnv(String(item.path).trim());
  const hint = { proc: '', cls: '', file: '' };
  switch (item.type) {
    case 'folder': {
      const err = await shell.openPath(p);
      if (err) throw new Error(err);
      hint.cls = 'CabinetWClass';
      break;
    }
    case 'url': {
      const url = new URL(/^[a-z][a-z0-9+.-]*:/i.test(p) ? p : `https://${p}`).href;
      const key = item.browser && item.browser !== 'default' ? item.browser : await defaultBrowser();
      const b = BROWSERS[key];
      if (b && IS_WIN) { await startViaCmd(b.exe, `${b.flag} "${url}"`); hint.proc = b.proc; } else await shell.openExternal(url);
      break;
    }
    case 'uri':
      await shell.openExternal(p);
      break;
    case 'app': {
      const ext = path.extname(p).toLowerCase();
      if (ext && ext !== '.exe') {
        if (ext === '.lnk') { try { hint.proc = path.basename(shell.readShortcutLink(p).target || '', '.exe'); } catch (_) { /* sin pista */ } }
        const err = await shell.openPath(p);
        if (err) throw new Error(err);
        break;
      }
      const { args, file } = resolveArgs(item);
      hint.file = file;
      hint.proc = procHint(p, args);
      if (hasPathSep(p)) {
        try { await spawnDetached(p, splitArgs(args), { cwd: path.dirname(p) }); } catch (e) {
          if (e.code === 'ENOENT') throw new Error('No se encontró el programa. Revisa la ruta.');
          if (e.code === 'EACCES' || e.code === 'EPERM') throw new Error('Permiso denegado al abrir el programa.');
          throw e;
        }
      } else {
        await startViaCmd(p, args);
      }
      break;
    }
    default: throw new Error('Tipo desconocido.');
  }
  return hint;
}

function killProcess(name) {
  return new Promise((resolve) => {
    execFile('taskkill', ['/IM', name, '/F', '/T'], { windowsHide: true, encoding: 'utf8' }, (err, out, errOut) => {
      if (!err) return resolve({ name, state: 'killed' });
      const text = `${out}${errOut}`.toLowerCase();
      if (err.code === 128 || text.includes('not found') || text.includes('no se encontr')) return resolve({ name, state: 'absent' });
      if (text.includes('denied') || text.includes('denegado')) return resolve({ name, state: 'denied' });
      resolve({ name, state: 'error' });
    });
  });
}

/* ------------------------------------------------------ activar espacio */

function send(msg) { if (win && !win.isDestroyed()) win.webContents.send('progress', msg); }

const POLL_MS = 100;
const LOOSE_MS = 4000;
const tolOk = (rect, t) => {
  const [l, tp, r, b] = rect.split(',').map(Number);
  return Math.abs(l - t.x) <= 10 && Math.abs(tp - t.y) <= 10 && Math.abs(r - (t.x + t.width)) <= 10 && Math.abs(b - (t.y + t.height)) <= 10;
};

async function runWorkspace(id) {
  const profile = data.profiles.find((p) => p.id === id);
  if (!profile) return { ok: false, error: 'Espacio no encontrado.' };
  if (run) return { ok: false, error: 'Ya hay un espacio de trabajo activándose.' };
  const ctl = { cancelled: false, skip: new Set() };
  run = ctl;

  const items = profile.items.filter((i) => i.enabled !== false);
  const kill = (profile.kill || []).map((s) => String(s).trim()).filter(Boolean)
    .map((s) => (/\.exe$/i.test(s) ? s : `${s}.exe`)).filter((s) => /^[\w .\-]+\.exe$/i.test(s));
  const timeout = Math.min(Math.max(parseInt(profile.timeout, 10) || 15, 3), 90) * 1000;

  const steps = [];
  if (kill.length) steps.push({ id: 'kill', label: `Cerrando procesos (${kill.length})` });
  items.forEach((i) => steps.push({ id: i.id, label: i.label || i.path }));
  send({ type: 'start', name: profile.name, icon: profile.icon, color: profile.color, steps });

  const warnings = []; const errors = [];
  const upd = (sid, status, detail) => send({ type: 'step', id: sid, status, detail: detail || '' });

  const states = items.map((item) => ({ item, status: 'launching', hint: null, hwnd: 0, rect: null }));
  const LIVE = ['launching', 'waiting', 'verifying'];
  const label = (st) => st.item.label || st.item.path;
  const finish = (st, status, detail) => {
    if (!LIVE.includes(st.status)) return;
    st.status = status; upd(st.item.id, status, detail);
    if (status === 'warn') warnings.push(`${label(st)}: ${detail}`);
    if (status === 'error') errors.push(`${label(st)}: ${detail}`);
  };

  try {
    if (!IS_WIN) throw new Error('El motor de ventanas solo funciona en Windows.');

    // 1) Recordar archivos usados desde la última vez
    const found = captureLastFiles(profile);
    persist();
    send({ type: 'memory', profileId: profile.id, lastActivated: profile.lastActivated, files: found });

    // 2) Cerrar procesos conflictivos (en paralelo con la preparación del motor)
    const warm = engine.start().catch((e) => { throw e; });
    if (kill.length) {
      upd('kill', 'running', 'Liberando memoria…');
      const res = await Promise.all(kill.map(killProcess));
      const killed = res.filter((r) => r.state === 'killed').map((r) => r.name);
      const denied = res.filter((r) => r.state === 'denied').map((r) => r.name);
      if (denied.length) {
        warnings.push(`Sin permiso para cerrar: ${denied.join(', ')}. Ejecuta Workspace Launcher como administrador.`);
        upd('kill', 'warn', `Acceso denegado: ${denied.join(', ')}`);
      } else upd('kill', 'done', killed.length ? `Cerrados: ${killed.join(', ')}` : 'Ninguno estaba abierto');
      if (killed.length) await sleep(400);
    }
    await warm;

    const display = pickDisplay(profile.monitor);
    const wa = screen.dipToScreenRect(null, display.workArea);
    const before = new Set((await engine.call('list')).map((w) => w.h));

    // 3) Abrir TODO a la vez
    states.forEach((st) => { st.rect = st.item.layout && st.item.layout !== 'none' ? layoutRect(st.item.layout, wa) : null; });
    const launching = Promise.all(states.map(async (st) => {
      const check = validateItem(st.item);
      if (!check.ok) { finish(st, 'error', check.msg); return; }
      upd(st.item.id, 'running', 'Abriendo…');
      try {
        st.hint = await launchItem(st.item);
        if (!LIVE.includes(st.status)) return;
        const what = st.hint.file ? ` ${path.basename(st.hint.file)}` : '';
        if (!st.rect) { finish(st, 'done', `Abierto${what}`); return; }
        st.status = 'waiting'; st.t0 = Date.now(); st.what = what;
        upd(st.item.id, 'running', `Esperando la ventana…${what ? ` (${what.trim()})` : ''}`);
      } catch (e) { finish(st, 'error', e.message); }
    }));

    // 4) Acomodar cada ventana apenas aparece
    const place = async (st, w, reused) => {
      st.hwnd = w.h; st.status = 'verifying'; st.tries = 0; st.reused = reused;
      upd(st.item.id, 'running', 'Acomodando ventana…');
      const r = st.rect;
      const err = await engine.call('place', { hwnd: w.h, x: r.x, y: r.y, w: r.width, h: r.height, max: st.item.layout === 'max' });
      if (err) { finish(st, 'warn', err); return; }
      st.next = Date.now() + 450;
    };

    while (!ctl.cancelled) {
      for (const st of states) {
        if (ctl.skip.has(st.item.id)) finish(st, 'done', 'Confirmado manualmente');
      }
      if (!states.some((s) => LIVE.includes(s.status))) break;

      const wins = await engine.call('list');
      const taken = new Set(states.map((s) => s.hwnd).filter(Boolean));
      const fresh = wins.filter((w) => !before.has(w.h) && !taken.has(w.h));
      const waiting = states.filter((s) => s.status === 'waiting');
      const hintedProcs = new Set(waiting.filter((s) => s.hint.proc).map((s) => s.hint.proc.toLowerCase()));
      const strict = (h, w) => (!h.cls || w.c === h.cls) && (!h.proc || w.p.toLowerCase() === h.proc.toLowerCase());
      const now = Date.now();

      for (const st of waiting.filter((s) => s.hint.proc || s.hint.cls)) {
        let w = fresh.find((x) => !taken.has(x.h) && strict(st.hint, x));
        if (!w && now - st.t0 > LOOSE_MS) w = fresh.find((x) => !taken.has(x.h) && (!st.hint.cls || x.c === st.hint.cls));
        if (w) { taken.add(w.h); await place(st, w, false); }
      }
      for (const st of waiting.filter((s) => !s.hint.proc && !s.hint.cls && s.status === 'waiting')) {
        const w = fresh.find((x) => !taken.has(x.h) && !hintedProcs.has(x.p.toLowerCase()));
        if (w) { taken.add(w.h); await place(st, w, false); }
      }
      for (const st of states.filter((s) => s.status === 'waiting')) {
        const limit = (st.hint.proc || st.hint.cls) ? timeout : Math.min(timeout, 10000);
        if (now - st.t0 < limit) continue;
        const ex = st.hint.proc ? wins.find((x) => !taken.has(x.h) && x.p.toLowerCase() === st.hint.proc.toLowerCase() && (!st.hint.cls || x.c === st.hint.cls)) : null;
        if (ex) { taken.add(ex.h); await place(st, ex, true); } else {
          finish(st, 'warn', 'Se abrió, pero no apareció una ventana nueva para acomodar (puede haberse abierto en una ventana existente). Usa "Ya abrió" si ya la ves.');
        }
      }

      // verificación breve: algunas apps se reposicionan al terminar de cargar
      for (const st of states.filter((s) => s.status === 'verifying' && Date.now() >= s.next)) {
        const r = st.rect;
        if (st.item.layout === 'max') { finish(st, 'done', st.reused ? 'Ventana existente maximizada' : 'Maximizada'); continue; }
        const cur = await engine.call('rect', { hwnd: st.hwnd });
        if (tolOk(cur, r)) finish(st, 'done', st.reused ? 'Ventana existente acomodada' : 'Acomodada');
        else if (st.tries >= 4) finish(st, 'warn', 'La app no respetó la posición exacta (tamaño mínimo propio).');
        else {
          st.tries += 1; st.next = Date.now() + 500;
          await engine.call('place', { hwnd: st.hwnd, x: r.x, y: r.y, w: r.width, h: r.height, max: false });
        }
      }
      await sleep(POLL_MS);
    }
    await launching;
  } catch (e) {
    errors.push(e.message);
    states.forEach((st) => finish(st, 'error', 'No se pudo completar.'));
  }

  const cancelled = ctl.cancelled;
  states.forEach((st) => { if (LIVE.includes(st.status)) { st.status = 'cancel'; upd(st.item.id, 'cancel', 'Cancelado'); } });
  run = null;
  send({ type: 'done', ok: errors.length === 0 && !cancelled, cancelled, warnings, errors });
  if ((!win || !win.isVisible()) && Notification.isSupported()) {
    new Notification({
      title: profile.name,
      body: cancelled ? 'Activación cancelada.' : (errors.length ? 'Se activó con errores. Abre la app para ver el detalle.' : 'Espacio de trabajo listo.'),
      icon: ICON,
    }).show();
  }
  return { ok: errors.length === 0, warnings, errors };
}

/* ------------------------------------------------------------ ventana/tray */

function showWindow() {
  if (!win) return createWindow();
  if (win.isMinimized()) win.restore();
  win.show(); win.focus();
  return null;
}

function createWindow() {
  win = new BrowserWindow({
    width: 1100, height: 760, minWidth: 860, minHeight: 600,
    backgroundColor: '#1c1c20', title: 'Workspace Launcher', icon: ICON,
    titleBarStyle: 'hidden',
    titleBarOverlay: { color: '#1c1c20', symbolColor: '#ececf0', height: 40 },
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true, nodeIntegration: false, sandbox: true },
  });
  win.setMenuBarVisibility(false);
  win.loadFile(path.join(__dirname, 'src', 'index.html'));
  win.on('close', (e) => { if (!quitting) { e.preventDefault(); win.hide(); } });
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
}

function createTray() {
  tray = new Tray(nativeImage.createFromPath(ICON).resize({ width: 16, height: 16 }));
  tray.setToolTip('Workspace Launcher');
  tray.rebuild = () => {
    tray.setContextMenu(Menu.buildFromTemplate([
      ...data.profiles.map((p) => ({ label: `${p.icon || ''} ${p.name}`.trim(), click: () => runWorkspace(p.id) })),
      { type: 'separator' },
      { label: 'Abrir Workspace Launcher', click: showWindow },
      { label: 'Salir', click: () => { quitting = true; app.quit(); } },
    ]));
  };
  tray.rebuild();
  tray.on('click', showWindow);
}

/* ------------------------------------------------------------------- IPC */

ipcMain.handle('state:load', () => ({
  data,
  version: app.getVersion(),
  platform: process.platform,
  dataFile: DATA_FILE(),
  displays: screen.getAllDisplays().map((d, i) => ({
    id: String(d.id), name: `Pantalla ${i + 1}${d.id === screen.getPrimaryDisplay().id ? ' (principal)' : ''}`,
    width: d.size.width, height: d.size.height,
  })),
  shortcutErrors: registerShortcuts(),
}));

ipcMain.handle('state:save', (_e, incoming) => {
  if (!incoming || !Array.isArray(incoming.profiles)) return { ok: false };
  // Los campos de memoria pertenecen al proceso principal: no se pisan con datos viejos de la interfaz.
  const oldP = new Map(data.profiles.map((p) => [p.id, p]));
  for (const p of incoming.profiles) {
    const o = oldP.get(p.id);
    p.lastActivated = o ? o.lastActivated : undefined;
    const oi = new Map(((o && o.items) || []).map((i) => [i.id, i]));
    p.items.forEach((i) => { const x = oi.get(i.id); i.lastFile = x ? x.lastFile : undefined; });
  }
  data = incoming;
  try { persist(); } catch (e) { return { ok: false, error: `No se pudo guardar: ${e.message}` }; }
  if (tray && tray.rebuild) tray.rebuild();
  return { ok: true, shortcutErrors: registerShortcuts() };
});

ipcMain.handle('dialog:pick', async (_e, type) => {
  let opts;
  if (type === 'folder') opts = { properties: ['openDirectory'] };
  else if (type === 'file') opts = { properties: ['openFile'] };
  else opts = { properties: ['openFile'], filters: [{ name: 'Programas y accesos directos', extensions: ['exe', 'lnk', 'bat', 'cmd'] }, { name: 'Todos los archivos', extensions: ['*'] }] };
  const r = await dialog.showOpenDialog(win, opts);
  return r.canceled ? null : r.filePaths[0];
});

ipcMain.handle('item:validate', (_e, item) => validateItem(item));
ipcMain.handle('item:forget', (_e, pid, iid) => {
  const p = data.profiles.find((x) => x.id === pid); const it = p && p.items.find((x) => x.id === iid);
  if (it) { delete it.lastFile; persist(); }
  return true;
});
ipcMain.handle('workspace:activate', (_e, id) => runWorkspace(id));
ipcMain.handle('workspace:skip', (_e, itemId) => { if (run) run.skip.add(itemId); return true; });
ipcMain.handle('workspace:cancel', () => { if (run) run.cancelled = true; return true; });
ipcMain.handle('app:openData', () => shell.showItemInFolder(DATA_FILE()));
ipcMain.handle('app:autostart', (_e, v) => {
  data.settings.autostart = !!v; persist();
  applyAutostart();
  return true;
});

/* ------------------------------------------------------ iniciar con Windows */

function applyAutostart() {
  if (!app.isPackaged) return; // en desarrollo no se registra electron.exe al iniciar sesión
  app.setLoginItemSettings({ openAtLogin: !!data.settings.autostart, name: LOGIN_NAME, args: ['--hidden'] });
}

// Las versiones anteriores registraban "Iniciar con Windows" como "electron.app.Electron".
// Se quita esa entrada (solo si apunta a Workspace Launcher) y se vuelve a aplicar con el nombre propio.
function migrateAutostart() {
  if (!IS_WIN || !app.isPackaged) return;
  execFile('reg', ['query', RUN_KEY, '/v', LEGACY_LOGIN_NAME], { windowsHide: true, encoding: 'utf8', timeout: 4000 }, (err, out) => {
    if (!err && /Workspace Launcher\.exe/i.test(String(out))) {
      app.setLoginItemSettings({ openAtLogin: false, name: LEGACY_LOGIN_NAME });
    }
    applyAutostart();
  });
}

/* ----------------------------------------------------------------- ciclo */

if (!app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on('second-instance', showWindow);
  if (IS_WIN) app.setAppUserModelId(APP_ID);
  app.whenReady().then(() => {
    loadData();
    migrateAutostart();
    createWindow();
    createTray();
    if (process.argv.includes('--hidden')) win.hide();
    if (IS_WIN) { engine.start().catch(() => {}); defaultBrowser(); } // precalentar para que activar sea inmediato
  });
  app.on('before-quit', () => { quitting = true; });
  app.on('will-quit', () => { globalShortcut.unregisterAll(); engine.stop(); });
  app.on('window-all-closed', () => { /* sigue en la bandeja */ });
}
