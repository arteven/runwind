// PROTOTYPE variant C, "By moment": Spike-first. Throwaway (issue arteven/runwind#10).
// The Moment (Spike, dangerous/boss Enemy ability, death, Near-death) is the primary unit;
// the continuous Run timeline is only a navigation strip at the top.
(function () {
  'use strict';

  const ICON = 'https://assets.rpglogs.com/img/warcraft/abilities/';
  const LABEL_W = 132;
  const MERGE_GAP = 3000, MERGE_CAP = 20000, PAD = 10000, BDA = 5000;
  const CLASS_COL = {
    'Death Knight': '#e0435b', 'Demon Hunter': '#c66bf0', Druid: '#ff8a2a', Evoker: '#3ec9a7',
    Hunter: '#b2d66f', Mage: '#5ccfee', Monk: '#2bff98', Paladin: '#f58cba', Priest: '#e8e8e8',
    Rogue: '#fff468', Shaman: '#3d9bff', Warlock: '#9d8cf0', Warrior: '#d2aa7a',
  };
  // Hand list for the prototype only: tank active mitigation is not an OmniCD category,
  // so it is derived from casts with a fixed buff duration.
  const MITIGATION = {
    192081: { dur: 7000 },  // Ironfur
    2565: { dur: 6000 },    // Shield Block
    203720: { dur: 6000 },  // Demon Spikes
    53600: { dur: 4500 },   // Shield of the Righteous
  };
  const KIND = {
    death: { label: 'Death', short: 'Death', col: '#ff5a5a' },
    near: { label: 'Near-death', short: 'Near', col: '#ffa040' },
    spike: { label: 'Spike', short: 'Spike', col: '#ff5fb0' },
    danger: { label: 'Dangerous ability', short: 'Danger', col: '#f2cf4a' },
    boss: { label: 'Boss ability', short: 'Boss', col: '#a58bff' },
  };
  const KIND_ORDER = ['death', 'near', 'spike', 'danger', 'boss'];

  const CSS = `
.vC{position:absolute;inset:0;display:grid;grid-template-columns:288px 1fr;grid-template-rows:34px 66px minmax(0,1fr);
  font:12px/1.3 system-ui,-apple-system,"Segoe UI",Ubuntu,sans-serif;color:#d8dce3;background:#14161a;user-select:none}
.vC *{box-sizing:border-box}
.vC button{font:inherit;color:inherit;background:#262a32;border:1px solid #363b45;border-radius:4px;padding:2px 7px;cursor:pointer}
.vC button:hover{background:#323743}
.vC button.on{background:#3a4152;border-color:#6b7690;color:#fff}
.vC .vC-head{grid-column:1/3;display:flex;align-items:center;gap:14px;padding:0 10px;border-bottom:1px solid #2a2e36;background:#181b20;white-space:nowrap;overflow:hidden}
.vC .vC-title{font-weight:600;font-size:13px}
.vC .vC-dim{color:#8a919e}
.vC .vC-grp{display:flex;align-items:center;gap:4px}
.vC .vC-pchip{display:inline-flex;align-items:center;gap:4px;padding:2px 7px;border-radius:10px;border:1px solid #363b45;cursor:pointer;background:#1d2026}
.vC .vC-pchip.on{background:#2c3342;border-color:#7b88a6}
.vC .vC-pchip .r{font-size:9px;font-weight:700;color:#14161a;border-radius:3px;padding:0 3px;background:#8a919e}
.vC .vC-pchip.on .r{background:#cfd6e4}
.vC .vC-pchip .st{font-size:10px;color:#8a919e}
.vC .vC-pchip.on .st{color:#9fe0a8}
.vC .vC-ov{grid-column:1/3;position:relative;border-bottom:1px solid #2a2e36;cursor:pointer;background:#16181d;margin:0}
.vC .vC-ov-in{position:absolute;left:10px;right:10px;top:4px;bottom:4px}
.vC .vC-ov-pull{position:absolute;top:0;height:15px;border-radius:2px;font-size:10px;line-height:15px;padding:0 3px;overflow:hidden;white-space:nowrap;text-overflow:clip;background:#262b35;color:#aeb5c2}
.vC .vC-ov-pull.boss{background:#4a2f5c;color:#f0dcff;font-weight:600}
.vC .vC-ov svg{position:absolute;left:0;top:17px;width:100%;height:28px}
.vC .vC-ov-m{position:absolute;top:47px;height:10px;width:3px;margin-left:-1px;border-radius:1px}
.vC .vC-ov-m.sel{top:45px;height:14px;width:5px;margin-left:-2px;outline:1px solid #fff}
.vC .vC-ov-view{position:absolute;top:-2px;bottom:-2px;border:1px solid #e8eefc;border-radius:2px;background:rgba(232,238,252,.08);pointer-events:none;min-width:3px}
.vC .vC-ov-ph{position:absolute;top:-4px;bottom:-4px;width:2px;margin-left:-1px;background:#4fe3ff;pointer-events:none}
.vC .vC-list{grid-row:3;display:flex;flex-direction:column;min-height:0;border-right:1px solid #2a2e36;background:#171a1f}
.vC .vC-filt{display:flex;flex-wrap:wrap;gap:4px;padding:6px 8px;border-bottom:1px solid #2a2e36}
.vC .vC-chip{display:inline-flex;align-items:center;gap:4px;padding:1px 6px;border-radius:9px;border:1px solid #363b45;cursor:pointer;font-size:11px;color:#8a919e}
.vC .vC-chip i{width:8px;height:8px;border-radius:2px;display:inline-block;opacity:.35}
.vC .vC-chip.on{color:#e6eaf2;border-color:#596173;background:#22262e}
.vC .vC-chip.on i{opacity:1}
.vC .vC-lhint{padding:3px 8px;font-size:10.5px;color:#7d8491;border-bottom:1px solid #2a2e36}
.vC .vC-items{overflow-y:auto;flex:1;min-height:0}
.vC .vC-pullsep{padding:5px 8px 2px;font-size:10.5px;color:#8a919e;text-transform:uppercase;letter-spacing:.04em;border-top:1px solid #23262d;background:#15171b;position:sticky;top:0;z-index:2}
.vC .vC-pullsep.boss{color:#d9b8ff}
.vC .vC-mi{padding:5px 8px 6px 10px;border-left:3px solid transparent;cursor:pointer;border-bottom:1px solid #1f2228}
.vC .vC-mi:hover{background:#1d2128}
.vC .vC-mi.sel{background:#252b36;border-left-color:#4fe3ff}
.vC .vC-mi-top{display:flex;align-items:center;gap:6px}
.vC .vC-mi-t{font-variant-numeric:tabular-nums;font-weight:600;color:#fff;min-width:34px}
.vC .vC-badge{font-size:10px;font-weight:600;padding:0 4px;border-radius:3px;color:#14161a;white-space:nowrap}
.vC .vC-mi-ab{display:flex;gap:6px;margin-top:3px;overflow:hidden;white-space:nowrap;color:#b7bdc8;font-size:11px}
.vC .vC-mi-ab span{display:inline-flex;align-items:center;gap:3px;overflow:hidden;text-overflow:ellipsis;max-width:100%}
.vC .vC-mi-v{margin-top:2px;font-size:11px;color:#9aa1ad;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.vC .vC-mi-v b{font-weight:600}
.vC .vC-ic{position:relative;display:inline-block;flex:none;border-radius:3px;overflow:hidden;color:#fff;font-weight:700;text-align:center;vertical-align:middle;text-shadow:0 1px 1px rgba(0,0,0,.6)}
.vC .vC-ic img{position:absolute;inset:0;width:100%;height:100%}
.vC .vC-det{grid-row:3;grid-column:2;display:flex;flex-direction:column;min-width:0;min-height:0}
.vC .vC-dh{display:flex;align-items:flex-start;gap:10px;padding:6px 10px 5px;border-bottom:1px solid #2a2e36;background:#181b20}
.vC .vC-dh-main{flex:1;min-width:0}
.vC .vC-dh-t{font-size:14px;font-weight:600;color:#fff;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.vC .vC-dh-v{font-size:12px;color:#b8bfcb;margin-top:2px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.vC .vC-dh-ctl{display:flex;flex-direction:column;align-items:flex-end;gap:4px;flex:none}
.vC .vC-dh-ctl .row{display:flex;gap:4px;align-items:center}
.vC .vC-ph-read{font-variant-numeric:tabular-nums;color:#4fe3ff;font-weight:600;cursor:pointer}
.vC .vC-sc{flex:1;min-height:0;overflow-y:auto;overflow-x:hidden;position:relative}
.vC .vC-stk{position:sticky;top:0;z-index:6;background:#14161a;border-bottom:1px solid #2a2e36}
.vC .vC-row{display:flex;position:relative}
.vC .vC-lab{width:${LABEL_W}px;flex:none;padding:0 6px 0 10px;font-size:10.5px;color:#8a919e;display:flex;align-items:center;white-space:nowrap;overflow:hidden}
.vC .vC-trk{position:relative;flex:1;overflow:hidden;cursor:crosshair}
.vC .vC-axis .vC-trk{height:20px;border-bottom:1px solid #262a31}
.vC .vC-tk{position:absolute;top:0;bottom:0;border-left:1px solid #2c3038;font-size:10px;color:#7d8491;padding:2px 0 0 3px;white-space:nowrap;font-variant-numeric:tabular-nums}
.vC .vC-band{position:absolute;top:0;bottom:0;pointer-events:none}
.vC .vC-band.b{background:rgba(90,140,255,.06)}
.vC .vC-band.d{background:rgba(255,200,80,.09)}
.vC .vC-band.a{background:rgba(90,255,170,.05)}
.vC .vC-blab{position:absolute;top:2px;font-size:9.5px;font-weight:600;letter-spacing:.05em;text-transform:uppercase;pointer-events:none;white-space:nowrap}
.vC .vC-sp{position:absolute;bottom:0;height:3px;background:#ff5fb0;pointer-events:auto}
.vC .vC-ph{position:absolute;top:0;bottom:0;width:2px;margin-left:-1px;background:#4fe3ff;z-index:5;pointer-events:none;box-shadow:0 0 4px rgba(79,227,255,.6)}
.vC .vC-vl{position:absolute;top:0;bottom:0;width:0;border-left:1px dashed;pointer-events:none;opacity:.55;z-index:0}
.vC .vC-en{position:absolute;height:17px;display:flex;align-items:center;gap:3px;white-space:nowrap;font-size:10.5px;color:#e9e3c4}
.vC .vC-en.minor{color:#9c98b8;opacity:.8}
.vC .vC-en.int{text-decoration:line-through;opacity:.5}
.vC .vC-cbar{position:absolute;height:3px;background:#f2cf4a;opacity:.6;border-radius:1px}
.vC .vC-mx{position:relative;padding-bottom:6px}
.vC .vC-ovl{position:absolute;top:0;bottom:0;left:${LABEL_W}px;right:0;pointer-events:none;overflow:hidden}
.vC .vC-pb{position:relative;margin:4px 6px 0 0;border:1px solid #262a31;border-left:3px solid #39404d;border-radius:3px;background:rgba(24,27,32,.55)}
.vC .vC-pb.healer{border-left-color:#5ad17a}
.vC .vC-pb.tank{border-left-color:#ff8a2a}
.vC .vC-ph2{display:flex;align-items:center;gap:8px;padding:2px 8px 2px 7px;height:20px;border-bottom:1px solid #22262d;position:relative;z-index:2}
.vC .vC-ph2 .nm{font-weight:700;font-size:12px}
.vC .vC-ph2 .sum{flex:1;min-width:0;overflow:hidden;white-space:nowrap;text-overflow:ellipsis;color:#c3c9d4;font-size:11px}
.vC .vC-ph2 .sum b{color:#fff}
.vC .vC-ph2 .sum .warn{color:#ff8a7a}
.vC .vC-x{font-size:10px;padding:0 5px;background:transparent;border-color:#363b45;color:#8a919e}
.vC .vC-pb .vC-row{border-bottom:1px solid rgba(255,255,255,.025)}
.vC .vC-pb .vC-lab{width:${LABEL_W - 4}px}
.vC .vC-cond{margin:3px 6px 0 0;border:1px solid #22262d;border-left:3px solid #2c313b;border-radius:3px}
.vC .vC-cond .vC-lab{width:${LABEL_W - 4}px;gap:5px;color:#c3c9d4;font-size:11px}
.vC .vC-cond .vC-lab .nm{font-weight:600;overflow:hidden;text-overflow:ellipsis}
.vC .vC-heat{position:absolute;top:0;bottom:0}
.vC .vC-bar{position:absolute;height:12px;border-radius:2px;display:flex;align-items:center;gap:3px;overflow:hidden;white-space:nowrap;font-size:10px;color:#fff;padding-right:3px;min-width:2px}
.vC .vC-bar.def{background:rgba(46,196,182,.55);border:1px solid #2ec4b6}
.vC .vC-bar.mit{background:rgba(255,138,42,.5);border:1px solid #ff8a2a;border-radius:0}
.vC .vC-bar.gap{background:repeating-linear-gradient(135deg,rgba(255,80,80,.28) 0 3px,transparent 3px 6px);border:none;color:#ff9a8a}
.vC .vC-bar.heal{background:rgba(90,209,122,.45);border:1px solid #5ad17a}
.vC .vC-bar.ext{background:rgba(78,168,255,.5);border:1px solid #4ea8ff}
.vC .vC-bar.raid{background:rgba(160,190,255,.3);border:1px dashed #a0beff}
.vC .vC-bar.disp{background:rgba(199,125,255,.45);border:1px solid #c77dff}
.vC .vC-bar.dang{background:rgba(242,140,70,.4);border:1px solid #f28c46}
.vC .vC-bar.dead{background:repeating-linear-gradient(135deg,rgba(255,90,90,.35) 0 4px,rgba(0,0,0,.2) 4px 8px);border:none;color:#ffb0b0;font-weight:700;height:auto;top:1px;bottom:1px;justify-content:flex-end;padding-right:6px}
.vC .vC-press{position:absolute;top:0;bottom:0;width:2px;margin-left:-1px;background:#fff;opacity:.85}
.vC .vC-press:after{content:"";position:absolute;top:0;left:-3px;border:4px solid transparent;border-top-color:#fff}
.vC .vC-icm{position:absolute;display:flex;align-items:center;gap:3px;white-space:nowrap;font-size:10px;color:#dfe4ec}
.vC .vC-icm.cd .vC-ic{outline:1.5px solid #5ad17a}
.vC .vC-icm.raidcd .vC-ic{outline:1.5px solid #a0beff}
.vC .vC-icm.disp .vC-ic{outline:1.5px solid #c77dff}
.vC .vC-icm.intr .vC-ic{outline:1.5px solid #f2cf4a}
.vC .vC-icm.ext .vC-ic{outline:1.5px solid #4ea8ff}
.vC .vC-dtick{position:absolute;top:3px;bottom:3px;width:2px;margin-left:-1px;background:#9aa6bd;opacity:.8}
.vC .vC-mk{position:absolute;top:50%;transform:translate(-50%,-50%);font-weight:800;white-space:nowrap;font-size:11px;z-index:3;display:flex;align-items:center;gap:2px;text-shadow:0 0 3px #000,0 0 3px #000}
.vC .vC-mk.death{color:#ff5a5a;font-size:13px}
.vC .vC-mk.near{color:#ffa040}
.vC .vC-mk.weak{color:#ffa040;opacity:.45;font-size:10px}
.vC .vC-hp{position:absolute;width:5px;height:5px;margin:-2px 0 0 -2px;border-radius:50%;background:#fff;z-index:2}
.vC .vC-empty{position:absolute;left:6px;top:50%;transform:translateY(-50%);font-size:10px;color:#5f6673;font-style:italic;white-space:nowrap;pointer-events:none}
.vC .vC-mana{position:absolute;inset:1px 0}
.vC .vC-rd{border-top:1px solid #2a2e36;background:#171a1f;padding:4px 10px 5px;max-height:34%;overflow-y:auto;flex:none}
.vC .vC-rd-h{display:flex;gap:8px;align-items:baseline;font-size:11px;color:#8a919e;margin-bottom:3px}
.vC .vC-rd-h b{color:#e6eaf2;font-size:12px}
.vC .vC-rd-g{display:grid;grid-template-columns:110px 1fr 1fr 1fr;gap:2px 8px;align-items:start}
.vC .vC-rd-ch{font-size:10px;font-weight:700;letter-spacing:.05em;text-transform:uppercase}
.vC .vC-rd-n{font-weight:600;font-size:11.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;padding-top:2px}
.vC .vC-rd-c{display:flex;flex-wrap:wrap;gap:3px 6px;min-height:20px;align-items:center;font-size:10.5px;border-radius:3px;padding:2px 4px}
.vC .vC-rd-c.b{background:rgba(90,140,255,.07)}
.vC .vC-rd-c.d{background:rgba(255,200,80,.1)}
.vC .vC-rd-c.a{background:rgba(90,255,170,.06)}
.vC .vC-rd-c .it{display:inline-flex;align-items:center;gap:3px;white-space:nowrap}
.vC .vC-rd-c .it.cd{color:#fff;font-weight:600}
.vC .vC-rd-c .it.cd .vC-ic{outline:1.5px solid #5ad17a}
.vC .vC-rd-c .it.pers .vC-ic{outline:1.5px solid #2ec4b6}
.vC .vC-rd-c .it.ext .vC-ic{outline:1.5px solid #4ea8ff}
.vC .vC-rd-c .it.sm{color:#9aa1ad}
.vC .vC-rd-c .none{color:#6b7280;font-style:italic}
.vC .vC-leg{display:flex;flex-wrap:wrap;gap:2px 12px;padding:4px 10px;border-top:1px solid #2a2e36;font-size:10.5px;color:#9aa1ad;background:#15171b;flex:none}
.vC .vC-leg span{display:inline-flex;align-items:center;gap:4px;white-space:nowrap}
.vC .vC-leg i{display:inline-block;width:14px;height:9px;border-radius:2px}
.vC .vC-tip{position:fixed;z-index:100000;pointer-events:none;background:#0c0e11;border:1px solid #4a5160;border-radius:5px;padding:6px 8px;max-width:340px;font-size:11.5px;line-height:1.4;box-shadow:0 6px 20px rgba(0,0,0,.6);display:none;color:#d8dce3}
.vC .vC-tip .tt{display:flex;align-items:center;gap:6px;font-weight:700;color:#fff;font-size:12.5px;margin-bottom:2px}
.vC .vC-tip .k{color:#8a919e}
`;

  function esc(s) { return String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }
  function fmt(ms) {
    const neg = ms < 0; const s = Math.floor(Math.abs(ms) / 1000);
    return (neg ? '-' : '') + Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0');
  }
  function fmt1(ms) { return fmt(ms) + '.' + Math.floor(Math.abs(ms) % 1000 / 100); }
  function secs(ms) { return (ms / 1000).toFixed(ms < 10000 ? 1 : 0) + ' s'; }
  function hue(id) { let h = 0; for (const c of String(id)) h = (h * 31 + c.charCodeAt(0)) % 360; return h; }

  window.VARIANTS.C = {
    name: 'By moment',
    render(root, data) {
      // ---------- cleanup from a previous render ----------
      if (window.__vC_off) { try { window.__vC_off(); } catch (e) { /* ignore */ } }
      const offs = [];
      window.__vC_off = () => { offs.forEach(f => f()); offs.length = 0; };
      if (!document.getElementById('vC-style')) {
        const st = document.createElement('style'); st.id = 'vC-style'; st.textContent = CSS; document.head.appendChild(st);
      }

      // ---------- data prep ----------
      const A = data.abilities;
      const ab = id => A[id] || { name: '#' + id };
      const isDanger = id => { const k = (A[id] && A[id].keySources) || []; return k.some(s => s !== 'MDT'); };
      const players = data.players;
      const pById = {}; players.forEach(p => { pById[p.id] = p; });
      const pName = id => (id == null ? null : pById[id] ? pById[id].name : '#' + id);
      const pCol = p => CLASS_COL[p.class] || '#ccc';
      const healer = players.find(p => p.role === 'healer') || players[0];
      const pullById = {}; data.pulls.forEach(p => { pullById[p.id] = p; });
      const runEnd = data.run.durationMs;
      const lanes = data.lanes;
      const cat = id => (A[id] && A[id].category) || null;

      const P = {}; // per-player derived
      players.forEach(p => {
        const L = lanes[p.id];
        const mit = L.casts.filter(c => MITIGATION[c.abilityId]).map(c => ({ t: c.t, e: c.t + MITIGATION[c.abilityId].dur, id: c.abilityId }));
        const debuffs = L.debuffs.filter(d => (A[d.abilityId] && A[d.abilityId].dispelType) || isDanger(d.abilityId));
        const acts = L.casts.concat(L.cooldowns).map(c => c.t).sort((a, b) => a - b);
        const dead = L.deaths.map(d => {
          const nx = acts.find(t => t > d.t + 1000);
          return { t: d.t, e: nx != null ? nx : runEnd, d };
        });
        P[p.id] = { L, mit, debuffs, dead, mitIds: new Set(mit.map(m => m.id)) };
      });

      const dangerOrBoss = c => isDanger(c.abilityId) || (pullById[c.pullId] && pullById[c.pullId].kind === 'boss');
      const pullAt = t => data.pulls.find(p => t >= p.startMs - 1000 && t <= p.endMs + 1000) || null;

      // ---------- state ----------
      const hp = new URLSearchParams(location.hash.slice(1));
      const st = {
        nd: [5, 10, 20].includes(+hp.get('nd')) ? +hp.get('nd') : 5,
        f: { death: true, near: true, spike: true, danger: true, boss: hp.get('boss') === '1' },
        tracked: new Set([healer.id]),
        sel: 0, v0: 0, v1: 20000, ph: 0,
      };
      if (hp.get('track')) hp.get('track').split(',').forEach(x => { const p = players.find(q => String(q.id) === x || q.name === x || q.role === x); if (p) st.tracked.add(p.id); });

      // ---------- Moments ----------
      let moments = [];
      function buildMoments() {
        const ev = [];
        data.spikes.forEach(s => ev.push({ kind: 'spike', s: s.startMs, e: s.endMs, spike: s }));
        players.forEach(p => {
          lanes[p.id].deaths.forEach(d => {
            const first = d.hpBeforePct.length ? d.hpBeforePct[0].t : d.t - 3000;
            ev.push({ kind: 'death', s: Math.max(first, d.t - 6000), e: d.t + 500, t: d.t, p, d });
          });
          lanes[p.id].lowHealth.forEach(l => { if (l.minHpPct <= st.nd) ev.push({ kind: 'near', s: l.t - 2000, e: l.t + 1000, t: l.t, p, l }); });
        });
        data.enemyCasts.forEach(c => {
          const dg = isDanger(c.abilityId);
          const boss = pullById[c.pullId] && pullById[c.pullId].kind === 'boss';
          if (!dg && !boss) return;
          ev.push({ kind: dg ? 'danger' : 'boss', s: c.t, e: c.t + Math.max(c.dur, 1500), t: c.t, c });
        });
        const evs = ev.filter(e => st.f[e.kind]).sort((a, b) => a.s - b.s);
        const out = []; let cur = null;
        for (const e of evs) {
          if (cur && e.s <= cur.e + MERGE_GAP && Math.max(cur.e, e.e) - cur.s <= MERGE_CAP) { cur.items.push(e); cur.e = Math.max(cur.e, e.e); }
          else { cur = { s: e.s, e: e.e, items: [e] }; out.push(cur); }
        }
        const kindN = {};
        out.forEach((m, i) => {
          m.i = i;
          m.kinds = {}; m.items.forEach(e => { m.kinds[e.kind] = (m.kinds[e.kind] || 0) + 1; });
          m.primary = KIND_ORDER.find(k => m.kinds[k]);
          m.tags = {}; KIND_ORDER.forEach(k => { if (m.kinds[k]) { kindN[k] = (kindN[k] || 0) + 1; m.tags[k] = kindN[k]; } });
          m.pull = pullAt((m.s + m.e) / 2);
          annotate(m);
        });
        moments = out;
      }

      function sumParty(a, b) { let s = 0; for (const [t, v] of data.partyDamagePerSec) if (t >= a && t < b) s += v; return s; }
      function annotate(m) {
        // top Enemy abilities: Spike tops, killing blows / Near-death hits, then the casts themselves
        const ids = [];
        const add = id => { if (id != null && !ids.includes(id)) ids.push(id); };
        m.items.filter(e => e.kind === 'spike').forEach(e => e.spike.topAbilityIds.forEach(add));
        m.items.filter(e => e.kind === 'death').forEach(e => add(e.d.abilityId));
        m.items.filter(e => e.kind === 'near').forEach(e => add(e.l.abilityId));
        m.items.filter(e => e.kind === 'danger').forEach(e => add(e.c.abilityId));
        m.items.filter(e => e.kind === 'boss').forEach(e => add(e.c.abilityId));
        m.abil = ids;
        m.dmg = sumParty(m.s, m.e + 1000);
        m.peak = Math.max(0, ...m.items.filter(e => e.kind === 'spike').map(e => e.spike.peakPctSum));
        const w0 = m.s - BDA, w1 = m.e + BDA;
        let def = 0, ext = 0; const majors = [];
        players.forEach(p => lanes[p.id].cooldowns.forEach(c => {
          if (c.t < w0 || c.t > w1) return;
          const k = cat(c.abilityId);
          if (k === 'personal') def++;
          if (k === 'external') ext++;
          if (p.id === healer.id && (k === 'raid' || (k === 'healing' && (A[c.abilityId].cooldownMs || 0) >= 60000))) majors.push(ab(c.abilityId).name);
        }));
        const deaths = m.items.filter(e => e.kind === 'death');
        const nears = m.items.filter(e => e.kind === 'near');
        const healerDead = P[healer.id].dead.some(d => d.t < m.s && d.e > m.s);
        const parts = [];
        if (deaths.length) parts.push(`<b style="color:${KIND.death.col}">${deaths.map(e => e.p.name).join(', ')} died</b>`);
        if (nears.length) parts.push(`<b style="color:${KIND.near.col}">${nears.length} Near-death</b>`);
        parts.push(def ? `${def} defensive${def > 1 ? 's' : ''} used` : '<span style="color:#ff8a7a">no defensives</span>');
        if (ext) parts.push(`${ext} external${ext > 1 ? 's' : ''}`);
        if (healerDead) parts.push('<b style="color:#ff8a7a">healer dead</b>');
        else parts.push(majors.length ? `<b style="color:#7fe39a">${[...new Set(majors)].join(', ')}</b>` : 'no healing CD');
        m.verdict = parts.join(' · ');
        m.healerDead = healerDead;
      }

      function momentTitle(m) {
        const d = m.items.find(e => e.kind === 'death');
        if (d) return `${d.p.name} died to ${ab(d.d.abilityId).name}`;
        const n = m.items.filter(e => e.kind === 'near').sort((a, b) => a.l.minHpPct - b.l.minHpPct)[0];
        if (n) return `${n.p.name} Near-death at ${n.l.minHpPct.toFixed(1)}% (${ab(n.l.abilityId).name})`;
        if (m.kinds.spike) return `Spike: party took ${Math.round(m.peak)}% HP in 5 s`;
        const c = m.items.find(e => e.kind === 'danger') || m.items[0];
        return `${ab(c.c.abilityId).name} (${c.c.sourceName})`;
      }

      // ---------- DOM skeleton ----------
      const wrap = document.createElement('div'); wrap.className = 'vC';
      root.appendChild(wrap);
      wrap.innerHTML = `
        <div class="vC-head"></div>
        <div class="vC-ov"><div class="vC-ov-in"></div></div>
        <div class="vC-list"><div class="vC-filt"></div><div class="vC-lhint"></div><div class="vC-items"></div></div>
        <div class="vC-det">
          <div class="vC-dh"></div>
          <div class="vC-sc"><div class="vC-stk"></div><div class="vC-mx"></div></div>
          <div class="vC-rd"></div>
          <div class="vC-leg"></div>
        </div>
        <div class="vC-tip"></div>`;
      const $ = s => wrap.querySelector(s);
      const headEl = $('.vC-head'), ovEl = $('.vC-ov-in'), filtEl = $('.vC-filt'), hintEl = $('.vC-lhint'), itemsEl = $('.vC-items');
      const dhEl = $('.vC-dh'), scEl = $('.vC-sc'), stkEl = $('.vC-stk'), mxEl = $('.vC-mx'), rdEl = $('.vC-rd'), legEl = $('.vC-leg'), tipEl = $('.vC-tip');

      // tooltip registry
      const tips = { o: [], l: [], d: [], r: [] };
      const reg = (ns, o) => { tips[ns].push(o); return `data-t="${ns}${tips[ns].length - 1}"`; };

      function icon(id, size) {
        const a = ab(id); size = size || 16;
        const words = a.name.replace(/[^A-Za-z ]/g, '').split(' ').filter(Boolean);
        const ini = ((words[0] || '?')[0] + (words[1] ? words[1][0] : (words[0] || '')[1] || '')).toUpperCase();
        const img = a.icon ? `<img src="${ICON + a.icon}" alt="" loading="lazy" onerror="this.remove()">` : '';
        return `<span class="vC-ic" style="width:${size}px;height:${size}px;font-size:${Math.round(size * 0.5)}px;line-height:${size}px;background:hsl(${hue(id)},45%,34%)">${ini}${img}</span>`;
      }

      // ---------- header ----------
      function drawHead() {
        const roleL = { tank: 'T', healer: 'H', dps: 'D' };
        headEl.innerHTML = `
          <span class="vC-title">${esc(data.run.title)}</span>
          <span class="vC-dim">${fmt(runEnd)} · ${data.run.timed ? 'timed' : 'depleted'} · ${data.pulls.length} Pulls</span>
          <span class="vC-grp"><span class="vC-dim">Tracked players:</span>${players.map(p => `
            <span class="vC-pchip ${st.tracked.has(p.id) ? 'on' : ''}" data-track="${p.id}" title="Click to ${st.tracked.has(p.id) ? 'untrack' : 'track'} ${esc(p.name)}">
              <span class="r">${roleL[p.role] || '?'}</span><span style="color:${pCol(p)}">${esc(p.name)}</span><span class="st">${st.tracked.has(p.id) ? '●' : '○'}</span></span>`).join('')}
          </span>
          <span class="vC-grp"><span class="vC-dim">Near-death ≤</span>${[5, 10, 20].map(v => `<button class="${st.nd === v ? 'on' : ''}" data-nd="${v}">${v}%</button>`).join('')}</span>`;
      }

      // ---------- overview ----------
      const pdMax = Math.max(1, ...data.partyDamagePerSec.map(x => x[1]));
      function drawOverview() {
        tips.o = [];
        const X = t => (t / runEnd * 100).toFixed(3) + '%';
        let h = '';
        data.pulls.forEach(p => {
          h += `<div class="vC-ov-pull ${p.kind}" style="left:${X(p.startMs)};width:calc(${X(p.endMs - p.startMs)} - 1px)" ${reg('o', { title: `Pull ${p.id}: ${p.name}`, t: p.startMs, dur: p.endMs - p.startMs, extra: p.kind === 'boss' ? 'Boss' : 'Trash' })}>${p.kind === 'boss' ? '☠ ' : ''}${esc(p.name)}</div>`;
        });
        const pts = data.partyDamagePerSec.map(([t, v]) => `${(t / 1000).toFixed(0)},${(100 - v / pdMax * 100).toFixed(1)}`);
        const W = (runEnd / 1000).toFixed(0);
        h += `<svg viewBox="0 0 ${W} 100" preserveAspectRatio="none"><polyline points="${pts.join(' ')}" fill="none" stroke="#e46a8f" stroke-width="1" vector-effect="non-scaling-stroke" opacity=".85"/>
          ${data.spikes.map(s => `<rect x="${s.startMs / 1000}" y="0" width="${(s.endMs - s.startMs) / 1000}" height="100" fill="#ff5fb0" opacity=".18"/>`).join('')}</svg>`;
        moments.forEach(m => {
          h += `<div class="vC-ov-m ${m.i === st.sel ? 'sel' : ''}" data-m="${m.i}" style="left:${X((m.s + m.e) / 2)};background:${KIND[m.primary].col}" ${reg('o', { title: momentTitle(m), t: m.s, dur: m.e - m.s, extra: 'Click to open this Moment' })}></div>`;
        });
        h += `<div class="vC-ov-view" style="left:${X(Math.max(0, st.v0))};width:${X(Math.min(runEnd, st.v1) - Math.max(0, st.v0))}"></div>`;
        h += `<div class="vC-ov-ph" style="left:${X(st.ph)}"></div>`;
        ovEl.innerHTML = h;
      }

      // ---------- Moment list ----------
      function drawFilters() {
        const all = {}; // count Moments if only that kind were on, approximated by event count
        filtEl.innerHTML = KIND_ORDER.map(k => `<span class="vC-chip ${st.f[k] ? 'on' : ''}" data-f="${k}"><i style="background:${KIND[k].col}"></i>${k === 'near' ? `Near-death ≤${st.nd}%` : KIND[k].label}${k === 'boss' ? ' (other)' : ''}</span>`).join('');
        void all;
        hintEl.innerHTML = `${moments.length} Moments · <b style="color:#cfd6e4">J</b> next · <b style="color:#cfd6e4">K</b> previous`;
      }
      function drawList() {
        tips.l = [];
        let h = '', lastPull = undefined;
        moments.forEach(m => {
          if (m.pull !== lastPull) {
            lastPull = m.pull;
            h += `<div class="vC-pullsep ${m.pull ? m.pull.kind : ''}">${m.pull ? `${m.pull.kind === 'boss' ? '☠ Boss' : 'Trash'} · ${esc(m.pull.name)}` : 'Between Pulls'}</div>`;
          }
          const badges = KIND_ORDER.filter(k => m.kinds[k]).map(k => `<span class="vC-badge" style="background:${KIND[k].col}">${KIND[k].short}${m.kinds[k] > 1 ? ' ×' + m.kinds[k] : ''}</span>`).join('');
          const abil = m.abil.slice(0, 3).map(id => `<span>${icon(id, 14)}${esc(ab(id).name)}</span>`).join('');
          h += `<div class="vC-mi ${m.i === st.sel ? 'sel' : ''}" data-m="${m.i}">
            <div class="vC-mi-top"><span class="vC-mi-t">${fmt(m.s)}</span>${badges}${m.dmg >= 1 ? `<span class="vC-dim" style="margin-left:auto;font-size:10.5px" title="Party damage taken during the Moment, sum of % max HP">${Math.round(m.dmg)}%</span>` : ''}</div>
            <div class="vC-mi-ab">${abil}</div>
            <div class="vC-mi-v">${m.verdict}</div></div>`;
        });
        itemsEl.innerHTML = h || '<div style="padding:12px;color:#8a919e">No Moments match the filters.</div>';
      }
      function scrollListToSel() {
        const el = itemsEl.querySelector('.vC-mi.sel');
        if (!el) return;
        const top = el.offsetTop - itemsEl.offsetTop, bot = top + el.offsetHeight;
        if (top < itemsEl.scrollTop + 24 || bot > itemsEl.scrollTop + itemsEl.clientHeight) itemsEl.scrollTop = top - itemsEl.clientHeight / 3;
      }

      // ---------- packing ----------
      function pack(items, maxLanes) {
        // items: {x, w, wSmall}; returns lane count; sets it.lane and it.small
        const right = [];
        for (const it of items) {
          let lane = right.findIndex(r => r + 3 <= it.x);
          if (lane < 0 && right.length < maxLanes) { lane = right.length; right.push(-1e9); }
          if (lane < 0 && it.wSmall != null) { it.small = true; lane = right.findIndex(r => r + 2 <= it.x); }
          if (lane < 0) { it.small = it.wSmall != null; lane = right.indexOf(Math.min(...right)); }
          it.lane = lane; right[lane] = it.x + (it.small ? it.wSmall : it.w);
        }
        return Math.max(1, right.length);
      }

      // ---------- detail ----------
      function moment() { return moments[st.sel]; }
      function setMoment(i, opts) {
        if (!moments.length) return;
        st.sel = Math.max(0, Math.min(moments.length - 1, i));
        const m = moment();
        st.v0 = m.s - PAD; st.v1 = m.e + PAD;
        st.ph = m.s;
        drawOverview(); drawList(); drawDetail(); drawReadout();
        if (!opts || opts.scroll !== false) scrollListToSel();
      }

      function trackRect() { const el = stkEl.querySelector('.vC-axis .vC-trk'); return el ? el.getBoundingClientRect() : { left: 0, width: 1 }; }

      function drawDetail() {
        tips.d = [];
        const m = moment();
        if (!m) { dhEl.innerHTML = '<div class="vC-dim">No Moment selected.</div>'; stkEl.innerHTML = ''; mxEl.innerHTML = ''; return; }
        const v0 = st.v0, v1 = st.v1, span = v1 - v0;
        const W = Math.max(200, scEl.clientWidth - LABEL_W - 8);
        const X = t => (t - v0) / span * 100;
        const xp = t => (t - v0) / span * W;
        const L = (t) => `left:${X(t).toFixed(3)}%`;
        const LW = (t, e) => { const a = Math.max(t, v0 - span * 0.02), b = Math.min(e, v1 + span * 0.02); return `left:${X(a).toFixed(3)}%;width:${Math.max(0, X(b) - X(a)).toFixed(3)}%`; };
        const inV = (t, e) => (e == null ? t >= v0 - 500 && t <= v1 + 500 : t < v1 && e > v0);
        const bb = { b: [m.s - BDA, m.s], d: [m.s, Math.max(m.e, m.s + 500)], a: [m.e, m.e + BDA] };
        const bandsHTML = (labels) => Object.entries(bb).map(([k, [a, b]]) => `<div class="vC-band ${k}" style="${LW(a, b)}"></div>` +
          (labels ? `<div class="vC-blab" style="left:calc(${X(a).toFixed(2)}% + 3px);color:${k === 'd' ? '#f6cf6a' : k === 'b' ? '#8fb0ff' : '#7fe3b0'}">${k === 'b' ? 'before' : k === 'd' ? 'during' : 'after'}</div>` : '')).join('');
        const phHTML = st.ph >= v0 && st.ph <= v1 ? `<div class="vC-ph" style="${L(st.ph)}"></div>` : '';

        // header
        const pull = m.pull;
        dhEl.innerHTML = `
          <div class="vC-dh-main">
            <div class="vC-dh-t">${fmt(m.s)}–${fmt(m.e)} · ${esc(momentTitle(m))} ${pull ? `<span style="font-size:12px;font-weight:400;color:${pull.kind === 'boss' ? '#d9b8ff' : '#aeb5c2'}">· ${pull.kind === 'boss' ? '☠ ' : ''}${esc(pull.name)}</span>` : ''}</div>
            <div class="vC-dh-v">${KIND_ORDER.filter(k => m.kinds[k]).map(k => `<span class="vC-badge" style="background:${KIND[k].col}">${KIND[k].short}${m.kinds[k] > 1 ? ' ×' + m.kinds[k] : ''}</span>`).join(' ')} ${m.verdict} · <span class="vC-dim">party took ${Math.round(m.dmg)}% HP over the Moment</span></div>
          </div>
          <div class="vC-dh-ctl">
            <div class="row">
              <button data-act="pspike" title="Previous Spike">◀ Spike</button><button data-act="nspike" title="Next Spike">Spike ▶</button>
              <span style="width:6px"></span>
              <button data-act="zout" title="Zoom out">−</button><button data-act="zin" title="Zoom in">+</button><button data-act="zreset" title="Back to the Moment window (−10 s … +10 s)">±10 s</button>
            </div>
            <div class="row"><span class="vC-dim">window ${secs(span)} · wheel zoom · drag pan · click = playhead</span>
              <span class="vC-ph-read" data-act="seek" title="Stand-in for seeking the Footage">▶ Footage → ${fmt1(st.ph)}</span></div>
          </div>`;

        // axis + Enemy abilities (sticky)
        const step = [1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000].find(s => span / s <= W / 64) || 600000;
        let ax = bandsHTML(true);
        for (let t = Math.ceil(v0 / step) * step; t <= v1; t += step) ax += `<div class="vC-tk" style="${L(t)}"><span style="position:relative;top:7px">${fmt(t)}</span></div>`;
        data.spikes.forEach(s => { if (inV(s.startMs, s.endMs)) ax += `<div class="vC-sp" style="${LW(s.startMs, s.endMs)}" ${reg('d', { title: 'Spike', t: s.startMs, dur: s.endMs - s.startMs, extra: `Party took ${Math.round(s.peakPctSum)}% of max HP in 5 s<br>Top: ${s.topAbilityIds.map(i => esc(ab(i).name)).join(', ')}` })}></div>`; });
        ax += phHTML;

        const ecs = data.enemyCasts.filter(c => dangerOrBoss(c) && inV(c.t, c.t + Math.max(c.dur, 1)))
          .map(c => { const nm = ab(c.abilityId).name; return { c, x: xp(c.t), w: 20 + nm.length * 5.6, wSmall: 17 }; });
        { const lastAt = {}; ecs.forEach(it => { const k = it.c.abilityId; if (lastAt[k] != null && it.x - lastAt[k] < 260) { it.w = 17; it.rep = true; } else lastAt[k] = it.x; }); }
        const eLanes = pack(ecs, 3);
        let en = bandsHTML(false);
        ecs.forEach(it => {
          const c = it.c, dg = isDanger(c.abilityId), top = 2 + it.lane * 19;
          if (c.dur > 0) en += `<div class="vC-cbar" style="${LW(c.t, c.t + c.dur)};top:${top + 16}px;background:${dg ? '#f2cf4a' : '#a58bff'}"></div>`;
          en += `<div class="vC-en ${dg ? '' : 'minor'} ${c.interrupted ? 'int' : ''}" style="${L(c.t)};top:${top}px" ${reg('d', { id: c.abilityId, t: c.t, dur: c.dur, src: c.sourceName, tgt: '—', extra: `${dg ? 'Dangerous' : 'Boss Pull, not flagged dangerous'} (${(ab(c.abilityId).keySources || []).join(', ') || 'no source'})${c.interrupted ? '<br><b>Interrupted</b>' : ''}` })}>${icon(c.abilityId, 15)}${it.small || it.rep ? '' : esc(ab(c.abilityId).name)}</div>`;
        });
        if (!ecs.length) en += '<div class="vC-empty">No dangerous Enemy abilities in this window</div>';
        en += phHTML;
        stkEl.innerHTML = `<div class="vC-row vC-axis"><div class="vC-lab">Time from Key start</div><div class="vC-trk">${ax}</div></div>
          <div class="vC-row"><div class="vC-lab">Enemy abilities</div><div class="vC-trk" style="height:${eLanes * 19 + 4}px">${en}</div></div>`;

        // ---------- matrix ----------
        const order = players.slice().sort((a, b) => {
          const r = p => (p.id === healer.id ? 0 : p.role === 'tank' ? 1 : 2);
          return (st.tracked.has(a.id) ? 0 : 10) + r(a) - ((st.tracked.has(b.id) ? 0 : 10) + r(b));
        });
        let mx = `<div class="vC-ovl">${bandsHTML(false)}`;
        players.forEach(p => {
          lanes[p.id].deaths.forEach(d => { if (inV(d.t)) mx += `<div class="vC-vl" style="${L(d.t)};border-color:${KIND.death.col}"></div>`; });
          lanes[p.id].lowHealth.forEach(l => { if (l.minHpPct <= st.nd && inV(l.t)) mx += `<div class="vC-vl" style="${L(l.t)};border-color:${KIND.near.col}"></div>`; });
        });
        mx += phHTML + '</div>';

        const row = (label, h, inner, extraStyle) => `<div class="vC-row" style="${extraStyle || ''}"><div class="vC-lab">${label}</div><div class="vC-trk" style="height:${h}px">${inner}</div></div>`;
        const empty = txt => `<div class="vC-empty">${txt}</div>`;
        const deadBars = p => P[p.id].dead.filter(d => inV(d.t, d.e)).map(d => `<div class="vC-bar dead" style="${LW(d.t, d.e)}" ${reg('d', { title: `${p.name} dead`, t: d.t, dur: d.e - d.t, extra: d.e >= runEnd ? 'Not back before the Run ended' : 'Until their next cast (released / resurrected)' })}>dead</div>`).join('');

        function heat(p, full) {
          let h = '';
          lanes[p.id].damagePerSec.forEach(([t, v]) => {
            if (!inV(t, t + 1000)) return;
            const a = Math.min(1, Math.pow(v / 80, 0.8));
            h += `<div class="vC-heat" style="${LW(t, t + 1000)};background:rgba(255,${Math.round(120 - 80 * a)},50,${(0.1 + 0.85 * a).toFixed(2)})" ${reg('d', { title: 'Damage taken', t, dur: 1000, src: 'Enemies', tgt: p.name, extra: `<b>${v.toFixed(1)}%</b> of max HP in this second` })}></div>`;
          });
          // hp dips: death recap points + Near-death minimum
          if (full) lanes[p.id].deaths.forEach(d => d.hpBeforePct.forEach(x => { if (inV(x.t)) h += `<div class="vC-hp" style="${L(x.t)};top:${(2 + (1 - x.hpPct / 100) * (full - 4)).toFixed(1)}px" ${reg('d', { id: x.abilityId, t: x.t, src: '?', tgt: p.name, extra: `Hit for ${Math.round(x.amount / 1000)}k → <b>${x.hpPct}%</b> HP` })}></div>`; }));
          lanes[p.id].deaths.forEach(d => { if (inV(d.t)) h += `<div class="vC-mk death" style="${L(d.t)}" ${reg('d', { title: `Death: ${p.name}`, t: d.t, src: d.sourceName, tgt: p.name, extra: `Killing blow: <b>${esc(ab(d.abilityId).name)}</b><br>Last hits: ${d.hpBeforePct.map(x => `${fmt(x.t)} ${esc(ab(x.abilityId).name)} → ${x.hpPct}%`).join('<br>')}` })}>✖ died</div>`; });
          lanes[p.id].lowHealth.forEach(l => {
            if (!inV(l.t)) return;
            const on = l.minHpPct <= st.nd;
            h += `<div class="vC-mk ${on ? 'near' : 'weak'}" style="${L(l.t)}" ${reg('d', { title: on ? `Near-death: ${p.name}` : `HP dip (above the ${st.nd}% Near-death threshold)`, t: l.t, src: l.sourceName, tgt: p.name, extra: `${esc(ab(l.abilityId).name)} took them to <b>${l.minHpPct}%</b><br>${l.recoveredMs != null ? `Back above 50% after ${secs(l.recoveredMs)}` : 'Did not recover above 50%'}` })}>◆${on ? ' ' + Math.round(l.minHpPct * 10) / 10 + '%' : ''}</div>`;
          });
          return h + deadBars(p);
        }

        function barLanes(list, cls, laneH, maxL, tipFn, labelFn) {
          const its = list.map(b => ({ b, x: xp(b.t), w: Math.max(2, xp(b.e) - xp(b.t)) }));
          const n = pack(its, maxL);
          let h = '';
          its.forEach(it => {
            const lbl = labelFn ? labelFn(it.b, it.w) : '';
            h += `<div class="vC-bar ${typeof cls === 'function' ? cls(it.b) : cls}" style="${LW(it.b.t, it.b.e)};top:${2 + it.lane * laneH}px" ${reg('d', tipFn(it.b))}>${lbl}</div>`;
          });
          return { h, n };
        }
        const nameIn = (id, w) => (w > 22 ? icon(id, 11) : '') + (w > 70 ? esc(ab(id).name) : '');

        function iconRow(list, maxL, clsFn, tipFn, named) {
          const its = list.map(c => ({ c, x: xp(c.t) - 8, w: named ? 22 + ab(c.abilityId).name.length * 5.4 : 18, wSmall: named ? 18 : null }));
          const dense = its.length > (W / 18) * maxL;
          if (dense) return { h: its.map(it => `<div class="vC-dtick" style="${L(it.c.t)}" ${reg('d', tipFn(it.c))}></div>`).join(''), n: 1 };
          const n = pack(its, maxL);
          return {
            h: its.map(it => `<div class="vC-icm ${clsFn ? clsFn(it.c) : ''}" style="left:${(X(it.c.t) - 0).toFixed(3)}%;margin-left:-8px;top:${2 + it.lane * 19}px" ${reg('d', tipFn(it.c))}>${icon(it.c.abilityId, 16)}${named && !it.small ? esc(ab(it.c.abilityId).name) : ''}</div>`).join(''), n,
          };
        }

        const buffTip = p => b => ({ id: b.abilityId, t: b.t, dur: b.e - b.t, src: pName(b.sourceId) || p.name, tgt: p.name, extra: cat(b.abilityId) ? `Category: ${cat(b.abilityId)}` : '' });
        const pressTip = p => c => ({ id: c.abilityId, t: c.t, src: p.name, tgt: c.targetId != null ? pName(c.targetId) : 'self', extra: `${cat(c.abilityId) ? `Category: ${cat(c.abilityId)} · ` : ''}${A[c.abilityId] && A[c.abilityId].cooldownMs ? `CD ${secs(A[c.abilityId].cooldownMs)}` : (c.dur ? `cast ${secs(c.dur)}` : 'instant')}` });
        const pressTicks = (p, list) => list.map(c => `<div class="vC-press" style="${L(c.t)}" ${reg('d', pressTip(p)(c))}></div>`).join('');

        function uptime(intervals, a, b) {
          const iv = intervals.map(x => [Math.max(a, x.t), Math.min(b, x.e)]).filter(x => x[1] > x[0]).sort((x, y) => x[0] - y[0]);
          let tot = 0, ce = -Infinity, cs = 0;
          iv.forEach(([s, e]) => { if (s > ce) { if (ce > cs) tot += ce - cs; cs = s; ce = e; } else ce = Math.max(ce, e); });
          if (ce > cs && ce !== -Infinity) tot += ce - cs;
          return tot / (b - a);
        }

        let blocks = '';
        order.forEach(p => {
          const D = P[p.id], Lp = D.L;
          const buffs = Lp.buffs.map(b => ({ ...b, e: b.t + b.dur })).filter(b => inV(b.t, b.e));
          const cds = Lp.cooldowns.filter(c => inV(c.t));
          const persBuffs = buffs.filter(b => cat(b.abilityId) === 'personal' && b.sourceId === p.id);
          const persPress = cds.filter(c => cat(c.abilityId) === 'personal');
          if (!st.tracked.has(p.id)) {
            // condensed: damage heat + Near-death/death + defensives only
            const db = barLanes(persBuffs, 'def', 0, 1, buffTip(p), () => '');
            const defs = db.h.replace(/top:2px/g, 'top:auto;bottom:1px;height:5px');
            blocks += `<div class="vC-cond"><div class="vC-row"><div class="vC-lab"><span class="nm" style="color:${pCol(p)}" title="${esc(p.spec + ' ' + p.class + ' · ' + p.role)}">${esc(p.name)}</span><button class="vC-x" style="margin-left:auto" data-track="${p.id}" title="Track ${esc(p.name)}: show the full rows">+ track</button></div>
              <div class="vC-trk" style="height:22px">${heat(p, 0)}${defs}${pressTicks(p, persPress).replace(/class="vC-press"/g, 'class="vC-press" style="opacity:.5"').replace(/" style="opacity:.5" style="/g, '" style="opacity:.5;')}</div></div></div>`;
            return;
          }
          const isTank = p.role === 'tank';
          const a = Math.max(v0, 0), b = v1;
          // summary line
          const sum = [];
          if (isTank) {
            const up = uptime(D.mit, a, b);
            const mitName = D.mit.length ? ab(D.mit[0].id).name : 'Active mitigation';
            sum.push(`<b>${esc(mitName)} up ${Math.round(up * 100)}%</b> of window` + (up < 0.6 ? ' <span class="warn">(gaps)</span>' : ''));
          }
          const defNames = [...new Set(Lp.buffs.filter(x => cat(x.abilityId) === 'personal' && x.sourceId === p.id).map(x => x.abilityId))];
          defNames.forEach(id => {
            const u = uptime(Lp.buffs.filter(x => x.abilityId === id).map(x => ({ t: x.t, e: x.t + x.dur })), a, b);
            if (u > 0) sum.push(`${esc(ab(id).name)} ${Math.round(u * 100)}%`);
          });
          if (!isTank && !sum.length) sum.push('<span class="warn">no personal defensive up in window</span>');
          if (p.usesMana && Lp.mana.length) {
            const mv = t => { let v = null; for (const [tt, x] of Lp.mana) { if (tt <= t) v = x; else break; } return v; };
            const m0 = mv(m.s), m1 = mv(m.e + BDA);
            if (m0 != null) sum.push(`mana ${Math.round(m0)}% → ${Math.round(m1)}%`);
          }
          const nCasts = Lp.casts.filter(c => c.t >= m.s - BDA && c.t <= m.e + BDA).length;
          sum.push(`${nCasts} casts in ±5 s`);

          let rows = '';
          rows += row('Damage · HP · deaths', 22, heat(p, 22));
          if (isTank) {
            // stacks of active mitigation, plus red gaps where none is up
            const evs = []; D.mit.forEach(x => { if (inV(x.t, x.e)) { evs.push([x.t, 1]); evs.push([x.e, -1]); } });
            evs.sort((x, y) => x[0] - y[0] || x[1] - y[1]);
            let h = '', n = 0, last = v0 - span; const segs = [];
            evs.forEach(([t, d]) => { if (t > last) segs.push({ t: last, e: t, n }); n += d; last = t; });
            segs.push({ t: last, e: v1 + span, n });
            segs.forEach(s => {
              if (!inV(s.t, s.e)) return;
              const nm = D.mit.length ? ab(D.mit[0].id).name : 'Active mitigation';
              if (s.n > 0) h += `<div class="vC-bar mit" style="${LW(s.t, s.e)};top:3px;height:16px;opacity:${(0.45 + 0.2 * Math.min(3, s.n)).toFixed(2)}" ${reg('d', { title: `${nm} ×${s.n}`, t: s.t, dur: s.e - s.t, src: p.name, tgt: 'self', extra: `${s.n} stack${s.n > 1 ? 's' : ''} (derived from casts, ${secs(MITIGATION[D.mit[0].id].dur)} each)` })}>${xp(s.e) - xp(s.t) > 24 ? '×' + s.n : ''}</div>`;
              else if (s.e - s.t > 300) h += `<div class="vC-bar gap" style="${LW(s.t, s.e)};top:3px;height:16px" ${reg('d', { title: `No ${nm}`, t: Math.max(s.t, v0), dur: Math.min(s.e, v1) - Math.max(s.t, v0), src: p.name, tgt: 'self', extra: 'Gap in active mitigation' })}>${xp(Math.min(s.e, v1)) - xp(Math.max(s.t, v0)) > 40 ? 'no ' + esc(nm) : ''}</div>`;
            });
            h += pressTicks(p, Lp.casts.filter(c => MITIGATION[c.abilityId] && inV(c.t))).replace(/vC-press"/g, 'vC-press" data-x="1"');
            rows += row(`<span style="color:#ffb070;font-weight:600">Active mitigation</span>`, 22, h || empty('none'));
          }
          // defensives: uptime bars + press ticks
          {
            const r = barLanes(persBuffs, 'def', 14, 2, buffTip(p), (b, w) => nameIn(b.abilityId, w));
            rows += row('Defensives <span class="vC-dim">&nbsp;(personal)</span>', Math.max(18, r.n * 14 + 4), r.h + pressTicks(p, persPress) + (persBuffs.length || persPress.length ? '' : empty('no personal defensive in window')));
          }
          // externals / raid CDs: received bars (from others) + given ticks
          {
            const inB = buffs.filter(b => (cat(b.abilityId) === 'external' || cat(b.abilityId) === 'raid') && b.sourceId !== p.id);
            const out = cds.filter(c => cat(c.abilityId) === 'external' || (cat(c.abilityId) === 'raid'));
            const r = barLanes(inB, b => (cat(b.abilityId) === 'external' ? 'ext' : 'raid'), 14, 2, buffTip(p), (b, w) => (w > 22 ? icon(b.abilityId, 11) : '') + (w > 70 ? '← ' + esc(pName(b.sourceId)) : ''));
            const o = iconRow(out, 1, c => (cat(c.abilityId) === 'external' ? 'ext' : 'raidcd'), c => ({ ...pressTip(p)(c), tgt: c.targetId != null ? pName(c.targetId) : 'party' }), true);
            const h = Math.max(18, r.n * 14 + 4, out.length ? 21 : 0);
            rows += row('Externals in ← / out →', h, r.h + o.h.replace(/top:2px/g, 'top:1px') + (inB.length || out.length ? '' : empty('no externals in or out (none were cast in this Run)')));
          }
          // healing CDs: presses with names + uptime bars (e.g. Ascendance)
          {
            const hb = buffs.filter(b => cat(b.abilityId) === 'healing' && b.sourceId === p.id && (A[b.abilityId].cooldownMs || 0) >= 45000);
            const hp2 = cds.filter(c => cat(c.abilityId) === 'healing');
            const r = barLanes(hb, 'heal', 0, 1, buffTip(p), () => '');
            const o = iconRow(hp2, 2, () => 'cd', pressTip(p), true);
            rows += row('Healing cooldowns', Math.max(21, o.n * 19 + 4), r.h.replace(/top:2px/g, 'top:auto;bottom:0;height:4px;') + o.h + (hb.length || hp2.length ? '' : empty('none pressed')));
          }
          // debuffs (dispellable + from dangerous Enemy abilities)
          {
            const dl = D.debuffs.map(x => ({ ...x, e: x.t + x.dur })).filter(x => inV(x.t, x.e));
            const r = barLanes(dl, x => (A[x.abilityId] && A[x.abilityId].dispelType ? 'disp' : 'dang'), 14, 3, x => ({
              id: x.abilityId, t: x.t, dur: x.dur, src: x.sourceName, tgt: p.name,
              extra: `${A[x.abilityId] && A[x.abilityId].dispelType ? `Dispellable (${A[x.abilityId].dispelType})` : 'From a dangerous Enemy ability'}${x.stacks > 1 ? ` · ${x.stacks} stacks` : ''}${x.dispelledBy != null ? `<br>Dispelled by <b>${esc(pName(x.dispelledBy))}</b>` : ''}`,
            }), (x, w) => nameIn(x.abilityId, w) + (x.dispelledBy != null && w > 90 ? ' ✓' : ''));
            rows += row('Debuffs', Math.max(18, r.n * 14 + 4), r.h + (dl.length ? '' : empty('no dispellable or dangerous debuffs')));
          }
          // casts: everything pressed (+ dispels / interrupts, which live in cooldowns)
          {
            const util = cds.filter(c => cat(c.abilityId) === 'dispel' || cat(c.abilityId) === 'interrupt');
            const cl = Lp.casts.filter(c => inV(c.t) && !D.mitIds.has(c.abilityId)).concat(util).sort((x, y) => x.t - y.t);
            const r = iconRow(cl, 2, c => (cat(c.abilityId) === 'dispel' ? 'disp' : cat(c.abilityId) === 'interrupt' ? 'intr' : ''), pressTip(p), false);
            rows += row(`Casts <span class="vC-dim">&nbsp;(${cl.length})</span>`, Math.max(20, r.n * 19 + 2), r.h + (cl.length ? '' : empty('no casts')));
          }
          if (p.usesMana) {
            const pts = Lp.mana.filter(([t]) => t >= v0 - 5000 && t <= v1 + 5000);
            const mpts = pts.map(([t, v]) => `${(X(t) * 10).toFixed(1)},${(100 - v).toFixed(1)}`).join(' ');
            const marks = pts.filter(([t]) => inV(t)).map(([t, v]) => `<div style="position:absolute;${L(t)};top:0;bottom:0;width:6px;margin-left:-3px" ${reg('d', { title: `Mana ${Math.round(v)}%`, t, src: p.name, tgt: '' })}></div>`).join('');
            rows += row('Mana', 20, `<svg class="vC-mana" viewBox="0 0 1000 100" preserveAspectRatio="none" style="width:100%;height:18px"><polyline points="${mpts}" fill="none" stroke="#4d8dff" stroke-width="1.5" vector-effect="non-scaling-stroke"/><line x1="0" x2="1000" y1="50" y2="50" stroke="#2a3140" stroke-dasharray="4 4" vector-effect="non-scaling-stroke"/></svg>${marks}`);
          }
          blocks += `<div class="vC-pb ${p.role}">
            <div class="vC-ph2"><span class="nm" style="color:${pCol(p)}">${esc(p.name)}</span><span class="vC-dim">${esc(p.spec)} ${esc(p.class)} · ${p.role}${p.id === healer.id ? ' (you)' : ''}</span>
              <span class="sum">${sum.join(' · ')}</span>${p.id === healer.id ? '' : `<button class="vC-x" data-track="${p.id}" title="Untrack: condense to one row">− untrack</button>`}</div>
            ${rows}</div>`;
        });
        mxEl.innerHTML = mx + blocks;
      }

      // ---------- before / during / after readout ----------
      function drawReadout() {
        tips.r = [];
        const m = moment();
        if (!m) { rdEl.innerHTML = ''; return; }
        const bands = [['b', 'Before', m.s - BDA, m.s], ['d', 'During', m.s, m.e + 1], ['a', 'After', m.e + 1, m.e + BDA]];
        const order = players.filter(p => st.tracked.has(p.id)).sort((a, b) => (a.id === healer.id ? -1 : b.id === healer.id ? 1 : 0));
        let g = `<div></div>${bands.map(([k, lab, a, b]) => `<div class="vC-rd-ch" style="color:${k === 'd' ? '#f6cf6a' : k === 'b' ? '#8fb0ff' : '#7fe3b0'}">${lab} <span class="vC-dim" style="font-weight:400;text-transform:none;letter-spacing:0">${fmt(a)}–${fmt(b)}</span></div>`).join('')}`;
        order.forEach(p => {
          const Lp = lanes[p.id];
          g += `<div class="vC-rd-n" style="color:${pCol(p)}">${esc(p.name)} <span class="vC-dim" style="font-weight:400">${p.role}</span></div>`;
          bands.forEach(([k, , a, b]) => {
            const cds = Lp.cooldowns.filter(c => c.t >= a && c.t < b);
            const casts = Lp.casts.filter(c => c.t >= a && c.t < b);
            const groups = new Map();
            cds.forEach(c => { const g2 = groups.get(c.abilityId) || { id: c.abilityId, cd: true, ts: [], tg: [] }; g2.ts.push(c.t); g2.tg.push(c.targetId); groups.set(c.abilityId, g2); });
            casts.forEach(c => { if (groups.has(c.abilityId)) return; const g2 = groups.get('c' + c.abilityId) || { id: c.abilityId, cd: false, ts: [], tg: [] }; g2.ts.push(c.t); g2.tg.push(c.targetId); groups.set('c' + c.abilityId, g2); });
            const dead = P[p.id].dead.find(d => d.t < b && d.e > a);
            let h = '';
            [...groups.values()].sort((x, y) => (y.cd - x.cd) || (x.ts[0] - y.ts[0])).forEach(gr => {
              const k2 = cat(gr.id);
              const cls = gr.cd ? (k2 === 'personal' ? 'cd pers' : k2 === 'external' ? 'cd ext' : 'cd') : 'sm';
              h += `<span class="it ${cls}" ${reg('r', { id: gr.id, t: gr.ts[0], src: p.name, tgt: gr.tg.map(x => (x == null ? 'self' : pName(x))).filter((v, i, s) => s.indexOf(v) === i).join(', '), extra: `${gr.cd ? `Cooldown (${k2})` : 'Cast'} pressed at ${gr.ts.map(fmt1).join(', ')}` })}>${icon(gr.id, 15)}${gr.cd ? esc(ab(gr.id).name) : ''}${gr.ts.length > 1 ? '×' + gr.ts.length : ''}</span>`;
            });
            if (dead) h = `<span class="it" style="color:#ff8a7a;font-weight:700">dead${dead.t >= a ? ' at ' + fmt(dead.t) : ''}</span>` + h;
            if (!h) h = '<span class="none">nothing pressed</span>';
            else if (![...groups.values()].some(x => x.cd)) h = '<span class="none" style="color:#ff9f8f">no cooldown ·</span>' + h;
            g += `<div class="vC-rd-c ${k}">${h}</div>`;
          });
        });
        rdEl.innerHTML = `<div class="vC-rd-h"><b>What did I press?</b><span>5 s before, during and 5 s after the Moment · cooldowns named, other casts as icons</span></div><div class="vC-rd-g">${g}</div>`;
      }

      function drawLegend() {
        const sw = (bg, bd) => `<i style="background:${bg};${bd ? 'border:1px solid ' + bd : ''}"></i>`;
        legEl.innerHTML = [
          `<span>${sw('linear-gradient(90deg,rgba(255,110,50,.15),rgba(255,40,50,.95))')}damage taken /s</span>`,
          `<span><b style="color:${KIND.near.col}">◆</b> Near-death (≤${st.nd}%, faded = above)</span>`,
          `<span><b style="color:${KIND.death.col}">✖</b> death</span>`,
          `<span>${sw('rgba(46,196,182,.55)', '#2ec4b6')}defensive up</span>`,
          `<span><b style="color:#fff">▾</b> pressed</span>`,
          `<span>${sw('rgba(255,138,42,.6)', '#ff8a2a')}tank mitigation ${sw('repeating-linear-gradient(135deg,rgba(255,80,80,.5) 0 3px,transparent 3px 6px)')}gap</span>`,
          `<span>${sw('rgba(78,168,255,.5)', '#4ea8ff')}external (none in this Run) ${sw('rgba(160,190,255,.3)', '#a0beff')}raid CD</span>`,
          `<span>${sw('rgba(90,209,122,.45)', '#5ad17a')}healing CD</span>`,
          `<span>${sw('rgba(199,125,255,.45)', '#c77dff')}dispellable ${sw('rgba(242,140,70,.4)', '#f28c46')}dangerous debuff</span>`,
          `<span>${sw('#4d8dff')}mana</span>`,
          `<span>${sw('#ff5fb0')}Spike</span>`,
          `<span>${sw('#4fe3ff')}playhead</span>`,
        ].join('');
      }

      // ---------- tooltip ----------
      function tipHTML(o) {
        const name = o.title || ab(o.id).name;
        let h = `<div class="tt">${o.id != null ? icon(o.id, 18) : ''}${esc(name)}</div>`;
        h += `<div><span class="k">at</span> ${fmt(o.t)}${o.dur ? ` – ${fmt(o.t + o.dur)} <span class="k">(${secs(o.dur)})</span>` : ` <span class="k">(${o.dur === 0 || o.dur == null ? 'instant' : ''})</span>`}</div>`;
        if (o.src || o.tgt) h += `<div>${esc(o.src || '?')} → ${esc(o.tgt || '—')}</div>`;
        if (o.extra) h += `<div class="k" style="margin-top:2px">${o.extra}</div>`;
        return h;
      }
      function showTip(el, x, y) {
        const key = el.getAttribute('data-t'); const o = tips[key[0]] && tips[key[0]][+key.slice(1)];
        if (!o) { tipEl.style.display = 'none'; return; }
        tipEl.innerHTML = tipHTML(o); tipEl.style.display = 'block';
        const r = tipEl.getBoundingClientRect();
        let L = x + 14, T = y + 14;
        if (L + r.width > window.innerWidth - 6) L = x - r.width - 10;
        if (T + r.height > window.innerHeight - 60) T = y - r.height - 10;
        tipEl.style.left = Math.max(4, L) + 'px'; tipEl.style.top = Math.max(4, T) + 'px';
      }
      wrap.addEventListener('mousemove', e => {
        if (drag) { tipEl.style.display = 'none'; return; }
        const el = e.target.closest && e.target.closest('[data-t]');
        if (el && wrap.contains(el)) showTip(el, e.clientX, e.clientY); else tipEl.style.display = 'none';
      });
      wrap.addEventListener('mouseleave', () => { tipEl.style.display = 'none'; });

      // ---------- interactions ----------
      function recompute() {
        const keepT = moment() ? (moment().s + moment().e) / 2 : 0;
        buildMoments();
        drawHead(); drawFilters(); drawLegend();
        if (!moments.length) { st.sel = 0; drawOverview(); drawList(); drawDetail(); drawReadout(); return; }
        let best = 0; moments.forEach((m, i) => { if (Math.abs((m.s + m.e) / 2 - keepT) < Math.abs((moments[best].s + moments[best].e) / 2 - keepT)) best = i; });
        setMoment(best);
      }
      function redrawView() { drawOverview(); drawDetail(); }
      function zoom(f, at) {
        const span = st.v1 - st.v0;
        const ns = Math.max(3000, Math.min(runEnd, span * f));
        if (at == null) at = (st.v0 + st.v1) / 2;
        const r = (at - st.v0) / span;
        st.v0 = at - r * ns; st.v1 = st.v0 + ns;
        redrawView();
      }
      function jumpSpike(dir) {
        const ref = moment() ? (dir > 0 ? moment().e : moment().s) : st.ph;
        const sp = dir > 0 ? data.spikes.find(s => s.startMs > ref) : data.spikes.slice().reverse().find(s => s.endMs < ref);
        if (!sp) return;
        const i = moments.findIndex(m => m.s <= sp.endMs && m.e >= sp.startMs);
        if (i >= 0) setMoment(i);
        else { st.v0 = sp.startMs - PAD; st.v1 = sp.endMs + PAD; st.ph = sp.startMs; redrawView(); }
      }

      wrap.addEventListener('click', e => {
        const t = e.target.closest('[data-track],[data-nd],[data-f],[data-m],[data-act]');
        if (!t || !wrap.contains(t)) return;
        if (t.dataset.track) {
          const id = +t.dataset.track;
          if (id === healer.id) return; // the healer stays tracked
          if (st.tracked.has(id)) st.tracked.delete(id); else st.tracked.add(id);
          drawHead(); drawDetail(); drawReadout();
        } else if (t.dataset.nd) { st.nd = +t.dataset.nd; recompute(); }
        else if (t.dataset.f) { st.f[t.dataset.f] = !st.f[t.dataset.f]; recompute(); }
        else if (t.dataset.m && !t.classList.contains('vC-ov-m')) { setMoment(+t.dataset.m, { scroll: false }); }
        else if (t.dataset.act) {
          const a = t.dataset.act;
          if (a === 'zin') zoom(1 / 1.5); else if (a === 'zout') zoom(1.5);
          else if (a === 'zreset') { const m = moment(); if (m) { st.v0 = m.s - PAD; st.v1 = m.e + PAD; redrawView(); } }
          else if (a === 'pspike') jumpSpike(-1); else if (a === 'nspike') jumpSpike(1);
          else if (a === 'seek') { t.style.background = '#1d4a55'; setTimeout(() => { t.style.background = ''; }, 250); }
        }
      });

      // overview: click jumps to the nearest Moment
      $('.vC-ov').addEventListener('click', e => {
        if (!moments.length) return;
        const r = ovEl.getBoundingClientRect();
        const t = (e.clientX - r.left) / r.width * runEnd;
        const mk = e.target.closest('.vC-ov-m');
        if (mk) { setMoment(+mk.dataset.m); return; }
        let best = 0; moments.forEach((m, i) => { const d = Math.min(Math.abs(m.s - t), Math.abs(m.e - t)); const db = Math.min(Math.abs(moments[best].s - t), Math.abs(moments[best].e - t)); if (d < db) best = i; });
        setMoment(best);
      });

      // detail: wheel zoom, drag pan, click playhead
      let drag = null;
      scEl.addEventListener('wheel', e => {
        if (e.target.closest('.vC-lab')) return; // wheel over labels scrolls rows
        if (!e.target.closest('.vC-trk')) return;
        e.preventDefault();
        const r = trackRect();
        const span = st.v1 - st.v0;
        if (Math.abs(e.deltaX) > Math.abs(e.deltaY)) { const d = e.deltaX / r.width * span; st.v0 += d; st.v1 += d; redrawView(); return; }
        zoom(e.deltaY > 0 ? 1.2 : 1 / 1.2, st.v0 + (e.clientX - r.left) / r.width * span);
      }, { passive: false });
      scEl.addEventListener('mousedown', e => {
        if (e.button !== 0 || !e.target.closest('.vC-trk') || e.target.closest('button')) return;
        const r = trackRect();
        drag = { x: e.clientX, v0: st.v0, v1: st.v1, w: r.width, left: r.left, moved: false };
        const mv = ev => {
          const dx = ev.clientX - drag.x;
          if (Math.abs(dx) > 3) drag.moved = true;
          if (!drag.moved) return;
          const d = -dx / drag.w * (drag.v1 - drag.v0);
          st.v0 = drag.v0 + d; st.v1 = drag.v1 + d; redrawView();
        };
        const up = ev => {
          window.removeEventListener('mousemove', mv); window.removeEventListener('mouseup', up);
          if (drag && !drag.moved) {
            st.ph = Math.round(st.v0 + (ev.clientX - drag.left) / drag.w * (st.v1 - st.v0));
            redrawView();
          }
          drag = null;
        };
        window.addEventListener('mousemove', mv); window.addEventListener('mouseup', up);
        offs.push(() => { window.removeEventListener('mousemove', mv); window.removeEventListener('mouseup', up); });
        e.preventDefault();
      });

      // keyboard: J next / K previous Moment (never arrows: the switcher owns them)
      const onKey = e => {
        if (!document.body.contains(wrap)) { window.removeEventListener('keydown', onKey); return; }
        const tg = e.target;
        if (tg && (tg.tagName === 'INPUT' || tg.tagName === 'TEXTAREA' || tg.isContentEditable)) return;
        if (e.ctrlKey || e.metaKey || e.altKey) return;
        const k = e.key.toLowerCase();
        if (k === 'j') { setMoment(st.sel + 1); e.preventDefault(); }
        else if (k === 'k') { setMoment(st.sel - 1); e.preventDefault(); }
        else if (k === '+' || k === '=') zoom(1 / 1.5);
        else if (k === '-') zoom(1.5);
      };
      window.addEventListener('keydown', onKey);
      offs.push(() => window.removeEventListener('keydown', onKey));
      const onResize = () => { if (!document.body.contains(wrap)) { window.removeEventListener('resize', onResize); return; } drawDetail(); };
      window.addEventListener('resize', onResize);
      offs.push(() => window.removeEventListener('resize', onResize));

      // ---------- first paint ----------
      buildMoments();
      drawHead(); drawFilters(); drawLegend();
      // debug: #variant=C&moment=death1 | near1 | spike3 | idx12 ; &track=27 ; &nd=10 ; &boss=1 ; &tip=5 ; &zoom=2
      let start = moments.findIndex(m => m.kinds.spike);
      const mq = hp.get('moment');
      if (mq) {
        const mm = mq.match(/^([a-z]+)(\d+)$/);
        if (mm && mm[1] === 'idx') start = +mm[2];
        else if (mm) { const i = moments.findIndex(m => m.tags[mm[1]] === +mm[2]); if (i >= 0) start = i; }
      }
      requestAnimationFrame(() => {
        if (!document.body.contains(wrap)) return;
        setMoment(Math.max(0, start));
        if (hp.get('zoom')) zoom(+hp.get('zoom'));
        if (hp.get('tip')) {
          const els = mxEl.querySelectorAll('[data-t]');
          const el = els[+hp.get('tip')] || els[0];
          if (el) { const r = el.getBoundingClientRect(); showTip(el, r.left + r.width / 2, r.top + r.height / 2); }
        }
      });
    },
  };
})();
