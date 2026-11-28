(() => {
  'use strict';
  window.__dpStarted = true;
  const app = document.getElementById('app');
  const NS = 'http://www.w3.org/2000/svg';
  const ICONS = {
    monitor: 'M21 3H3c-1.1 0-2 .9-2 2v12c0 1.1.9 2 2 2h7v2H8v2h8v-2h-2v-2h7c1.1 0 2-.9 2-2V5c0-1.1-.9-2-2-2zm0 14H3V5h18v12z',
    gamepad: 'M21 6H3c-1.1 0-2 .9-2 2v8c0 1.1.9 2 2 2h18c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2zm-10 7H8v3H6v-3H3v-2h3V8h2v3h3v2zm4.5 2c-.83 0-1.5-.67-1.5-1.5s.67-1.5 1.5-1.5 1.5.67 1.5 1.5-.67 1.5-1.5 1.5zm4-3c-.83 0-1.5-.67-1.5-1.5S18.67 9 19.5 9s1.5.67 1.5 1.5-.67 1.5-1.5 1.5z',
    list: 'M3 13h2v-2H3v2zm0 4h2v-2H3v2zm0-8h2V7H3v2zm4 4h14v-2H7v2zm0 4h14v-2H7v2zM7 7v2h14V7H7z',
    check: 'M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z',
    expand: 'M7 14H5v5h5v-2H7v-3zm-2-4h2V7h3V5H5v5zm12 7h-3v2h5v-5h-2v3zM14 5v2h3v3h2V5h-5z',
    shrink: 'M5 16h3v3h2v-5H5v2zm3-8H5v2h5V5H8v3zm6 11h2v-3h3v-2h-5v5zm2-11V5h-2v5h5V8h-3z'
  };
  const THEME_KEYS = ['AppBackground', 'Surface', 'SurfaceRaised', 'SurfaceHover', 'Stroke', 'ControlStroke', 'TextPrimary',
    'TextSecondary', 'Accent', 'AccentDark', 'AccentSoft', 'Warning', 'Danger', 'DangerSoft', 'InputBackground', 'ScreenOffFill'];

  let strings = {};
  let languages = [];
  let pcLanguage = 'en';
  let lang = safeGet('dp.lang') || '';
  let token = safeGet('dp.token');
  let state = null;
  let offline = false;
  let busy = false;
  let timer = null;

  function safeGet(k) { try { return localStorage.getItem(k); } catch { return null; } }
  function safeSet(k, v) { try { if (v == null) localStorage.removeItem(k); else localStorage.setItem(k, v); } catch { /* özel mod */ } }

  const t = (key, ...args) => {
    let s = strings[key] ?? key;
    args.forEach((v, i) => { s = s.split('{' + i + '}').join(String(v)); });
    return s;
  };

  function h(tag, props, ...kids) {
    const e = document.createElement(tag);
    for (const [k, v] of Object.entries(props || {})) {
      if (k === 'class') e.className = v;
      else if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
      else if (v !== false && v != null) e.setAttribute(k, v === true ? '' : v);
    }
    for (const c of kids.flat()) {
      if (c == null || c === false) continue;
      e.append(c.nodeType ? c : document.createTextNode(String(c)));
    }
    return e;
  }

  function icon(name, cls) {
    const s = document.createElementNS(NS, 'svg');
    s.setAttribute('viewBox', '0 0 24 24');
    if (cls) s.setAttribute('class', cls);
    const p = document.createElementNS(NS, 'path');
    p.setAttribute('d', ICONS[name]);
    s.append(p);
    return s;
  }

  async function api(path, body, method) {
    const headers = {};
    if (token) headers.Authorization = 'Bearer ' + token;
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    return fetch(path, { method: method || (body !== undefined ? 'POST' : 'GET'), headers, cache: 'no-store',
      body: body !== undefined ? JSON.stringify(body) : undefined });
  }

  function applyTheme(colors, isDark) {
    if (!colors) return;
    const root = document.documentElement.style;
    THEME_KEYS.forEach(k => { if (colors[k]) root.setProperty('--' + k, colors[k]); });
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', colors.AppBackground || '#0B1220');
    root.colorScheme = isDark ? 'dark' : 'light';
    safeSet('dp.theme', JSON.stringify({ colors, isDark }));
  }

  function restoreTheme() {
    try { const saved = JSON.parse(safeGet('dp.theme') || 'null'); if (saved) applyTheme(saved.colors, saved.isDark); } catch { /* yoksay */ }
  }

  /* Dil seçici: seçim bu telefonda saklanır; boşsa bilgisayarın dili kullanılır. */
  function langPicker() {
    if (!languages.length) return null;
    const select = h('select', { class: 'text lang', 'aria-label': t('lang_aut') },
      languages.map(l => h('option', { value: l.code, selected: l.code === (lang || pcLanguage) }, l.name)));
    select.addEventListener('change', async () => {
      lang = select.value; safeSet('dp.lang', lang);
      await loadStrings();
      if (token) await refresh(); else renderPair(null);
    });
    return h('div', { class: 'langrow' }, h('span', { class: 'muted' }, t('lang_label')), select);
  }

  /* Tam ekran: tarayıcı çubuklarını gizler. Yüklü (standalone) uygulamada zaten tam ekrandır. */
  const root = document.documentElement;
  const canFullscreen = !!(root.requestFullscreen || root.webkitRequestFullscreen);
  const isStandalone = () => window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
  const inFullscreen = () => !!(document.fullscreenElement || document.webkitFullscreenElement);

  function setFullscreen(on) {
    try {
      if (on) {
        const p = (root.requestFullscreen || root.webkitRequestFullscreen).call(root, { navigationUI: 'hide' });
        if (p && p.then) p.then(() => safeSet('dp.fs', '1')).catch(() => { });
      } else {
        (document.exitFullscreen || document.webkitExitFullscreen).call(document);
        safeSet('dp.fs', '0');
      }
    } catch { /* desteklenmiyor */ }
  }

  // Tarayıcılar tam ekrana yalnızca bir dokunuşla (kullanıcı hareketi) izin verir; bu yüzden sayfa varsayılan olarak ilk dokunuşta
  // tam ekrana geçer. Kullanıcı düğmeyle çıkarsa tercih kaydedilir ve bir daha kendiliğinden girilmez.
  if (canFullscreen && !isStandalone() && safeGet('dp.fs') !== '0') {
    const again = () => { if (!inFullscreen()) setFullscreen(true); document.removeEventListener('pointerup', again); };
    document.addEventListener('pointerup', again);
  }
  document.addEventListener('fullscreenchange', () => { if (state && !document.querySelector('.sheet-back')) renderMain(); });

  function top(connected) {
    const fsButton = canFullscreen && !isStandalone()
      ? h('button', { class: 'iconbtn', 'aria-label': inFullscreen() ? t('m_fullscreen_exit') : t('m_fullscreen'),
          title: inFullscreen() ? t('m_fullscreen_exit') : t('m_fullscreen'), onclick: () => setFullscreen(!inFullscreen()) },
          icon(inFullscreen() ? 'shrink' : 'expand'))
      : null;
    return h('div', { class: 'top' },
      h('img', { src: '/logo.png', alt: '' }),
      h('div', { class: 'name' }, 'DisplayPilot'),
      h('span', { class: 'chip' + (connected ? '' : ' off') }, connected ? t('m_connected') : t('m_offline')),
      fsButton);
  }

  /* ---------- Eşleşme ---------- */
  function pairCode() {
    const m = /[#&]pair=([A-Za-z0-9-]{4,16})/.exec(location.hash || '');
    return m ? m[1] : null;
  }

  function defaultName() {
    const ua = navigator.userAgent || '';
    if (/iPhone/.test(ua)) return 'iPhone';
    if (/iPad/.test(ua)) return 'iPad';
    const m = /Android[^;]*;\s*([^;)]+)/.exec(ua);
    return m ? m[1].trim().slice(0, 30) : 'Phone';
  }

  function renderPair(message) {
    stopPolling();
    const code = pairCode();
    const children = [h('div', { class: 'center' }, h('img', { src: '/logo.png', alt: '' }), h('h1', {}, t('m_pair_title')))];
    if (message) children.push(h('p', { class: 'muted' }, message));
    if (!code) {
      children.push(h('p', { class: 'muted' }, t('m_pair_nocode')));
    } else {
      const input = h('input', { class: 'text', type: 'text', maxlength: '40', value: defaultName(), 'aria-label': t('m_pair_name') });
      const button = h('button', { class: 'btn primary block' }, t('m_pair_button'));
      button.addEventListener('click', async () => {
        button.disabled = true; input.disabled = true;
        button.textContent = t('m_pair_waiting');
        try {
          const r = await api('/api/pair', { code, name: input.value });
          if (r.ok) {
            const data = await r.json();
            token = data.token; safeSet('dp.token', token);
            history.replaceState(null, '', location.pathname);
            await start();
            return;
          }
          renderPair(r.status === 403 ? t('m_pair_denied') : t('m_pair_invalid'));
        } catch { renderPair(t('m_offline')); }
      });
      children.push(h('p', { class: 'muted' }, t('m_pair_help')), h('label', { class: 'muted' }, t('m_pair_name')), input, button);
    }
    children.push(langPicker());
    app.replaceChildren(h('div', {}, ...children));
  }

  /* ---------- Ana ekran ---------- */
  function sheet(title, text, confirmText, danger) {
    return new Promise(resolve => {
      const done = v => { back.remove(); resolve(v); };
      const yes = h('button', { class: 'btn ' + (danger ? 'danger' : 'primary'), onclick: () => done(true) }, confirmText);
      const no = h('button', { class: 'btn', onclick: () => done(false) }, t('cancel'));
      const back = h('div', { class: 'sheet-back', onclick: e => { if (e.target === back) done(false); } },
        h('div', { class: 'sheet', role: 'dialog', 'aria-modal': 'true' },
          h('h3', {}, title), h('p', {}, text), confirmText ? h('div', { class: 'row' }, no, yes) : h('div', { class: 'row' }, no)));
      document.body.append(back);
      yes.focus?.();
    });
  }

  function notice(title, text) {
    return new Promise(resolve => {
      const back = h('div', { class: 'sheet-back', onclick: e => { if (e.target === back) { back.remove(); resolve(); } } },
        h('div', { class: 'sheet', role: 'dialog', 'aria-modal': 'true' }, h('h3', {}, title), h('p', {}, text),
          h('button', { class: 'btn primary block', onclick: () => { back.remove(); resolve(); } }, 'OK')));
      document.body.append(back);
    });
  }

  function showBusy() {
    const el = h('div', { class: 'busy', role: 'alert' }, h('div', { class: 'box' }, h('div', { class: 'spin' }), h('div', {}, t('m_busy'))));
    document.body.append(el);
    return () => el.remove();
  }

  async function run(path, body, title) {
    if (busy) return;
    busy = true;
    const hide = showBusy();
    let result = null, failed = false;
    try {
      const r = await api(path, body);
      if (r.status === 401) { hide(); busy = false; return logoutLocal(t('m_session_expired')); }
      result = await r.json();
    } catch { failed = true; }
    hide(); busy = false;
    if (failed) { await notice(title, t('m_offline')); }
    else if (result) { await notice(result.heading || title, result.message || ''); }
    await refresh();
  }

  async function applyProfile(p) {
    if (p.isActive || (state && state.busy)) return;
    const ok = await sheet(t('m_confirm_title'), t('m_confirm_text', p.name), t('m_confirm_yes'));
    if (ok) await run('/api/apply', { profileId: p.id }, p.name);
  }

  async function recover() {
    const ok = await sheet(t('m_recover'), t('m_recover_confirm'), t('m_recover_yes'), true);
    if (ok) await run('/api/recover', {}, t('m_recover'));
  }

  async function forget() {
    const ok = await sheet(t('m_forget'), t('m_forget_confirm'), t('m_forget_yes'), true);
    if (!ok) return;
    try { await api('/api/logout', {}); } catch { /* çevrimdışı olabilir */ }
    logoutLocal();
  }

  function logoutLocal(message) {
    token = null; state = null; safeSet('dp.token', null);
    renderPair(message || null);
  }

  function modeButton(p, iconName) {
    const disabled = !!(state && state.busy);
    return h('button', { class: 'mode' + (p.isActive ? ' active' : ''), disabled, onclick: () => applyProfile(p) },
      icon(iconName),
      h('div', { class: 'body' }, h('div', { class: 't' }, p.name), p.summary ? h('div', { class: 's' }, p.summary) : null),
      p.isActive ? icon('check', 'tick') : null);
  }

  function renderMain() {
    if (!state) return;
    const s = state;
    const kind = (s.status.kind || 'Info').toLowerCase();
    const cls = kind === 'error' ? ' err' : (kind === 'warning' || kind === 'partial' || kind === 'recovery') ? ' warn' : '';
    const desktop = s.profiles.find(p => p.kind === 'desktop');
    const consoleP = s.profiles.find(p => p.kind === 'console');
    const custom = s.profiles.filter(p => p.kind === 'custom');
    const active = s.displays.filter(d => d.isActive).length;

    const parts = [top(!offline)];
    if (s.needsSetup) parts.push(h('div', { class: 'card' }, t('m_setup_needed')));
    parts.push(h('div', { class: 'card status' + cls }, h('div', { class: 'bar' }),
      h('div', {}, h('div', { class: 'h' }, s.status.heading), h('div', {}, s.status.message))));
    parts.push(h('div', { class: 'card summary' },
      h('div', {}, h('div', { class: 'k' }, t('sum_layout')), h('div', { class: 'v' }, s.layoutName)),
      h('div', {}, h('div', { class: 'k' }, t('sum_displays')), h('div', { class: 'v' }, t('sum_counts', active, s.displays.length))),
      h('div', { class: 'wide' }, h('div', { class: 'k' }, t('sum_recovery')), h('div', { class: 'v' }, s.recoveryHotkey))));

    parts.push(h('h2', {}, t('mode_heading')));
    if (desktop) parts.push(modeButton(desktop, 'monitor'));
    if (consoleP) parts.push(modeButton(consoleP, 'gamepad'));
    if (custom.length) { parts.push(h('h2', {}, t('prof_heading'))); custom.forEach(p => parts.push(modeButton(p, 'list'))); }

    parts.push(h('h2', {}, t('displays_heading')));
    parts.push(h('div', { class: 'card' }, s.displays.map((d, i) =>
      h('div', { class: 'display' },
        h('div', { class: 'num' }, String(i + 1)),
        h('div', { class: 'main' }, h('div', { class: 'm' }, d.position && d.position !== '—' ? d.name : d.model),
          h('div', { class: 'd' }, [d.connection, d.resolution].filter(Boolean).join(' · '))),
        h('div', {}, h('span', { class: 'badge' + (d.isActive ? ' on' : '') }, d.isActive ? t('state_active') : t('state_detected')),
          d.isPrimary ? h('span', { class: 'badge pri' }, t('state_primary')) : null)))));

    parts.push(h('button', { class: 'btn danger block', onclick: recover }, t('m_recover')));
    parts.push(langPicker());
    parts.push(h('div', { class: 'foot' }, h('button', { class: 'link', onclick: forget }, t('m_forget'))));
    if (!isStandalone()) {
      parts.push(h('div', { class: 'muted certhelp' }, h('a', { href: '/cert.cer', download: 'DisplayPilot-certificate.cer' }, t('m_cert_link')),
        h('div', {}, t('m_cert_help'))));
    }
    app.replaceChildren(h('div', {}, ...parts));
  }

  async function refresh() {
    if (!token) return;
    try {
      const r = await api('/api/state' + (lang ? '?lang=' + encodeURIComponent(lang) : ''));
      if (r.status === 401) return logoutLocal(t('m_session_expired'));
      if (!r.ok) throw new Error(String(r.status));
      state = await r.json();
      offline = false;
      applyTheme(state.colors, state.isDark);
      document.documentElement.lang = state.language || 'en';
    } catch { offline = true; }
    if (!document.querySelector('.sheet-back') && !busy) renderMain();
  }

  function startPolling() {
    stopPolling();
    timer = setInterval(() => { if (document.visibilityState === 'visible') refresh(); }, 3000);
  }
  function stopPolling() { if (timer) { clearInterval(timer); timer = null; } }
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible' && token) refresh(); });

  // Ağ isteği takılırsa sayfa boş kalmasın: zaman aşımı ile vazgeçilir.
  function fetchTimeout(url, ms) {
    const ctl = new AbortController();
    const id = setTimeout(() => ctl.abort(), ms || 8000);
    return fetch(url, { cache: 'no-store', signal: ctl.signal }).finally(() => clearTimeout(id));
  }

  async function loadStrings() {
    try { strings = await (await fetchTimeout('/api/strings' + (lang ? '?lang=' + encodeURIComponent(lang) : ''))).json(); } catch { strings = {}; }
    if (!languages.length) {
      try { const l = await (await fetchTimeout('/api/languages')).json(); languages = l.languages; pcLanguage = l.current; } catch { /* yoksay */ }
    }
  }

  // Beklenmedik bir hata olursa boş sayfa yerine okunabilir bir ileti ve "Yeniden dene" düğmesi gösterilir.
  function showFatal(err) {
    try {
      const msg = String((err && (err.message || err.reason && err.reason.message)) || err || 'error').slice(0, 200);
      app.replaceChildren(h('div', { class: 'center' }, h('img', { src: '/logo.png', alt: '' }), h('h1', {}, 'DisplayPilot'),
        h('p', { class: 'muted' }, msg),
        h('button', { class: 'btn primary', onclick: () => (window.__dpResetStale ? window.__dpResetStale(() => location.reload()) : location.reload()) }, 'Reload')));
    } catch { /* yoksay */ }
  }
  const stillLoading = () => !!app.querySelector('.spin');
  window.addEventListener('error', e => { if (stillLoading()) showFatal(e.error || e.message); });
  window.addEventListener('unhandledrejection', e => { if (stillLoading()) showFatal(e.reason); });

  async function start() {
    await loadStrings();
    if (!token) return renderPair(null);
    await refresh();
    if (token) { await loadStrings(); renderMain(); startPolling(); }
  }

  // Hizmet çalışanı yalnızca güvenli bağlamda (güvenilen sertifika) kaydolur; yüklenebilir uygulama için gereklidir.
  // Sayfa çizildikten sonra kaydolur; hiçbir hata ilk ekranı etkilemez.
  window.addEventListener('load', () => {
    try {
      if ('serviceWorker' in navigator && window.isSecureContext) navigator.serviceWorker.register('/sw.js').catch(() => { });
    } catch { /* yoksay */ }
  });

  restoreTheme();
  // Ağ yanıtı beklenirken bile ekran boş kalmasın.
  app.replaceChildren(h('div', { class: 'center' }, h('img', { src: '/logo.png', alt: '' }), h('div', { class: 'spin' })));
  start().catch(showFatal);
})();