// Graph weapon animation editor. Mirrors GraphWeaponAnimPlayer/GraphWeaponAnimPose (C#) for sampling and drawing.
// Canvas coordinates: source canvas pixels, y down, rotation clockwise on screen.
"use strict";

const $ = id => document.getElementById(id);
const PART_CHANNELS = ["x", "y", "rot", "visible"];
const POSE_CHANNELS = ["carrier", "handle", "trigger", "hammer", "launcher"];
const CHANNEL_INFO = {
  x: { label: "x", min: -400, max: 400, step: 1, rest: 0 },
  y: { label: "y", min: -400, max: 600, step: 1, rest: 0 },
  rot: { label: "회전", min: -180, max: 180, step: 0.5, rest: 0 },
  visible: { label: "표시", min: 0, max: 1, step: 1, rest: 1 },
  carrier: { label: "노리쇠", min: 0, max: 1, step: 0.01, rest: 0 },
  handle: { label: "장전손잡이", min: 0, max: 1, step: 0.01, rest: 0 },
  trigger: { label: "방아쇠", min: 0, max: 14, step: 0.5, rest: 0 },
  hammer: { label: "공이치기", min: 0, max: 38, step: 0.5, rest: 0 },
};
const HAND_REST = { "hand:left": [1250, 330], "hand:right": [760, 360] };
const FPS = 30;

const state = {
  frames: [], frame: null, clips: [], clip: null,
  target: "slot:magazine", time: 0, playing: false, lastTick: 0,
  selKey: null, // {track, key}
  undo: [], redo: [], dirty: false,
  view: { scale: 0.5, ox: 0, oy: 0, fitted: false },
  images: {}, alpha: {},
};

// ------------------------------------------------------------------ data access

async function api(path, body) {
  const res = await fetch(path, body === undefined ? {} : { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
  const json = await res.json();
  if (!res.ok || json.error) throw new Error(json.error || res.statusText);
  return json;
}

function status(text, error) {
  const el = $("status");
  el.textContent = text;
  el.className = error ? "err" : "";
  el.title = text;
}

function image(texPath) {
  if (!texPath) return null;
  let img = state.images[texPath];
  if (!img) {
    img = new Image();
    img.onload = () => { buildAlpha(texPath, img); draw(); };
    img.src = "/tex/" + texPath + ".png";
    state.images[texPath] = img;
  }
  return img.complete && img.naturalWidth ? img : null;
}

function buildAlpha(texPath, img) {
  const c = document.createElement("canvas");
  c.width = img.naturalWidth; c.height = img.naturalHeight;
  const g = c.getContext("2d");
  g.drawImage(img, 0, 0);
  try { state.alpha[texPath] = { w: c.width, h: c.height, data: g.getImageData(0, 0, c.width, c.height).data }; } catch (e) { /* no hit mask */ }
}

// ------------------------------------------------------------------ sampling (same rules as C#)

function shape(ease, x) {
  switch (ease) {
    case "EaseIn": return x * x;
    case "EaseOut": return 1 - (1 - x) * (1 - x);
    case "EaseInOut": return x * x * (3 - 2 * x);
    default: return x;
  }
}

function sampleTrack(track, t) {
  const k = track.keys;
  if (!k.length) return 0;
  if (t <= k[0].t) return k[0].v;
  for (let i = 0; i < k.length - 1; i++) {
    const a = k[i], b = k[i + 1];
    if (t >= b.t) continue;
    const span = b.t - a.t;
    if (span <= 0 || a.ease === "Step") return a.v;
    return a.v + (b.v - a.v) * shape(a.ease, Math.min(1, Math.max(0, (t - a.t) / span)));
  }
  return k[k.length - 1].v;
}

function evaluate(clip, t) {
  const s = { slots: {}, spares: {}, weapon: move0(), pose: {}, hands: {}, magazineFull: false };
  if (!clip) return s;
  const handSeen = {}, handHidden = {};
  for (const tr of clip.tracks) {
    const v = sampleTrack(tr, t);
    if (tr.target === "pose") { s.pose[tr.channel] = v; continue; }
    if (tr.target.startsWith("hand:")) {
      const h = s.hands[tr.target] || (s.hands[tr.target] = { x: HAND_REST[tr.target][0], y: HAND_REST[tr.target][1], rot: 0, xSet: false, ySet: false });
      handSeen[tr.target] = true;
      if (tr.channel === "x") { h.x = v; h.xSet = true; }
      else if (tr.channel === "y") { h.y = v; h.ySet = true; }
      else if (tr.channel === "rot") h.rot = v;
      else if (tr.channel === "visible" && v < 0.5) handHidden[tr.target] = true;
      continue;
    }
    // spare:<slot> is a second copy of the installed part (the fresh magazine), placed from the part's assembled place.
    const spare = tr.target.startsWith("spare:");
    const bag = spare ? s.spares : s.slots, key = tr.target.slice(spare ? 6 : 5);
    const m = tr.target === "weapon" ? s.weapon : (bag[key] || (bag[key] = move0()));
    if (tr.channel === "x") m.x += v;
    else if (tr.channel === "y") m.y += v;
    else if (tr.channel === "rot") { m.rot += v; if (tr.pivot) m.pivot = tr.pivot; }
    else if (tr.channel === "visible" && v < 0.5) m.hidden = true;
  }
  for (const h in s.hands) s.hands[h].visible = handSeen[h] && !handHidden[h];
  if (!Object.keys(s.spares).length) for (const e of clip.events) if (e.name === "MagIn" && e.t <= t) s.magazineFull = true;
  return s;
}

function move0() { return { x: 0, y: 0, rot: 0, pivot: null, hidden: false }; }

// ------------------------------------------------------------------ geometry

function nodeCenter(node) {
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  for (const l of node.layers) {
    x0 = Math.min(x0, l.offset[0]); y0 = Math.min(y0, l.offset[1]);
    x1 = Math.max(x1, l.offset[0] + l.size[0]); y1 = Math.max(y1, l.offset[1] + l.size[1]);
  }
  return [node.shift[0] + (x0 + x1) / 2, node.shift[1] + (y0 + y1) / 2];
}

function referenceCenter(frame) {
  if (frame._ref) return frame._ref;
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  for (const n of frame.nodes) for (const l of n.layers) {
    x0 = Math.min(x0, l.offset[0] + n.shift[0]); y0 = Math.min(y0, l.offset[1] + n.shift[1]);
    x1 = Math.max(x1, l.offset[0] + n.shift[0] + l.size[0]); y1 = Math.max(y1, l.offset[1] + n.shift[1] + l.size[1]);
  }
  frame._ref = [(x0 + x1) / 2, (y0 + y1) / 2];
  frame._bounds = [x0, y0, x1, y1];
  return frame._ref;
}

function localMatrix(m, defaultPivot) {
  const p = m.pivot || defaultPivot;
  return new DOMMatrix().translate(m.x, m.y).translate(p[0], p[1]).rotate(m.rot).translate(-p[0], -p[1]);
}

function weaponMatrix(s) { return localMatrix(s.weapon, referenceCenter(state.frame)); }

function nodeBySlot(slot) { return state.frame.nodes.find(n => n.slot === slot); }

/** Matrix of a node's parents (and the whole rifle), without the node's own move. */
function parentMatrix(s, node) {
  let m = weaponMatrix(s);
  const chain = [];
  for (let p = node.parent ? nodeBySlot(node.parent) : null, d = 0; p && d < 32; p = p.parent ? nodeBySlot(p.parent) : null, d++) chain.unshift(p);
  for (const p of chain) { const mv = s.slots[p.slot]; if (mv) m = m.multiply(localMatrix(mv, nodeCenter(p))); }
  return m;
}

function nodeMatrix(s, node) {
  const mv = s.slots[node.slot];
  const m = parentMatrix(s, node);
  return mv ? m.multiply(localMatrix(mv, nodeCenter(node))) : m;
}

function hiddenChain(s, node) {
  for (let n = node, d = 0; n && d < 32; n = n.parent ? nodeBySlot(n.parent) : null, d++)
    if (s.slots[n.slot] && s.slots[n.slot].hidden) return true;
  return false;
}

function poseOf(s) {
  const p = { carrier: 0, handle: 0, trigger: 0, hammer: 0 };
  for (const c of POSE_CHANNELS) if (s.pose[c] !== undefined) p[c] = s.pose[c];
  p.carrier = Math.max(p.carrier, p.handle);
  return p;
}

/** Layer rectangle and its own rotation after the moving-part rules (GraphWeaponWorldRenderer.Place). */
function layerGeometry(node, layer, pose) {
  let x = layer.offset[0] + node.shift[0], y = layer.offset[1] + node.shift[1];
  let w = layer.size[0];
  const h = layer.size[1];
  let angle = layer.rotation || 0;
  const travel = state.frame.carrierTravel;
  switch (layer.motion) {
    case "BoltCarrier": x -= pose.carrier * travel; break;
    case "ChargingHandle": x -= pose.handle * travel; break;
    case "Spring": { const sq = Math.min(w - 1, pose.carrier * travel); w -= sq; break; }
    case "Trigger": angle = pose.trigger; break;
    case "Hammer": angle = (pose.hammer / 38 - 1) * 90; break;
  }
  const pivot = layer.pivot ? [layer.pivot[0] + node.shift[0], layer.pivot[1] + node.shift[1]] : [x + w / 2, y + h / 2];
  return { x, y, w, h, angle, pivot };
}

function drawList(s) {
  const pose = poseOf(s);
  const list = [];
  for (const node of state.frame.nodes) {
    if (hiddenChain(s, node)) continue;
    const m = nodeMatrix(s, node);
    for (const layer of node.layers) list.push({ node, layer, m, g: layerGeometry(node, layer, pose) });
  }
  for (const slot in s.spares) {
    const mv = s.spares[slot], node = nodeBySlot(slot);
    if (!node || mv.hidden) continue;
    const m = weaponMatrix(s).multiply(localMatrix(mv, nodeCenter(node)));
    for (const layer of node.layers) list.push({ node, layer, m, g: layerGeometry(node, layer, pose), spare: true });
  }
  list.sort((a, b) => a.layer.layer - b.layer.layer);
  return list;
}

// ------------------------------------------------------------------ drawing

const view = $("view"), vctx = view.getContext("2d");

function viewMatrix() { return new DOMMatrix().translate(state.view.ox, state.view.oy).scale(state.view.scale); }

function fitView() {
  if (!state.frame) return;
  referenceCenter(state.frame);
  const [x0, y0, x1, y1] = state.frame._bounds;
  const w = view.clientWidth, h = view.clientHeight;
  const scale = Math.min(w / (x1 - x0 + 500), h / (y1 - y0 + 700));
  state.view = { scale, ox: w / 2 - (x0 + x1) / 2 * scale, oy: h / 2 - ((y0 + y1) / 2 + 120) * scale, fitted: true };
}

function draw() {
  const dpr = window.devicePixelRatio || 1;
  const w = view.clientWidth, h = view.clientHeight;
  if (view.width !== w * dpr || view.height !== h * dpr) { view.width = w * dpr; view.height = h * dpr; }
  vctx.setTransform(1, 0, 0, 1, 0, 0);
  vctx.clearRect(0, 0, view.width, view.height);
  if (!state.frame) return;
  if (!state.view.fitted && w > 0) fitView();
  const base = new DOMMatrix().scale(dpr).multiply(viewMatrix());
  const s = evaluate(state.clip, state.time);
  for (const item of drawList(s)) {
    const img = image(item.layer.texPath);
    const g = item.g;
    vctx.setTransform(base.multiply(item.m).translate(g.pivot[0], g.pivot[1]).rotate(g.angle).translate(-g.pivot[0], -g.pivot[1]));
    const selected = state.target === (item.spare ? "spare:" : "slot:") + item.node.slot;
    if (img) vctx.drawImage(img, g.x, g.y, g.w, g.h);
    else { vctx.fillStyle = "#56606b"; vctx.fillRect(g.x, g.y, g.w, g.h); }
    if (selected) { vctx.strokeStyle = "rgba(255,211,92,.8)"; vctx.lineWidth = 2 / state.view.scale; vctx.strokeRect(g.x, g.y, g.w, g.h); }
  }
  // Pivot of the selected target.
  const piv = selectedPivotWorld(s);
  if (piv) {
    vctx.setTransform(base);
    const r = 7 / state.view.scale;
    vctx.strokeStyle = "#ffd35c"; vctx.lineWidth = 2 / state.view.scale;
    vctx.beginPath(); vctx.arc(piv.x, piv.y, r, 0, Math.PI * 2); vctx.moveTo(piv.x - r * 1.6, piv.y); vctx.lineTo(piv.x + r * 1.6, piv.y);
    vctx.moveTo(piv.x, piv.y - r * 1.6); vctx.lineTo(piv.x, piv.y + r * 1.6); vctx.stroke();
  }
  // Hands.
  const wm = weaponMatrix(s);
  for (const key of ["hand:left", "hand:right"]) {
    const hnd = s.hands[key];
    if (!hnd || !hnd.visible) continue;
    const p = wm.transformPoint(new DOMPoint(hnd.x, hnd.y));
    vctx.setTransform(base.translate(p.x, p.y).rotate(hnd.rot + Math.atan2(wm.b, wm.a) * 180 / Math.PI));
    const size = (state.clip.handSize || [48, 48]);
    const img = image(state.clip.handTexPath);
    if (img) vctx.drawImage(img, -size[0] / 2, -size[1] / 2, size[0], size[1]);
    else {
      vctx.fillStyle = key === "hand:left" ? "rgba(120,190,255,.55)" : "rgba(255,150,120,.55)";
      vctx.strokeStyle = state.target === key ? "#ffd35c" : "#fff";
      vctx.lineWidth = 2 / state.view.scale;
      vctx.beginPath(); vctx.ellipse(0, 0, size[0] / 2, size[1] / 2, 0, 0, Math.PI * 2); vctx.fill(); vctx.stroke();
      vctx.beginPath(); vctx.moveTo(0, 0); vctx.lineTo(size[0] / 2, 0); vctx.stroke();
      vctx.fillStyle = "#fff"; vctx.font = `${14 / state.view.scale}px sans-serif`; vctx.fillText(key === "hand:left" ? "L" : "R", -4 / state.view.scale, 5 / state.view.scale);
    }
  }
  drawTimeline();
}

function selectedPivotWorld(s) {
  const t = state.target;
  if (t === "weapon") return parentPivot(null, s.weapon, referenceCenter(state.frame), true);
  if (t.startsWith("spare:")) {
    const node = nodeBySlot(t.slice(6));
    return node ? parentPivot(weaponMatrix(s), s.spares[node.slot] || move0(), nodeCenter(node), false) : null;
  }
  if (!t.startsWith("slot:")) return null;
  const node = nodeBySlot(t.slice(5));
  if (!node) return null;
  const mv = s.slots[node.slot] || move0();
  return parentPivot(parentMatrix(s, node), mv, nodeCenter(node), false);
}

function parentPivot(parent, mv, defaultPivot, isWeapon) {
  const p = mv.pivot || defaultPivot;
  // The pivot moves with the node's own translation (rotation leaves it in place).
  if (isWeapon) return new DOMMatrix().translate(mv.x, mv.y).transformPoint(new DOMPoint(p[0], p[1]));
  return parent.multiply(new DOMMatrix().translate(mv.x, mv.y)).transformPoint(new DOMPoint(p[0], p[1]));
}

// ------------------------------------------------------------------ editing model

function snapshot() { return JSON.stringify(state.clip); }

function pushUndo() {
  state.undo.push(snapshot());
  if (state.undo.length > 200) state.undo.shift();
  state.redo.length = 0;
}

function restore(json) {
  const i = state.clips.indexOf(state.clip);
  state.clip = JSON.parse(json);
  state.clips[i] = state.clip;
  state.selKey = null;
  changed(false);
}

function findTrack(target, channel) { return state.clip.tracks.find(t => t.target === target && t.channel === channel); }

function restValue(target, channel) {
  if (target.startsWith("hand:") && (channel === "x" || channel === "y")) return HAND_REST[target][channel === "x" ? 0 : 1];
  return CHANNEL_INFO[channel].rest;
}

function currentValue(target, channel) {
  const tr = findTrack(target, channel);
  return tr ? sampleTrack(tr, state.time) : restValue(target, channel);
}

function snapTime(t) { return $("snap").checked ? Math.round(t * FPS) / FPS : Math.round(t * 1000) / 1000; }

/** Sets a key at the playhead; a new track also gets a rest key at 0 so the motion starts from the assembled pose. */
function setKey(target, channel, value, time = state.time) {
  let tr = findTrack(target, channel);
  time = snapTime(time);
  if (!tr) {
    tr = { target, channel, pivot: null, keys: [] };
    state.clip.tracks.push(tr);
    if (time > 0.0001) tr.keys.push({ t: 0, v: restValue(target, channel), ease: "EaseInOut" });
  }
  let key = tr.keys.find(k => Math.abs(k.t - time) < 0.5 / FPS);
  if (!key) {
    key = { t: time, v: value, ease: channel === "visible" ? "Step" : "EaseInOut" };
    tr.keys.push(key);
    tr.keys.sort((a, b) => a.t - b.t);
  }
  key.v = channel === "visible" ? (value >= 0.5 ? 1 : 0) : Math.round(value * 100) / 100;
  state.selKey = { track: tr, key };
  return key;
}

function changed(save = true) {
  state.dirty = true;
  refreshTargets();
  refreshChannels();
  refreshKeyForm();
  refreshEvents();
  refreshProblems();
  draw();
  if (save && $("autosave").checked) scheduleSave();
}

let saveTimer = 0;
function scheduleSave() { clearTimeout(saveTimer); saveTimer = setTimeout(saveFile, 350); }

async function saveFile() {
  if (!state.clip) return;
  const file = state.clip.file;
  const clips = state.clips.filter(c => c.file === file).map(c => { const o = { ...c }; delete o.file; return o; });
  try {
    const r = await api("/api/save", { file, clips });
    state.dirty = false;
    status(`저장 ${new Date().toLocaleTimeString()} → ${r.written.length}곳` + (r.mirrorError ? ` (설치본 실패: ${r.mirrorError})` : ""), !!r.mirrorError);
  } catch (e) { status("저장 실패: " + e.message, true); }
}

// ------------------------------------------------------------------ panels

function targetsOf() {
  const list = [{ id: "weapon", label: "총 전체" }, { id: "pose", label: "작동부 (노리쇠·손잡이·방아쇠)" },
    { id: "hand:left", label: "왼손" }, { id: "hand:right", label: "오른손" }];
  for (const n of state.frame.nodes) list.push({ id: "slot:" + n.slot, label: n.slot, title: n.label });
  // A second copy of a magazine (or of any part a clip already uses one of).
  for (const n of state.frame.nodes)
    if (n.capacity > 0 || (state.clip && state.clip.tracks.some(tr => tr.target === "spare:" + n.slot)))
      list.push({ id: "spare:" + n.slot, label: n.slot + " (예비)", title: "두 번째 " + n.label + ": 보이기 채널이 켜진 동안만 그린다" });
  return list;
}

function refreshTargets() {
  const ul = $("targets");
  ul.innerHTML = "";
  for (const t of targetsOf()) {
    const li = document.createElement("li");
    const used = state.clip && state.clip.tracks.some(tr => tr.target === t.id);
    li.innerHTML = `<span></span><span class="dot">${used ? "◆" : ""}</span>`;
    li.firstChild.textContent = t.label;
    li.title = t.title || t.id;
    if (t.id === state.target) li.className = "sel";
    li.onclick = () => { state.target = t.id; refreshTargets(); refreshChannels(); draw(); };
    ul.appendChild(li);
  }
  $("targetName").textContent = state.target;
}

function refreshChannels() {
  const box = $("channels");
  box.innerHTML = "";
  if (!state.clip) return;
  const channels = state.target === "pose" ? POSE_CHANNELS : PART_CHANNELS;
  for (const ch of channels) {
    const info = CHANNEL_INFO[ch];
    const v = currentValue(state.target, ch);
    const row = document.createElement("div");
    row.className = "ch";
    const hand = state.target.startsWith("hand:") && (ch === "x" || ch === "y");
    const min = hand ? -200 : info.min, max = hand ? 2400 : info.max;
    row.innerHTML = `<span>${info.label}</span><input type="range" min="${min}" max="${max}" step="${info.step}"><input type="number" step="${info.step}"><button title="키 추가/갱신">◆</button>`;
    const [range, number, btn] = row.querySelectorAll("input,button");
    range.value = number.value = Math.round(v * 100) / 100;
    const has = !!findTrack(state.target, ch);
    btn.style.color = has ? "var(--key)" : "";
    let started = false;
    range.oninput = () => {
      if (!started) { pushUndo(); started = true; }
      setKey(state.target, ch, +range.value); number.value = range.value;
      refreshKeyForm(); draw();
    };
    range.onchange = () => { started = false; changed(); };
    number.onchange = () => { pushUndo(); setKey(state.target, ch, +number.value); changed(); };
    btn.onclick = () => { pushUndo(); setKey(state.target, ch, currentValue(state.target, ch)); changed(); };
    box.appendChild(row);
  }
}

function refreshClipForm() {
  const c = state.clip;
  document.body.className = c ? "kind-" + c.kind : "";
  if (!c) return;
  $("f_defName").value = c.defName; $("f_label").value = c.label || ""; $("f_file").value = c.file;
  $("f_kind").value = c.kind; $("f_variant").value = c.variant || "Any"; $("f_stoppage").value = c.stoppage || "None";
  $("f_length").value = c.length; $("f_loop").checked = !!c.loop; $("f_weight").value = c.weight ?? 1;
  $("f_family").value = c.family || ""; $("f_frames").value = (c.frames || []).join(", ");
  $("f_handTexPath").value = c.handTexPath || ""; $("f_handSize").value = c.handSize ? c.handSize.join(",") : "";
}

function bindClipForm() {
  const bind = (id, apply) => $(id).addEventListener("change", () => { if (!state.clip) return; pushUndo(); apply($(id)); refreshClipForm(); refreshClipList(); changed(); });
  bind("f_defName", el => { state.clip.defName = el.value.replace(/[^A-Za-z0-9_]/g, "_"); });
  bind("f_label", el => { state.clip.label = el.value; });
  bind("f_file", el => { let v = el.value.replace(/[^A-Za-z0-9_\-.]/g, "_"); if (!v.endsWith(".xml")) v += ".xml"; state.clip.file = v; });
  bind("f_kind", el => { state.clip.kind = el.value; });
  bind("f_variant", el => { state.clip.variant = el.value; });
  bind("f_stoppage", el => { state.clip.stoppage = el.value; });
  bind("f_length", el => { state.clip.length = Math.max(0.05, +el.value || 1); });
  bind("f_loop", el => { state.clip.loop = el.checked; });
  bind("f_weight", el => { state.clip.weight = Math.max(0, +el.value); });
  bind("f_family", el => { state.clip.family = el.value.trim(); });
  bind("f_frames", el => { state.clip.frames = el.value.split(",").map(s => s.trim()).filter(Boolean); });
  bind("f_handTexPath", el => { state.clip.handTexPath = el.value.trim(); });
  bind("f_handSize", el => { const p = el.value.split(",").map(Number); state.clip.handSize = p.length === 2 && p.every(n => n > 0) ? p : null; });
}

function refreshKeyForm() {
  const sel = state.selKey;
  const dis = !sel;
  for (const id of ["k_t", "k_v", "k_ease", "k_del"]) $(id).disabled = dis;
  if (!sel) { $("k_t").value = $("k_v").value = ""; return; }
  $("k_t").value = sel.key.t; $("k_v").value = sel.key.v; $("k_ease").value = sel.key.ease || "Linear";
}

function bindKeyForm() {
  $("k_t").onchange = () => { if (!state.selKey) return; pushUndo(); state.selKey.key.t = Math.max(0, Math.min(state.clip.length, +$("k_t").value)); state.selKey.track.keys.sort((a, b) => a.t - b.t); changed(); };
  $("k_v").onchange = () => { if (!state.selKey) return; pushUndo(); state.selKey.key.v = +$("k_v").value; changed(); };
  $("k_ease").onchange = () => { if (!state.selKey) return; pushUndo(); state.selKey.key.ease = $("k_ease").value; changed(); };
  $("k_del").onclick = deleteSelectedKey;
}

function deleteSelectedKey() {
  const sel = state.selKey;
  if (!sel) return;
  pushUndo();
  sel.track.keys.splice(sel.track.keys.indexOf(sel.key), 1);
  if (!sel.track.keys.length) state.clip.tracks.splice(state.clip.tracks.indexOf(sel.track), 1);
  state.selKey = null;
  changed();
}

function refreshEvents() {
  const ul = $("events");
  ul.innerHTML = "";
  if (!state.clip) return;
  state.clip.events.sort((a, b) => a.t - b.t);
  for (const e of state.clip.events) {
    const li = document.createElement("li");
    li.innerHTML = `<input type="number" step="0.01" style="width:58px"><span></span><button title="삭제">✕</button>`;
    const [t, span, del] = [li.children[0], li.children[1], li.children[2]];
    t.value = e.t;
    span.textContent = e.name + (e.value ? " · " + e.value : "");
    t.onchange = () => { pushUndo(); e.t = Math.max(0, +t.value); changed(); };
    span.onclick = () => { state.time = e.t; draw(); };
    del.onclick = () => { pushUndo(); state.clip.events.splice(state.clip.events.indexOf(e), 1); changed(); };
    ul.appendChild(li);
  }
}

function refreshProblems() {
  const ul = $("problems");
  ul.innerHTML = "";
  const c = state.clip;
  if (!c) return;
  const out = [];
  const names = c.events.map(e => e.name);
  if (c.kind === "Reload" && !names.includes("MagIn")) out.push("장전 클립에 MagIn 이벤트가 없다 (새 탄창이 가득 찬 모습으로 바뀌지 않음).");
  if (c.kind === "Reload" && c.variant === "Empty" && !names.includes("BoltRelease")) out.push("빈 탄창 장전 클립에 BoltRelease 이벤트가 없다 (후퇴 고정된 노리쇠가 클립이 끝날 때까지 풀리지 않음).");
  if (c.kind === "ClearStoppage" && !names.includes("StoppageClear")) out.push("고장 대처 클립에 StoppageClear 이벤트가 없다.");
  if (state.clips.filter(o => o.defName === c.defName).length > 1) out.push("defName이 다른 클립과 겹친다.");
  for (const tr of c.tracks) {
    if (tr.keys.some(k => k.t > c.length + 1e-6)) out.push(`${tr.target}/${tr.channel}: 길이 뒤에 키가 있다.`);
    if (c.loop && tr.keys.length && Math.abs(tr.keys[0].v - tr.keys[tr.keys.length - 1].v) > 1e-3) out.push(`${tr.target}/${tr.channel}: 반복 클립인데 처음과 끝 값이 다르다.`);
    if (tr.target.startsWith("slot:") && !nodeBySlot(tr.target.slice(5))) out.push(`${tr.target}: 이 총기에 없는 슬롯.`);
    if (tr.target.startsWith("spare:") && !nodeBySlot(tr.target.slice(6))) out.push(`${tr.target}: 이 총기에 없는 슬롯.`);
  }
  for (const e of c.events) if (e.name === "Sound" && !e.value) out.push(`Sound 이벤트(${e.t}s)에 SoundDef 이름이 없다.`);
  if (!out.length) { ul.innerHTML = `<li class="ok">문제 없음</li>`; return; }
  for (const text of out) { const li = document.createElement("li"); li.className = "warn"; li.textContent = text; ul.appendChild(li); }
}

function clipsForFrame() {
  const f = state.frame;
  return state.clips.filter(c => (c.frames && c.frames.length) ? c.frames.includes(f.defName) : (!c.family || c.family === f.family));
}

function refreshClipList() {
  const sel = $("clip");
  sel.innerHTML = "";
  for (const c of clipsForFrame()) {
    const o = document.createElement("option");
    o.value = state.clips.indexOf(c);
    o.textContent = `${c.defName} (${c.kind}${c.kind === "Reload" && c.variant !== "Any" ? "/" + c.variant : ""})`;
    if (c === state.clip) o.selected = true;
    sel.appendChild(o);
  }
}

function selectClip(clip) {
  state.clip = clip;
  state.undo.length = state.redo.length = 0;
  state.selKey = null;
  state.time = Math.min(state.time, clip ? clip.length : 0);
  refreshClipList(); refreshClipForm(); changed(false);
}

function newClip(copy) {
  const f = state.frame;
  let base = copy ? JSON.parse(JSON.stringify(state.clip)) : {
    file: state.clip ? state.clip.file : `GraphAnims_${f.family || "Misc"}.xml`, defName: "", label: "", family: f.family, frames: [],
    kind: "Idle", variant: "Any", stoppage: "None", length: 2, loop: false, weight: 1, handTexPath: "", handSize: null, tracks: [], events: [],
  };
  let name = copy ? state.clip.defName + "_Copy" : `HDGA_${f.label.replace(/[^A-Za-z0-9]/g, "")}_New`;
  while (state.clips.some(c => c.defName === name)) name += "_";
  base.defName = name;
  state.clips.push(base);
  selectClip(base);
  scheduleSave();
}

// ------------------------------------------------------------------ viewport interaction

function toCanvas(ev) {
  const r = view.getBoundingClientRect();
  return viewMatrix().inverse().transformPoint(new DOMPoint(ev.clientX - r.left, ev.clientY - r.top));
}

function pick(p) {
  const s = evaluate(state.clip, state.time);
  // Hands first: they are drawn on top.
  const wm = weaponMatrix(s);
  for (const key of ["hand:right", "hand:left"]) {
    const h = s.hands[key];
    if (!h || !h.visible) continue;
    const q = wm.transformPoint(new DOMPoint(h.x, h.y));
    const size = (state.clip.handSize || [48, 48]);
    if (Math.hypot(q.x - p.x, q.y - p.y) < Math.max(size[0], size[1]) / 2 + 6 / state.view.scale) return key;
  }
  const list = drawList(s);
  for (let i = list.length - 1; i >= 0; i--) {
    const it = list[i], g = it.g;
    const m = it.m.translate(g.pivot[0], g.pivot[1]).rotate(g.angle).translate(-g.pivot[0], -g.pivot[1]);
    const q = m.inverse().transformPoint(p);
    if (q.x < g.x || q.y < g.y || q.x > g.x + g.w || q.y > g.y + g.h) continue;
    const a = state.alpha[it.layer.texPath];
    if (a) {
      const ix = Math.floor((q.x - g.x) / g.w * a.w), iy = Math.floor((q.y - g.y) / g.h * a.h);
      if (a.data[(iy * a.w + ix) * 4 + 3] < 40) continue;
    }
    return (it.spare ? "spare:" : "slot:") + it.node.slot;
  }
  return null;
}

let drag = null;
view.addEventListener("contextmenu", e => e.preventDefault());
view.addEventListener("mousedown", ev => {
  if (!state.frame) return;
  const p = toCanvas(ev);
  if (ev.button === 1 || ev.button === 2) { drag = { kind: "pan", x: ev.clientX, y: ev.clientY, ox: state.view.ox, oy: state.view.oy }; return; }
  if (!state.clip) return;
  if (!ev.ctrlKey) {
    const hit = pick(p);
    if (hit && hit !== state.target) { state.target = hit; refreshTargets(); refreshChannels(); }
    if (!hit && !state.target.startsWith("hand:") && state.target !== "weapon") { draw(); return; }
  }
  const t = state.target;
  if (t === "pose") return;
  const s = evaluate(state.clip, state.time);
  pushUndo();
  if (ev.ctrlKey && t !== "weapon" && !t.startsWith("hand:")) { drag = { kind: "pivot" }; dragPivot(p); return; }
  if (ev.shiftKey) {
    const piv = t.startsWith("hand:") ? weaponMatrix(s).transformPoint(new DOMPoint(s.hands[t] ? s.hands[t].x : HAND_REST[t][0], s.hands[t] ? s.hands[t].y : HAND_REST[t][1])) : selectedPivotWorld(s);
    drag = { kind: "rot", piv, a0: Math.atan2(p.y - piv.y, p.x - piv.x), r0: currentValue(t, "rot") };
    return;
  }
  // Screen delta to the target's own move space (before its parents' transforms).
  let lin;
  if (t === "weapon") lin = new DOMMatrix();
  else if (t.startsWith("hand:") || t.startsWith("spare:")) lin = weaponMatrix(s);
  else lin = parentMatrix(s, nodeBySlot(t.slice(5)));
  lin = new DOMMatrix([lin.a, lin.b, lin.c, lin.d, 0, 0]).inverse();
  drag = { kind: "move", p0: p, x0: currentValue(t, "x"), y0: currentValue(t, "y"), lin };
});
window.addEventListener("mousemove", ev => {
  if (!drag) return;
  if (drag.kind === "pan") {
    state.view.ox = drag.ox + ev.clientX - drag.x; state.view.oy = drag.oy + ev.clientY - drag.y; draw(); return;
  }
  const p = toCanvas(ev), t = state.target;
  if (drag.kind === "move") {
    const d = drag.lin.transformPoint(new DOMPoint(p.x - drag.p0.x, p.y - drag.p0.y));
    setKey(t, "x", drag.x0 + d.x); setKey(t, "y", drag.y0 + d.y);
  } else if (drag.kind === "rot") {
    let a = (Math.atan2(p.y - drag.piv.y, p.x - drag.piv.x) - drag.a0) * 180 / Math.PI;
    if (a > 180) a -= 360; if (a < -180) a += 360;
    let v = drag.r0 + a;
    if (ev.altKey) v = Math.round(v / 5) * 5;
    setKey(t, "rot", v);
  } else if (drag.kind === "pivot") dragPivot(p);
  drag.moved = true;
  refreshKeyForm(); refreshChannels(); draw();
});
window.addEventListener("mouseup", () => {
  if (drag && drag.kind !== "pan") { if (drag.moved || drag.kind === "pivot") changed(); else state.undo.pop(); }
  drag = null;
});

function dragPivot(p) {
  // The pivot is stored in the node's own space (before its parents move it).
  const s = evaluate(state.clip, state.time);
  const node = nodeBySlot(state.target.slice(5));
  const mv = s.slots[node.slot] || move0();
  const q = parentMatrix(s, node).multiply(new DOMMatrix().translate(mv.x, mv.y)).inverse().transformPoint(p);
  let tr = findTrack(state.target, "rot");
  if (!tr) { setKey(state.target, "rot", 0); tr = findTrack(state.target, "rot"); }
  tr.pivot = [Math.round(q.x), Math.round(q.y)];
  draw();
}

view.addEventListener("wheel", ev => {
  ev.preventDefault();
  const r = view.getBoundingClientRect();
  const mx = ev.clientX - r.left, my = ev.clientY - r.top;
  const k = Math.exp(-ev.deltaY * 0.0015);
  state.view.ox = mx - (mx - state.view.ox) * k; state.view.oy = my - (my - state.view.oy) * k;
  state.view.scale *= k;
  draw();
}, { passive: false });

// ------------------------------------------------------------------ timeline

const tl = $("tl"), tctx = tl.getContext("2d");
const TL = { left: 170, rowH: 18, top: 22 };

function tracksSorted() {
  if (!state.clip) return [];
  const order = t => t.target === "weapon" ? 0 : t.target === "pose" ? 1 : t.target.startsWith("hand") ? 2 : 3;
  return [...state.clip.tracks].sort((a, b) => order(a) - order(b) || a.target.localeCompare(b.target) || PART_CHANNELS.concat(POSE_CHANNELS).indexOf(a.channel) - PART_CHANNELS.concat(POSE_CHANNELS).indexOf(b.channel));
}

function timeToX(t) { return TL.left + (t / state.clip.length) * (tl.clientWidth - TL.left - 14); }
function xToTime(x) { return Math.max(0, Math.min(state.clip.length, (x - TL.left) / (tl.clientWidth - TL.left - 14) * state.clip.length)); }

function drawTimeline() {
  const dpr = window.devicePixelRatio || 1;
  const w = tl.clientWidth, h = tl.clientHeight;
  if (tl.width !== w * dpr || tl.height !== h * dpr) { tl.width = w * dpr; tl.height = h * dpr; }
  tctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  tctx.clearRect(0, 0, w, h);
  $("timeText").textContent = state.time.toFixed(2) + " s";
  if (!state.clip) return;
  const c = state.clip;
  tctx.font = "11px Segoe UI, sans-serif";
  // Ruler.
  tctx.fillStyle = "#30353c"; tctx.fillRect(0, 0, w, TL.top);
  tctx.strokeStyle = "#4a515a"; tctx.fillStyle = "#8b939c";
  const step = c.length > 4 ? 0.5 : c.length > 1.5 ? 0.25 : 0.1;
  for (let t = 0; t <= c.length + 1e-6; t += step) {
    const x = timeToX(t);
    tctx.beginPath(); tctx.moveTo(x, TL.top - 6); tctx.lineTo(x, h); tctx.stroke();
    tctx.fillText(t.toFixed(2), x + 2, 12);
  }
  // Events row.
  const rows = tracksSorted();
  let y = TL.top;
  tctx.fillStyle = "#d46a6a"; tctx.fillText("이벤트", 6, y + 13);
  for (const e of c.events) {
    const x = timeToX(e.t);
    tctx.fillRect(x - 1, y + 2, 2, TL.rowH - 4);
    tctx.fillText(e.name, x + 3, y + 13);
  }
  y += TL.rowH;
  for (const tr of rows) {
    const sel = tr.target === state.target;
    tctx.fillStyle = sel ? "rgba(255,211,92,.08)" : "transparent";
    tctx.fillRect(0, y, w, TL.rowH);
    tctx.fillStyle = sel ? "#ffd35c" : "#d9dde2";
    tctx.fillText(`${tr.target}  ${CHANNEL_INFO[tr.channel] ? CHANNEL_INFO[tr.channel].label : tr.channel}`, 6, y + 13);
    // Segments.
    for (let i = 0; i < tr.keys.length - 1; i++) {
      const a = tr.keys[i], b = tr.keys[i + 1];
      if (a.v === b.v) continue;
      tctx.fillStyle = "rgba(111,179,232,.18)";
      tctx.fillRect(timeToX(a.t), y + 6, timeToX(b.t) - timeToX(a.t), TL.rowH - 12);
    }
    for (const k of tr.keys) {
      const x = timeToX(k.t), cy = y + TL.rowH / 2;
      const isSel = state.selKey && state.selKey.key === k;
      tctx.fillStyle = isSel ? "#ffd35c" : "#6fb3e8";
      tctx.beginPath(); tctx.moveTo(x, cy - 6); tctx.lineTo(x + 6, cy); tctx.lineTo(x, cy + 6); tctx.lineTo(x - 6, cy); tctx.closePath(); tctx.fill();
    }
    y += TL.rowH;
  }
  // Playhead.
  const px = timeToX(state.time);
  tctx.strokeStyle = "#e0a63a"; tctx.lineWidth = 2;
  tctx.beginPath(); tctx.moveTo(px, 0); tctx.lineTo(px, h); tctx.stroke(); tctx.lineWidth = 1;
}

function timelineHit(ev) {
  const r = tl.getBoundingClientRect();
  const x = ev.clientX - r.left, y = ev.clientY - r.top;
  const row = Math.floor((y - TL.top) / TL.rowH) - 1; // -1: events row
  return { x, y, row, track: row >= 0 ? tracksSorted()[row] : null, events: row === -1 };
}

let tdrag = null;
tl.addEventListener("mousedown", ev => {
  if (!state.clip) return;
  const hit = timelineHit(ev);
  if (hit.x < TL.left) { if (hit.track) { state.target = hit.track.target; refreshTargets(); refreshChannels(); draw(); } return; }
  if (hit.track) {
    const key = hit.track.keys.find(k => Math.abs(timeToX(k.t) - hit.x) < 7);
    if (key) {
      state.selKey = { track: hit.track, key };
      state.target = hit.track.target;
      pushUndo();
      tdrag = { kind: "key", key, track: hit.track };
      refreshTargets(); refreshChannels(); refreshKeyForm(); draw();
      return;
    }
  }
  if (hit.events) {
    const e = state.clip.events.find(e => Math.abs(timeToX(e.t) - hit.x) < 6);
    if (e) { pushUndo(); tdrag = { kind: "event", e }; return; }
  }
  tdrag = { kind: "scrub" };
  state.time = snapTime(xToTime(hit.x));
  refreshChannels(); draw();
});
tl.addEventListener("dblclick", ev => {
  const hit = timelineHit(ev);
  if (!hit.track || hit.x < TL.left) return;
  pushUndo();
  state.time = snapTime(xToTime(hit.x));
  setKey(hit.track.target, hit.track.channel, sampleTrack(hit.track, state.time));
  changed();
});
window.addEventListener("mousemove", ev => {
  if (!tdrag) return;
  const r = tl.getBoundingClientRect();
  const t = snapTime(xToTime(ev.clientX - r.left));
  if (tdrag.kind === "scrub") state.time = t;
  else if (tdrag.kind === "key") { tdrag.key.t = t; tdrag.track.keys.sort((a, b) => a.t - b.t); tdrag.moved = true; refreshKeyForm(); }
  else if (tdrag.kind === "event") { tdrag.e.t = t; tdrag.moved = true; }
  refreshChannels(); draw();
});
window.addEventListener("mouseup", () => {
  if (tdrag && (tdrag.kind === "key" || tdrag.kind === "event")) { if (tdrag.moved) changed(); else state.undo.pop(); }
  tdrag = null;
});

// ------------------------------------------------------------------ playback

function tick(now) {
  if (state.playing && state.clip) {
    const dt = (now - state.lastTick) / 1000 * +$("speed").value;
    const before = state.time;
    let t = state.time + dt;
    if (t >= state.clip.length) {
      if ($("loopPlay").checked) t %= state.clip.length;
      else { t = state.clip.length; setPlaying(false); }
    }
    flashEvents(before, t);
    state.time = t;
    draw();
  }
  state.lastTick = now;
  requestAnimationFrame(tick);
}

let flashTimer = 0;
function flashEvents(a, b) {
  const crossed = state.clip.events.filter(e => b >= a ? e.t > a && e.t <= b : e.t > a || e.t <= b);
  if (!crossed.length) return;
  $("eventFlash").textContent = crossed.map(e => e.name + (e.value ? " " + e.value : "")).join(" · ");
  clearTimeout(flashTimer);
  flashTimer = setTimeout(() => { $("eventFlash").textContent = ""; }, 600);
}

function setPlaying(on) {
  state.playing = on;
  $("play").textContent = on ? "❚❚" : "▶";
  if (!on) refreshChannels();
}

// ------------------------------------------------------------------ wiring

window.addEventListener("keydown", ev => {
  const typing = ["INPUT", "SELECT", "TEXTAREA"].includes(document.activeElement.tagName) && document.activeElement.type !== "range" && document.activeElement.type !== "checkbox";
  if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === "s") { ev.preventDefault(); saveFile(); return; }
  if (typing) return;
  if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === "z") { ev.preventDefault(); if (state.undo.length) { state.redo.push(snapshot()); restore(state.undo.pop()); scheduleSave(); } return; }
  if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === "y") { ev.preventDefault(); if (state.redo.length) { state.undo.push(snapshot()); restore(state.redo.pop()); scheduleSave(); } return; }
  if (!state.clip) return;
  if (ev.key === " ") { ev.preventDefault(); setPlaying(!state.playing); }
  else if (ev.key === "Delete" || ev.key === "Backspace") deleteSelectedKey();
  else if (ev.key === "ArrowRight") { state.time = Math.min(state.clip.length, snapTime(state.time + 1 / FPS)); refreshChannels(); draw(); }
  else if (ev.key === "ArrowLeft") { state.time = Math.max(0, snapTime(state.time - 1 / FPS)); refreshChannels(); draw(); }
  else if (ev.key.toLowerCase() === "k") {
    pushUndo();
    for (const ch of state.target === "pose" ? POSE_CHANNELS : PART_CHANNELS) setKey(state.target, ch, currentValue(state.target, ch));
    changed();
  } else if (ev.key.toLowerCase() === "f") { fitView(); draw(); }
});

$("play").onclick = () => setPlaying(!state.playing);
$("save").onclick = saveFile;
$("newClip").onclick = () => newClip(false);
$("dupClip").onclick = () => state.clip && newClip(true);
$("delClip").onclick = () => {
  if (!state.clip || !confirm(`${state.clip.defName} 클립을 지울까? (파일에서도 빠진다)`)) return;
  const file = state.clip.file;
  state.clips.splice(state.clips.indexOf(state.clip), 1);
  const next = clipsForFrame()[0] || null;
  state.clip = { file }; // save the file without the clip
  saveFile().then(() => selectClip(next));
};
$("frame").onchange = () => {
  state.frame = state.frames[+$("frame").value];
  state.view.fitted = false;
  const list = clipsForFrame();
  selectClip(list.includes(state.clip) ? state.clip : list[0] || null);
};
$("clip").onchange = () => selectClip(state.clips[+$("clip").value]);
$("gamePlay").onclick = async () => {
  if (!state.clip) return;
  try { await saveFile(); await api("/api/play", { defName: state.clip.defName, loop: true }); status(`게임에 재생 요청: ${state.clip.defName}`); }
  catch (e) { status("재생 요청 실패: " + e.message, true); }
};
$("gameStop").onclick = async () => { try { await api("/api/play", { defName: "stop" }); status("게임 재생 정지 요청"); } catch (e) { status(e.message, true); } };
$("e_add").onclick = () => {
  if (!state.clip) return;
  pushUndo();
  state.clip.events.push({ t: snapTime(state.time), name: $("e_name").value, value: $("e_value").value.trim() });
  changed();
};
window.addEventListener("resize", draw);
window.addEventListener("beforeunload", e => { if (state.dirty && !$("autosave").checked) { e.preventDefault(); e.returnValue = ""; } });

async function init() {
  bindClipForm();
  bindKeyForm();
  try {
    const [frames, clips, info] = await Promise.all([api("/api/frames"), api("/api/anims"), api("/api/info")]);
    state.frames = frames;
    state.clips = clips;
    const sel = $("frame");
    frames.forEach((f, i) => { const o = document.createElement("option"); o.value = i; o.textContent = `${f.label} (${f.defName})`; sel.appendChild(o); });
    const start = Math.max(0, frames.findIndex(f => f.defName === "HDG_Frame_AR15_M4A1"));
    sel.value = start;
    state.frame = frames[start];
    selectClip(clipsForFrame()[0] || null);
    status(`클립 ${clips.length}개 · 저장 위치 ${info.animDir}` + (info.mirror ? ` + 설치본` : " (설치본 미러 꺼짐)"));
  } catch (e) { status("불러오기 실패: " + e.message, true); }
  requestAnimationFrame(t => { state.lastTick = t; tick(t); });
}

init();
