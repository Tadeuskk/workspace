'use strict';

/* ------------------------------------------------------------ constantes */
const LAYOUTS = {
  max: { label: 'Pantalla completa', r: [0, 0, 1, 1] },
  left: { label: 'Mitad izquierda', r: [0, 0, .5, 1] },
  right: { label: 'Mitad derecha', r: [.5, 0, .5, 1] },
  tl: { label: 'Superior izquierdo', r: [0, 0, .5, .5] },
  tr: { label: 'Superior derecho', r: [.5, 0, .5, .5] },
  bl: { label: 'Inferior izquierdo', r: [0, .5, .5, .5] },
  br: { label: 'Inferior derecho', r: [.5, .5, .5, .5] },
  none: { label: 'No mover', r: null },
};
const TYPES = { app: 'Aplicación (.exe / acceso directo)', folder: 'Carpeta local', url: 'URL web', uri: 'Juego / URI' };
const EXAMPLES = {
  app: [
    ['Bloc de notas', 'notepad.exe'], ['Calculadora', 'calc.exe'], ['Windows Terminal', 'wt.exe'],
    ['Google Chrome', 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe'],
    ['Microsoft Edge', 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe'],
    ['VS Code (instalación de usuario)', '%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\Code.exe'],
    ['Discord', '%LOCALAPPDATA%\\Discord\\Update.exe', '--processStart Discord.exe'],
  ],
  folder: [
    ['Documentos', '%USERPROFILE%\\Documents'], ['Descargas', '%USERPROFILE%\\Downloads'],
    ['Escritorio', '%USERPROFILE%\\Desktop'], ['Imágenes', '%USERPROFILE%\\Pictures'],
  ],
  url: [
    ['Google Classroom', 'https://classroom.google.com'], ['GitHub', 'https://github.com'],
    ['YouTube', 'https://www.youtube.com'], ['Gmail', 'https://mail.google.com'],
  ],
  uri: [
    ['Steam (abrir)', 'steam://open/main'], ['Steam: juego por ID (ej. Rocket League)', 'steam://rungameid/252950'],
    ['Spotify (abrir)', 'spotify:'], ['Spotify: lista de reproducción', 'spotify:playlist:ID_DE_LA_LISTA'],
    ['Epic Games Launcher', 'com.epicgames.launcher://apps'],
  ],
};
const HELP = {
  app: 'Ruta completa a un .exe o .lnk, o un nombre del PATH como notepad.exe. Admite variables como %USERPROFILE%.',
  folder: 'Ruta de una carpeta existente. Se abrirá en el Explorador.',
  url: 'Dirección que empieza con https://. Se abre en tu navegador predeterminado.',
  uri: 'Un enlace de protocolo, como steam://rungameid/ID o spotify:playlist:ID.',
};
const EXT_PRESETS = [['PDF', 'pdf'], ['Código', 'py,js,ts,jsx,tsx,html,css,java,c,cpp,cs,php,go,rs,json,md,sql'], ['Word', 'doc,docx'], ['Excel', 'xls,xlsx,csv'], ['Imágenes', 'png,jpg,jpeg,gif,webp']];
const BROWSER_OPTS = [['default', 'Predeterminado'], ['msedge', 'Microsoft Edge'], ['chrome', 'Google Chrome'], ['firefox', 'Firefox']];
const COLORS = ['#4cc2ff', '#7ee787', '#ff7b72', '#d2a8ff', '#f2cc60', '#ffa657', '#79c0ff', '#ff9ec7'];
const EMOJIS = ['📚', '💻', '🎮', '🎧', '🎨', '📊', '✉️', '🛠️', '🎬', '🏋️', '🧠', '🚀', '📝', '🌐', '☕', '📷'];
const TILE_COLORS = ['#4cc2ff', '#7ee787', '#ffa657', '#d2a8ff', '#f2cc60', '#ff9ec7', '#79c0ff', '#ff7b72'];

/* ---------------------------------------------------------------- estado */
const S = { data: null, version: '', view: 'grid', editId: null, displays: [], platform: '', shortcutErrors: {}, check: {}, dataFile: '' };
const $ = (s, r = document) => r.querySelector(s);
const esc = (v) => String(v ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const uid = () => Math.random().toString(36).slice(2, 10);
const prof = () => S.data.profiles.find((p) => p.id === S.editId);

let saveTimer = null;
const timers = {};
function save(now) {
  clearTimeout(saveTimer);
  const run = async () => {
    const res = await window.api.save(S.data);
    if (res && res.ok) { S.shortcutErrors = res.shortcutErrors || {}; refreshShortcutHint(); }
    else toast((res && res.error) || 'No se pudo guardar la configuración.', true);
  };
  if (now) return run();
  saveTimer = setTimeout(run, 400);
}
function toast(msg, err) {
  const el = document.createElement('div');
  el.className = `toast${err ? ' err' : ''}`; el.textContent = msg;
  $('#toasts').appendChild(el); setTimeout(() => el.remove(), 4500);
}

/* ---------------------------------------------------------- mini monitor */
function tilesHTML(items, colorFn, labels) {
  return items.map((it, i) => {
    const l = LAYOUTS[it.layout]; if (!l || !l.r) return '';
    const [x, y, w, h] = l.r; const c = colorFn(it, i);
    return `<div class="tile" style="left:${x * 100}%;top:${y * 94}%;width:${w * 100}%;height:${h * 94}%;background:${c}b8">${labels ? `<span>${i + 1}</span>` : ''}</div>`;
  }).join('');
}
const activeItems = (p) => p.items.filter((i) => i.enabled !== false);
function monHTML(p) { return `<div class="mon" aria-hidden="true">${tilesHTML(activeItems(p), () => p.color, false)}</div>`; }

/* ------------------------------------------------------------- cuadrícula */
function renderGrid() {
  const ps = S.data.profiles;
  $('#app').innerHTML = `
    <div class="head">
      <div class="grow"><h1>Espacios de trabajo</h1><p>Un clic o un atajo abre tus apps y acomoda cada ventana.</p></div>
      <label class="switch"><input type="checkbox" id="autostart" ${S.data.settings.autostart ? 'checked' : ''}> Iniciar con Windows</label>
      <button class="btn" data-act="data-folder" title="Mostrar el archivo JSON de configuración">Archivo de datos</button>
      <button class="btn primary" data-act="new">Nuevo espacio</button>
    </div>
    ${S.platform !== 'win32' ? '<div class="summary" style="margin-bottom:16px">Estás en un sistema que no es Windows: puedes editar espacios, pero el motor de ventanas solo funciona en Windows.</div>' : ''}
    <div class="grid">
      ${ps.map((p) => {
        const n = activeItems(p).length; const err = S.shortcutErrors[p.id];
        return `<div class="card" style="--accent:${p.color}">
          <button class="card-act" data-act="activate" data-id="${p.id}" aria-label="Activar ${esc(p.name)}"></button>
          <button class="btn icon card-edit" data-act="edit" data-id="${p.id}" aria-label="Editar ${esc(p.name)}" title="Editar">✎</button>
          <div class="card-top"><div class="badge">${esc(p.icon)}</div><div><h2>${esc(p.name)}</h2>
            <div class="meta">${n} ${n === 1 ? 'elemento' : 'elementos'}${(p.kill || []).length ? ` · cierra ${p.kill.length} proceso${p.kill.length > 1 ? 's' : ''}` : ''}</div></div></div>
          ${monHTML(p)}
          <div class="card-bottom">${p.shortcut ? `<span class="kbd">${esc(p.shortcut)}</span>` : '<span class="meta">Sin atajo</span>'}
            <span class="go">Activar</span></div>
          ${err ? `<div class="hint err">${esc(err)}</div>` : ''}
        </div>`;
      }).join('')}
      <button class="card new" data-act="new"><span class="plus">+</span>Crear espacio desde cero</button>
    </div>
    ${S.version ? `<div class="app-version">v${esc(S.version)}</div>` : ''}`;
  $('#autostart').onchange = (e) => { S.data.settings.autostart = e.target.checked; window.api.setAutostart(e.target.checked); };
}

/* ---------------------------------------------------------------- editor */
function layoutBtn(key, cur) {
  const l = LAYOUTS[key];
  const inner = l.r ? `<i style="left:${l.r[0] * 100}%;top:${l.r[1] * 100}%;width:${l.r[2] * 100}%;height:${l.r[3] * 100}%"></i>` : '';
  return `<button type="button" class="lay ${cur === key ? 'on' : ''}" data-act="layout" data-v="${key}" aria-pressed="${cur === key}"><span class="m">${inner}</span>${l.label}</button>`;
}
function itemHTML(it, i, p) {
  const ex = EXAMPLES[it.type];
  const canBrowse = it.type === 'app' || it.type === 'folder';
  return `<article class="item ${it.enabled === false ? 'off' : ''}" data-idx="${i}" data-iid="${it.id}">
    <div class="item-top">
      <input type="checkbox" data-field="enabled" ${it.enabled !== false ? 'checked' : ''} title="Incluir al activar" aria-label="Incluir al activar">
      <span class="num" style="background:${TILE_COLORS[i % 8]}">${i + 1}</span>
      <select data-field="type" aria-label="Tipo">${Object.entries(TYPES).map(([k, v]) => `<option value="${k}" ${it.type === k ? 'selected' : ''}>${v}</option>`).join('')}</select>
      <input type="text" class="label" data-field="label" value="${esc(it.label)}" placeholder="Nombre (opcional)" aria-label="Nombre">
      <button class="btn icon" data-act="up" title="Subir" ${i === 0 ? 'disabled' : ''}>↑</button>
      <button class="btn icon" data-act="down" title="Bajar" ${i === p.items.length - 1 ? 'disabled' : ''}>↓</button>
      <button class="btn icon danger" data-act="del-item" title="Quitar">✕</button>
    </div>
    <div class="pathrow">
      <input type="text" data-field="path" value="${esc(it.path)}" placeholder="${esc(HELP[it.type])}" spellcheck="false" aria-label="Ruta o comando">
      ${canBrowse ? '<button class="btn" data-act="browse">Examinar…</button>' : ''}
      <select data-act="example" aria-label="Ejemplos comunes"><option value="">Ejemplos…</option>${ex.map((e, k) => `<option value="${k}">${esc(e[0])}</option>`).join('')}</select>
    </div>
    <div class="status" data-status>${statusText(it)}</div>
    ${it.type === 'app' ? `<div class="args"><input type="text" data-field="args" value="${esc(it.args)}" placeholder="Argumentos opcionales, por ejemplo --new-window" aria-label="Argumentos"></div>` : ''}
    ${it.type === 'url' ? `<div class="args"><label class="inline">Navegador <select data-field="browser">${BROWSER_OPTS.map((b) => `<option value="${b[0]}" ${(it.browser || 'default') === b[0] ? 'selected' : ''}>${b[1]}</option>`).join('')}</select></label><span class="hint"> Se abre en una ventana nueva para poder acomodarla.</span></div>` : ''}
    ${it.type === 'app' ? rememberHTML(it) : ''}
    <div class="layouts" role="group" aria-label="Disposición de la ventana">${Object.keys(LAYOUTS).map((k) => layoutBtn(k, it.layout)).join('')}</div>
  </article>`;
}
function rememberHTML(it) {
  const body = it.remember ? `
    <div class="row" style="margin-top:8px">
      <div class="field"><label>Extensiones que se recuerdan</label><div class="pathrow"><input type="text" data-field="exts" value="${esc(it.exts)}" placeholder="pdf" spellcheck="false"><select data-act="exts-preset" aria-label="Tipos comunes"><option value="">Tipos comunes…</option>${EXT_PRESETS.map((e, k) => `<option value="${k}">${e[0]}</option>`).join('')}</select></div></div>
      <div class="field"><label>Archivo por defecto (si todavía no hay ninguno)</label><div class="pathrow"><input type="text" data-field="fallback" value="${esc(it.fallback)}" placeholder="Opcional" spellcheck="false"><button class="btn" data-act="browse-fallback">Examinar…</button></div></div>
    </div>
    <div class="hint">Último recordado: ${it.lastFile ? `<strong>${esc(it.lastFile)}</strong> <button class="btn" data-act="forget">Olvidar</button>` : 'ninguno todavía'}.
      Se busca entre los archivos que abriste desde la última vez que activaste este espacio y se inserta donde pongas <code>{ultimo}</code> en los argumentos. Si no hay ninguno, la app se abre sin archivo.</div>` : '';
  return `<div class="remember"><label class="switch"><input type="checkbox" data-field="remember" ${it.remember ? 'checked' : ''}> Recordar el último archivo usado en este espacio</label>${body}</div>`;
}
function statusText(it) {
  const c = S.check[it.id];
  if (!c) return HELP[it.type];
  return `<span class="${c.ok ? 'ok' : 'bad'}" style="color:inherit">${c.ok ? '✔' : '✖'} ${esc(c.msg)}</span>`;
}
function setStatus(id) {
  const el = document.querySelector(`[data-iid="${id}"] [data-status]`); if (!el) return;
  const c = S.check[id]; el.className = `status ${c ? (c.ok ? 'ok' : 'bad') : ''}`;
  const it = prof().items.find((x) => x.id === id); el.innerHTML = statusText(it);
}
async function validate(it) {
  S.check[it.id] = await window.api.validate(it); setStatus(it.id);
}

function previewHTML(p) {
  const on = activeItems(p);
  const disp = S.displays.find((d) => d.id === p.monitor) || S.displays[0];
  const ratio = disp ? disp.width / disp.height : 16 / 9;
  return `<div class="mon" style="aspect-ratio:${ratio.toFixed(3)} / 1">${tilesHTML(on, (it, i) => TILE_COLORS[p.items.indexOf(it) % 8], true)}</div>
    <ul class="legend">${on.length ? on.map((it) => { const idx = p.items.indexOf(it); return `<li><span class="num" style="background:${TILE_COLORS[idx % 8]}">${idx + 1}</span>${esc(it.label || it.path || 'Sin nombre')}<span class="meta">${LAYOUTS[it.layout].label}</span></li>`; }).join('') : '<li class="meta">Agrega elementos para verlos aquí.</li>'}</ul>`;
}
function refreshPreview() { const el = $('#preview'); if (el) el.innerHTML = previewHTML(prof()); }
function refreshShortcutHint() {
  const el = $('#sc-hint'); if (!el || S.view !== 'edit') return;
  const e = S.shortcutErrors[S.editId]; el.className = `hint${e ? ' err' : ''}`;
  el.textContent = e || 'Haz clic y pulsa la combinación. Escape o Retroceso la borran.';
}

function renderEditor() {
  const p = prof(); if (!p) { S.view = 'grid'; return render(); }
  const keep = $('.ed-main') ? $('#app').scrollTop : 0;
  $('#app').innerHTML = `<div style="--accent:${p.color}">
    <div class="head">
      <button class="btn" data-act="back">← Volver</button>
      <div class="grow"><h1>${esc(p.icon)} ${esc(p.name || 'Espacio sin nombre')}</h1></div>
      <button class="btn danger" data-act="delete">Eliminar</button>
      <button class="btn primary" data-act="activate" data-id="${p.id}">Activar ahora</button>
    </div>
    <div class="ed-body">
      <div>
        <section class="panel"><h3>General</h3>
          <div class="row">
            <div class="field" style="flex:2"><label for="f-name">Nombre</label><input id="f-name" type="text" data-pfield="name" value="${esc(p.name)}"></div>
            <div class="field"><label for="f-sc">Atajo de teclado global (opcional)</label><input id="f-sc" type="text" class="shortcut" readonly data-pfield="shortcut" value="${esc(p.shortcut)}" placeholder="Ctrl+Alt+1"><div id="sc-hint" class="hint"></div></div>
          </div>
          <div class="row" style="margin-top:12px">
            <div class="field"><label>Icono</label><div class="emojis">${EMOJIS.map((e) => `<button type="button" class="em ${p.icon === e ? 'on' : ''}" data-act="emoji" data-v="${e}">${e}</button>`).join('')}</div></div>
            <div class="field"><label>Color</label><div class="swatches">${COLORS.map((c) => `<button type="button" class="sw ${p.color === c ? 'on' : ''}" style="background:${c}" data-act="color" data-v="${c}" aria-label="Color ${c}"></button>`).join('')}</div></div>
          </div>
          <div class="row" style="margin-top:12px">
            <div class="field"><label for="f-mon">Pantalla de destino</label><select id="f-mon" data-pfield="monitor"><option value="primary">Pantalla principal</option>${S.displays.map((d) => `<option value="${d.id}" ${p.monitor === d.id ? 'selected' : ''}>${esc(d.name)} · ${d.width}×${d.height}</option>`).join('')}</select></div>
            <div class="field"><label for="f-to">Espera máxima por ventana (segundos)</label><input id="f-to" type="number" min="3" max="90" data-pfield="timeout" value="${p.timeout || 15}"></div>
          </div>
        </section>
        <section class="panel"><div class="row" style="align-items:center;margin-bottom:12px"><h3 style="margin:0;flex:1">Apps, carpetas y enlaces</h3><button class="btn primary" data-act="add-item">Agregar elemento</button></div>
          ${p.items.length ? p.items.map((it, i) => itemHTML(it, i, p)).join('') : '<div class="empty">Este espacio no abre nada todavía. Agrega el primer elemento.</div>'}
        </section>
        <section class="panel"><h3>Cerrar procesos conflictivos antes de iniciar</h3>
          <p class="sub">Un nombre por línea o separados por comas, por ejemplo chrome.exe o discord.exe. Se cierran a la fuerza y se pierde lo que no esté guardado.</p>
          <textarea data-pfield="kill" placeholder="chrome.exe&#10;discord.exe" spellcheck="false">${esc((p.kill || []).join('\n'))}</textarea>
        </section>
      </div>
      <aside class="side"><section class="panel"><h3>Vista previa en pantalla</h3><div id="preview">${previewHTML(p)}</div></section></aside>
    </div></div>`;
  $('#app').scrollTop = keep; refreshShortcutHint();
  p.items.forEach((it) => validate(it));
}

function render() { S.view === 'grid' ? renderGrid() : renderEditor(); }

/* --------------------------------------------------------------- atajos */
function accelFromEvent(e) {
  const mods = []; if (e.ctrlKey) mods.push('Ctrl'); if (e.altKey) mods.push('Alt'); if (e.shiftKey) mods.push('Shift'); if (e.metaKey) mods.push('Super');
  const c = e.code; let k = null;
  const map = { ArrowUp: 'Up', ArrowDown: 'Down', ArrowLeft: 'Left', ArrowRight: 'Right', Space: 'Space', Enter: 'Return', Home: 'Home', End: 'End', PageUp: 'PageUp', PageDown: 'PageDown', Insert: 'Insert', Delete: 'Delete', Minus: '-', Equal: '=', Comma: ',', Period: '.', Slash: '/' };
  if (/^Key[A-Z]$/.test(c)) k = c.slice(3);
  else if (/^Digit\d$/.test(c)) k = c.slice(5);
  else if (/^Numpad\d$/.test(c)) k = `num${c.slice(6)}`;
  else if (/^F\d{1,2}$/.test(c)) k = c;
  else if (map[c]) k = map[c];
  return k && mods.length ? [...mods, k].join('+') : null;
}

/* ---------------------------------------------------------------- eventos */
document.addEventListener('keydown', (e) => {
  if (!e.target.matches || !e.target.matches('input.shortcut')) return;
  if (e.key === 'Tab') return;
  e.preventDefault();
  const p = prof(); if (!p) return;
  if (e.key === 'Escape' || e.key === 'Backspace') p.shortcut = '';
  else { const a = accelFromEvent(e); if (!a) return; p.shortcut = a; }
  e.target.value = p.shortcut; save();
});

document.addEventListener('input', (e) => {
  const t = e.target; const p = prof(); if (!p || S.view !== 'edit') return;
  if (t.dataset.pfield && t.dataset.pfield !== 'shortcut') {
    const f = t.dataset.pfield;
    if (f === 'kill') p.kill = t.value.split(/[\n,;]+/).map((s) => s.trim()).filter(Boolean);
    else if (f === 'timeout') p.timeout = Math.min(90, Math.max(3, parseInt(t.value, 10) || 15));
    else p[f] = t.value;
    if (f === 'name') $('.head h1').textContent = `${p.icon} ${p.name || 'Espacio sin nombre'}`;
    if (f === 'monitor') refreshPreview();
    save(); return;
  }
  const card = t.closest('.item'); if (!card || !t.dataset.field) return;
  const it = p.items[+card.dataset.idx]; const f = t.dataset.field;
  if (f === 'enabled') { it.enabled = t.checked; card.classList.toggle('off', !t.checked); }
  else if (f === 'remember') {
    it.remember = t.checked;
    const a = String(it.args || '');
    it.args = it.remember ? (a.includes('{ultimo}') ? a : `${a} {ultimo}`.trim()) : a.split('{ultimo}').join('').trim();
    save(true); renderEditor(); return;
  }
  else if (f === 'type') { it.type = t.value; it.path = ''; it.args = ''; delete S.check[it.id]; save(true); renderEditor(); return; }
  else it[f] = t.value;
  if (f === 'path') { clearTimeout(timers[it.id]); timers[it.id] = setTimeout(() => validate(it), 350); }
  refreshPreview(); save();
});

document.addEventListener('change', (e) => {
  const t = e.target; const p = prof();
  if (t.dataset.act === 'exts-preset' && p) {
    const it = p.items[+t.closest('.item').dataset.idx]; const pr = EXT_PRESETS[+t.value];
    if (pr) { it.exts = pr[1]; save(true); renderEditor(); }
    return;
  }
  if (t.dataset.act === 'example' && p) {
    const it = p.items[+t.closest('.item').dataset.idx]; const ex = EXAMPLES[it.type][+t.value];
    if (!ex) return;
    it.path = ex[1]; it.args = ex[2] || ''; if (!it.label) it.label = ex[0].split(' (')[0].split(':')[0];
    save(true); renderEditor();
  }
});

document.addEventListener('click', async (e) => {
  const b = e.target.closest('[data-act]'); if (!b || b.tagName === 'SELECT') return;
  const a = b.dataset.act; const p = prof();
  const card = b.closest('.item'); const idx = card ? +card.dataset.idx : -1;
  switch (a) {
    case 'new': {
      const np = { id: uid(), name: 'Nuevo espacio', icon: '🚀', color: COLORS[S.data.profiles.length % COLORS.length], shortcut: '', monitor: 'primary', timeout: 15, kill: [], items: [] };
      S.data.profiles.push(np); S.editId = np.id; S.view = 'edit'; save(true); render(); break;
    }
    case 'edit': S.editId = b.dataset.id; S.view = 'edit'; render(); break;
    case 'back': S.view = 'grid'; S.editId = null; await save(true); render(); break;
    case 'delete':
      if (confirm(`¿Eliminar "${p.name}"? Esta acción no se puede deshacer.`)) {
        S.data.profiles = S.data.profiles.filter((x) => x.id !== p.id); S.view = 'grid'; await save(true); render();
      } break;
    case 'emoji': p.icon = b.dataset.v; save(true); renderEditor(); break;
    case 'color': p.color = b.dataset.v; save(true); renderEditor(); break;
    case 'add-item': p.items.push({ id: uid(), enabled: true, type: 'app', label: '', path: '', args: '', layout: 'left', browser: 'default', remember: false, exts: '', fallback: '' }); save(true); renderEditor(); break;
    case 'del-item': p.items.splice(idx, 1); save(true); renderEditor(); break;
    case 'up': if (idx > 0) { [p.items[idx - 1], p.items[idx]] = [p.items[idx], p.items[idx - 1]]; save(true); renderEditor(); } break;
    case 'down': if (idx < p.items.length - 1) { [p.items[idx + 1], p.items[idx]] = [p.items[idx], p.items[idx + 1]]; save(true); renderEditor(); } break;
    case 'layout': p.items[idx].layout = b.dataset.v; save(true); renderEditor(); break;
    case 'browse': {
      const it = p.items[idx]; const r = await window.api.pick(it.type);
      if (r) { it.path = r; if (!it.label) it.label = r.split(/[\\/]/).pop().replace(/\.[^.]+$/, ''); save(true); renderEditor(); }
      break;
    }
    case 'activate': {
      await save(true);
      const res = await window.api.activate(b.dataset.id);
      if (res && !res.ok && res.error && !res.errors) toast(res.error, true);
      break;
    }
    case 'forget': { const it = p.items[idx]; delete it.lastFile; await window.api.forget(p.id, it.id); renderEditor(); break; }
    case 'browse-fallback': {
      const it = p.items[idx]; const r = await window.api.pick('file');
      if (r) { it.fallback = r; save(true); renderEditor(); }
      break;
    }
    case 'skip': b.disabled = true; window.api.skip(b.dataset.id); break;
    case 'cancel': b.disabled = true; b.textContent = 'Cancelando…'; window.api.cancel(); break;
    case 'data-folder': window.api.openDataFolder(); break;
    default:
  }
});

/* -------------------------------------------------------- progreso en vivo */
const ICONS = { pending: '', running: '', done: '✓', warn: '!', error: '✕', cancel: '–' };
let prog = null;
window.api.onProgress((m) => {
  const ov = $('#overlay');
  if (m.type === 'memory') {
    const pr = S.data.profiles.find((x) => x.id === m.profileId);
    if (pr) { pr.lastActivated = m.lastActivated; pr.items.forEach((it) => { if (m.files[it.id]) it.lastFile = m.files[it.id]; }); }
    return;
  }
  if (m.type === 'start') {
    prog = { steps: Object.fromEntries(m.steps.map((s) => [s.id, 'pending'])), total: m.steps.length };
    ov.hidden = false;
    ov.innerHTML = `<div class="dialog" role="dialog" aria-modal="true" aria-label="Activando" style="--accent:${m.color}">
      <h2>${esc(m.icon)} ${esc(m.name)}</h2><div class="bar"><i id="pbar"></i></div>
      <ul class="steps">${m.steps.map((s) => `<li id="st-${s.id}" class="pending"><span class="ico"></span><span><span class="t">${esc(s.label)}</span><span class="d">En espera</span></span>${s.id === 'kill' ? '' : `<button class="btn skip" data-act="skip" data-id="${s.id}" title="Si ya ves abierta la ventana, deja de esperarla">Ya abrió</button>`}</li>`).join('')}</ul>
      <div id="pend"><div class="actions"><button class="btn" data-act="cancel">Cancelar</button></div></div></div>`;
  } else if (m.type === 'step' && prog) {
    const li = $(`#st-${m.id}`); if (!li) return;
    li.className = m.status; li.querySelector('.ico').textContent = ICONS[m.status] || '';
    li.querySelector('.d').textContent = m.detail || '';
    prog.steps[m.id] = m.status;
    const fin = Object.values(prog.steps).filter((s) => ['done', 'warn', 'error', 'cancel'].includes(s)).length;
    $('#pbar').style.width = `${Math.round((fin / Math.max(prog.total, 1)) * 100)}%`;
  } else if (m.type === 'done') {
    $('#pbar').style.width = '100%';
    const bad = [...m.errors.map((x) => ['Error', x]), ...m.warnings.map((x) => ['Aviso', x])];
    $('#pend').innerHTML = `${bad.length ? `<div class="summary"><strong>${m.cancelled ? 'Cancelado' : (m.errors.length ? 'Terminó con problemas' : 'Listo, con avisos')}</strong><ul>${bad.map((x) => `<li>${esc(x[1])}</li>`).join('')}</ul></div>` : `<div class="summary">${m.cancelled ? 'Activación cancelada. Lo que ya se abrió sigue abierto.' : 'Espacio de trabajo listo.'}</div>`}
      <div class="actions"><button class="btn primary" id="close-ov">Cerrar</button></div>`;
    $('#close-ov').onclick = () => { ov.hidden = true; ov.innerHTML = ''; };
    $('#close-ov').focus();
    if (!bad.length && !m.cancelled) setTimeout(() => { if (!ov.hidden && $('#close-ov')) { ov.hidden = true; ov.innerHTML = ''; } }, 2500);
  }
});

/* ---------------------------------------------------------------- inicio */
(async function init() {
  const r = await window.api.load();
  S.data = r.data; S.version = r.version; S.displays = r.displays; S.platform = r.platform; S.shortcutErrors = r.shortcutErrors; S.dataFile = r.dataFile;
  render();
})();
