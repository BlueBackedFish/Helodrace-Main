# Builds a self-contained interactive 2D tactical replay HTML viewer from a CombatRecorder output folder.
param([Parameter(Mandatory)][string]$CaptureDir)
$ErrorActionPreference = 'Stop'

$mapJson = Get-Content -LiteralPath (Join-Path $CaptureDir 'map.json') -Raw -Encoding UTF8
$framesLines = Get-Content -LiteralPath (Join-Path $CaptureDir 'frames.jsonl') -Encoding UTF8 | Where-Object { $_.Trim().Length -gt 0 }
$eventsLines = Get-Content -LiteralPath (Join-Path $CaptureDir 'events.jsonl') -Encoding UTF8 | Where-Object { $_.Trim().Length -gt 0 }
$reportMd = if (Test-Path -LiteralPath (Join-Path $CaptureDir 'report.md')) {
    Get-Content -LiteralPath (Join-Path $CaptureDir 'report.md') -Raw -Encoding UTF8
} else { '' }

$framesArray = '[' + ($framesLines -join ",`n") + ']'
$eventsArray = '[' + ($eventsLines -join ",`n") + ']'
$reportEsc = $reportMd.Replace('\', '\\').Replace('`', '\`').Replace('${', '\${')

$html = @"
<!DOCTYPE html>
<html lang="ko">
<head>
<meta charset="utf-8" />
<title>Helodrace RaidAI Tactical Replay</title>
<style>
  * { box-sizing: border-box; }
  body { margin: 0; font-family: 'Segoe UI', system-ui, sans-serif; background: #0f1318; color: #e6edf3; display: flex; height: 100vh; overflow: hidden; }
  #left { flex: 1; display: flex; flex-direction: column; min-width: 0; }
  #toolbar { display: flex; align-items: center; gap: 8px; padding: 8px 12px; background: #161b22; border-bottom: 1px solid #30363d; flex-wrap: wrap; }
  button, select { background: #21262d; color: #e6edf3; border: 1px solid #30363d; border-radius: 6px; padding: 5px 10px; cursor: pointer; font-size: 13px; }
  button:hover { background: #30363d; }
  #scrub { flex: 1; min-width: 180px; }
  #canvasWrap { flex: 1; position: relative; overflow: hidden; background: #0b0e12; }
  canvas { display: block; width: 100%; height: 100%; cursor: grab; }
  canvas:active { cursor: grabbing; }
  #side { width: 380px; background: #161b22; border-left: 1px solid #30363d; display: flex; flex-direction: column; overflow: hidden; }
  .tabs { display: flex; border-bottom: 1px solid #30363d; }
  .tab { flex: 1; text-align: center; padding: 8px; cursor: pointer; font-size: 13px; background: #161b22; border: none; border-radius: 0; }
  .tab.active { background: #21262d; color: #58a6ff; border-bottom: 2px solid #58a6ff; }
  .pane { flex: 1; overflow-y: auto; padding: 10px; font-size: 12px; line-height: 1.45; display: none; }
  .pane.active { display: block; }
  .ev { padding: 4px 6px; border-bottom: 1px solid #21262d; cursor: pointer; }
  .ev:hover { background: #1f2630; }
  .ev .t { color: #8b949e; font-family: monospace; margin-right: 6px; }
  .ev.Hit { border-left: 3px solid #f85149; }
  .ev.Decision { border-left: 3px solid #d29922; }
  .ev.StackUp { border-left: 3px solid #a371f7; }
  .ev.Order { border-left: 3px solid #58a6ff; }
  .ev.Job { border-left: 3px solid #3fb950; }
  pre { white-space: pre-wrap; word-break: break-word; font-family: ui-monospace, Consolas, monospace; font-size: 11.5px; }
  .badge { display: inline-block; padding: 1px 6px; border-radius: 10px; font-size: 11px; background: #21262d; margin-right: 4px; }
</style>
</head>
<body>
<div id="left">
  <div id="toolbar">
    <button id="playBtn">Play</button>
    <button id="stepBack">-10t</button>
    <button id="stepFwd">+10t</button>
    <select id="speedSel">
      <option value="0.5">0.5x</option>
      <option value="1" selected>1x</option>
      <option value="2">2x</option>
      <option value="4">4x</option>
    </select>
    <input id="scrub" type="range" min="0" max="0" value="0" />
    <span id="timeLbl" style="font-family:monospace;font-size:12px;">t+0 | 00:00</span>
    <button id="fitBtn">Fit Action</button>
    <label style="font-size:12px;"><input id="chkOrders" type="checkbox" checked /> Orders</label>
    <label style="font-size:12px;"><input id="chkTrails" type="checkbox" checked /> Trails</label>
    <label style="font-size:12px;"><input id="chkLabels" type="checkbox" checked /> Labels</label>
  </div>
  <div id="canvasWrap"><canvas id="cv"></canvas></div>
</div>
<div id="side">
  <div class="tabs">
    <button class="tab active" data-pane="panePawn">Pawn</button>
    <button class="tab" data-pane="paneEvents">Events</button>
    <button class="tab" data-pane="paneReport">Report</button>
  </div>
  <div id="panePawn" class="pane active">Click any raider or colonist on the map to inspect live state &amp; job history.</div>
  <div id="paneEvents" class="pane"></div>
  <div id="paneReport" class="pane"><pre id="reportPre"></pre></div>
</div>
<script>
const MAP = $mapJson;
const FRAMES = $framesArray;
const EVENTS = $eventsArray;
const REPORT = ``$reportEsc``;

document.getElementById('reportPre').textContent = REPORT;
const cv = document.getElementById('cv');
const ctx = cv.getContext('2d');
const scrub = document.getElementById('scrub');
const timeLbl = document.getElementById('timeLbl');
scrub.max = Math.max(0, FRAMES.length - 1);

let idx = 0, playing = false, speed = 1, lastTs = 0, accum = 0;
let selectedId = null;
let camX = MAP.width / 2, camZ = MAP.height / 2, zoom = 6;

const SQUAD_COLORS = ['#58a6ff','#f78166','#a371f7','#3fb950','#d29922','#79c0ff'];
const ORDER_COLORS = { Advance:'#f85149', Hold:'#d29922', Support:'#e3b341', Move:'#58a6ff', Withdraw:'#bc8cff', None:'#6e7681' };

function fmtTime(sec) {
  const s = Math.max(0, Math.floor(sec || 0));
  return String(Math.floor(s/60)).padStart(2,'0') + ':' + String(s%60).padStart(2,'0');
}

function fitAction() {
  let minX = MAP.width, maxX = 0, minZ = MAP.height, maxZ = 0;
  for (const f of FRAMES) {
    for (const r of f.raiders) { if (r.x >= 0) { minX = Math.min(minX, r.x); maxX = Math.max(maxX, r.x); minZ = Math.min(minZ, r.z); maxZ = Math.max(maxZ, r.z); } }
    for (const c of f.colonists) { if (c.x >= 0) { minX = Math.min(minX, c.x); maxX = Math.max(maxX, c.x); minZ = Math.min(minZ, c.z); maxZ = Math.max(maxZ, c.z); } }
  }
  if (minX <= maxX) {
    camX = (minX + maxX) / 2;
    camZ = (minZ + maxZ) / 2;
    const spanX = Math.max(20, maxX - minX + 16);
    const spanZ = Math.max(20, maxZ - minZ + 16);
    zoom = Math.min(cv.width / spanX, cv.height / spanZ);
  }
}

function worldToScreen(x, z) {
  return [(x - camX) * zoom + cv.width / 2, (camZ - z) * zoom + cv.height / 2];
}
function screenToWorld(sx, sz) {
  return [camX + (sx - cv.width / 2) / zoom, camZ - (sz - cv.height / 2) / zoom];
}

function resize() {
  cv.width = cv.parentElement.clientWidth;
  cv.height = cv.parentElement.clientHeight;
  draw();
}
window.addEventListener('resize', resize);

let dragging = false, dragX = 0, dragY = 0;
cv.addEventListener('mousedown', e => { dragging = true; dragX = e.clientX; dragY = e.clientY; });
window.addEventListener('mouseup', () => dragging = false);
window.addEventListener('mousemove', e => {
  if (!dragging) return;
  camX -= (e.clientX - dragX) / zoom;
  camZ += (e.clientY - dragY) / zoom;
  dragX = e.clientX; dragY = e.clientY;
  draw();
});
cv.addEventListener('wheel', e => {
  e.preventDefault();
  zoom = Math.max(2, Math.min(40, zoom * (e.deltaY < 0 ? 1.15 : 0.87)));
  draw();
}, { passive: false });

cv.addEventListener('click', e => {
  const rect = cv.getBoundingClientRect();
  const [wx, wz] = screenToWorld(e.clientX - rect.left, e.clientY - rect.top);
  const f = FRAMES[idx];
  if (!f) return;
  let best = null, bestD = 3.5;
  for (const p of [...f.raiders, ...f.colonists]) {
    const d = Math.hypot(p.x - wx, p.z - wz);
    if (d < bestD) { bestD = d; best = p; }
  }
  selectedId = best ? best.id : null;
  renderPawnPane();
  draw();
});

function renderPawnPane() {
  const el = document.getElementById('panePawn');
  const f = FRAMES[idx];
  if (!f || !selectedId) { el.textContent = 'Click any raider or colonist on the map to inspect live state & job history.'; return; }
  const p = f.raiders.find(r => r.id === selectedId) || f.colonists.find(c => c.id === selectedId);
  if (!p) return;
  const hist = EVENTS.filter(e => e.id === selectedId && e.tick <= f.tick).slice(-18).reverse();
  let html = `<div><b>${p.n}</b> <span class="badge">${p.r || 'Colonist'}</span> <span class="badge">sq ${p.sq ?? '-'}</span></div>`;
  html += `<div style="margin:6px 0;font-family:monospace;">pos=(${p.x},${p.z}) order=${p.ord||'-'} focus=(${p.fx??-1},${p.fz??-1})<br/>job=${p.job} moving=${p.mv} dest=(${p.dx??-1},${p.dz??-1})<br/>cover=${p.cov??'-'} supp=${p.sup??'-'} funnel=${p.fun??false} stance=${p.st||'-'}</div>`;
  html += `<b>Recent events:</b>`;
  for (const e of hist) {
    html += `<div class="ev ${e.type}"><span class="t">t+${e.rel}</span><b>${e.type}</b> ${e.job || e.order || e.verb || ''} ${e.target ? '→ ' + e.target : ''}</div>`;
  }
  el.innerHTML = html;
}

function buildEventsPane() {
  const el = document.getElementById('paneEvents');
  const interesting = EVENTS.filter(e => e.type !== 'Shot').slice(0, 400);
  el.innerHTML = interesting.map(e => {
    const detail = e.type === 'Hit' ? `${e.victim} ← ${e.instigator} (${e.dmg} dmg, cov=${e.cover})`
      : e.type === 'Decision' ? `${e.unit}: ${e.decision}`
      : e.type === 'StackUp' ? `${e.unit} → ${e.stage} @(${e.bx},${e.bz})`
      : e.type === 'Order' ? `${e.pawn}: ${e.old} → ${e.order} @(${e.fx},${e.fz})`
      : e.type === 'Job' ? `${e.pawn}: ${e.job} (${e.target})`
      : `${e.pawn || ''} ${e.mode || ''}`;
    return `<div class="ev ${e.type}" data-tick="${e.tick}"><span class="t">${fmtTime(e.t)} t+${e.rel}</span><b>${e.type}</b> ${detail}</div>`;
  }).join('');
  el.querySelectorAll('.ev').forEach(node => node.addEventListener('click', () => {
    const targetTick = Number(node.dataset.tick);
    const found = FRAMES.findIndex(f => f.tick >= targetTick);
    if (found >= 0) { idx = found; scrub.value = idx; draw(); renderPawnPane(); }
  }));
}

function draw() {
  ctx.clearRect(0, 0, cv.width, cv.height);
  const f = FRAMES[idx];
  if (!f) return;
  timeLbl.textContent = `t+${f.rel} | ${fmtTime(f.t)} (frame ${idx+1}/${FRAMES.length})`;

  // Walls, doors, cover, turrets
  ctx.fillStyle = '#3b434d';
  for (const [x, z] of MAP.walls) { const [sx, sy] = worldToScreen(x, z); ctx.fillRect(sx - zoom/2, sy - zoom/2, zoom, zoom); }
  ctx.fillStyle = '#8b5e3c';
  for (const [x, z] of MAP.doors) { const [sx, sy] = worldToScreen(x, z); ctx.fillRect(sx - zoom/2, sy - zoom/2, zoom, zoom); }
  ctx.fillStyle = '#25313d';
  for (const [x, z] of MAP.cover) { const [sx, sy] = worldToScreen(x, z); ctx.fillRect(sx - zoom/2, sy - zoom/2, zoom, zoom); }
  ctx.fillStyle = '#f85149';
  for (const [x, z] of MAP.turrets) { const [sx, sy] = worldToScreen(x, z); ctx.beginPath(); ctx.arc(sx, sy, Math.max(3, zoom*0.4), 0, Math.PI*2); ctx.fill(); }

  // Active Stack-Ups
  for (const su of (f.stackUps || [])) {
    const [bx, by] = worldToScreen(su.bx, su.bz);
    ctx.strokeStyle = '#a371f7'; ctx.lineWidth = 2;
    ctx.strokeRect(bx - zoom/2, by - zoom/2, zoom, zoom);
    ctx.fillStyle = 'rgba(163,113,247,0.35)';
    for (const [sx0, sz0] of su.slots) { const [sx, sy] = worldToScreen(sx0, sz0); ctx.fillRect(sx - zoom/2, sy - zoom/2, zoom, zoom); }
  }

  // Movement trails (last 12 frames)
  if (document.getElementById('chkTrails').checked) {
    const start = Math.max(0, idx - 12);
    for (const r of f.raiders) {
      ctx.strokeStyle = 'rgba(88,166,255,0.28)'; ctx.lineWidth = 1.5;
      ctx.beginPath();
      let first = true;
      for (let k = start; k <= idx; k++) {
        const pr = FRAMES[k].raiders.find(x => x.id === r.id);
        if (!pr || !pr.alive) continue;
        const [sx, sy] = worldToScreen(pr.x, pr.z);
        if (first) { ctx.moveTo(sx, sy); first = false; } else ctx.lineTo(sx, sy);
      }
      ctx.stroke();
    }
  }

  // Order focus lines
  if (document.getElementById('chkOrders').checked) {
    for (const r of f.raiders) {
      if (!r.alive || r.down || r.fx < 0) continue;
      const [sx, sy] = worldToScreen(r.x, r.z);
      const [fx, fy] = worldToScreen(r.fx, r.fz);
      ctx.strokeStyle = ORDER_COLORS[r.ord] || '#6e7681';
      ctx.globalAlpha = 0.45; ctx.lineWidth = 1;
      ctx.beginPath(); ctx.moveTo(sx, sy); ctx.lineTo(fx, fy); ctx.stroke();
      ctx.globalAlpha = 1;
    }
  }

  // Colonists
  for (const c of f.colonists) {
    const [sx, sy] = worldToScreen(c.x, c.z);
    ctx.fillStyle = !c.alive ? '#484f58' : c.down ? '#d29922' : '#3fb950';
    ctx.beginPath(); ctx.arc(sx, sy, Math.max(3.5, zoom*0.38), 0, Math.PI*2); ctx.fill();
    if (document.getElementById('chkLabels').checked) {
      ctx.fillStyle = '#aff5b4'; ctx.font = '10px sans-serif';
      ctx.fillText(c.n, sx + 5, sy - 4);
    }
  }

  // Raiders
  for (const r of f.raiders) {
    const [sx, sy] = worldToScreen(r.x, r.z);
    const col = !r.alive ? '#484f58' : r.down ? '#9e6a03' : SQUAD_COLORS[(r.sq >= 0 ? r.sq : 0) % SQUAD_COLORS.length];
    ctx.fillStyle = col;
    ctx.beginPath(); ctx.arc(sx, sy, Math.max(4, zoom*0.42), 0, Math.PI*2); ctx.fill();
    if (r.id === selectedId) { ctx.strokeStyle = '#ffffff'; ctx.lineWidth = 2; ctx.stroke(); }
    if (r.job === 'HD_SledgehammerBreach') { ctx.strokeStyle = '#ff7b72'; ctx.lineWidth = 2; ctx.stroke(); }
    if (document.getElementById('chkLabels').checked && r.alive) {
      ctx.fillStyle = '#e6edf3'; ctx.font = '10px monospace';
      ctx.fillText(`${r.n} [${r.ord}:${r.job.replace('HD_SledgehammerBreach','SLEDGE').replace('Wait_Combat','WaitC')}]`, sx + 6, sy + 3);
    }
  }
}

document.getElementById('playBtn').onclick = () => { playing = !playing; document.getElementById('playBtn').textContent = playing ? 'Pause' : 'Play'; };
document.getElementById('stepBack').onclick = () => { idx = Math.max(0, idx - 1); scrub.value = idx; draw(); renderPawnPane(); };
document.getElementById('stepFwd').onclick = () => { idx = Math.min(FRAMES.length - 1, idx + 1); scrub.value = idx; draw(); renderPawnPane(); };
document.getElementById('speedSel').onchange = e => speed = Number(e.target.value);
document.getElementById('fitBtn').onclick = () => { fitAction(); draw(); };
scrub.oninput = e => { idx = Number(e.target.value); draw(); renderPawnPane(); };
['chkOrders','chkTrails','chkLabels'].forEach(id => document.getElementById(id).onchange = draw);

document.querySelectorAll('.tab').forEach(btn => btn.onclick = () => {
  document.querySelectorAll('.tab').forEach(b => b.classList.remove('active'));
  document.querySelectorAll('.pane').forEach(p => p.classList.remove('active'));
  btn.classList.add('active');
  document.getElementById(btn.dataset.pane).classList.add('active');
});

function loop(ts) {
  if (playing) {
    const dt = Math.min(100, ts - lastTs);
    accum += dt * speed;
    const stepMs = 166; // 10 ticks at 60 tps
    while (accum >= stepMs) {
      accum -= stepMs;
      if (idx < FRAMES.length - 1) { idx++; scrub.value = idx; }
      else { playing = false; document.getElementById('playBtn').textContent = 'Play'; break; }
    }
    draw();
    renderPawnPane();
  }
  lastTs = ts;
  requestAnimationFrame(loop);
}

buildEventsPane();
resize();
fitAction();
draw();
requestAnimationFrame(loop);
</script>
</body>
</html>
"@

[IO.File]::WriteAllText((Join-Path $CaptureDir 'replay.html'), $html, [Text.UTF8Encoding]::new($false))
Write-Host "Generated replay.html in $CaptureDir"
