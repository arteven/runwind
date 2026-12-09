// PROTOTYPE variant B — "By category: party rows". Throwaway; see SCHEMA.md and issue #10.
// Rows are kinds of thing on one shared time axis; players are colours; tracking filters, it never adds rows.
(function () {
  'use strict';

  const CLASS_COLORS = {
    'Death Knight': '#C41E3A', 'Demon Hunter': '#A330C9', Druid: '#FF7C0A', Evoker: '#33937F', Hunter: '#AAD372',
    Mage: '#3FC7EB', Monk: '#00FF98', Paladin: '#F48CBA', Priest: '#FFFFFF', Rogue: '#FFF468', Shaman: '#0070DD',
    Warlock: '#8788EE', Warrior: '#C69B6D'
  };
  const DISPEL = { Magic: '#4aa3ff', Curse: '#c06cff', Poison: '#6fd36a', Disease: '#d6a85a', Bleed: '#ff5050', Enrage: '#ff9a3c' };
  const ICON_BASE = 'https://assets.rpglogs.com/img/warcraft/abilities/';
  // Tank rotational mitigation that the Log only has as casts (no categorised buff): estimated uptime per cast.
  const ROTATIONAL = { Ironfur: 7000, 'Shield Block': 6000 };
  const GUT = 224;            // label gutter width
  const DANGER = '#ff5d5d', BOSSGREY = '#8d95a3', PLAYHEAD = '#7fdcff', SPIKE = '255,140,40';
  const DIM = 0.26;

  // State survives re-renders (switching variants and back).
  const S = { tracked: null, mode: 'dim', nd: 5, collapsed: {}, view: null, playhead: 0, hover: null };
  const memo = new WeakMap();
  const icons = new Map();
  let requestDraw = () => {};

  // ---------- helpers ----------
  function fmt(t, tenths) {
    const neg = t < 0, a = Math.abs(t);
    if (tenths) {
      const d = Math.round(a / 100), m = Math.floor(d / 600), r = d % 600;
      return (neg ? '−' : '') + m + ':' + (r / 10).toFixed(1).padStart(4, '0');
    }
    const s = Math.floor(a / 1000), m = Math.floor(s / 60);
    return (neg ? '−' : '') + m + ':' + String(s % 60).padStart(2, '0');
  }
  function fmtDur(ms) {
    if (!ms) return 'instant';
    if (ms < 60000) return (ms / 1000).toFixed(ms < 10000 ? 1 : 0) + ' s';
    return fmt(ms);
  }
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }
  function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
  function hashColor(s) { let h = 0; for (const c of String(s)) h = (h * 31 + c.charCodeAt(0)) | 0; return `hsl(${Math.abs(h) % 360},38%,36%)`; }
  function initials(name, n) { const w = String(name).replace(/[^A-Za-z ]/g, '').split(/\s+/).filter(Boolean); return (w.length > 1 ? w[0][0] + w[1][0] : (w[0] || '?').slice(0, 2)).slice(0, n).toUpperCase(); }
  function lum(hex) { const n = parseInt(hex.slice(1), 16); return (0.299 * (n >> 16) + 0.587 * ((n >> 8) & 255) + 0.114 * (n & 255)) / 255; }
  function rgba(hex, a) { const n = parseInt(hex.slice(1), 16); return `rgba(${n >> 16},${(n >> 8) & 255},${n & 255},${a})`; }
  function merge(iv) {
    iv = iv.slice().sort((a, b) => a[0] - b[0]); const out = [];
    for (const [a, b] of iv) { if (out.length && a <= out[out.length - 1][1]) out[out.length - 1][1] = Math.max(out[out.length - 1][1], b); else out.push([a, b]); }
    return out;
  }
  function overlap(iv, a, b) { let s = 0; for (const [x, y] of iv) { const lo = Math.max(x, a), hi = Math.min(y, b); if (hi > lo) s += hi - lo; } return s; }

  // ---------- data prep ----------
  function prep(d) {
    if (memo.has(d)) return memo.get(d);
    const A = d.abilities;
    const ab = id => A[id] || { name: 'Ability ' + id };
    const cat = id => (A[id] && A[id].category) || null;
    const danger = id => { const a = A[id]; return !!(a && a.keySources && a.keySources.some(s => s !== 'MDT')); };
    const players = d.players.map(p => Object.assign({}, p, { color: CLASS_COLORS[p.class] || '#bbbbbb', L: d.lanes[p.id] || {} }));
    const P = {}; players.forEach(p => { P[p.id] = p; });
    const pname = id => (id == null ? null : P[id] ? P[id].name : 'actor ' + id);
    const tank = players.find(p => p.role === 'tank'), healer = players.find(p => p.role === 'healer');
    const pulls = d.pulls.map((p, i) => Object.assign({}, p, { n: i + 1 }));
    const pullById = {}; pulls.forEach(p => { pullById[p.id] = p; });
    const combat = pulls.map(p => [p.startMs, p.endMs]);

    const enemy = [];
    for (const c of d.enemyCasts) {
      const pull = pullById[c.pullId], dg = danger(c.abilityId);
      if (!(dg || (pull && pull.kind === 'boss'))) continue;
      enemy.push({ t: c.t, dur: c.dur || 0, aid: c.abilityId, src: c.sourceName, danger: dg, interrupted: c.interrupted, pull });
    }
    enemy.sort((a, b) => a.t - b.t);
    const interrupted = d.enemyCasts.filter(c => c.interrupted);

    const R = { deaths: {}, nd: {}, personal: {}, ext: {}, heal: {}, debuff: {}, dispint: {}, casts: {}, mana: {} };
    players.forEach(p => { for (const k in R) R[k][p.id] = []; });
    let tankLines = [];
    const byT = (a, b) => a.t - b.t;

    for (const p of players) {
      const L = p.L, buffs = L.buffs || [], cds = L.cooldowns || [];
      const used = new Set();
      const ownBuff = (aid, t) => buffs.find(b => !used.has(b) && b.abilityId === aid && b.sourceId === p.id && b.t >= t - 500 && b.t <= t + 2500);
      const isTank = p === tank;
      R.deaths[p.id] = (L.deaths || []).map(x => ({ kind: 'death', t: x.t, aid: x.abilityId, pid: p.id, src: x.sourceName, raw: x }));
      R.nd[p.id] = (L.lowHealth || []).map(x => ({ kind: 'nd', t: x.t, aid: x.abilityId, pid: p.id, src: x.sourceName, raw: x }));

      const lines = new Map();
      const line = (aid, est) => { if (!lines.has(aid)) lines.set(aid, { aid, name: ab(aid).name, est: !!est, marks: [] }); return lines.get(aid); };

      // casts of categorised abilities
      for (const c of cds) {
        const k = cat(c.abilityId);
        if (k === 'personal' || k === 'healing' || k === 'raid' || k === 'external') {
          const b = ownBuff(c.abilityId, c.t); if (b) used.add(b);
          const m = { t: c.t, dur: b ? b.dur : 0, aid: c.abilityId, pid: p.id, cat: k, src: p.name, tgt: pname(c.targetId) || p.name };
          if (k === 'external') { m.casterId = p.id; m.pid = c.targetId || p.id; m.tgt = pname(m.pid); if (!b) R.ext[m.pid].push(m); }
          else if (isTank && (k === 'personal' || k === 'healing')) line(c.abilityId).marks.push(m);
          else if (k === 'personal') R.personal[p.id].push(m);
          else R.heal[p.id].push(m);
        } else if (k === 'dispel' || k === 'interrupt') {
          const m = { t: c.t, dur: 0, aid: c.abilityId, pid: p.id, cat: k, src: p.name, tgt: pname(c.targetId) };
          if (k === 'interrupt') {
            let best = null;
            for (const e of interrupted) { const dt = Math.abs(e.t - c.t); if (dt <= 2000 && (!best || dt < Math.abs(best.t - c.t))) best = e; }
            if (best) { m.tgt = best.sourceName; m.kicked = best.abilityId; }
          }
          R.dispint[p.id].push(m);
        }
      }
      // buffs without a matching cast
      for (const b of buffs) {
        if (used.has(b)) continue;
        const k = cat(b.abilityId);
        const m = { t: b.t, dur: b.dur, aid: b.abilityId, pid: p.id, cat: k, src: pname(b.sourceId), tgt: p.name };
        if (k === 'external') { m.casterId = b.sourceId; R.ext[p.id].push(m); }
        else if (b.sourceId !== p.id) continue; // raid cooldowns land on the caster's track only
        else if (isTank && (k === 'personal' || k === 'healing')) line(b.abilityId).marks.push(m);
        else if (k === 'personal') R.personal[p.id].push(m);
        else if (k === 'healing' || k === 'raid') R.heal[p.id].push(m);
      }
      // tank rotational mitigation, estimated from casts
      if (isTank) {
        const rot = [];
        for (const c of L.casts || []) {
          const nm = ab(c.abilityId).name;
          if (ROTATIONAL[nm]) rot.push({ t: c.t, aid: c.abilityId, dur: ROTATIONAL[nm] });
        }
        const groups = new Map();
        rot.forEach(r => { if (!groups.has(r.aid)) groups.set(r.aid, []); groups.get(r.aid).push(r); });
        const rotLines = [];
        for (const [aid, list] of groups) {
          const ev = []; list.forEach(r => { ev.push([r.t, 1], [r.t + r.dur, -1]); });
          ev.sort((a, b) => a[0] - b[0] || a[1] - b[1]);
          const segs = []; let n = 0, last = null;
          for (const [t, dlt] of ev) { if (n > 0 && last != null && t > last) segs.push({ t: last, dur: t - last, stacks: n, aid, pid: p.id, est: true }); n += dlt; last = t; }
          rotLines.push({ aid, name: ab(aid).name, est: true, segs, casts: list.length, marks: segs });
        }
        const order = id => { const k = cat(id); return k === 'personal' ? 0 : 1; };
        const rest = [...lines.values()].sort((a, b) => order(a.aid) - order(b.aid) || b.marks.length - a.marks.length);
        tankLines = rotLines.concat(rest);
        tankLines.forEach(l => { l.marks.sort(byT); l.iv = merge(l.marks.filter(m => m.dur > 0).map(m => [m.t, m.t + m.dur])); });
      }
      R.debuff[p.id] = (L.debuffs || []).filter(x => (A[x.abilityId] && A[x.abilityId].dispelType) || danger(x.abilityId))
        .map(x => ({ t: x.t, dur: x.dur, aid: x.abilityId, pid: p.id, src: x.sourceName, tgt: p.name, stacks: x.stacks, dispelledBy: x.dispelledBy,
          dispelType: A[x.abilityId] && A[x.abilityId].dispelType, danger: danger(x.abilityId), debuff: true }));
      R.casts[p.id] = (L.casts || []).map(c => ({ t: c.t, dur: c.dur || 0, aid: c.abilityId, pid: p.id, src: p.name, tgt: pname(c.targetId), cast: true }));
      if (p.usesMana) R.mana[p.id] = L.mana || [];
      for (const k of ['personal', 'heal', 'debuff', 'dispint', 'casts']) R[k][p.id].sort(byT);
    }
    for (const p of players) R.ext[p.id].sort(byT);

    // damage per second, per player, for the stacked party area
    const off = 30, n = Math.ceil(d.run.durationMs / 1000) + 60;
    const dmg = {}; let dmgMax = 0;
    const total = new Float32Array(n);
    for (const p of players) {
      const a = new Float32Array(n);
      for (const [t, v] of p.L.damagePerSec || []) { const i = Math.floor(t / 1000) + off; if (i >= 0 && i < n) { a[i] += v; total[i] += v; } }
      dmg[p.id] = a;
    }
    const nz = Array.from(total).filter(v => v > 0).sort((a, b) => a - b);
    dmgMax = nz.length ? nz[Math.floor(nz.length * 0.985)] : 100; // clip the few tallest seconds so the rest is readable
    const party = new Float32Array(n);
    for (const [t, v] of d.partyDamagePerSec) { const i = Math.floor(t / 1000) + off; if (i >= 0 && i < n) party[i] = v; }

    const M = { d, A, ab, cat, danger, players, P, pname, tank, healer, pulls, combat, enemy, R, tankLines, dmg, total, party, off, n,
      dmgMax: Math.ceil(Math.max(dmgMax, 100) / 50) * 50, spikes: d.spikes.map((s, i) => Object.assign({ n: i + 1 }, s)),
      extCount: players.reduce((s, p) => s + R.ext[p.id].length, 0) };
    memo.set(d, M);
    return M;
  }

  // ---------- icons ----------
  function iconImg(file) {
    if (!file) return null;
    let e = icons.get(file);
    if (!e) {
      e = { img: new Image(), st: 0 };
      e.img.onload = () => { e.st = 1; requestDraw(); };
      e.img.onerror = () => { e.st = -1; };
      e.img.src = ICON_BASE + file;
      icons.set(file, e);
    }
    return e.st === 1 ? e.img : null;
  }
  function drawIcon(ctx, a, x, y, s) {
    const img = iconImg(a.icon);
    if (img) { ctx.drawImage(img, x, y, s, s); return; }
    ctx.fillStyle = hashColor(a.name); ctx.fillRect(x, y, s, s);
    ctx.fillStyle = '#fff'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    ctx.font = `600 ${Math.max(6, Math.floor(s * 0.52))}px system-ui,sans-serif`;
    ctx.fillText(initials(a.name, s >= 13 ? 2 : 1), x + s / 2, y + s / 2 + 0.5);
    ctx.textAlign = 'left';
  }
  function iconHtml(a) {
    const fb = `<span class="vB-ic" style="background:${hashColor(a.name)}">${esc(initials(a.name, 2))}</span>`;
    if (!a.icon) return fb;
    return `<span class="vB-icw">${fb}<img class="vB-ic" src="${ICON_BASE + esc(a.icon)}" onerror="this.remove()"></span>`;
  }

  // ---------- CSS ----------
  function ensureStyle() {
    if (document.getElementById('vB-style')) return;
    const st = el('style'); st.id = 'vB-style';
    st.textContent = `
.vB { position:absolute; inset:0; display:flex; flex-direction:column; background:#14161a; color:#d8dce3; font:12px/1.3 system-ui,-apple-system,"Segoe UI",Ubuntu,sans-serif; user-select:none; }
.vB .vB-head { flex:none; padding:6px 10px 5px; border-bottom:1px solid #262a31; display:flex; flex-direction:column; gap:5px; background:#181b20; }
.vB .vB-line { display:flex; align-items:center; gap:6px 16px; flex-wrap:wrap; }
.vB .vB-grp { display:inline-flex; align-items:center; gap:5px; }
.vB .vB-title { font-weight:650; font-size:13px; color:#eef1f5; }
.vB .vB-muted { color:#8b93a1; }
.vB .vB-chip { display:inline-flex; align-items:center; gap:5px; padding:1px 8px 1px 4px; border-radius:999px; border:1px solid #353b45; cursor:pointer; color:#8b93a1; }
.vB .vB-chip:hover { border-color:#5a6270; }
.vB .vB-chip.on { color:#f2f4f7; }
.vB .vB-chip .vB-role { font-size:10px; color:#8b93a1; }
.vB .vB-sw { width:10px; height:10px; border-radius:2px; display:inline-block; flex:none; }
.vB .vB-chip:not(.on) .vB-sw { opacity:.35; }
.vB .vB-seg { display:inline-flex; border:1px solid #353b45; border-radius:6px; overflow:hidden; }
.vB .vB-seg button, .vB .vB-btn { all:unset; padding:1px 8px; cursor:pointer; color:#aeb5c0; }
.vB .vB-seg button + button { border-left:1px solid #353b45; }
.vB .vB-seg button.on { background:#2f3b4d; color:#fff; }
.vB .vB-btn { border:1px solid #353b45; border-radius:6px; }
.vB .vB-btn:hover, .vB .vB-seg button:hover { background:#252b35; }
.vB select { background:#1d2128; color:#d8dce3; border:1px solid #353b45; border-radius:6px; font:inherit; padding:1px 4px; max-width:170px; }
.vB .vB-ph { color:${PLAYHEAD}; font-variant-numeric:tabular-nums; font-weight:600; }
.vB .vB-num { font-variant-numeric:tabular-nums; }
.vB .vB-axis { position:relative; height:20px; flex:none; border-bottom:1px solid #262a31; background:#16191d; }
.vB .vB-axis .vB-axl { position:absolute; left:8px; top:3px; font-size:10px; color:#6f7785; }
.vB .vB-axis canvas { position:absolute; top:0; left:${GUT}px; cursor:pointer; }
.vB .vB-board { position:relative; flex:1; overflow-y:auto; overflow-x:hidden; }
.vB .vB-inner { position:relative; }
.vB .vB-gut { position:absolute; left:0; top:0; width:${GUT}px; }
.vB .vB-rt { position:absolute; left:6px; width:104px; font-weight:600; font-size:11px; line-height:13px; color:#c9cfd8; cursor:pointer; }
.vB .vB-rt.col { width:${GUT - 12}px; white-space:nowrap; color:#7d8592; font-weight:500; }
.vB .vB-rt:hover { color:#fff; }
.vB .vB-car { display:inline-block; width:10px; color:#6c7480; font-size:9px; }
.vB .vB-tl { position:absolute; right:6px; width:${GUT - 116}px; display:flex; align-items:center; justify-content:flex-end; gap:4px; white-space:nowrap; overflow:hidden; color:#aeb5c0; font-size:10px; }
.vB .vB-tl.p { cursor:pointer; }
.vB .vB-tl.p:hover { color:#fff; }
.vB .vB-tl.dim { color:#666e7a; }
.vB .vB-tl.dim .vB-sw { opacity:.35; }
.vB .vB-tl .vB-sw { width:8px; height:8px; }
.vB .vB-tl .vB-nm { overflow:hidden; text-overflow:ellipsis; min-width:0; }
.vB .vB-up { color:#eef1f5; font-variant-numeric:tabular-nums; min-width:26px; text-align:right; }
.vB canvas.vB-cv { position:absolute; top:0; left:${GUT}px; cursor:crosshair; }
.vB .vB-legend { flex:none; padding:3px 10px 4px; border-top:1px solid #262a31; display:flex; flex-wrap:wrap; gap:2px 12px; font-size:10.5px; color:#9aa2af; background:#181b20; }
.vB .vB-legend span.k { display:inline-flex; align-items:center; gap:5px; }
.vB .vB-lg { display:inline-block; width:14px; height:8px; border-radius:1px; }
.vB .vB-tip { position:absolute; pointer-events:none; z-index:10; background:rgba(12,14,17,.96); border:1px solid #3a404a; border-radius:6px; padding:7px 9px; max-width:360px; font-size:12px; box-shadow:0 6px 20px rgba(0,0,0,.55); display:none; }
.vB .vB-tip .vB-th { display:flex; align-items:center; gap:7px; font-weight:650; color:#f2f4f7; margin-bottom:3px; }
.vB .vB-tip .vB-tag { font-weight:500; font-size:10px; color:#8b93a1; border:1px solid #3a404a; border-radius:4px; padding:0 4px; }
.vB .vB-tip .vB-tr { color:#c9cfd8; }
.vB .vB-tip .vB-tx { color:#8b93a1; font-size:11px; }
.vB .vB-icw { position:relative; width:18px; height:18px; flex:none; }
.vB .vB-icw .vB-ic { position:absolute; left:0; top:0; }
.vB .vB-ic { width:18px; height:18px; border-radius:3px; display:inline-flex; align-items:center; justify-content:center; font-size:9px; font-weight:700; color:#fff; flex:none; }
`;
    document.head.appendChild(st);
  }

  // ---------- render ----------
  function render(root, data) {
    if (window.__vB_cleanup) { try { window.__vB_cleanup(); } catch (e) { /* ignore */ } }
    ensureStyle();
    const M = prep(data);
    const runEnd = data.run.durationMs;
    const DOM0 = -12000, DOM1 = runEnd + 8000;
    if (!S.tracked) S.tracked = new Set([M.healer ? M.healer.id : M.players[0].id]);
    if (!S.view) S.view = [-5000, runEnd + 5000];

    // debug params (screenshots only): spike=N track=Name,Name mode=hide nd=20 view=a-b(seconds) collapse=id,id tip=x,y
    const hp = new URLSearchParams(location.hash.slice(1));
    if (hp.get('track')) S.tracked = new Set(hp.get('track').split(',').map(n => (M.players.find(p => p.name === n) || {}).id).filter(Boolean));
    if (hp.get('mode')) S.mode = hp.get('mode');
    if (hp.get('nd')) S.nd = +hp.get('nd');
    if (hp.get('collapse')) hp.get('collapse').split(',').forEach(id => { S.collapsed[id] = true; });
    if (hp.get('view')) { const [a, b] = hp.get('view').split('-').map(Number); S.view = [a * 1000, b * 1000]; }
    if (hp.get('spike')) { const s = M.spikes[+hp.get('spike') - 1]; if (s) jumpToSpike(s, true); }

    const listeners = [];
    const on = (t, ev, fn, opt) => { t.addEventListener(ev, fn, opt); listeners.push([t, ev, fn, opt]); };

    const wrap = el('div', 'vB'); root.appendChild(wrap);
    const head = el('div', 'vB-head'); wrap.appendChild(head);
    const axis = el('div', 'vB-axis'); wrap.appendChild(axis);
    const viewEl = el('div', 'vB-axl vB-num'); axis.appendChild(viewEl); viewEl.title = 'Visible range, m:ss from Key start';
    const axCv = el('canvas'); axis.appendChild(axCv);
    const board = el('div', 'vB-board'); wrap.appendChild(board);
    const inner = el('div', 'vB-inner'); board.appendChild(inner);
    const gut = el('div', 'vB-gut'); inner.appendChild(gut);
    const cv = el('canvas', 'vB-cv'); inner.appendChild(cv);
    const legend = el('div', 'vB-legend'); wrap.appendChild(legend);
    const tip = el('div', 'vB-tip'); wrap.appendChild(tip);

    let rows = [], W = 600, H = 100, hits = [], dpr = window.devicePixelRatio || 1;
    let phEl, spikeEl, pullSel;
    const isTracked = pid => S.tracked.has(pid);
    const shown = p => S.mode === 'dim' || isTracked(p.id);
    const X = t => (t - S.view[0]) / (S.view[1] - S.view[0]) * W;
    const T = x => S.view[0] + x / W * (S.view[1] - S.view[0]);

    function setView(a, b) {
      let span = Math.min(Math.max(b - a, 5000), DOM1 - DOM0);
      if (a < DOM0) a = DOM0; if (a + span > DOM1) a = DOM1 - span;
      S.view = [a, a + span];
    }
    function zoomAt(f, tc) {
      const [a, b] = S.view, span = b - a, ns = Math.min(Math.max(span * f, 5000), DOM1 - DOM0);
      setView(tc - (tc - a) * ns / span, tc - (tc - a) * ns / span + ns);
    }
    function jumpToSpike(s, noDraw) {
      const mid = (s.startMs + s.endMs) / 2, span = Math.max(60000, (s.endMs - s.startMs) * 4);
      S.view = [mid - span / 2, mid + span / 2];
      S.playhead = s.startMs;
      if (!noDraw) draw();
    }
    function spikeStep(dir) {
      const ph = S.playhead;
      const s = dir > 0 ? M.spikes.find(x => x.startMs > ph + 50) : [...M.spikes].reverse().find(x => x.startMs < ph - 50);
      if (s) jumpToSpike(s);
    }

    // ---------- header ----------
    function buildHeader() {
      head.replaceChildren();
      const l1 = el('div', 'vB-line'), l2 = el('div', 'vB-line');
      head.append(l1, l2);
      const r = data.run;
      const t = el('span', 'vB-title', `${r.title}`);
      const meta = el('span', 'vB-muted', ` · ${fmt(r.durationMs)} · ${r.timed ? 'timed' : 'depleted'} · ${M.pulls.length} Pulls`);
      const g0 = el('span', 'vB-grp'); g0.append(t, meta); l1.appendChild(g0);

      const g1 = el('span', 'vB-grp'); g1.appendChild(el('span', 'vB-muted', 'Tracked players'));
      for (const p of M.players) {
        const c = el('span', 'vB-chip' + (isTracked(p.id) ? ' on' : ''));
        c.title = (isTracked(p.id) ? 'Untrack ' : 'Track ') + p.name + ` (${p.spec} ${p.class})`;
        const sw = el('span', 'vB-sw'); sw.style.background = p.color;
        c.append(sw, el('span', null, p.name), el('span', 'vB-role', p.role === 'tank' ? 'tank' : p.role === 'healer' ? 'healer' : 'dps'));
        if (isTracked(p.id)) { c.style.borderColor = p.color; c.style.background = rgba(p.color, 0.16); }
        c.onclick = () => toggleTrack(p.id);
        g1.appendChild(c);
      }
      l1.appendChild(g1);

      const g2 = el('span', 'vB-grp'); g2.appendChild(el('span', 'vB-muted', 'Untracked'));
      g2.appendChild(seg([['dim', 'Dim'], ['hide', 'Hide']], S.mode, v => { S.mode = v; relayout(); }));
      l2.appendChild(g2);
      const g3 = el('span', 'vB-grp'); g3.appendChild(el('span', 'vB-muted', 'Near-death ≤'));
      g3.appendChild(seg([[5, '5%'], [10, '10%'], [20, '20%']], S.nd, v => { S.nd = v; relayout(); }));
      l2.appendChild(g3);

      const g4 = el('span', 'vB-grp'); g4.appendChild(el('span', 'vB-muted', 'Zoom'));
      g4.appendChild(btn('−', 'Zoom out (−)', () => { zoomAt(1.6, (S.view[0] + S.view[1]) / 2); draw(); }));
      g4.appendChild(btn('+', 'Zoom in (+)', () => { zoomAt(1 / 1.6, (S.view[0] + S.view[1]) / 2); draw(); }));
      g4.appendChild(btn('Whole Run', 'Fit the whole Run (0)', () => { S.view = [-5000, runEnd + 5000]; draw(); }));
      pullSel = el('select'); pullSel.title = 'Zoom to a Pull (or double-click a Pull)';
      pullSel.appendChild(new Option('Zoom to Pull…', ''));
      M.pulls.forEach(p => pullSel.appendChild(new Option(`${p.n}. ${p.kind === 'boss' ? 'BOSS ' : ''}${p.name}`, p.id)));
      pullSel.onchange = () => { const p = M.pulls.find(x => String(x.id) === pullSel.value); if (p) zoomPull(p); };
      g4.appendChild(pullSel);
      l2.appendChild(g4);

      const g5 = el('span', 'vB-grp');
      g5.appendChild(btn('◀ Spike', 'Previous Spike ( [ )', () => spikeStep(-1)));
      spikeEl = el('span', 'vB-num vB-muted'); g5.appendChild(spikeEl);
      g5.appendChild(btn('Spike ▶', 'Next Spike ( ] )', () => spikeStep(1)));
      l2.appendChild(g5);

      const g6 = el('span', 'vB-grp');
      g6.appendChild(el('span', 'vB-muted', 'Playhead')); g6.title = 'Stands in for seeking the Footage. Click anywhere on the timeline (or a mark) to move it.';
      phEl = el('span', 'vB-ph'); g6.appendChild(phEl);
      l2.appendChild(g6);

      head.title = 'Wheel: zoom · Shift+wheel or drag: pan · click: move playhead · [ / ]: previous/next Spike · + / − / 0: zoom';
    }
    function seg(opts, cur, fn) {
      const s = el('span', 'vB-seg');
      for (const [v, label] of opts) { const b = el('button', String(v) === String(cur) ? 'on' : '', label); b.onclick = () => fn(v); s.appendChild(b); }
      return s;
    }
    function btn(label, title, fn) { const b = el('button', 'vB-btn', label); b.title = title; b.onclick = fn; return b; }
    function toggleTrack(pid) { if (S.tracked.has(pid)) S.tracked.delete(pid); else S.tracked.add(pid); relayout(); }
    function zoomPull(p) { const pad = (p.endMs - p.startMs) * 0.04 + 2000; setView(p.startMs - pad, p.endMs + pad); draw(); }

    // ---------- legend ----------
    function buildLegend() {
      const items = [
        ['<span class="vB-lg" style="background:#c9cfd8"></span>', 'uptime'],
        ['<span class="vB-lg" style="width:2px;background:#c9cfd8"></span>', 'instant cast'],
        ['<span class="vB-lg" style="background:repeating-linear-gradient(135deg,#c9cfd8 0 2px,rgba(201,207,216,.3) 2px 5px)"></span>', 'debuff'],
        ['<span class="vB-lg" style="height:3px;background:linear-gradient(90deg,' + DISPEL.Magic + ' 0 25%,' + DISPEL.Curse + ' 25% 50%,' + DISPEL.Poison + ' 50% 75%,' + DISPEL.Bleed + ' 75%)"></span>', 'dispellable'],
        ['<b style="color:#c9cfd8">◆</b>', 'dispel'], ['<b style="color:#c9cfd8">▲</b>', 'interrupt'],
        ['<b style="color:#ff6b6b">✕</b>', 'death'], ['<b style="color:#c9cfd8">▼</b>', 'Near-death'],
        [`<span class="vB-lg" style="background:${DANGER}"></span>`, 'dangerous Enemy ability'],
        [`<span class="vB-lg" style="background:${BOSSGREY}"></span>`, 'other boss ability'],
        [`<span class="vB-lg" style="border:1px solid ${DANGER};background:none;box-sizing:border-box"></span>`, 'interrupted'],
        [`<span class="vB-lg" style="background:rgba(${SPIKE},.45)"></span>`, 'Spike'],
        ['<b>*</b>', 'estimated'],
        ['', M.extCount ? `Externals: ${M.extCount}` : 'Externals: none in this Run']
      ];
      legend.innerHTML = items.map(([sw, t]) => `<span class="k">${sw}${esc(t)}</span>`).join('');
    }

    // ---------- rows ----------
    const measureCtx = document.createElement('canvas').getContext('2d');
    function titleLines(s) { measureCtx.font = '600 11px system-ui,sans-serif'; return measureCtx.measureText(s).width + 12 > 104 ? 2 : 1; }
    function buildRows() {
      const out = [];
      const add = (id, title, tracks, empty, hint) => out.push({ id, title, tracks, empty, hint });
      const ps = M.players.filter(shown);
      add('pulls', 'Pulls', [{ kind: 'pulls', h: 20 }], null, 'Boss and trash Pulls. Double-click a Pull to zoom to it.');
      add('enemy', 'Enemy abilities', [{ kind: 'enemy', h: 43 }], null, 'Every Enemy ability on boss Pulls; only dangerous ones (listed by LittleWigs, DBM or the Encounter Journal, not just MDT) on trash.');
      add('damage', 'Party damage', [{ kind: 'damage', h: 46 }], null, 'Damage taken per second, as % of each player\'s max HP, stacked by player. Spikes shaded.');
      add('deaths', 'Deaths & Near-deaths', ps.map(p => ({ kind: 'deaths', pid: p.id, h: 13,
        marks: M.R.deaths[p.id].concat(M.R.nd[p.id].filter(x => x.raw.minHpPct <= S.nd)).sort((a, b) => a.t - b.t) })).filter(t => t.marks.length),
        `No deaths or Near-deaths ≤ ${S.nd}% for the shown players`);
      const pt = [];
      if (M.tank && shown(M.tank) && M.tankLines.length) {
        pt.push({ kind: 'sub', pid: M.tank.id, h: 11, label: `${M.tank.name} (tank)`, text: 'tank mitigation · uptime % = in combat, within the view' });
        M.tankLines.forEach(l => pt.push({ kind: 'tankline', pid: M.tank.id, h: 10, line: l }));
        if (ps.some(p => p !== M.tank && M.R.personal[p.id].length)) pt.push({ kind: 'gap', h: 3 });
      }
      ps.filter(p => p !== M.tank && M.R.personal[p.id].length).forEach(p => pt.push({ kind: 'bars', pid: p.id, h: 11, marks: M.R.personal[p.id] }));
      add('personal', 'Personal defensives', pt, 'No personal defensives for the shown players', 'Personal defensive buffs with uptime. The tank gets a mitigation sub-track with one line per ability and its uptime.');
      add('ext', 'Externals', ps.filter(p => M.R.ext[p.id].length).map(p => ({ kind: 'bars', pid: p.id, h: 11, marks: M.R.ext[p.id], ext: true })),
        M.extCount ? 'No externals on the shown players'
          : 'No externals were cast in this Run. One would show here on its target\'s sub-track, filled in the caster\'s colour (given and received).',
        'External defensives, on the target\'s sub-track, in the caster\'s colour.');
      add('heal', 'Healing & raid cooldowns', ps.filter(p => M.R.heal[p.id].length).map(p => ({ kind: 'bars', pid: p.id, h: 11, marks: M.R.heal[p.id] })),
        'No healing or raid cooldowns for the shown players');
      add('debuff', 'Debuffs', ps.filter(p => M.R.debuff[p.id].length).map(p => ({ kind: 'bars', pid: p.id, h: 11, marks: M.R.debuff[p.id], hatch: true })),
        'No dispellable or dangerous debuffs on the shown players', 'Debuffs that are dispellable, or come from a dangerous Enemy ability, on the player who had them.');
      add('dispint', 'Dispels & interrupts', ps.filter(p => M.R.dispint[p.id].length).map(p => ({ kind: 'bars', pid: p.id, h: 11, marks: M.R.dispint[p.id], marker: true })),
        'No dispels or interrupts for the shown players', '◆ dispel, ▲ interrupt.');
      const cp = M.players.filter(p => (isTracked(p.id) || p === M.healer) && shown(p) && M.R.casts[p.id].length);
      add('casts', cp.length > 1 || (cp[0] && cp[0] !== M.healer) ? 'Casts' : 'Healer casts', cp.map(p => ({ kind: 'casts', pid: p.id, h: 17, marks: M.R.casts[p.id] })),
        'Track the healer to see their casts', 'Everything the healer pressed, plus any other tracked player.');
      add('mana', 'Mana', ps.filter(p => p.usesMana && M.R.mana[p.id].length).map(p => ({ kind: 'mana', pid: p.id, h: 26, pts: M.R.mana[p.id] })),
        'No mana users shown');

      let y = 0;
      for (const r of out) {
        r.collapsed = !!S.collapsed[r.id];
        r.y = y;
        if (r.collapsed) { r.h = 17; y += r.h; continue; }
        const minH = titleLines(r.title) * 13 + 7;
        let ty = y + 3;
        if (!r.tracks.length) r.tracks = [{ kind: 'empty', h: 14, text: r.empty }];
        for (const t of r.tracks) { t.y = ty; ty += t.h + 1; }
        r.h = Math.max(minH, ty - y + 3);
        y += r.h;
      }
      return { rows: out, H: y };
    }

    function relayout() {
      buildHeader();
      const L = buildRows(); rows = L.rows; H = L.H;
      inner.style.height = H + 'px';
      gut.replaceChildren();
      for (const r of rows) {
        const t = el('div', 'vB-rt' + (r.collapsed ? ' col' : ''));
        t.style.top = (r.y + (r.collapsed ? 2 : 3)) + 'px';
        t.innerHTML = `<span class="vB-car">${r.collapsed ? '▶' : '▼'}</span>${esc(r.title)}`;
        t.title = (r.collapsed ? 'Expand' : 'Collapse') + ' this row' + (r.hint ? '\n' + r.hint : '');
        t.onclick = () => { S.collapsed[r.id] = !S.collapsed[r.id]; relayout(); };
        gut.appendChild(t);
        if (r.collapsed) continue;
        for (const tr of r.tracks) {
          if (tr.kind === 'damage') {
            const lb = el('div', 'vB-tl'); lb.style.top = (tr.y + tr.h - 12) + 'px'; lb.style.height = '12px'; lb.style.color = '#6f7785';
            lb.textContent = `scale 0–${M.dmgMax}%`; lb.title = '% of max HP, summed over the party; the few tallest seconds are clipped (white tick)';
            gut.appendChild(lb); continue;
          }
          if (tr.kind === 'pulls' || tr.kind === 'enemy' || tr.kind === 'empty') continue;
          const p = tr.pid != null ? M.P[tr.pid] : null;
          const lb = el('div', 'vB-tl');
          lb.style.top = tr.y + 'px'; lb.style.height = tr.h + 'px';
          lb.style.fontSize = Math.min(10, tr.h) + 'px';
          if (tr.kind === 'gap') continue;
          if (tr.kind === 'sub') {
            lb.classList.add('p'); if (!isTracked(tr.pid)) lb.classList.add('dim');
            const sw = el('span', 'vB-sw'); sw.style.background = M.P[tr.pid].color;
            lb.append(el('span', 'vB-nm', tr.label), sw); lb.onclick = () => toggleTrack(tr.pid); gut.appendChild(lb); continue;
          }
          if (tr.kind === 'tankline') {
            lb.appendChild(el('span', 'vB-nm', tr.line.name + (tr.line.est ? '*' : '')));
            tr.upEl = el('span', 'vB-up'); lb.appendChild(tr.upEl);
            lb.title = tr.line.est ? `${tr.line.name}: no buff in the Log, estimated as ${ROTATIONAL[tr.line.name] / 1000} s per cast (${tr.line.casts} casts)` : tr.line.name;
            if (!isTracked(tr.pid)) lb.classList.add('dim');
            gut.appendChild(lb); continue;
          }
          if (p) {
            lb.classList.add('p');
            if (!isTracked(p.id)) lb.classList.add('dim');
            const sw = el('span', 'vB-sw'); sw.style.background = p.color;
            lb.append(el('span', null, tr.kind === 'mana' ? p.name + ' mana' : p.name), sw);
            lb.title = (isTracked(p.id) ? 'Untrack ' : 'Track ') + p.name;
            lb.onclick = () => toggleTrack(p.id);
          }
          gut.appendChild(lb);
        }
      }
      resize();
    }

    function resize() {
      dpr = window.devicePixelRatio || 1;
      W = Math.max(200, board.clientWidth - GUT);
      cv.width = Math.round(W * dpr); cv.height = Math.round(H * dpr);
      cv.style.width = W + 'px'; cv.style.height = H + 'px';
      axCv.width = Math.round(W * dpr); axCv.height = Math.round(20 * dpr);
      axCv.style.width = W + 'px'; axCv.style.height = '20px';
      draw();
    }

    // ---------- drawing ----------
    let hatchCache = new Map();
    function hatch(ctx, color) {
      if (hatchCache.has(color)) return hatchCache.get(color);
      const c = document.createElement('canvas'); c.width = c.height = 6;
      const g = c.getContext('2d');
      g.fillStyle = rgba(color, 0.3); g.fillRect(0, 0, 6, 6);
      g.strokeStyle = color; g.lineWidth = 1.7; g.beginPath();
      g.moveTo(0, 6); g.lineTo(6, 0); g.moveTo(-1, 1); g.lineTo(1, -1); g.moveTo(5, 7); g.lineTo(7, 5); g.stroke();
      const p = ctx.createPattern(c, 'repeat'); hatchCache.set(color, p); return p;
    }
    function fitText(ctx, s, w) {
      if (w < 8) return '';
      if (ctx.measureText(s).width <= w) return s;
      let lo = 0, hi = s.length;
      while (lo < hi) { const m = (lo + hi + 1) >> 1; if (ctx.measureText(s.slice(0, m) + '…').width <= w) lo = m; else hi = m - 1; }
      return lo ? s.slice(0, lo) + '…' : '';
    }
    function hit(x0, y0, x1, y1, tipf, seek, extra) {
      if (x1 - x0 < 5) { const c = (x0 + x1) / 2; x0 = c - 2.5; x1 = c + 2.5; }
      hits.push(Object.assign({ x0, y0, x1, y1, tip: tipf, seek }, extra || {}));
    }
    const pxPerSec = () => W / (S.view[1] - S.view[0]) * 1000;

    function draw() {
      hits = [];
      const ctx = cv.getContext('2d');
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, W, H);
      const [v0, v1] = S.view;
      // row backgrounds
      rows.forEach((r, i) => { ctx.fillStyle = i % 2 ? '#171a1f' : '#15171b'; ctx.fillRect(0, r.y, W, r.h); ctx.fillStyle = '#23272e'; ctx.fillRect(0, r.y + r.h - 1, W, 1); });
      // out of combat: darken gaps
      ctx.fillStyle = 'rgba(0,0,0,0.22)';
      let prev = DOM0;
      for (const p of M.pulls) { const a = X(prev), b = X(p.startMs); if (b > a) ctx.fillRect(a, 0, b - a, H); prev = p.endMs; }
      ctx.fillRect(X(prev), 0, W - X(prev) + 1, H);
      // grid
      const step = tickStep();
      ctx.fillStyle = 'rgba(255,255,255,0.035)';
      for (let t = Math.ceil(v0 / step) * step; t <= v1; t += step) ctx.fillRect(Math.round(X(t)), 0, 1, H);
      // spikes across everything
      const phSpike = M.spikes.find(s => S.playhead >= s.startMs && S.playhead <= s.endMs);
      for (const s of M.spikes) {
        const a = X(s.startMs), b = X(s.endMs); if (b < 0 || a > W) continue;
        ctx.fillStyle = `rgba(${SPIKE},${s === phSpike ? 0.11 : 0.06})`; ctx.fillRect(a, 0, Math.max(2, b - a), H);
      }
      for (const r of rows) {
        if (r.collapsed) continue;
        for (const tr of r.tracks) drawTrack(ctx, r, tr);
      }
      // death lines across all rows
      for (const p of M.players) {
        if (!shown(p)) continue;
        for (const dth of M.R.deaths[p.id]) {
          const x = X(dth.t); if (x < 0 || x > W) continue;
          ctx.globalAlpha = isTracked(p.id) ? 0.75 : 0.3;
          ctx.strokeStyle = '#ff5050'; ctx.lineWidth = 1; ctx.setLineDash([3, 3]);
          ctx.beginPath(); ctx.moveTo(x + 0.5, 0); ctx.lineTo(x + 0.5, H); ctx.stroke(); ctx.setLineDash([]);
          ctx.globalAlpha = 1;
        }
      }
      // playhead
      const px = X(S.playhead);
      if (px >= 0 && px <= W) { ctx.fillStyle = PLAYHEAD; ctx.fillRect(Math.round(px) - 1, 0, 2, H); }
      // hover outline
      if (S.hover) {
        const hv = hits.find(h => h.key && h.key === S.hover.key) || null;
        if (hv) { ctx.strokeStyle = '#ffffff'; ctx.lineWidth = 1.5; ctx.strokeRect(hv.x0 - 1, hv.y0 - 1, hv.x1 - hv.x0 + 2, hv.y1 - hv.y0 + 2); }
      }
      drawAxis();
      // readouts
      phEl.textContent = fmt(S.playhead, true);
      viewEl.textContent = `from Key start · ${fmt(v0)}–${fmt(v1)}`;
      const idx = phSpike ? phSpike.n : 0;
      spikeEl.textContent = idx ? `Spike ${idx} of ${M.spikes.length}` : `${M.spikes.length} Spikes`;
      // tank uptime labels
      for (const r of rows) for (const tr of r.tracks) if (tr.upEl) {
        let cmb = 0; for (const [a, b] of M.combat) cmb += Math.max(0, Math.min(b, v1) - Math.max(a, v0));
        let cov = 0; for (const [a, b] of M.combat) { const lo = Math.max(a, v0), hi = Math.min(b, v1); if (hi > lo) cov += overlap(tr.line.iv, lo, hi); }
        tr.upEl.textContent = cmb > 0 ? Math.round(cov / cmb * 100) + '%' : '–';
      }
    }

    function tickStep() {
      const span = S.view[1] - S.view[0];
      for (const s of [1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000, 600000]) if (s / span * W >= 64) return s;
      return 600000;
    }
    function drawAxis() {
      const ctx = axCv.getContext('2d');
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, W, 20);
      const step = tickStep(), [v0, v1] = S.view;
      ctx.font = '10px system-ui,sans-serif'; ctx.textBaseline = 'middle'; ctx.fillStyle = '#8b93a1';
      for (let t = Math.ceil(v0 / step) * step; t <= v1; t += step) {
        const x = Math.round(X(t)); ctx.fillRect(x, 14, 1, 6);
        ctx.fillText(fmt(t), x + 3, 9);
      }
      const px = X(S.playhead);
      if (px >= -40 && px <= W + 40) {
        const s = fmt(S.playhead, true); ctx.font = '600 10px system-ui,sans-serif';
        const w = ctx.measureText(s).width + 8, bx = Math.min(Math.max(px - w / 2, 0), W - w);
        ctx.fillStyle = PLAYHEAD; ctx.fillRect(bx, 2, w, 15);
        ctx.fillStyle = '#0b0d10'; ctx.fillText(s, bx + 4, 10);
      }
    }

    function alphaFor(pid) { return isTracked(pid) ? 1 : DIM; }

    function drawTrack(ctx, r, tr) {
      const y = tr.y, h = tr.h, [v0, v1] = S.view, pps = pxPerSec();
      ctx.font = '10px system-ui,sans-serif'; ctx.textBaseline = 'middle'; ctx.textAlign = 'left';
      if (tr.kind === 'empty') {
        ctx.fillStyle = '#6f7785'; ctx.font = 'italic 11px system-ui,sans-serif';
        ctx.fillText(tr.text, 8, y + h / 2); return;
      }
      if (tr.kind === 'gap') return;
      if (tr.kind === 'sub') {
        ctx.fillStyle = 'rgba(255,255,255,0.03)'; ctx.fillRect(0, y, W, h);
        ctx.fillStyle = '#7d8592'; ctx.font = 'italic 9.5px system-ui,sans-serif'; ctx.fillText(tr.text, 6, y + h / 2 + 0.5); return;
      }
      if (tr.kind === 'pulls') {
        for (const p of M.pulls) {
          const a = X(p.startMs), b = X(p.endMs); if (b < 0 || a > W) continue;
          const boss = p.kind === 'boss';
          ctx.fillStyle = boss ? '#4b3a17' : '#252c36'; ctx.fillRect(a, y + 1, Math.max(1, b - a), h - 2);
          ctx.fillStyle = boss ? '#e0b04a' : '#4a5566'; ctx.fillRect(a, y + 1, Math.max(1, b - a), 2);
          ctx.font = (boss ? '600 ' : '') + '10.5px system-ui,sans-serif';
          ctx.fillStyle = boss ? '#f3d58f' : '#aab3c0';
          const la = Math.max(a, 0) + 4, lw = Math.min(b, W) - la - 2;
          const s = fitText(ctx, `${boss ? '☠ ' : ''}${p.name}`, lw);
          if (s) ctx.fillText(s, la, y + h / 2 + 1);
          hit(a, y, b, y + h, () => ({ title: p.name, tag: boss ? 'boss Pull' : 'trash Pull', t: p.startMs, dur: p.endMs - p.startMs,
            lines: [`Pull ${p.n} of ${M.pulls.length} · ends ${fmt(p.endMs)}`, 'Double-click to zoom to this Pull'] }), p.startMs, { key: 'pull' + p.id, pull: p });
        }
        return;
      }
      if (tr.kind === 'enemy') {
        const laneH = 14, nl = 3, lanes = new Array(nl).fill(-1e9);
        const showLbl = pps >= 7;
        ctx.font = '10px system-ui,sans-serif';
        for (const e of M.enemy) {
          const x0 = X(e.t); if (x0 > W + 4) break;
          const xe = X(e.t + e.dur), w = Math.max(xe - x0, 3);
          const a = M.ab(e.aid);
          const lblW = showLbl ? 15 + ctx.measureText(a.name).width + 6 : 0;
          const foot = Math.max(w, lblW, 4);
          if (x0 + foot < -4) continue;
          let lane = lanes.findIndex(v => v <= x0 - 1);
          if (lane < 0) { lane = 0; for (let i = 1; i < nl; i++) if (lanes[i] < lanes[lane]) lane = i; }
          lanes[lane] = x0 + foot;
          const yy = y + 1 + lane * laneH, col = e.danger ? DANGER : BOSSGREY;
          if (e.interrupted) {
            ctx.strokeStyle = col; ctx.lineWidth = 1; ctx.strokeRect(x0 + 0.5, yy + 1.5, w - 1, laneH - 4);
          } else {
            if (e.dur) { ctx.fillStyle = rgba(col, 0.38); ctx.fillRect(x0, yy + 1, w, laneH - 3); }
            ctx.fillStyle = col; ctx.fillRect(x0, yy + 1, e.dur ? 2 : 3, laneH - 3);
          }
          if (showLbl) {
            drawIcon(ctx, a, x0 + 2, yy + 1, 11);
            ctx.fillStyle = e.danger ? '#ffd0d0' : '#aab3c0'; ctx.font = '10px system-ui,sans-serif';
            ctx.fillText(a.name, x0 + 16, yy + laneH / 2);
          }
          hit(x0, yy, x0 + (showLbl ? foot : w), yy + laneH - 1, () => ({ aid: e.aid, title: a.name, tag: e.danger ? 'dangerous' : 'boss ability', t: e.t, dur: e.dur,
            src: e.src, tgt: null, lines: [e.dur ? `cast time ${fmtDur(e.dur)}` : 'instant / no cast bar', e.interrupted ? 'interrupted' : null,
              e.danger ? 'flagged by ' + (a.keySources || []).filter(s => s !== 'MDT').join(', ') : 'only MDT lists it', e.pull ? `Pull: ${e.pull.name}` : null] }),
            e.t, { key: 'en' + e.t + '_' + e.aid });
        }
        return;
      }
      if (tr.kind === 'damage') {
        const top = y + 2, hh = h - 4, max = M.dmgMax;
        ctx.fillStyle = 'rgba(255,255,255,0.06)';
        for (let g = 100; g < max; g += 100) ctx.fillRect(0, Math.round(top + hh - g / max * hh), W, 1);
        const order = M.players.slice().sort((a, b) => (isTracked(b.id) ? 1 : 0) - (isTracked(a.id) ? 1 : 0));
        const msPerPx = (v1 - v0) / W;
        for (let x = 0; x < W; x++) {
          const ta = v0 + x * msPerPx, tb = ta + msPerPx;
          const s0 = Math.floor(ta / 1000) + M.off, s1 = Math.max(s0, Math.ceil(tb / 1000) - 1 + M.off);
          let best = -1, bv = 0;
          for (let s = Math.max(0, s0); s <= s1 && s < M.n; s++) if (M.total[s] > bv) { bv = M.total[s]; best = s; }
          if (best < 0) continue;
          let acc = 0;
          for (const p of order) {
            const v = M.dmg[p.id][best]; if (!v) continue;
            const hgt = Math.min(v / max * hh, hh - acc); if (hgt <= 0) break;
            if (isTracked(p.id)) { ctx.fillStyle = rgba(p.color, 0.9); }
            else if (S.mode === 'dim') { ctx.fillStyle = rgba(p.color, 0.28); }
            else { ctx.fillStyle = 'rgba(120,128,140,0.4)'; }
            ctx.fillRect(x, top + hh - acc - hgt, 1, hgt);
            acc += hgt;
          }
          if (M.total[best] > max) { ctx.fillStyle = '#ffffff'; ctx.fillRect(x, top - 1, 1, 2); }
        }
        hit(0, y, W, y + h, (mx) => {
          const t = T(mx), i = Math.floor(t / 1000) + M.off;
          if (i < 0 || i >= M.n) return null;
          const parts = M.players.map(p => [p, M.dmg[p.id][i]]).filter(x => x[1] > 0).sort((a, b) => b[1] - a[1]);
          return { title: 'Party damage taken', t: Math.floor(t / 1000) * 1000, dur: 1000, tag: 'per second',
            lines: [`party ${M.total[i].toFixed(0)}% of max HP (summed)`].concat(parts.map(([p, v]) => `${p.name} ${v.toFixed(0)}%`)) };
        }, null, { key: 'dmg', dyn: true });
        // spike bands + labels
        let lastLbl = -1e9;
        for (const s of M.spikes) {
          const a = X(s.startMs), b = X(s.endMs); if (b < 0 || a > W) continue;
          ctx.fillStyle = `rgba(${SPIKE},0.22)`; ctx.fillRect(a, y, Math.max(2, b - a), h);
          ctx.fillStyle = `rgb(${SPIKE})`; ctx.fillRect(a, y, Math.max(2, b - a), 2);
          if (a - lastLbl > 22) { ctx.fillStyle = '#ffc48a'; ctx.font = '600 9.5px system-ui,sans-serif'; ctx.fillText('S' + s.n, a + 2, y + 8); lastLbl = a; }
          hit(a, y, Math.max(b, a + 14), y + 12, () => ({ title: `Spike ${s.n} of ${M.spikes.length}`, tag: 'Spike', t: s.startMs, dur: s.endMs - s.startMs,
            lines: [`peak ${s.peakPctSum.toFixed(0)}% of max HP over ${data.spikeRule.windowMs / 1000} s (rule: ≥ ${data.spikeRule.thresholdPctSum}%)`,
              'top: ' + s.topAbilityIds.map(id => M.ab(id).name).join(', ')] }), s.startMs, { key: 'spk' + s.n });
        }
        return;
      }
      if (tr.kind === 'deaths') {
        const p = M.P[tr.pid]; let lastX = -1e9;
        ctx.globalAlpha = alphaFor(p.id);
        for (const m of tr.marks) {
          const x = X(m.t); if (x < -10 || x > W + 10) continue;
          const cy = y + h / 2;
          if (m.kind === 'death') {
            ctx.strokeStyle = '#0b0d10'; ctx.lineWidth = 4; xmark(ctx, x, cy, 4.5);
            ctx.strokeStyle = p.color; ctx.lineWidth = 2; xmark(ctx, x, cy, 4.5);
          } else {
            ctx.fillStyle = p.color; ctx.strokeStyle = '#0b0d10'; ctx.lineWidth = 1;
            ctx.beginPath(); ctx.moveTo(x - 5, cy - 4.5); ctx.lineTo(x + 5, cy - 4.5); ctx.lineTo(x, cy + 5); ctx.closePath(); ctx.fill(); ctx.stroke();
          }
          const lbl = m.kind === 'death' ? `${p.name[0]} died` : `${p.name[0]} ${m.raw.minHpPct.toFixed(0)}%`;
          ctx.font = '10px system-ui,sans-serif';
          if (x + 8 > lastX) { ctx.fillStyle = '#d8dce3'; ctx.fillText(lbl, x + 7, cy + 0.5); lastX = x + 8 + ctx.measureText(lbl).width; }
          hit(x - 6, y, x + 6, y + h, () => deathTip(m, p), m.t, { key: 'dn' + m.kind + p.id + m.t });
        }
        ctx.globalAlpha = 1;
        return;
      }
      if (tr.kind === 'tankline') {
        const p = M.P[tr.pid], l = tr.line;
        ctx.globalAlpha = alphaFor(p.id);
        for (const m of l.marks) {
          const x0 = X(m.t), x1 = X(m.t + (m.dur || 0)); if (x1 < -2 || x0 > W + 2) continue;
          if (m.dur > 0) {
            ctx.fillStyle = l.est ? rgba(p.color, m.stacks >= 3 ? 1 : m.stacks === 2 ? 0.7 : 0.42) : p.color;
            ctx.fillRect(x0, y + 1, Math.max(1.5, x1 - x0), h - 2);
            if (!l.est && x1 - x0 > 50) { ctx.fillStyle = lum(p.color) > 0.55 ? '#111' : '#fff'; ctx.font = '9px system-ui,sans-serif'; const s = fitText(ctx, l.name, x1 - x0 - 4); if (s) ctx.fillText(s, x0 + 2, y + h / 2 + 0.5); }
          } else { ctx.fillStyle = p.color; ctx.fillRect(x0 - 1, y, 2, h); }
          hit(x0, y, x1, y + h, () => l.est
            ? { aid: m.aid, title: `${l.name} ×${m.stacks}`, tag: 'tank · estimated', t: m.t, dur: m.dur, src: p.name, tgt: p.name,
                lines: [`no ${l.name} buff in the Log; uptime estimated as ${ROTATIONAL[l.name] / 1000} s per cast, stacking`] }
            : markTip(m, p), m.t, { key: 'tl' + l.aid + '_' + m.t });
        }
        ctx.globalAlpha = 1;
        return;
      }
      if (tr.kind === 'bars') { drawBars(ctx, tr, pps); return; }
      if (tr.kind === 'casts') {
        const p = M.P[tr.pid]; const showIc = pps >= 9; let lastIc = -1e9;
        ctx.globalAlpha = alphaFor(p.id);
        for (const m of tr.marks) {
          const x0 = X(m.t); if (x0 > W + 2) break;
          const x1 = X(m.t + m.dur); if (x1 < -16) continue;
          if (m.dur) { ctx.fillStyle = rgba(p.color, 0.35); ctx.fillRect(x0, y + 2, x1 - x0, h - 4); }
          ctx.fillStyle = p.color; ctx.fillRect(x0 - 0.5, y + 1, 1.5, h - 2);
          if (showIc && x0 - lastIc >= h) { drawIcon(ctx, M.ab(m.aid), x0 + 1, y + 1, h - 2); lastIc = x0; }
          hit(x0, y, Math.max(x1, x0 + (showIc ? h : 0)), y + h, () => ({ aid: m.aid, title: M.ab(m.aid).name, tag: 'cast', t: m.t, dur: m.dur, src: m.src, tgt: m.tgt,
            lines: [m.dur ? `cast time ${fmtDur(m.dur)}` : 'instant'] }), m.t, { key: 'c' + p.id + '_' + m.t + '_' + m.aid });
        }
        ctx.globalAlpha = 1;
        return;
      }
      if (tr.kind === 'mana') {
        const p = M.P[tr.pid], pts = tr.pts, top = y + 2, hh = h - 4;
        const Y = v => top + hh - v / 100 * hh;
        ctx.fillStyle = 'rgba(255,255,255,0.05)'; ctx.fillRect(0, Math.round(Y(50)), W, 1);
        ctx.globalAlpha = alphaFor(p.id);
        ctx.beginPath(); let started = false, lx = 0;
        for (let i = 0; i < pts.length; i++) {
          const [t, v] = pts[i]; const nx = pts[i + 1];
          if (nx && X(nx[0]) < 0) continue;
          const x = X(t);
          if (!started) { ctx.moveTo(x, Y(v)); started = true; } else ctx.lineTo(x, Y(v));
          lx = x; if (x > W) break;
        }
        if (started) {
          ctx.strokeStyle = p.color; ctx.lineWidth = 1.5; ctx.stroke();
          ctx.lineTo(lx, top + hh); ctx.lineTo(Math.max(X(pts[0][0]), -5), top + hh); ctx.closePath();
          ctx.fillStyle = rgba(p.color, 0.13); ctx.fill();
        }
        ctx.globalAlpha = 1;
        hit(0, y, W, y + h, (mx) => {
          const t = T(mx); let v = null, at = null;
          for (const [tt, vv] of pts) { if (tt > t) break; v = vv; at = tt; }
          return v == null ? null : { title: `${p.name}: mana ${v.toFixed(0)}%`, tag: 'mana', t: at, dur: 0, lines: [] };
        }, null, { key: 'mana' + p.id, dyn: true });
      }
    }
    function xmark(ctx, x, y, r) { ctx.beginPath(); ctx.moveTo(x - r, y - r); ctx.lineTo(x + r, y + r); ctx.moveTo(x + r, y - r); ctx.lineTo(x - r, y + r); ctx.stroke(); }

    function drawBars(ctx, tr, pps) {
      const y = tr.y, h = tr.h, track = M.P[tr.pid];
      const showIc = pps >= 4; let lastIc = -1e9;
      for (const m of tr.marks) {
        const x0 = X(m.t); if (x0 > W + 2) break;
        const x1 = X(m.t + (m.dur || 0)); if (x1 < -14) continue;
        const owner = M.P[m.casterId != null ? m.casterId : m.pid] || track;
        const col = owner.color;
        ctx.globalAlpha = (tr.ext ? (isTracked(owner.id) || isTracked(tr.pid)) : isTracked(tr.pid)) ? 1 : DIM;
        const a = M.ab(m.aid);
        if (m.dur > 0) {
          const w = Math.max(2, x1 - x0);
          ctx.fillStyle = tr.hatch ? hatch(ctx, col) : col;
          ctx.fillRect(x0, y + 1, w, h - 2);
          if (tr.hatch && m.dispelType) { ctx.fillStyle = DISPEL[m.dispelType] || '#fff'; ctx.fillRect(x0, y, w, 3); }
          if (m.dispelledBy != null && M.P[m.dispelledBy]) {
            const dc = M.P[m.dispelledBy].color; const cy = y + h / 2;
            ctx.fillStyle = dc; ctx.strokeStyle = '#0b0d10'; ctx.lineWidth = 1;
            ctx.beginPath(); ctx.moveTo(x1, cy - 4); ctx.lineTo(x1 + 4, cy); ctx.lineTo(x1, cy + 4); ctx.lineTo(x1 - 4, cy); ctx.closePath(); ctx.fill(); ctx.stroke();
          }
          if (tr.ext && m.casterId != null) { ctx.strokeStyle = M.P[tr.pid].color; ctx.lineWidth = 1; ctx.strokeRect(x0 + 0.5, y + 1.5, w - 1, h - 3); }
          let tx = x0 + 2;
          if (showIc && w >= h + 4) { drawIcon(ctx, a, x0 + 1, y + 1, h - 2); tx = x0 + h + 1; }
          const room = x0 + w - tx - 3;
          ctx.font = '9.5px system-ui,sans-serif';
          const s = room > 24 ? fitText(ctx, a.name, room) : (room > 6 ? owner.name[0] : '');
          if (s) {
            if (tr.hatch) { ctx.fillStyle = '#0b0d10'; ctx.fillRect(tx - 1, y + 2, ctx.measureText(s).width + 2, h - 4); ctx.fillStyle = '#eef1f5'; }
            else ctx.fillStyle = lum(col) > 0.55 ? '#111' : '#fff';
            ctx.fillText(s, tx, y + h / 2 + 0.5);
          }
        } else {
          ctx.fillStyle = col;
          const cy = y + h / 2;
          if (tr.marker && m.cat === 'dispel') { ctx.beginPath(); ctx.moveTo(x0, cy - 5); ctx.lineTo(x0 + 4, cy); ctx.lineTo(x0, cy + 5); ctx.lineTo(x0 - 4, cy); ctx.closePath(); ctx.fill(); }
          else if (tr.marker) { ctx.beginPath(); ctx.moveTo(x0, cy - 5); ctx.lineTo(x0 + 4, cy + 4); ctx.lineTo(x0 - 4, cy + 4); ctx.closePath(); ctx.fill(); }
          else ctx.fillRect(x0 - 1, y, 2, h);
          if (showIc && x0 - lastIc >= h + 2) { drawIcon(ctx, a, x0 + 4, y + 1, h - 2); lastIc = x0 + 4; }
        }
        hit(x0 - (m.dur ? 0 : 4), y, Math.max(x1, x0 + (showIc && !m.dur ? h + 3 : 4)), y + h, () => markTip(m, owner), m.t, { key: 'b' + tr.pid + '_' + m.t + '_' + m.aid });
      }
      ctx.globalAlpha = 1;
    }

    function markTip(m, owner) {
      const a = M.ab(m.aid);
      const lines = [];
      if (m.debuff) {
        if (m.stacks > 1) lines.push(`${m.stacks} stacks`);
        if (m.dispelType) lines.push(`dispellable: ${m.dispelType}`);
        if (m.danger) lines.push('from a dangerous Enemy ability');
        if (m.dispelledBy != null) lines.push(`dispelled by ${M.pname(m.dispelledBy)}`);
        else if (m.dispelType) lines.push('not dispelled');
        return { aid: m.aid, title: a.name, tag: 'debuff', t: m.t, dur: m.dur, src: m.src, tgt: m.tgt, lines };
      }
      if (m.kicked) lines.push(`interrupted ${M.ab(m.kicked).name}`);
      if (a.cooldownMs) lines.push(`cooldown ${fmtDur(a.cooldownMs)}`);
      if (!m.dur && (m.cat === 'healing' || m.cat === 'raid' || m.cat === 'personal')) lines.push('no matching buff in the Log, so no uptime');
      return { aid: m.aid, title: a.name, tag: m.cat || '', t: m.t, dur: m.dur, src: m.src || owner.name, tgt: m.tgt, lines };
    }
    function deathTip(m, p) {
      const a = M.ab(m.aid);
      if (m.kind === 'death') {
        return { aid: m.aid, title: `${p.name} died`, tag: 'death', t: m.t, dur: 0, src: m.src, tgt: p.name,
          lines: [`killing blow: ${a.name}`].concat((m.raw.hpBeforePct || []).map(x => `${fmt(x.t)}  ${M.ab(x.abilityId).name}  −${Math.round(x.amount / 1000)}k → ${x.hpPct.toFixed(0)}%`)) };
      }
      return { aid: m.aid, title: `Near-death: ${p.name} at ${m.raw.minHpPct.toFixed(1)}%`, tag: `≤ ${S.nd}%`, t: m.t, dur: m.raw.recoveredMs || 0, src: m.src, tgt: p.name,
        lines: [`lowest after ${a.name}`, m.raw.recoveredMs != null ? `back above 50% after ${fmtDur(m.raw.recoveredMs)}` : 'did not get back above 50%'] };
    }

    // ---------- tooltip & interaction ----------
    function hitAt(x, y) {
      let best = null, ba = Infinity;
      for (const h of hits) if (x >= h.x0 && x <= h.x1 && y >= h.y0 && y <= h.y1) { const ar = (h.x1 - h.x0) * (h.y1 - h.y0); if (ar <= ba) { ba = ar; best = h; } }
      return best;
    }
    function showTip(h, mx, cx, cy) {
      const t = h && h.tip(mx);
      if (!t) { tip.style.display = 'none'; return; }
      const a = t.aid != null ? M.ab(t.aid) : null;
      const st = t.dur ? `${fmt(t.t)}–${fmt(t.t + t.dur)} · ${fmtDur(t.dur)}` : `${fmt(t.t)} · instant`;
      const route = t.src || t.tgt ? `<div class="vB-tr">${esc(t.src || '?')} → ${esc(t.tgt || '—')}</div>` : '';
      tip.innerHTML = `<div class="vB-th">${a ? iconHtml(a) : ''}<span>${esc(t.title)}</span>${t.tag ? `<span class="vB-tag">${esc(t.tag)}</span>` : ''}</div>`
        + `<div class="vB-tr">${st} <span class="vB-tx">from Key start</span></div>` + route
        + (t.lines || []).filter(Boolean).map(l => `<div class="vB-tx">${esc(l)}</div>`).join('');
      tip.style.display = 'block';
      const wr = wrap.getBoundingClientRect();
      let lx = cx - wr.left + 14, ly = cy - wr.top + 14;
      const tw = tip.offsetWidth, th = tip.offsetHeight;
      if (lx + tw > wr.width - 4) lx = cx - wr.left - tw - 14;
      if (ly + th > wr.height - 4) ly = cy - wr.top - th - 10;
      tip.style.left = Math.max(4, lx) + 'px'; tip.style.top = Math.max(4, ly) + 'px';
    }
    function hover(e) {
      const r = cv.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top;
      const h = hitAt(x, y);
      const key = h ? h.key : null;
      if ((S.hover && S.hover.key) !== key) { S.hover = h && !h.dyn ? h : null; draw(); }
      showTip(h, x, e.clientX, e.clientY);
    }

    let drag = null;
    const down = e => { if (e.button !== 0) return; drag = { x: e.clientX, v: S.view.slice(), moved: false, src: e.currentTarget }; e.preventDefault(); };
    on(cv, 'mousedown', down); on(axCv, 'mousedown', down);
    on(window, 'mousemove', e => {
      if (drag) {
        const dx = e.clientX - drag.x;
        if (Math.abs(dx) > 3) drag.moved = true;
        if (drag.moved) { const sh = -dx / W * (drag.v[1] - drag.v[0]); setView(drag.v[0] + sh, drag.v[1] + sh); tip.style.display = 'none'; draw(); }
      }
    });
    on(window, 'mouseup', e => {
      if (!drag) return;
      const d = drag; drag = null;
      if (d.moved) return;
      const r = d.src.getBoundingClientRect(), x = e.clientX - r.left;
      let t = T(x);
      if (d.src === cv) { const h = hitAt(x, e.clientY - r.top); if (h && h.seek != null) t = h.seek; }
      S.playhead = Math.round(t); draw();
    });
    on(cv, 'mousemove', e => { if (!drag || !drag.moved) hover(e); });
    on(cv, 'mouseleave', () => { tip.style.display = 'none'; if (S.hover) { S.hover = null; draw(); } });
    on(cv, 'dblclick', e => {
      const r = cv.getBoundingClientRect(); const h = hitAt(e.clientX - r.left, e.clientY - r.top);
      if (h && h.pull) zoomPull(h.pull);
    });
    const wheel = e => {
      e.preventDefault();
      const r = cv.getBoundingClientRect(), x = e.clientX - r.left;
      if (e.shiftKey || Math.abs(e.deltaX) > Math.abs(e.deltaY)) {
        const d = (Math.abs(e.deltaX) > Math.abs(e.deltaY) ? e.deltaX : e.deltaY);
        const sh = d / W * (S.view[1] - S.view[0]); setView(S.view[0] + sh, S.view[1] + sh);
      } else zoomAt(Math.exp(e.deltaY * 0.0015), T(x));
      draw(); hover(e);
    };
    on(cv, 'wheel', wheel, { passive: false }); on(axCv, 'wheel', wheel, { passive: false });
    on(window, 'keydown', e => {
      const tg = e.target; if (tg && (tg.tagName === 'INPUT' || tg.tagName === 'SELECT' || tg.tagName === 'TEXTAREA')) return;
      if (e.key === '[') spikeStep(-1);
      else if (e.key === ']') spikeStep(1);
      else if (e.key === '+' || e.key === '=') { zoomAt(1 / 1.6, S.playhead); draw(); }
      else if (e.key === '-') { zoomAt(1.6, S.playhead); draw(); }
      else if (e.key === '0') { S.view = [-5000, runEnd + 5000]; draw(); }
    });
    const ro = new ResizeObserver(() => resize()); ro.observe(board);
    requestDraw = (() => { let q = false; return () => { if (q) return; q = true; requestAnimationFrame(() => { q = false; if (wrap.isConnected) draw(); }); }; })();

    let mo = null;
    const cleanup = () => {
      listeners.forEach(([t, ev, fn, opt]) => t.removeEventListener(ev, fn, opt)); listeners.length = 0;
      ro.disconnect(); if (mo) mo.disconnect();
      if (window.__vB_cleanup === cleanup) { window.__vB_cleanup = null; requestDraw = () => {}; }
    };
    window.__vB_cleanup = cleanup;
    // The switcher clears root on variant change; drop our window listeners when that happens.
    mo = new MutationObserver(() => { if (!wrap.isConnected) cleanup(); });
    mo.observe(root, { childList: true });

    buildLegend();
    relayout();

    if (hp.get('tip')) {
      const [tx, ty] = hp.get('tip').split(',').map(Number);
      const r = cv.getBoundingClientRect();
      hover({ clientX: r.left + tx, clientY: r.top + ty });
    }
  }

  window.VARIANTS.B = { name: 'By category: party rows', render };
})();
