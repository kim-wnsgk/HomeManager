'use strict';
/* global C */
(() => {
const $ = s => document.querySelector(s);
const T = 40, W = C.COLS * T, H = C.ROWS * T;
const EMOJI_FONT = '"Segoe UI Emoji","Apple Color Emoji","Noto Color Emoji",sans-serif';
const UI_FONT = '"Pretendard","Malgun Gothic","Apple SD Gothic Neo",sans-serif';
const speed = () => (S ? C.upVal(S, 'shoes') : 3.4); // 칸/초 (👟 운동화로 빨라짐)

const cv = $('#game');
let ctx = cv.getContext('2d');
cv.width = W; cv.height = H;

// ---------- 내 정보 ----------
let me = null;
try { me = JSON.parse(localStorage.getItem('ourhome.me')); } catch (e) { }
let pid = sessionStorage.getItem('ourhome.pid');
if (!pid) { pid = Math.random().toString(36).slice(2) + Date.now().toString(36); sessionStorage.setItem('ourhome.pid', pid); }

const self = { x: C.SPAWN.x, y: C.SPAWN.y, dir: 'r', moving: false, map: 'home' };
let banner = null;       // 지도 이름 띠 { text, at }
const followPos = {};    // 산책 중인 펫의 부드러운 위치
let S = null;            // 서버 상태
let offset = 0;          // 서버시간 - 내 시간
let others = [];         // 접속자 목록(서버)
let es = null;
let soundOn = localStorage.getItem('ourhome.sound') !== 'off';
let musicOn = localStorage.getItem('ourhome.music') === 'on';
let tab = 'garden';
let selSeed = localStorage.getItem('ourhome.seed') || 'strawberry';
if (!C.SEEDS[selSeed]) selSeed = 'strawberry';
let selItem = null;      // 꾸미기에서 고른 물건
let hover = null;        // 마우스가 올라간 칸
let path = [];           // 클릭 이동 경로
let pending = null;      // 도착하면 할 행동
let fishing = null;      // 낚시 진행 상태
const particles = [];
const snow = Array.from({ length: 80 }, () => ({ x: Math.random() * W, y: Math.random() * H, r: 1 + Math.random() * 2.2, s: 12 + Math.random() * 22, w: Math.random() * 6 }));
const rain = Array.from({ length: 110 }, () => ({ x: Math.random() * W, y: Math.random() * H, s: 380 + Math.random() * 200 }));
const now = () => Date.now() + offset;
const todayKey = () => C.dateKey(now());

// ---------- 소리 ----------
let actx = null;
function audio() { actx = actx || new (window.AudioContext || window.webkitAudioContext)(); return actx; }
function tone(f, t, len, vol, type = 'sine') {
  const a = audio();
  const o = a.createOscillator(), g = a.createGain();
  o.type = type; o.frequency.value = f;
  g.gain.setValueAtTime(0.0001, t);
  g.gain.exponentialRampToValueAtTime(vol, t + 0.02);
  g.gain.exponentialRampToValueAtTime(0.0001, t + len);
  o.connect(g); g.connect(a.destination);
  o.start(t); o.stop(t + len + 0.05);
}
function beep(notes, type = 'sine') {
  if (!soundOn) return;
  try {
    let t = audio().currentTime;
    for (const f of notes) { tone(f, t, 0.18, 0.12, type); t += 0.09; }
  } catch (e) { }
}
const SFX = {
  plant: () => beep([523, 659]), water: () => beep([784, 988, 1175], 'triangle'),
  harvest: () => beep([659, 784, 1047, 1319]), buy: () => beep([880, 1175]),
  place: () => beep([440, 660], 'triangle'), err: () => beep([220, 180], 'square'),
  letter: () => beep([988, 1319, 1568]), pet: () => beep([1047, 1319], 'triangle'),
  bite: () => beep([1568, 1568], 'square'), fish: () => beep([523, 784, 1047, 1568, 2093]),
  cook: () => beep([392, 523, 659, 784]), shutter: () => beep([2000, 1200], 'square'),
  step: () => beep([523, 659, 784], 'triangle'), coin: () => beep([1319, 1760, 2093], 'triangle'),
};
// 잔잔한 배경음악 (오르골 느낌)
const SCALE = [261.6, 293.7, 329.6, 392.0, 440.0, 523.3, 587.3, 659.3, 784.0];
const CHORDS = [[261.6, 329.6, 392.0], [220.0, 261.6, 329.6], [174.6, 220.0, 261.6], [196.0, 246.9, 293.7]];
let musicStep = 0, musicTimer = null;
// 🎵 주크박스: 곡마다 박자(ms)와 한 박에 할 일
const JINGLE = [659, 659, 659, 0, 659, 659, 659, 0, 659, 784, 523, 587, 659, 0, 0, 0, 698, 698, 698, 698, 698, 659, 659, 659, 659, 587, 587, 659, 587, 0, 784, 0];
const TRACKS = {
  orgel: { name: '🎵 오르골', ms: 480, tick(t, s) {
    if (s % 8 === 0) for (const f of CHORDS[(s / 8) % 4]) tone(f / 2, t, 3.6, 0.025);
    if (Math.random() < 0.7) tone(SCALE[Math.floor(Math.random() * SCALE.length)] * 2, t, 1.2, 0.03, 'triangle');
  } },
  waltz: { name: '🎹 피아노 왈츠', ms: 380, tick(t, s) {
    const ch = CHORDS[Math.floor(s / 6) % 4], b = s % 3;
    if (b === 0) tone(ch[0] / 2, t, 1.1, 0.045, 'triangle');
    else for (const f of ch) tone(f, t, 0.35, 0.014, 'triangle');
    if (b === 0 || Math.random() < 0.35) tone(ch[Math.floor(Math.random() * 3)] * 2, t + 0.02, 0.7, 0.03, 'sine');
  } },
  lofi: { name: '☕ 로파이', ms: 520, tick(t, s) {
    const ch = [[220, 261.6, 329.6, 392], [174.6, 220, 261.6, 329.6], [196, 246.9, 293.7, 349.2], [164.8, 196, 246.9, 293.7]][Math.floor(s / 8) % 4];
    if (s % 8 === 0) for (const f of ch) tone(f, t, 4.2, 0.016, 'sine');
    if (s % 4 === 0) tone(55 * (s % 8 ? 1.5 : 1), t, 0.5, 0.06, 'sine');
    if (s % 2 === 1) tone(5200, t, 0.03, 0.006, 'square');
    if (Math.random() < 0.3) tone(ch[Math.floor(Math.random() * 4)] * 2, t + 0.12, 0.9, 0.022, 'triangle');
  } },
  carol: { name: '🎄 겨울 캐럴', ms: 260, tick(t, s) {
    const f = JINGLE[s % JINGLE.length];
    if (f) { tone(f, t, 0.3, 0.035, 'triangle'); tone(f * 2, t, 0.12, 0.008, 'sine'); }
    if (s % 4 === 0) tone([131, 175, 196, 131][Math.floor(s / 8) % 4], t, 0.5, 0.04, 'sine');
    if (s % 2 === 0) tone(2600 + (s % 4) * 200, t, 0.05, 0.006, 'square');
  } },
};
let track = TRACKS[localStorage.getItem('ourhome.track')] ? localStorage.getItem('ourhome.track') : 'orgel';
function musicTick() {
  if (!musicOn || chillScene || arc || walkOn) return;
  try { TRACKS[track].tick(audio().currentTime + 0.05, musicStep); musicStep++; } catch (e) { }
}
function setMusic(on) {
  musicOn = on;
  localStorage.setItem('ourhome.music', on ? 'on' : 'off');
  $('#musicBtn').style.opacity = on ? 1 : 0.45;
  if (musicTimer) { clearInterval(musicTimer); musicTimer = null; }
  if (on) musicTimer = setInterval(musicTick, TRACKS[track].ms);
}

// ---------- 알림 ----------
function toast(text, err) {
  const d = document.createElement('div');
  d.className = 'toast' + (err ? ' err' : '');
  d.textContent = text;
  $('#toasts').appendChild(d);
  setTimeout(() => d.remove(), err ? 2600 : 2400);
  while ($('#toasts').children.length > 4) $('#toasts').firstChild.remove();
}

// ---------- 서버 통신 ----------
async function act(type, data = {}) {
  try {
    const r = await fetch('/act', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ pid, type, ...data }) });
    const j = await r.json();
    if (!j.ok) { if (type !== 'move') { toast(j.error, true); SFX.err(); } return null; }
    if (j.msg) { toast(j.msg); if (BIG.test(j.msg)) celebrate(j.msg.replace(/\(.*?\)/g, '').slice(0, 34)); }
    return j;
  } catch (e) {
    if (type !== 'move') toast('서버에 연결할 수 없어요', true);
    return null;
  }
}

// ---------- 움직임 효과 (코인 날아가기 · 축하 · 맵 전환) ----------
let shownCoins = null, coinAnim = 0;
function animateCoins(to) {
  const elc = $('#coins');
  if (shownCoins == null) { shownCoins = to; elc.textContent = to; return; }
  const from = shownCoins, diff = to - from;
  shownCoins = to;
  if (!diff) return;
  if (diff > 0) coinFly(Math.min(8, 2 + Math.floor(diff / 25)));
  const start = performance.now(), id = ++coinAnim;
  const stepC = t => {
    if (id !== coinAnim) return;
    const k = Math.min(1, (t - start) / 700), e = 1 - Math.pow(1 - k, 3);
    elc.textContent = Math.round(from + diff * e);
    if (k < 1) requestAnimationFrame(stepC);
  };
  requestAnimationFrame(stepC);
  const pill = elc.parentElement; pill.classList.remove('bump'); void pill.offsetWidth; pill.classList.add('bump');
}
function coinFly(n) {
  const r = cv.getBoundingClientRect(), tgt = $('#coins').getBoundingClientRect();
  const sx = r.left + self.x / C.COLS * r.width, sy = r.top + self.y / C.ROWS * r.height;
  for (let i = 0; i < n; i++) {
    const d = document.createElement('div');
    d.className = 'coinfly'; d.textContent = '🪙';
    d.style.left = (sx + (Math.random() - 0.5) * 40) + 'px'; d.style.top = (sy + (Math.random() - 0.5) * 30) + 'px';
    document.body.appendChild(d);
    setTimeout(() => {
      const b = d.getBoundingClientRect();
      d.style.transform = `translate(${tgt.left - b.left}px, ${tgt.top - b.top}px) scale(.6)`;
      d.style.opacity = '0.2';
    }, 30 + i * 70);
    setTimeout(() => d.remove(), 1100 + i * 70);
  }
}
const confetti = [];
function celebrate(text) {
  const cols = ['#ff8fab', '#ffd25a', '#6ca0f6', '#7dcf8a', '#b18cf0', '#ff9f5a'];
  for (let i = 0; i < 90; i++) confetti.push({ x: W / 2 + (Math.random() - 0.5) * 120, y: H * 0.35, vx: (Math.random() - 0.5) * 520, vy: -200 - Math.random() * 380, r: Math.random() * 6, vr: (Math.random() - 0.5) * 12, c: cols[i % cols.length], life: 2.6 + Math.random() });
  if (text) {
    const d = document.createElement('div'); d.className = 'celebrate'; d.textContent = text;
    document.body.appendChild(d); setTimeout(() => d.remove(), 2900);
  }
  beep([784, 988, 1175, 1568], 'triangle');
}
function stepConfetti(dt) {
  for (let i = confetti.length - 1; i >= 0; i--) {
    const p = confetti[i];
    p.vy += 520 * dt; p.vx *= 0.99; p.x += p.vx * dt; p.y += p.vy * dt; p.r += p.vr * dt; p.life -= dt;
    if (p.life <= 0 || p.y > H + 20) confetti.splice(i, 1);
  }
}
function drawConfetti(c) {
  for (const p of confetti) {
    c.save(); c.translate(p.x, p.y); c.rotate(p.r); c.globalAlpha = Math.min(1, p.life);
    c.fillStyle = p.c; c.fillRect(-4, -2.5, 8, 5); c.restore();
  }
  c.globalAlpha = 1;
}
let fadeAt = 0;   // 지도 바뀔 때 살짝 어두워졌다 밝아짐
const BIG = /스탬프 5곳|애정 레벨|업적 달성|이심전심|황금|7일 선물|크리스마스|네잎클로버|최고 기록|더 친해졌어요|아늑함 단계/;

function connect() {
  if (es) es.close();
  const q = new URLSearchParams({ pid, name: me.name, color: me.color, acc: me.acc, x: self.x, y: self.y, map: self.map });
  es = new EventSource('/events?' + q);
  es.addEventListener('state', e => {
    const prevLetters = S ? S.letters.length : -1;
    // 예전 버전 서버가 보낸 상태에도 빈 칸을 채워서 화면이 깨지지 않게
    S = Object.assign({
      storage: {}, dishes: {}, fishCaught: {}, stats: {}, achv: {}, love: 0, quests: { date: '', list: [] },
      photos: [], anniv: { met: '', wedding: '' }, bucket: [], petFed: {}, harvested: {}, pets: [], letters: [], chat: [],
      visited: {}, forage: {}, shells: { date: '', taken: [] }, wishDay: {}, diaryDay: { date: '', by: {} },
      up: {}, attend: {}, surprises: [], quiz: { date: '', ans: {} }, swingAt: 0, santaDay: {}, treeDay: '',
    }, JSON.parse(e.data));
    offset = S.now - Date.now();
    animateCoins(S.coins);
    if (!itemSeen.size) for (const o of S.items) itemSeen.set(o.id, 0);   // 처음 보이는 물건은 튕기지 않게
    if (prevLetters >= 0 && S.letters.length > prevLetters) {
      const last = S.letters[S.letters.length - 1];
      if (last.from !== me.name) SFX.letter();
    }
    renderPanels();
  });
  es.addEventListener('players', e => { others = JSON.parse(e.data); renderOnline(); if (S) renderPets(); });
  es.addEventListener('notice', e => { const tx = JSON.parse(e.data).text; toast(tx); if (BIG.test(tx)) celebrate(tx.replace(/\(.*?\)/g, '').slice(0, 34)); });
  es.addEventListener('invite', e => inviteToast(JSON.parse(e.data)));
  es.onopen = () => { setConn(true); lastSent = ''; if (chillScene) setTimeout(() => act('chill', { scene: chillScene }), 300); };
  es.onerror = () => setConn(false);
}
function setConn(ok) {
  const c = $('#conn');
  c.textContent = ok ? '● 연결됨' : '연결 끊김 · 다시 연결 중…';
  c.className = 'pill ' + (ok ? 'good' : 'bad');
}

let lastSent = '', lastSendAt = 0;
function sendMove(force) {
  const t = performance.now();
  const fish = !!fishing;
  const key = `${self.x.toFixed(2)},${self.y.toFixed(2)},${self.dir},${self.moving},${fish},${self.map}`;
  if (key === lastSent) return;
  if (!force && t - lastSendAt < 70) return;
  lastSent = key; lastSendAt = t;
  act('move', { x: +self.x.toFixed(3), y: +self.y.toFixed(3), dir: self.dir, moving: self.moving, fishing: fish, map: self.map });
}

// ---------- 지도 계산 ----------
function blocked(tx, ty) { return C.isBlocked(tx, ty, self.map); }
const mapOf = p => p.map || 'home';
function changeMap(ex) {
  self.map = ex.to; self.x = ex.sx; self.y = ex.sy;
  path = []; pending = null; fishing = null; keys.clear();
  const m = C.MAPS[ex.to];
  banner = { text: `${m.icon} ${m.name}`, at: performance.now() };
  fadeAt = performance.now();
  SFX.step();
  sendMove(true);
  renderTop();
}
function hits(x, y) {
  const r = 0.26;
  for (const [dx, dy] of [[-r, -0.05], [r, -0.05], [-r, 0.3], [r, 0.3]]) {
    if (blocked(Math.floor(x + dx), Math.floor(y + dy))) return true;
  }
  return false;
}
function tryMove(dx, dy) {
  if (dx && !hits(self.x + dx, self.y)) self.x += dx;
  if (dy && !hits(self.x, self.y + dy)) self.y += dy;
}
// 목표 근처(반경 maxDist)의 걸을 수 있는 칸까지 BFS
function findPath(goalX, goalY, maxDist) {
  const sx = Math.floor(self.x), sy = Math.floor(self.y);
  const key = (x, y) => y * C.COLS + x;
  const prev = new Map([[key(sx, sy), -1]]);
  const q = [[sx, sy]];
  const ok = (x, y) => Math.hypot(x + 0.5 - goalX, y + 0.5 - goalY) <= maxDist;
  while (q.length) {
    const [x, y] = q.shift();
    if (ok(x, y)) {
      const out = [];
      let k = key(x, y);
      while (k !== -1) { out.unshift([k % C.COLS + 0.5, Math.floor(k / C.COLS) + 0.5]); k = prev.get(k); }
      out.shift();
      if (!out.length && !ok(sx, sy)) return null;
      return out;
    }
    for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
      const nx = x + dx, ny = y + dy;
      if (blocked(nx, ny) || prev.has(key(nx, ny))) continue;
      prev.set(key(nx, ny), key(x, y));
      q.push([nx, ny]);
    }
  }
  return null;
}

// 펫 위치 (시간 기반이라 두 컴퓨터에서 같은 곳에 보임)
function rand(seed) { const x = Math.sin(seed * 12.9898) * 43758.5453; return x - Math.floor(x); }
function petTarget(pet, slot) {
  const home = (C.PETS[pet.kind] || {}).home;
  const r1 = rand(pet.id * 97 + slot), r2 = rand(pet.id * 131 + slot * 7 + 3);
  if (home === 'in') return [C.HOUSE.x0 + 1.5 + r1 * (C.HOUSE.x1 - C.HOUSE.x0 - 2.2), C.HOUSE.y0 + 1.6 + r2 * (C.HOUSE.y1 - C.HOUSE.y0 - 2.2)];
  return [12.5 + r1 * 8.5, 8.4 + r2 * 4.6];
}
const sleepy = () => { const h = new Date(now()).getHours(); return h >= 23 || h < 6; };
function petPos(pet) {
  if (sleepy()) { const a = petTarget(pet, 0); return { x: a[0], y: a[1], moving: false, dir: 'r', sleep: true }; }
  const P = 7000, t = now() + pet.id * 1300;
  const slot = Math.floor(t / P), f = (t % P) / P;
  const a = petTarget(pet, slot - 1), b = petTarget(pet, slot);
  const m = Math.min(1, f / 0.45), e = m * m * (3 - 2 * m);
  return { x: a[0] + (b[0] - a[0]) * e, y: a[1] + (b[1] - a[1]) * e, moving: m < 1, dir: b[0] < a[0] ? 'l' : 'r' };
}
// 펫이 지금 어느 지도 어디에 있는지 (산책 중이면 주인을 따라감)
function followerOf(pet) {
  if (!pet.follow) return null;
  if (me && pet.follow === me.name) return self;
  return others.find(o => o.name === pet.follow && o.pid !== pid) || null;
}
function petView(pet) {
  const f = followerOf(pet);
  if (f) {
    const k = pet.id, dir = f.dir === 'l' ? 1 : -1;
    const tx = f.x + dir * 0.75, ty = f.y + 0.15;
    const cur = followPos[k] && followPos[k].map === mapOf(f) ? followPos[k] : (followPos[k] = { x: tx, y: ty, map: mapOf(f) });
    return { x: cur.x, y: cur.y, map: mapOf(f), moving: Math.hypot(tx - cur.x, ty - cur.y) > 0.08, dir: tx < cur.x ? 'l' : 'r', tx, ty, walking: true };
  }
  delete followPos[pet.id];
  return { ...petPos(pet), map: 'home' };
}
function stepFollowers(dt) {
  if (!S) return;
  for (const pet of S.pets) {
    const v = followPos[pet.id], f = followerOf(pet);
    if (!v || !f) continue;
    const dir = f.dir === 'l' ? 1 : -1;
    const tx = f.x + dir * 0.75, ty = f.y + 0.15;
    const k = Math.min(1, dt * 4);
    v.x += (tx - v.x) * k; v.y += (ty - v.y) * k;
  }
}

// 동네 친구들 (그림만 — 시간 기반이라 두 컴퓨터에서 같은 곳에 보임)
const CRITTERS = {
  home: [{ icon: '🦋', x0: 13, x1: 20, y0: 1, y1: 8, fly: true }],
  town: [{ icon: '🐦', x0: 6, x1: 16, y0: 4, y1: 11 }, { icon: '🐈', x0: 2, x1: 8, y0: 4, y1: 11, stray: true }, { icon: '🕊️', x0: 9, x1: 14, y0: 8, y1: 11 }],
  beach: [{ icon: '🦀', x0: 2, x1: 20, y0: 7, y1: 9 }, { icon: '🦀', x0: 5, x1: 18, y0: 6, y1: 9 }, { icon: '🐦', x0: 3, x1: 19, y0: 2, y1: 6, fly: true }],
  hill: [{ icon: '🐝', x0: 3, x1: 18, y0: 2, y1: 11, fly: true }, { icon: '🦋', x0: 2, x1: 19, y0: 2, y1: 12, fly: true }, { icon: '🐇', x0: 13, x1: 19, y0: 9, y1: 12 }],
  forest: [{ icon: '🐿️', x0: 2, x1: 19, y0: 2, y1: 11 }, { icon: '🦔', x0: 3, x1: 18, y0: 6, y1: 11 }, { icon: '🦋', x0: 4, x1: 18, y0: 2, y1: 10, fly: true }],
};
function critterPos(c, i) {
  const P = c.fly ? 4000 : 9000, t = now() + i * 2711;
  const slot = Math.floor(t / P), f = (t % P) / P;
  const at = s => [c.x0 + rand(s * 3.1 + i) * (c.x1 - c.x0), c.y0 + rand(s * 7.7 + i * 5) * (c.y1 - c.y0)];
  const a = at(slot - 1), b = at(slot);
  const m = Math.min(1, f / (c.fly ? 0.9 : 0.35)), e = m * m * (3 - 2 * m);
  return { x: a[0] + (b[0] - a[0]) * e, y: a[1] + (b[1] - a[1]) * e, moving: m < 1, dir: b[0] < a[0] ? 'l' : 'r' };
}

// 상호작용할 수 있는 것들 (지금 있는 지도 기준)
function forageReady(i, map = 'forest') { return S && S.forage[C.forageKey(map, i)] !== C.forageSlot(now()); }
const plotsOpen = () => (S ? C.plotCount(S) : 9);
const santaReady = () => S && C.season(todayKey()) === 'winter' && S.santaDay[me.name] !== todayKey();
const appleReady = () => S && C.treeLevel(S.days.length) >= 3 && S.treeDay !== todayKey();
function shellReady(i) { return S && !(S.shells.date === todayKey() && S.shells.taken.includes(i)); }
function interactables() {
  const list = [], map = self.map;
  if (map === 'home') {
    C.PLOTS.slice(0, plotsOpen()).forEach(([x, y], i) => list.push({ kind: 'plot', i, x: x + 0.5, y: y + 0.5 }));
    list.push({ kind: 'mail', x: C.MAILBOX.x + 0.5, y: C.MAILBOX.y + 0.5 });
    list.push({ kind: 'tree', x: C.TREE.x + 0.5, y: C.TREE.y + 0.5 });
    list.push({ kind: 'desk', x: C.DESK.x + 0.5, y: C.DESK.y + 0.5 });
    if (C.weather(todayKey()) === 'snow' && S && S.snowDay !== todayKey()) list.push({ kind: 'snowpile', x: C.SNOW_SPOT.x + 0.5, y: C.SNOW_SPOT.y + 0.5 });
  } else {
    for (const p of C.MAPS[map].props) if (p.kind) list.push({ kind: p.kind, x: p.x + (p.w || 1) / 2, y: p.y + (p.h || 1) / 2, r: p.r });
    if (C.MAPS[map].forage) C.MAPS[map].forage.forEach((s, i) => { if (forageReady(i, map)) list.push({ kind: 'forage', idx: i, k: s.k, x: s.x + 0.5, y: s.y + 0.5 }); });
    if (map === 'beach') C.shellSpots(todayKey()).forEach((s, i) => { if (shellReady(i)) list.push({ kind: 'shell', idx: i, x: s.x + 0.5, y: s.y + 0.5 }); });
    (CRITTERS[map] || []).forEach((c, i) => { if (c.stray) { const p = critterPos(c, i); list.push({ kind: 'stray', x: p.x, y: p.y }); } });
  }
  // 상대가 숨긴 깜짝 선물
  if (S) for (const g of S.surprises) if (g.map === map && g.by !== me.name) list.push({ kind: 'gift', id: g.id, x: g.x, y: g.y, r: 1.5 });
  if (S) for (const pet of S.pets) {
    if (!C.PETS[pet.kind]) continue;
    const v = petView(pet);
    if (v.map === map) list.push({ kind: 'pet', pet, x: v.x, y: v.y });
  }
  return list;
}
function nearest() {
  // 나를 따라오는 펫은 늘 옆에 있으니, 다른 게 가까이 없을 때만
  let best = null, bs = 1, pet = null;
  for (const it of interactables()) {
    const r = it.r || 1.45, d = Math.hypot(it.x - self.x, it.y - self.y) / r;
    if (it.kind === 'pet' && it.pet.follow === me.name) { if (d < 1) pet = it; continue; }
    if (d < bs) { bs = d; best = it; }
  }
  if (!best && C.waterAt(self.map, self.x, self.y)) { const w = C.waterSpot(self.map, self.x, self.y); best = { kind: 'pond', x: w.x, y: w.y }; }
  return best || pet;
}
const fertCount = () => (S && S.storage.fert) || 0;
function describe(it) {
  if (fishing) {
    if (fishing.phase === 'wait') return '🎣 입질을 기다리는 중… (움직이면 그만둬요)';
    if (fishing.phase === 'bite') return '❗ 지금! [Space]';
    if (fishing.phase === 'reel') return '🎣 초록 칸에 왔을 때 [Space]';
    return '';
  }
  if (!it || !S) return '';
  if (it.kind === 'mail') return '[Space] 💌 편지함 열기';
  if (it.kind === 'tree') return `[Space] 🌳 우리 나무 보기 (함께한 날 ${S.days.length}일)` + (appleReady() ? ' · 🍎 사과가 열렸어요' : '') + (santaReady() ? ' · 🎁 산타 선물이 있어요!' : '');
  if (it.kind === 'gift') return '[Space] 🎁 반짝이는 게 있어요! 열어 보기';
  if (it.kind === 'snowpile') return '[Space] ⛄ 둘이 같이 눈사람 만들기';
  if (it.kind === 'swing') return '[Space] 🎠 그네 타기 (둘이 같이 타면 💗)';
  if (it.kind === 'scope') return '[Space] 🔭 망원경으로 별 보기 (별멍)';
  if (it.kind === 'picnic') return '[Space] 🧺 피크닉: 만든 요리를 둘이 나눠 먹으면 💗 2배';
  if (it.kind === 'pond') return self.map === 'beach' ? '[Space] 🎣 바다 낚시하기' : '[Space] 🎣 낚시하기';
  if (it.kind === 'desk') return '[Space] 📔 일기장 열기';
  if (it.kind === 'wish') return S.wishDay[me.name] === todayKey() ? '⛲ 오늘 소원은 빌었어요. 내일 또 와요' : '[Space] ⛲ 동전(5코인) 던지고 소원 빌기';
  if (it.kind === 'cafe') return '[Space] ☕ 카페 데이트 (둘이 함께 · 10코인)';
  if (it.kind === 'market') { const g = C.goodInfo(C.marketDeal(todayKey())); return `[Space] 🏪 오늘의 특가: ${g.icon} ${g.name} ${C.MARKET_MULT}배로 팔기 (창고 ${S.storage[C.marketDeal(todayKey())] || 0}개)`; }
  if (it.kind === 'board') return '[Space] 📋 마을 게시판 (오늘의 미션)';
  if (it.kind === 'photozone') return '[Space] 💒 포토존에서 기념사진 찍기';
  if (it.kind === 'campfire' || it.kind === 'chill_fire') return '[Space] 🔥 모닥불 앞에 앉아 불멍하기 (둘이 함께면 💗)';
  if (it.kind === 'chill_sea') return '[Space] 🌊 벤치에 앉아 노을 보며 파도멍';
  if (it.kind === 'forage') { const g = C.FORAGE[it.k]; return `[Space] ${g.icon} ${g.name} 따기`; }
  if (it.kind === 'shell') return '[Space] ✨ 반짝이는 것 줍기';
  if (it.kind === 'stray') return '[Space] 🐈 길냥이 쓰다듬기';
  if (it.kind === 'pet') {
    const info = C.PETS[it.pet.kind];
    const fed = S.petFed[it.pet.id] === todayKey();
    return `[Space] ${info.icon} ${petLabel(it.pet)} 쓰다듬기 · ` + (fed ? '오늘은 배불러요' : '[F] 먹이 주기') + ' · 🐾 펫 탭에서 놀아주기·산책';
  }
  const pl = S.plots[it.i];
  if (!pl) { const s = C.SEEDS[selSeed]; return `[Space] ${s.icon} ${s.name} 심기 (${s.cost}코인)`; }
  const s = C.SEEDS[pl.seed];
  if (C.plotStage(pl) === 3) return `[Space] ${s.icon} ${s.name} 수확하기`;
  const fert = fertCount() ? ` · [F] 🧪 비료(${fertCount()})` : '';
  const pct = Math.floor(pl.growth / s.grow * 100);
  const wet = pl.wetUntil > now();
  const mine = pl.waterers[me.name] > now() - C.WET_MS;
  if (wet && mine && !C.isCoop(pl, now())) return `${s.icon} 자라는 중 ${pct}% · 상대도 물을 주면 💕 1.5배!${fert}`;
  if (wet && mine) return `${s.icon} 💕 함께 키우는 중 · ${pct}%${fert}`;
  return `[Space] 💧 ${s.name}에 물 주기 (${pct}%)${fert}`;
}
async function interact(it) {
  if (!it || !S) return;
  if (it.kind === 'mail') { setTab('letters'); return; }
  if (it.kind === 'tree') {
    const r = await act('tree');
    if (r && !(r.data && r.data.none)) { SFX.harvest(); burst(it.x, it.y - 1, r.data.icon, 6); return; }
    const d = S.days.length, next = C.TREE_STEPS.find(n => n > d);
    toast(next ? `🌳 함께한 날 ${d}일 · ${next - d}일 더 함께하면 나무가 자라요` + (d < 7 ? ' (7일부터 사과가 열려요)' : '') : `🌸 함께한 날 ${d}일 · 우리 나무가 활짝 폈어요!`);
    return;
  }
  if (it.kind === 'gift') {
    const r = await act('find', { id: it.id });
    if (r) { SFX.letter(); burst(it.x, it.y - 0.5, '💝', 10); showNote(r.data.from, r.data.text); }
    return;
  }
  if (it.kind === 'scope') { enterChill('stars'); return; }
  if (it.kind === 'snowpile') { const r = await act('snowman'); if (r) { SFX.harvest(); burst(it.x, it.y - 0.5, '❄️', 10); celebrate('⛄ 눈사람 완성!'); } return; }
  if (it.kind === 'swing' || it.kind === 'picnic') {
    const r = await act(it.kind);
    if (r) { SFX.pet(); burst(it.x, it.y - 0.8, it.kind === 'swing' ? '💗' : '😋', 8); }
    return;
  }
  if (it.kind === 'pond') { startFishing(); return; }
  if (it.kind === 'desk') { setTab('diary'); return; }
  if (it.kind === 'campfire' || it.kind === 'chill_fire') { enterChill('fire'); return; }
  if (it.kind === 'chill_sea') { enterChill('sea'); return; }
  if (it.kind === 'board') { setTab('us'); return; }
  if (it.kind === 'photozone') { takePhoto(); return; }
  if (it.kind === 'stray') { burst(it.x, it.y - 0.6, '💕', 4); SFX.pet(); toast('🐈 냐아~ 길냥이가 골골송을 불러요'); return; }
  if (['wish', 'cafe', 'market'].includes(it.kind)) {
    const r = await act(it.kind);
    if (r) { SFX.coin(); burst(it.x, it.y - 0.8, it.kind === 'wish' ? '✨' : it.kind === 'market' ? '🪙' : '💗', 7); }
    return;
  }
  if (it.kind === 'forage' || it.kind === 'shell') {
    const r = await act(it.kind, { idx: it.idx });
    if (r) { SFX.harvest(); burst(it.x, it.y - 0.3, r.data.icon, 4); }
    return;
  }
  if (it.kind === 'pet') {
    burst(it.x, it.y - 0.6, '💕', 5); SFX.pet();
    act('pet', { id: it.pet.id });
    return;
  }
  const pl = S.plots[it.i];
  if (!pl) { if (await act('plant', { plot: it.i, seed: selSeed })) { SFX.plant(); burst(it.x, it.y, '🌱', 3); } return; }
  if (C.plotStage(pl) === 3) {
    const r = await act('harvest', { plot: it.i });
    if (r) { SFX.harvest(); burst(it.x, it.y, r.data.icon, 5); floatText(it.x, it.y - 0.5, '창고로 🧺'); }
    return;
  }
  if (await act('water', { plot: it.i })) { SFX.water(); burst(it.x, it.y - 0.2, '💧', 5); }
}
async function secondary(it) {
  if (!it || !S || fishing) return;
  if (it.kind === 'pet') {
    const r = await act('feed', { id: it.pet.id });
    if (r) { SFX.harvest(); burst(it.x, it.y - 0.5, '🎁', 4); }
    return;
  }
  if (it.kind === 'plot' && S.plots[it.i] && C.plotStage(S.plots[it.i]) < 3) {
    if (await act('fert', { plot: it.i })) { SFX.plant(); burst(it.x, it.y, '✨', 6); }
  }
}

// ---------- 낚시 ----------
function startFishing() {
  path = []; pending = null;
  const b = C.waterSpot(self.map, self.x, self.y);
  if (b.x !== self.x) self.dir = b.x < self.x ? 'l' : 'r';
  fishing = { phase: 'wait', until: performance.now() + 1500 + Math.random() * 3500, bx: b.x, by: b.y };
  beep([660], 'triangle');
}
function stopFishing(msg) { if (msg) toast(msg); fishing = null; }
async function fishingPress() {
  const f = fishing, t = performance.now();
  if (f.phase === 'wait') { stopFishing('🎣 너무 빨리 당겼어요. 물고기가 도망갔어요'); return; }
  if (f.phase === 'bite') {
    f.phase = 'loading';
    const r = await act('bite');
    if (!r || fishing !== f) { fishing = null; return; }
    const w = r.data.w;
    f.phase = 'reel'; f.start = t; f.pos = 0;
    f.speed = w >= 20 ? 0.9 : w >= 6 ? 1.3 : w >= 1.5 ? 1.75 : 2.3;
    f.zone = Math.min(0.45, (w >= 20 ? 0.3 : w >= 6 ? 0.22 : w >= 1.5 ? 0.16 : 0.11) * C.upVal(S, 'rod'));
    f.center = f.zone / 2 + Math.random() * (1 - f.zone);
    f.until = t + 6000;
    return;
  }
  if (f.phase === 'reel') {
    const ok = Math.abs(f.pos - f.center) <= f.zone / 2;
    f.phase = 'loading';
    const r = await act('reel', { ok });
    fishing = null;
    if (ok && r) { SFX.fish(); burst(f.bx, f.by, r.data.icon, 6); floatText(self.x, self.y - 1, r.data.icon); }
    else if (!ok) toast('🎣 아깝다! 물고기가 빠져나갔어요');
  }
}
function updateFishing() {
  const f = fishing;
  if (!f) return;
  const t = performance.now();
  if (f.phase === 'wait' && t >= f.until) { f.phase = 'bite'; f.until = t + 900; SFX.bite(); }
  else if (f.phase === 'bite' && t >= f.until) { stopFishing('🎣 놓쳤어요… 다시 해 보세요'); }
  else if (f.phase === 'reel') {
    const k = ((t - f.start) / 1000 * f.speed) % 2;
    f.pos = k < 1 ? k : 2 - k;
    if (t >= f.until) { act('reel', { ok: false }); stopFishing('🎣 너무 오래 기다려서 줄이 풀렸어요'); }
  }
}

// ---------- 기념사진 ----------
async function takePhoto() {
  if (!S) return;
  SFX.shutter();
  const fl = $('#flash'); fl.classList.add('on'); setTimeout(() => fl.classList.remove('on'), 60);
  const pc = document.createElement('canvas');
  pc.width = W; pc.height = H + 44;
  const c = pc.getContext('2d');
  c.fillStyle = '#fffaf5'; c.fillRect(0, 0, pc.width, pc.height);
  c.drawImage(cv, 0, 0);
  c.fillStyle = '#7a5a50'; c.font = `bold 18px ${UI_FONT}`; c.textBaseline = 'middle';
  const names = [...new Set(others.map(p => p.name))].join(' ♥ ') || me.name;
  const d = new Date(now());
  const mp = C.MAPS[self.map];
  c.textAlign = 'left'; c.fillText(`${mp.icon} ${mp.name} · ${names}`, 16, H + 22);
  c.textAlign = 'right'; c.fillText(`${d.getFullYear()}.${d.getMonth() + 1}.${d.getDate()} ${d.toLocaleTimeString('ko-KR', { hour: 'numeric', minute: '2-digit' })}`, W - 16, H + 22);
  try {
    const r = await fetch('/photo', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ pid, data: pc.toDataURL('image/jpeg', 0.88) }) });
    const j = await r.json();
    if (j.ok) toast(j.msg); else toast(j.error, true);
  } catch (e) { toast('사진을 저장하지 못했어요', true); }
}

// ---------- 파티클 ----------
function ring(x, y, color) { particles.push({ x, y, vx: 0, vy: 0, life: 0.6, ring: true, color }); }
function burst(x, y, emoji, n) {
  ring(x, y, { '💧': '#7cc4e8', '🌱': '#7dcf8a', '💕': '#ff8fab', '💗': '#ff8fab', '✨': '#ffd25a', '🎁': '#f6b25c', '💝': '#ff6f91' }[emoji] || 'rgba(255,255,255,.9)');
  for (let i = 0; i < n; i++) particles.push({ x, y, vx: (Math.random() - 0.5) * 1.6, vy: -1.2 - Math.random() * 1.2, life: 1.1, emoji });
}
function floatText(x, y, text) { particles.push({ x, y, vx: 0, vy: -0.8, life: 1.4, text }); }

// ---------- 입력 ----------
const keys = new Set();
const typing = () => ['INPUT', 'TEXTAREA'].includes(document.activeElement && document.activeElement.tagName);
const overlayOpen = () => !$('#login').classList.contains('hide') || !$('#viewer').classList.contains('hide') || !$('#note').classList.contains('hide');
addEventListener('keydown', e => {
  if (walkOn) return;
  if (!me || overlayOpen()) { if (e.key === 'Escape') { closeViewer(); $('#note').classList.add('hide'); } return; }
  if (arc && !typing()) { arcKeyDown(e); return; }
  if (e.key === 'Escape' && chillScene) { if (typing()) document.activeElement.blur(); else exitChill(); return; }
  if (e.key === 'Escape') { selItem = null; renderInventory(); if (fishing) stopFishing('🎣 낚시를 그만뒀어요'); document.activeElement.blur(); return; }
  if (typing()) {
    if (e.key === 'Enter' && document.activeElement.id === 'chatIn') {
      const t = $('#chatIn').value.trim();
      if (t) act('chat', { text: t });
      $('#chatIn').value = '';
      $('#chatIn').blur();
    }
    if (e.key === 'Enter' && document.activeElement.id === 'bucketIn') $('#bucketAdd').click();
    if (e.key === 'Enter' && document.activeElement.id === 'lanternIn') $('#lanternBtn').click();
    return;
  }
  if (e.key === 'Enter') { $('#chatIn').focus(); e.preventDefault(); return; }
  if (e.key === ' ') { e.preventDefault(); if (e.repeat) return; if (fishing) fishingPress(); else interact(nearest()); return; }
  const k = e.key.toLowerCase();
  if (k === 'f') { secondary(nearest()); return; }
  if (k === 'p') { takePhoto(); return; }
  if (k === 'g') { hideGift(); return; }
  if (k === 'o') { openArcade(); return; }
  if (k === 'j') { window.openWalk && window.openWalk(); return; }
  if (k === 'h') { $('#chillBtn').click(); return; }
  const n = Number(e.key);
  if (n >= 1 && n <= C.EMOTES.length) { act('emote', { e: C.EMOTES[n - 1] }); return; }
  if (chillScene) return;
  if (['arrowup', 'arrowdown', 'arrowleft', 'arrowright', 'w', 'a', 's', 'd'].includes(k)) {
    keys.add(k); e.preventDefault(); path = []; pending = null;
    if (fishing) stopFishing('🎣 낚시를 그만뒀어요');
  }
});
addEventListener('keyup', e => keys.delete(e.key.toLowerCase()));
addEventListener('blur', () => keys.clear());

function canvasTile(e) {
  const r = cv.getBoundingClientRect();
  const x = (e.clientX - r.left) / r.width * C.COLS, y = (e.clientY - r.top) / r.height * C.ROWS;
  return { fx: x, fy: y, x: Math.floor(x), y: Math.floor(y) };
}
cv.addEventListener('mousemove', e => { hover = canvasTile(e); });
cv.addEventListener('mouseleave', () => { hover = null; });
cv.addEventListener('contextmenu', e => { e.preventDefault(); selItem = null; renderInventory(); });
cv.addEventListener('click', async e => {
  if (!S) return;
  const t = canvasTile(e);
  if (fishing) { fishingPress(); return; }
  if (tab === 'deco' && self.map === 'home') {
    if (selItem) {
      if (await act('place', { kind: selItem, x: t.x, y: t.y })) {
        SFX.place();
        if (!(S.inventory[selItem] > 1)) selItem = null;
      }
      return;
    }
    const at = S.items.filter(o => o.x === t.x && o.y === t.y);
    const top = at.find(o => (C.ITEMS[o.kind] || {}).layer !== 'rug') || at[0];
    if (top) { if (await act('pickup', { id: top.id })) SFX.place(); return; }
  }
  // 연못·바다를 누르면 낚시
  const seaY = (C.MAPS[self.map] || {}).seaY;
  if ((self.map === 'home' && C.isPond(t.x, t.y)) || (seaY && t.y >= seaY)) {
    if (C.waterAt(self.map, self.x, self.y)) { startFishing(); return; }
    const p = seaY ? findPath(t.x + 0.5, seaY - 0.5, 0.6) : findPath(t.x + 0.5, t.y + 0.5, 1.2);
    if (p) { path = p; pending = { kind: 'pond' }; }
    return;
  }
  // 클릭한 곳의 상호작용 대상
  let target = null, bd = 0.75;
  for (const it of interactables()) {
    const d = Math.hypot(it.x - t.fx, it.y - t.fy);
    if (d < bd) { bd = d; target = it; }
  }
  if (target) {
    const r = target.r || 1.45;
    if (Math.hypot(target.x - self.x, target.y - self.y) < r) { interact(target); return; }
    const p = findPath(target.x, target.y, Math.min(1.2, r - 0.2) + (target.r ? 0.4 : 0));
    if (p) { path = p; pending = target; }
    return;
  }
  // 지도 끝 출구를 누르면 그곳으로
  const ex = C.exitAt(self.map, t.x, t.y);
  if (ex) { const p = findPath(t.x + 0.5, t.y + 0.5, 0.1); if (p) { path = p; pending = null; } return; }
  if (blocked(t.x, t.y)) return;
  const p = findPath(t.x + 0.5, t.y + 0.5, 0.1);
  if (p) { path = p; pending = null; }
});

// ---------- 루프 ----------
let lastT = performance.now(), dustT = 0;
function update(dt) {
  let vx = 0, vy = 0;
  if (!typing() && !fishing && !chillScene && !arc && !walkOn) {
    if (keys.has('arrowleft') || keys.has('a')) vx -= 1;
    if (keys.has('arrowright') || keys.has('d')) vx += 1;
    if (keys.has('arrowup') || keys.has('w')) vy -= 1;
    if (keys.has('arrowdown') || keys.has('s')) vy += 1;
  }
  if (!vx && !vy && path.length && !chillScene) {
    const [tx, ty] = path[0];
    const dx = tx - self.x, dy = ty - self.y, d = Math.hypot(dx, dy);
    if (d < 0.08) { self.x = tx; self.y = ty; path.shift(); }
    else { const sp = speed(); vx = dx / d; vy = dy / d; if (d < sp * dt) { vx *= d / (sp * dt); vy *= d / (sp * dt); } }
    if (!path.length && pending) {
      const it = pending; pending = null;
      if (it.kind === 'pond') { if (C.waterAt(self.map, self.x, self.y)) startFishing(); }
      else interact(it);
    }
  }
  const len = Math.hypot(vx, vy);
  if (len > 1) { vx /= len; vy /= len; }
  if (vx || vy) {
    tryMove(vx * speed() * dt, vy * speed() * dt);
    if (vx < -0.1) self.dir = 'l'; else if (vx > 0.1) self.dir = 'r';
  }
  self.moving = !!(vx || vy);
  // 지도 끝 출구에 닿으면 다른 곳으로
  if (self.moving) {
    const ex = C.exitAt(self.map, Math.floor(self.x), Math.floor(self.y));
    if (ex) changeMap(ex);
  }
  stepFollowers(dt);
  updateFishing();
  stepConfetti(dt);
  dustT -= dt;
  if (dustT <= 0) {
    dustT = 0.16;
    const movers = others.filter(o => o.pid !== pid && o.moving && mapOf(o) === self.map);
    if (self.moving) movers.push(self);
    for (const m of movers) particles.push({ x: m.x + (Math.random() - 0.5) * 0.2, y: m.y + 0.32, vx: (Math.random() - 0.5) * 0.4, vy: -0.15, life: 0.45, dust: true });
  }
  if (S) sendMove(!self.moving);

  for (let i = particles.length - 1; i >= 0; i--) {
    const p = particles[i];
    p.x += p.vx * dt; p.y += p.vy * dt; if (!p.dust && !p.ring) p.vy += (p.float ? -0.2 : 1.6) * dt; p.life -= dt;
    if (p.text) p.vy = -0.8;
    if (p.life <= 0) particles.splice(i, 1);
  }
}
let hintAt = 0, heartAt = 0, fireAt = 0;
function frame(t) {
  // 느린 컴퓨터에서도 같은 속도로 움직이도록 잘게 나눠 계산
  let dt = Math.min(0.25, (t - lastT) / 1000);
  lastT = t;
  if (me && S) {
    while (dt > 0) { const s = Math.min(0.05, dt); update(s); dt -= s; }
    // 둘이 붙어 있으면 하트가 퐁퐁
    if (t - heartAt > 650) {
      heartAt = t;
      for (const o of others) {
        if (o.pid === pid || o.name === me.name) continue;
        if (mapOf(o) === self.map && Math.hypot(o.x - self.x, o.y - self.y) <= 1.3)
          particles.push({ x: (o.x + self.x) / 2 + (Math.random() - 0.5) * 0.4, y: Math.min(o.y, self.y) - 0.9, vx: 0, vy: -0.5, life: 1.3, emoji: '💗', float: true });
      }
    }
    // 기념일이면 불꽃놀이
    if (annivNow.length && t - fireAt > 900) {
      fireAt = t;
      burst(2 + Math.random() * 18, 1 + Math.random() * 5, ['🎆', '🎇', '✨', '🎉'][Math.floor(Math.random() * 4)], 3);
    }
    if (arc || walkOn) { /* 오락실·산책 화면이 덮고 있음 */ } else if (chillScene) drawChill(t); else draw(t / 1000);
    if (t - hintAt > 120) {
      hintAt = t;
      const desc = describe(nearest());
      const hint = $('#hint');
      if (hint.textContent !== desc) hint.textContent = desc;
      hint.classList.toggle('show', !!desc);
    }
  }
  requestAnimationFrame(frame);
}

// ---------- 그리기 ----------
let bg = null, bgKey = '';
const mapBgs = {};
// 마을·바닷가·숲 바탕 (한 번만 그려 둠)
function mapBg(id) {
  if (mapBgs[id]) return mapBgs[id];
  const cvs = document.createElement('canvas'); cvs.width = W; cvs.height = H;
  const c = cvs.getContext('2d'), m = C.MAPS[id];
  const tile = (x, y, a, b) => { c.fillStyle = (x + y) % 2 ? a : b; c.fillRect(x * T, y * T, T, T); };
  const tuft = (x, y, col) => { const r = rand(x * 31 + y * 17); if (r < 0.35) { c.fillStyle = col; c.fillRect(x * T + r * 30 + 4, y * T + rand(x + y * 7) * 28 + 6, 3, 6); c.fillRect(x * T + r * 30 + 8, y * T + rand(x + y * 7) * 28 + 8, 3, 4); } };
  const stone = (x, y) => {
    c.fillStyle = (x + y) % 2 ? '#e9e2d6' : '#e2d9cb'; c.fillRect(x * T, y * T, T, T);
    c.strokeStyle = '#cfc4b3'; c.lineWidth = 1; c.strokeRect(x * T + 0.5, y * T + 0.5, T / 2, T / 2); c.strokeRect(x * T + T / 2 + 0.5, y * T + T / 2 + 0.5, T / 2 - 1, T / 2 - 1);
  };
  const pathTile = (x, y, col, dot) => { c.fillStyle = col; rr(c, x * T + 2, y * T + 2, T - 4, T - 4, 9); c.fill(); c.fillStyle = dot; c.beginPath(); c.arc(x * T + 13, y * T + 14, 3, 0, 7); c.arc(x * T + 27, y * T + 26, 2.5, 0, 7); c.fill(); };
  if (id === 'town') {
    for (let y = 0; y < C.ROWS; y++) for (let x = 0; x < C.COLS; x++) { tile(x, y, '#a3db92', '#9ad489'); tuft(x, y, '#86c475'); }
    for (let y = 3; y <= 11; y++) for (let x = 4; x <= 17; x++) stone(x, y);
    for (let x = 0; x <= 4; x++) pathTile(x, 11, '#ecd9b4', '#dcc69c');
    for (let y = 11; y <= 13; y++) pathTile(11, y, '#ecd9b4', '#dcc69c');
    // 광장 둥근 무늬
    c.strokeStyle = 'rgba(180,160,130,.45)'; c.lineWidth = 3; c.beginPath(); c.arc(11 * T, 7 * T, 3.2 * T, 0, 7); c.stroke();
    for (const b of m.buildings) {
      const x = b.x0 * T, y = b.y0 * T, w = (b.x1 - b.x0 + 1) * T, h = (b.y1 - b.y0 + 1) * T;
      c.fillStyle = b.wall; rr(c, x + 4, y + 14, w - 8, h - 14, 6); c.fill();
      c.strokeStyle = shade(b.roof.length === 7 ? b.roof : '#999999', -30); c.lineWidth = 2; c.stroke();
      c.fillStyle = b.roof; rr(c, x, y, w, 26, 8); c.fill();
      for (let i = 0; i < w; i += 16) { c.fillStyle = i / 16 % 2 ? '#fff' : b.roof; c.fillRect(x + i + 2, y + 26, 14, 10); }
      // 창문·문
      c.fillStyle = '#bfe3f5'; rr(c, x + 14, y + 52, 30, 24, 4); c.fill(); rr(c, x + w - 44, y + 52, 30, 24, 4); c.fill();
      c.fillStyle = '#8a5a3a'; rr(c, x + w / 2 - 14, y + h - 40, 28, 40, 4); c.fill();
      c.font = `22px ${EMOJI_FONT}`; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText(b.icon, x + w / 2, y + 44);
      c.fillStyle = '#fff'; c.font = `bold 12px ${UI_FONT}`; c.fillText(b.name, x + w / 2, y + 13);
    }
  } else if (id === 'beach') {
    for (let y = 0; y < C.ROWS; y++) for (let x = 0; x < C.COLS; x++) {
      tile(x, y, '#f6e2b3', '#f2dca9');
      const r = rand(x * 13 + y * 29); if (r < 0.3) { c.fillStyle = '#e8cf95'; c.beginPath(); c.arc(x * T + r * 36 + 2, y * T + rand(x * 3 + y) * 36 + 2, 1.6, 0, 7); c.fill(); }
    }
    // 나무 산책로
    for (let y = 0; y <= 2; y++) { c.fillStyle = '#c99a6b'; c.fillRect(11 * T + 4, y * T, T - 8, T); c.fillStyle = '#a97a4f'; for (let k = 0; k < 4; k++) c.fillRect(11 * T + 4, y * T + k * 10 + 4, T - 8, 2); }
    // 바다
    const sy = m.seaY * T;
    const g = c.createLinearGradient(0, sy, 0, H); g.addColorStop(0, '#7fd0ea'); g.addColorStop(1, '#3a97c9');
    c.fillStyle = g; c.fillRect(0, sy - 6, W, H - sy + 6);
    c.fillStyle = '#e9d39c'; c.fillRect(0, sy - 14, W, 8);
  } else if (id === 'hill') {
    for (let y = 0; y < C.ROWS; y++) for (let x = 0; x < C.COLS; x++) {
      tile(x, y, '#b5e3a0', '#aedb98'); tuft(x, y, '#95cc82');
      const r = rand(x * 41 + y * 23);
      if (r < 0.32) { c.fillStyle = ['#ffd1dc', '#fff3a8', '#e3d1ff', '#ffffff'][Math.floor(r * 12.5) % 4]; c.beginPath(); c.arc(x * T + 8 + r * 70 % 26, y * T + 8 + rand(y * 5 + x) * 24, 2.6, 0, 7); c.fill(); }
    }
    // 구불구불 오솔길
    for (let x = 0; x <= 10; x++) pathTile(x, 7, '#ecd9b4', '#dcc69c');
    for (let y = 5; y <= 7; y++) pathTile(10, y, '#ecd9b4', '#dcc69c');
    for (let x = 11; x <= 17; x++) pathTile(x, 3 + (x > 14 ? 0 : 0), '#ecd9b4', '#dcc69c');
    for (let y = 3; y <= 6; y++) pathTile(11, y, '#ecd9b4', '#dcc69c');
    // 벚꽃 잎 깔림
    for (let i = 0; i < 70; i++) { c.fillStyle = 'rgba(255,183,200,.7)'; c.beginPath(); c.ellipse(rand(i * 7.7) * W, rand(i * 3.3) * H, 3, 1.8, rand(i) * 3, 0, 7); c.fill(); }
  } else if (id === 'forest') {
    for (let y = 0; y < C.ROWS; y++) for (let x = 0; x < C.COLS; x++) { tile(x, y, '#7fbf72', '#78b86b'); tuft(x, y, '#64a659'); }
    for (let y = 7; y <= 13; y++) pathTile(12, y, '#d9c29a', '#c4ab80');
    c.fillStyle = 'rgba(210,190,140,.55)'; c.beginPath(); c.ellipse(11.5 * T, 5.6 * T, 3.6 * T, 2.4 * T, 0, 0, 7); c.fill();
  }
  // 출구 팻말
  for (const e of m.exits) drawExitSign(c, e);
  return (mapBgs[id] = cvs);
}
function drawExitSign(c, e) {
  const to = C.MAPS[e.to], cx = e.x * T + T / 2, cy = e.y * T + T / 2;
  const label = `${e.arrow} ${to.icon} ${to.name}`;
  c.font = `bold 11px ${UI_FONT}`;
  const w = c.measureText(label).width + 22;
  let bx = cx - w / 2, by = cy - 11;
  if (e.x === 0) bx = 2; else if (e.x === C.COLS - 1) bx = W - w - 2;
  if (e.y === 0) by = 4; else if (e.y === C.ROWS - 1) by = H - 26;
  c.fillStyle = 'rgba(255,248,236,.92)'; rr(c, bx, by, w, 22, 11); c.fill();
  c.strokeStyle = '#d8bfa0'; c.lineWidth = 1; c.stroke();
  c.fillStyle = '#7a5a40'; c.textAlign = 'center'; c.textBaseline = 'middle';
  c.font = `bold 11px ${UI_FONT}, ${EMOJI_FONT}`; c.fillText(label, bx + w / 2, by + 11.5);
}
function shade(hex, amt) {
  const n = parseInt(hex.slice(1), 16);
  const f = c => Math.max(0, Math.min(255, Math.round(c + amt)));
  return `rgb(${f(n >> 16)},${f((n >> 8) & 255)},${f(n & 255)})`;
}
function rr(c, x, y, w, h, r) {
  c.beginPath(); c.moveTo(x + r, y); c.arcTo(x + w, y, x + w, y + h, r); c.arcTo(x + w, y + h, x, y + h, r);
  c.arcTo(x, y + h, x, y, r); c.arcTo(x, y, x + w, y, r); c.closePath();
}
function buildBg() {
  const wall = C.WALL_COLORS[S.wall] || C.WALL_COLORS[0], floor = C.FLOOR_COLORS[S.floor] || C.FLOOR_COLORS[0];
  const key = wall + floor + plotsOpen();
  if (key === bgKey) return;
  bgKey = key;
  bg = document.createElement('canvas'); bg.width = W; bg.height = H;
  const c = bg.getContext('2d');
  // 잔디
  for (let y = 0; y < C.ROWS; y++) for (let x = 0; x < C.COLS; x++) {
    c.fillStyle = (x + y) % 2 ? '#a3db92' : '#9ad489';
    c.fillRect(x * T, y * T, T, T);
    const r = rand(x * 31 + y * 17);
    if (r < 0.35) { c.fillStyle = '#86c475'; c.fillRect(x * T + r * 30 + 4, y * T + rand(x + y * 7) * 28 + 6, 3, 6); c.fillRect(x * T + r * 30 + 8, y * T + rand(x + y * 7) * 28 + 8, 3, 4); }
  }
  // 오솔길
  for (let y = 0; y < C.ROWS; y++) for (let x = 0; x < C.COLS; x++) {
    if (!C.isPath(x, y) || C.isWall(x, y) || (x === C.DOOR.x && y === C.DOOR.y)) continue;
    c.fillStyle = '#ecd9b4'; rr(c, x * T + 2, y * T + 2, T - 4, T - 4, 9); c.fill();
    c.fillStyle = '#dcc69c'; c.beginPath(); c.arc(x * T + 13, y * T + 14, 3, 0, 7); c.arc(x * T + 27, y * T + 26, 2.5, 0, 7); c.fill();
  }
  // 연못
  c.fillStyle = '#7cc4e8';
  c.beginPath(); c.ellipse(3.2 * T, 12 * T, 1.9 * T, 1.15 * T, 0, 0, 7); c.fill();
  c.fillStyle = '#a8dcf4'; c.beginPath(); c.ellipse(2.7 * T, 11.6 * T, 0.7 * T, 0.25 * T, -0.2, 0, 7); c.fill();
  c.font = `14px ${EMOJI_FONT}`; c.textAlign = 'center'; c.textBaseline = 'middle';
  c.fillText('🪷', 4.1 * T, 11.7 * T); c.fillText('🪷', 2.1 * T, 12.5 * T);
  // 밭 둘레 울타리 느낌
  c.strokeStyle = '#c9a77a'; c.lineWidth = 3; c.setLineDash([10, 6]);
  const open = C.PLOTS.slice(0, plotsOpen());
  const fx1 = Math.max(...open.map(q => q[0])) + 1.7, fy1 = Math.max(...open.map(q => q[1])) + 1.7;
  rr(c, 13.3 * T, 1.3 * T, (fx1 - 13.3) * T, (fy1 - 1.3) * T, 14); c.stroke(); c.setLineDash([]);
  // 집 바닥
  const h = C.HOUSE;
  for (let y = h.y0 + 1; y < h.y1; y++) for (let x = h.x0 + 1; x < h.x1; x++) {
    c.fillStyle = (x + y) % 2 ? floor : shade(floor, -6);
    c.fillRect(x * T, y * T, T, T);
    c.fillStyle = shade(floor, -18);
    c.fillRect(x * T, y * T + T / 2, T, 1);
    c.fillRect(x * T + ((y % 2) ? 12 : 28), y * T, 1, T / 2);
    c.fillRect(x * T + ((y % 2) ? 30 : 8), y * T + T / 2, 1, T / 2);
  }
  // 문턱 + 매트
  c.fillStyle = floor; c.fillRect(C.DOOR.x * T, C.DOOR.y * T, T, T);
  c.fillStyle = '#c96f7d'; rr(c, C.DOOR.x * T + 5, C.DOOR.y * T + 10, T - 10, T - 20, 5); c.fill();
  // 벽
  for (let y = h.y0; y <= h.y1; y++) for (let x = h.x0; x <= h.x1; x++) {
    if (!C.isWall(x, y)) continue;
    if (y === h.y0) {
      c.fillStyle = wall; c.fillRect(x * T, y * T, T, T);
      c.fillStyle = shade(wall, -10);
      for (let i = 4; i < T; i += 10) c.fillRect(x * T + i, y * T, 2, T - 12);
      c.fillStyle = shade(wall, -40); c.fillRect(x * T, y * T + T - 10, T, 10);
      c.fillStyle = shade(wall, -60); c.fillRect(x * T, y * T, T, 4);
    } else {
      c.fillStyle = shade(wall, -55); c.fillRect(x * T, y * T, T, T);
      c.fillStyle = shade(wall, -30); c.fillRect(x * T + 3, y * T + 3, T - 6, T - 6);
    }
  }
  for (const e of C.MAPS.home.exits) drawExitSign(c, e);
}
// 이모지는 글자로 매번 그리면 아주 느려서(특히 돌리거나 많을 때) 한 번 그림으로 만들어 두고 재사용
const emojiCache = new Map();
function emojiSprite(ch, size) {
  const s = Math.max(4, Math.round(size)), key = ch + '|' + s;
  let sp = emojiCache.get(key);
  if (sp) return sp;
  if (emojiCache.size > 800) emojiCache.clear();
  const k = 2;   // 화면이 커져도 또렷하게 2배로
  const m = document.createElement('canvas').getContext('2d');
  m.font = `${s}px ${EMOJI_FONT}`;
  const w = Math.ceil(Math.max(s, m.measureText(ch).width) + s * 0.4), h = Math.ceil(s * 1.5);
  const c = document.createElement('canvas'); c.width = w * k; c.height = h * k;
  const g = c.getContext('2d'); g.scale(k, k);
  g.font = `${s}px ${EMOJI_FONT}`; g.textAlign = 'center'; g.textBaseline = 'middle';
  g.fillText(ch, w / 2, h / 2);
  sp = { c, w, h, s };
  emojiCache.set(key, sp);
  return sp;
}
function emojiOn(c, ch, x, y, size, alpha = 1) {
  const sp = emojiSprite(ch, size), f = size / sp.s;
  c.globalAlpha = alpha;
  c.drawImage(sp.c, x - sp.w * f / 2, y - sp.h * f / 2, sp.w * f, sp.h * f);
  c.globalAlpha = 1;
  c.textAlign = 'center'; c.textBaseline = 'middle';
}
function emoji(ch, x, y, size, alpha = 1) { emojiOn(ctx, ch, x, y, size, alpha); }
function drawRug(it, x, y, alpha = 1) {
  ctx.globalAlpha = alpha;
  ctx.fillStyle = it.color; rr(ctx, x * T + 2, y * T + 2, T - 4, T - 4, 8); ctx.fill();
  ctx.strokeStyle = 'rgba(255,255,255,.7)'; ctx.lineWidth = 2; ctx.setLineDash([4, 3]);
  rr(ctx, x * T + 6, y * T + 6, T - 12, T - 12, 5); ctx.stroke(); ctx.setLineDash([]);
  if (it.heart) { ctx.fillStyle = 'rgba(255,255,255,.85)'; ctx.font = `16px ${UI_FONT}`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText('♥', x * T + T / 2, y * T + T / 2 + 1); }
  ctx.globalAlpha = 1;
}
function drawItem(o, alpha = 1) {
  const it = C.ITEMS[o.kind];
  if (!it) return;
  if (it.layer === 'rug') return drawRug(it, o.x, o.y, alpha);
  const sc = it.scale || 1;
  if (it.layer === 'wall') { emoji(it.icon, o.x * T + T / 2, o.y * T + T / 2 - 4, 24, alpha); return; }
  ctx.globalAlpha = 0.18 * alpha; ctx.fillStyle = '#000';
  ctx.beginPath(); ctx.ellipse(o.x * T + T / 2, o.y * T + T - 6, 13 * sc, 4 * sc, 0, 0, 7); ctx.fill();
  ctx.globalAlpha = 1;
  let pop = 1;
  if (o.id) {
    if (!itemSeen.has(o.id)) itemSeen.set(o.id, performance.now());
    const k = (performance.now() - itemSeen.get(o.id)) / 380;
    if (k < 1) pop = 1 + 2.2 * Math.pow(k - 1, 3) + 1.2 * Math.pow(k - 1, 2);   // 살짝 튕기며 커짐
  }
  const size = 28 * sc * pop;
  emoji(it.icon, o.x * T + T / 2, o.y * T + T - 6 - size / 2 + 2, size, alpha);
}
const plotSeen = {}, plotPop = {}, itemSeen = new Map();
function drawPlot(i, t) {
  const [x, y] = C.PLOTS[i], pl = S.plots[i], px = x * T, py = y * T;
  const wet = pl && pl.wetUntil > now();
  ctx.fillStyle = wet ? '#6e4a32' : '#9c7250';
  rr(ctx, px + 3, py + 3, T - 6, T - 6, 8); ctx.fill();
  ctx.fillStyle = wet ? '#5c3c27' : '#875f40';
  for (let k = 0; k < 3; k++) ctx.fillRect(px + 8, py + 10 + k * 9, T - 16, 2);
  if (!pl || !C.SEEDS[pl.seed]) return;
  const st = C.plotStage(pl), s = C.SEEDS[pl.seed];
  const bob = st === 3 ? Math.sin(t * 4 + i) * 2 : 0;
  const pk = (pl.seed + ':' + st);
  if (plotSeen[i] !== pk) { if (plotSeen[i] !== undefined) plotPop[i] = t; plotSeen[i] = pk; }
  const pp = plotPop[i] != null ? (t - plotPop[i]) / 0.5 : 1;
  const popS = pp < 1 ? 1 + Math.sin(pp * Math.PI) * 0.45 : 1;
  ctx.save(); ctx.translate(px + T / 2, py + T / 2); ctx.scale(popS, popS); ctx.translate(-px - T / 2, -py - T / 2);
  if (st === 0) emoji('🌰', px + T / 2, py + T / 2 + 4, 14);
  else if (st === 1) emoji('🌱', px + T / 2, py + T / 2, 20);
  else if (st === 2) emoji('🌿', px + T / 2, py + T / 2 - 2, 26);
  else {
    emoji(s.icon, px + T / 2, py + T / 2 - 3 + bob, 28);
    if (Math.sin(t * 3 + i * 2) > 0.6) emoji('✨', px + T - 6, py + 6, 12);
  }
  ctx.restore();
  if (st < 3) {
    ctx.fillStyle = 'rgba(255,255,255,.75)'; rr(ctx, px + 5, py + T - 7, T - 10, 4, 2); ctx.fill();
    ctx.fillStyle = C.isCoop(pl, now()) ? '#ff7fa0' : '#5cc06c';
    rr(ctx, px + 5, py + T - 7, (T - 10) * Math.min(1, pl.growth / s.grow), 4, 2); ctx.fill();
    if (wet) emoji('💧', px + 7, py + 7, 10);
    if (C.isCoop(pl, now())) emoji('💕', px + T - 7, py + 7, 11);
  }
}
function drawTree(t) {
  const lv = C.treeLevel(S.days.length), cx = C.TREE.x * T + T / 2, by = C.TREE.y * T + T - 2;
  const sway = Math.sin(t * 1.2) * 0.04;
  ctx.globalAlpha = 0.2; ctx.fillStyle = '#000';
  ctx.beginPath(); ctx.ellipse(cx, by - 4, 10 + lv * 6, 4 + lv, 0, 0, 7); ctx.fill(); ctx.globalAlpha = 1;
  const icons = ['🌱', '🌿', '🌳', '🌳', '🌳', '🌳'], sizes = [22, 30, 44, 60, 72, 80];
  ctx.save(); ctx.translate(cx, by); ctx.rotate(sway);
  emoji(icons[lv], 0, -sizes[lv] / 2 + 4, sizes[lv]);
  if (lv >= 4) for (let k = 0; k < 5; k++) emoji('🍎', Math.cos(k * 1.3) * 20, -48 + Math.sin(k * 2.1) * 14, 12);
  if (lv >= 5) for (let k = 0; k < 6; k++) emoji('🌸', Math.cos(k * 1.7 + 1) * 24, -56 + Math.sin(k * 1.1) * 16, 12);
  // 겨울: 반짝이 전구
  if (C.season(todayKey()) === 'winter' && lv >= 2) {
    const cols = ['#ff5a5a', '#ffd25a', '#5ad1ff', '#8cff6a'], hgt = sizes[lv];
    for (let k = 0; k < 9; k++) {
      const a = k / 9, on = Math.sin(t * 3 + k * 1.7) > -0.2;
      ctx.fillStyle = on ? cols[k % 4] : 'rgba(255,255,255,.3)';
      ctx.beginPath(); ctx.arc(Math.sin(a * 12) * hgt * 0.28, -hgt * 0.25 - a * hgt * 0.55, 2.4, 0, 7); ctx.fill();
    }
    emoji('⭐', 0, -hgt - 2, 14);
  }
  ctx.restore();
  if (santaReady()) emoji('🎁', cx + 18, by - 8 + Math.sin(t * 3) * 1.5, 18);
  if (appleReady()) emoji('🧺', cx - 20, by - 8, 16);
  // 팻말
  ctx.fillStyle = '#fff8ee'; rr(ctx, cx - 34, by + 2, 68, 18, 6); ctx.fill();
  ctx.strokeStyle = '#d8bfa0'; ctx.lineWidth = 1; ctx.stroke();
  ctx.fillStyle = '#7a5a40'; ctx.font = `bold 11px ${UI_FONT}`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  ctx.fillText(`💕 ${S.days.length}일`, cx, by + 11);
}
function drawMailbox(t) {
  const x = C.MAILBOX.x * T + T / 2, y = C.MAILBOX.y * T + T / 2;
  emoji('📮', x, y - 2, 28);
  const n = unreadLetters();
  if (n > 0) {
    ctx.fillStyle = '#e33'; ctx.beginPath(); ctx.arc(x + 12, y - 14 + Math.sin(t * 5) * 2, 7, 0, 7); ctx.fill();
    ctx.fillStyle = '#fff'; ctx.font = `bold 10px ${UI_FONT}`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    ctx.fillText(String(n), x + 12, y - 14 + Math.sin(t * 5) * 2);
  }
}
function drawRod(p, t, f) {
  // 낚싯대 + 줄 + 찌
  const x = p.x * T, y = p.y * T, dir = p.dir === 'l' ? -1 : 1;
  const tipX = x + dir * 22, tipY = y - 30;
  ctx.strokeStyle = '#8a5a3a'; ctx.lineWidth = 2.5;
  ctx.beginPath(); ctx.moveTo(x + dir * 6, y - 2); ctx.lineTo(tipX, tipY); ctx.stroke();
  const spot = f ? { x: f.bx, y: f.by } : C.waterSpot(mapOf(p), p.x, p.y);
  const biting = f && f.phase === 'bite';
  const bob = biting ? Math.sin(t * 40) * 3 + 3 : Math.sin(t * 3) * 1.5;
  const bx = spot.x * T, by = spot.y * T + bob;
  ctx.strokeStyle = 'rgba(255,255,255,.8)'; ctx.lineWidth = 1;
  ctx.beginPath(); ctx.moveTo(tipX, tipY); ctx.quadraticCurveTo((tipX + bx) / 2, Math.max(tipY, by) + 10, bx, by); ctx.stroke();
  ctx.fillStyle = '#ff5a5a'; ctx.beginPath(); ctx.arc(bx, by, 4, Math.PI, 0); ctx.fill();
  ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(bx, by, 4, 0, Math.PI); ctx.fill();
  if (biting) {
    ctx.strokeStyle = 'rgba(255,255,255,.7)';
    ctx.beginPath(); ctx.arc(bx, by + 2, 8 + (t * 20 % 6), 0, 7); ctx.stroke();
    emoji('❗', x, y - 58, 24);
  }
}
function drawReel(f) {
  const x = self.x * T, y = self.y * T - 64;
  const w = 150, h = 16, bx = Math.max(6, Math.min(W - w - 6, x - w / 2));
  ctx.fillStyle = 'rgba(255,255,255,.95)'; rr(ctx, bx - 6, y - 6, w + 12, h + 12, 10); ctx.fill();
  ctx.fillStyle = '#e9ddd6'; rr(ctx, bx, y, w, h, 6); ctx.fill();
  ctx.fillStyle = '#7ad48a'; ctx.fillRect(bx + (f.center - f.zone / 2) * w, y, f.zone * w, h);
  ctx.fillStyle = '#4a3b36'; ctx.fillRect(bx + f.pos * w - 2, y - 4, 4, h + 8);
}
function drawCharacter(p, t, isMe) {
  const ja = p.emoteAt ? now() - p.emoteAt : 1e9;
  const x = p.x * T, y = p.y * T - (ja < 520 ? Math.sin(ja / 520 * Math.PI) * 12 : 0);
  const walk = p.moving ? Math.sin(t * 14) : 0;
  const bob = Math.abs(walk) * 3;
  const face = p.dir === 'l' ? -1 : 1;
  ctx.globalAlpha = 0.2; ctx.fillStyle = '#000';
  ctx.beginPath(); ctx.ellipse(x, y + 12, 12, 4, 0, 0, 7); ctx.fill(); ctx.globalAlpha = 1;
  // 발
  ctx.fillStyle = shade(p.color, -60);
  ctx.beginPath(); ctx.ellipse(x - 5, y + 11 + walk * 1.5, 4, 3, 0, 0, 7); ctx.ellipse(x + 5, y + 11 - walk * 1.5, 4, 3, 0, 0, 7); ctx.fill();
  // 몸
  ctx.fillStyle = p.color; rr(ctx, x - 11, y - 6 - bob, 22, 18, 9); ctx.fill();
  ctx.fillStyle = shade(p.color, 40); rr(ctx, x - 7, y - 3 - bob, 14, 5, 3); ctx.fill();
  // 머리
  const hy = y - 15 - bob;
  ctx.fillStyle = '#ffe3cc'; ctx.beginPath(); ctx.arc(x, hy, 11, 0, 7); ctx.fill();
  ctx.fillStyle = shade(p.color, -70);
  ctx.beginPath(); ctx.arc(x, hy - 3, 11, Math.PI, 0); ctx.fill();
  ctx.fillStyle = '#3b2b25';
  const blink = (Math.floor(t * 10 + x) % 37) === 0;
  if (blink) { ctx.fillRect(x - 5 + face * 2, hy + 1, 4, 1.5); ctx.fillRect(x + 1 + face * 2, hy + 1, 4, 1.5); }
  else { ctx.beginPath(); ctx.arc(x - 3.5 + face * 2, hy + 1.5, 1.8, 0, 7); ctx.arc(x + 3.5 + face * 2, hy + 1.5, 1.8, 0, 7); ctx.fill(); }
  ctx.fillStyle = 'rgba(255,130,150,.45)';
  ctx.beginPath(); ctx.arc(x - 7 + face * 2, hy + 5, 2.4, 0, 7); ctx.arc(x + 7 + face * 2, hy + 5, 2.4, 0, 7); ctx.fill();
  if (p.acc) emoji(p.acc, x + 6, hy - 10, 14);
  // 이름표
  ctx.font = `bold 11px ${UI_FONT}`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  const nw = ctx.measureText(p.name).width + 12;
  ctx.fillStyle = isMe ? 'rgba(255,255,255,.95)' : 'rgba(255,255,255,.8)';
  rr(ctx, x - nw / 2, y + 16, nw, 15, 7); ctx.fill();
  ctx.fillStyle = shade(p.color, -50); ctx.fillText(p.name, x, y + 24);
  // 말풍선 / 감정표현
  const n = now();
  if (p.say && n - p.sayAt < 6000) speech(x, hy - 18, p.say);
  else if (p.emote && n - p.emoteAt < 3000) {
    const k = (n - p.emoteAt) / 3000;
    ctx.fillStyle = 'rgba(255,255,255,.95)';
    ctx.beginPath(); ctx.arc(x, hy - 28 - k * 4, 14, 0, 7); ctx.fill();
    emoji(p.emote, x, hy - 28 - k * 4, 17, k > 0.8 ? (1 - k) * 5 : 1);
  }
}
function speech(x, y, text) {
  ctx.font = `13px ${UI_FONT}`;
  const lines = [];
  let cur = '';
  for (const ch of text) {
    if (ctx.measureText(cur + ch).width > 150) { lines.push(cur); cur = ch; } else cur += ch;
  }
  if (cur) lines.push(cur);
  const w = Math.max(...lines.map(l => ctx.measureText(l).width)) + 16, h = lines.length * 16 + 10;
  const bx = ctx.canvas === cv ? Math.max(4, Math.min(W - w - 4, x - w / 2)) : x - w / 2, by = y - h;
  ctx.fillStyle = 'rgba(255,255,255,.97)'; ctx.strokeStyle = '#e8d6cc'; ctx.lineWidth = 1;
  rr(ctx, bx, by, w, h, 10); ctx.fill(); ctx.stroke();
  ctx.beginPath(); ctx.moveTo(x - 5, by + h); ctx.lineTo(x, by + h + 6); ctx.lineTo(x + 5, by + h); ctx.fill();
  ctx.fillStyle = '#4a3b36'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  lines.forEach((l, i) => ctx.fillText(l, bx + w / 2, by + 13 + i * 16));
}
function darkness() {
  const d = new Date(now()), h = d.getHours() + d.getMinutes() / 60;
  let a;
  if (h >= 7 && h < 17) a = 0;
  else if (h >= 17 && h < 20) a = (h - 17) / 3 * 0.5;
  else if (h >= 5 && h < 7) a = (7 - h) / 2 * 0.5;
  else a = 0.5;
  const w = C.weather(todayKey());
  if (w === 'rain') a += 0.12; else if (w === 'cloudy') a += 0.06;
  if (self.map === 'forest') a += 0.1;  // 숲 그늘
  return Math.min(0.62, a);
}
// 지금 지도의 불빛 [x, y, 세기]
function lights() {
  if (self.map === 'home') return S.items.filter(o => C.ITEMS[o.kind] && C.ITEMS[o.kind].light).map(o => [o.x * T + T / 2, o.y * T + T / 2, C.ITEMS[o.kind].light]);
  return C.MAPS[self.map].props.filter(p => p.light).map(p => [p.x * T + (p.w || 1) * T / 2, p.y * T + (p.h || 1) * T / 2, p.light]);
}
const fireflies = Array.from({ length: 22 }, (_, i) => ({ x: rand(i * 3.3) * W, y: rand(i * 7.1) * H, p: rand(i * 1.9) * 6 }));
let lightCv = null;
function drawNight(people) {
  const a = darkness();
  if (a <= 0) return;
  if (!lightCv) { lightCv = document.createElement('canvas'); lightCv.width = W; lightCv.height = H; }
  const l = lightCv.getContext('2d');
  l.globalCompositeOperation = 'source-over';
  l.clearRect(0, 0, W, H);
  l.fillStyle = `rgba(22,26,70,${a})`; l.fillRect(0, 0, W, H);
  l.globalCompositeOperation = 'destination-out';
  const glow = (x, y, r, s) => {
    const g = l.createRadialGradient(x, y, 0, x, y, r);
    g.addColorStop(0, `rgba(0,0,0,${s})`); g.addColorStop(1, 'rgba(0,0,0,0)');
    l.fillStyle = g; l.beginPath(); l.arc(x, y, r, 0, 7); l.fill();
  };
  const ls = lights();
  for (const [x, y, s] of ls) glow(x, y, 110 * s, 0.95);
  for (const p of people) glow(p.x * T, p.y * T, 55, 0.5);
  ctx.drawImage(lightCv, 0, 0);
  // 불빛 색
  ctx.globalCompositeOperation = 'lighter';
  for (const [x, y, s] of ls) {
    const r = 70 * s;
    const g = ctx.createRadialGradient(x, y, 0, x, y, r);
    g.addColorStop(0, `rgba(255,190,90,${Math.min(0.3, 0.5 * a)})`); g.addColorStop(1, 'rgba(255,190,90,0)');
    ctx.fillStyle = g; ctx.beginPath(); ctx.arc(x, y, r, 0, 7); ctx.fill();
  }
  // 숲 반딧불이
  if (self.map === 'forest' && a > 0.25) {
    const tt = performance.now() / 1000;
    for (const f of fireflies) {
      const x = (f.x + Math.sin(tt * 0.4 + f.p) * 40) % W, y = (f.y + Math.cos(tt * 0.3 + f.p) * 30) % H;
      const s = (Math.sin(tt * 2 + f.p) + 1) / 2;
      ctx.fillStyle = `rgba(220,255,120,${0.25 + s * 0.6})`; ctx.beginPath(); ctx.arc(x, y, 2 + s * 1.5, 0, 7); ctx.fill();
    }
  }
  ctx.globalCompositeOperation = 'source-over';
}
function drawBanner() {
  if (!banner) return;
  const k = (performance.now() - banner.at) / 1800;
  if (k >= 1) { banner = null; return; }
  const a = k < 0.15 ? k / 0.15 : k > 0.75 ? (1 - k) / 0.25 : 1;
  ctx.globalAlpha = a;
  ctx.font = `bold 26px ${UI_FONT}, ${EMOJI_FONT}`;
  const w = ctx.measureText(banner.text).width + 50;
  ctx.fillStyle = 'rgba(255,250,245,.92)'; rr(ctx, W / 2 - w / 2, 40, w, 50, 25); ctx.fill();
  ctx.fillStyle = '#7a5a50'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  ctx.fillText(banner.text, W / 2, 66);
  ctx.globalAlpha = 1;
}
const petals = Array.from({ length: 40 }, (_, i) => ({ x: rand(i * 5.3) * W, y: rand(i * 9.1) * H, s: 20 + rand(i * 2.2) * 30, w: rand(i * 4.4) * 6, r: rand(i) * 6 }));
let shoot = null, shootNext = 0;
function drawWeather(dt) {
  const w = C.weather(todayKey());
  // 꽃 언덕: 벚꽃잎이 살랑살랑
  if (self.map === 'hill' && w !== 'rain') {
    for (const f of petals) {
      f.y += f.s * dt; f.w += dt * 1.3; f.r += dt * 2; f.x += Math.sin(f.w) * 18 * dt + 10 * dt;
      if (f.y > H) { f.y = -6; f.x = Math.random() * W; }
      if (f.x > W) f.x = 0;
      ctx.save(); ctx.translate(f.x, f.y); ctx.rotate(f.r); ctx.fillStyle = 'rgba(255,183,205,.85)';
      ctx.beginPath(); ctx.ellipse(0, 0, 4, 2.4, 0, 0, 7); ctx.fill(); ctx.restore();
    }
  }
  // 밤하늘 별똥별 (가끔)
  const tt = performance.now();
  if (darkness() > 0.35 && w !== 'rain' && w !== 'snow') {
    if (!shoot && tt > shootNext) { shoot = { x: Math.random() * W * 0.7 + W * 0.2, y: Math.random() * H * 0.25, at: tt }; shootNext = tt + 7000 + Math.random() * 12000; }
    if (shoot) {
      const k = (tt - shoot.at) / 900;
      if (k >= 1) shoot = null;
      else {
        const x = shoot.x - k * 260, y = shoot.y + k * 120;
        const g = ctx.createLinearGradient(x, y, x + 70, y - 32); g.addColorStop(0, `rgba(255,255,230,${1 - k})`); g.addColorStop(1, 'rgba(255,255,230,0)');
        ctx.strokeStyle = g; ctx.lineWidth = 2.4; ctx.beginPath(); ctx.moveTo(x, y); ctx.lineTo(x + 70, y - 32); ctx.stroke();
      }
    }
  }
  if (w === 'snow') {
    ctx.fillStyle = 'rgba(255,255,255,.85)';
    ctx.beginPath();
    for (const f of snow) {
      f.y += f.s * dt; f.w += dt;
      if (f.y > H) { f.y = -4; f.x = Math.random() * W; }
      const x = f.x + Math.sin(f.w) * 6;
      ctx.moveTo(x + f.r, f.y); ctx.arc(x, f.y, f.r, 0, 7);
    }
    ctx.fill();
  } else if (w === 'rain') {
    ctx.strokeStyle = 'rgba(200,225,255,.55)'; ctx.lineWidth = 1.2;
    ctx.beginPath();
    for (const d of rain) {
      d.y += d.s * dt; d.x -= d.s * dt * 0.15;
      if (d.y > H) { d.y = -10; d.x = Math.random() * (W + 60); }
      ctx.moveTo(d.x, d.y); ctx.lineTo(d.x + 2, d.y - 10);
    }
    ctx.stroke();
  }
}

function drawPet(pet, v, t) {
  const info = C.PETS[pet.kind];
  const n = now();
  const playing = pet.playAt && n - pet.playAt < 2500;
  const tk = pet.trickAt ? (n - pet.trickAt) / 4000 : 9;
  let hop = playing ? Math.abs(Math.sin(t * 9)) * 14 : v.moving ? Math.abs(Math.sin(t * 10 + pet.id)) * 4 : 0;
  let spin = 0, stand = 0;
  if (tk < 1) {
    const tr = pet.trick || '';
    if (tr.includes('돌기')) spin = tk * Math.PI * 6;
    else if (tr.includes('점프')) hop = Math.abs(Math.sin(tk * Math.PI * 4)) * 26;
    else if (tr.includes('구르기')) { spin = tk * Math.PI * 4; hop = 4; }
    else if (tr.includes('서기')) stand = -0.5;
    else hop = Math.abs(Math.sin(tk * Math.PI * 6)) * 10;
  }
  const x = v.x * T, y = v.y * T;
  ctx.globalAlpha = 0.18; ctx.fillStyle = '#000'; ctx.beginPath(); ctx.ellipse(x, y + 10, 9, 3, 0, 0, 7); ctx.fill(); ctx.globalAlpha = 1;
  ctx.save(); ctx.translate(x, y - hop); if (v.dir === 'r') ctx.scale(-1, 1);
  if (v.sleep) ctx.rotate(-0.25);
  if (spin) ctx.rotate(spin); if (stand) ctx.rotate(stand);
  emoji(info.icon, 0, 0, 24); ctx.restore();
  if (pet.acc) emoji(pet.acc, x + (v.dir === 'r' ? 6 : -6), y - 14 - hop, 12);
  if (tk < 1) { for (let k = 0; k < 3; k++) emoji('⭐', x + Math.cos(t * 4 + k * 2.1) * 18, y - 18 + Math.sin(t * 4 + k * 2.1) * 10, 10, 1 - tk); emoji('👏', x, y - 34 - tk * 10, 14, 1 - tk); }
  if (v.sleep) emoji('💤', x + 12, y - 16 - Math.sin(t * 2) * 3, 12);
  else if (playing) emoji(['🎾', '🧶', '🪀', '🥏'][pet.id % 4], x + Math.sin(t * 6) * 18, y - 26 - Math.abs(Math.cos(t * 6)) * 12, 14);
  else if (pet.happyAt && n - pet.happyAt < 2500) emoji('💕', x, y - 24 - (n - pet.happyAt) / 200, 13);
  else if (S.petFed[pet.id] !== todayKey() && Math.sin(t * 1.3 + pet.id) > 0.7) {
    ctx.fillStyle = 'rgba(255,255,255,.92)'; ctx.beginPath(); ctx.arc(x + 12, y - 22, 10, 0, 7); ctx.fill();
    emoji('🍚', x + 12, y - 22, 11);
  }
  // 이름
  if (pet.name) {
    ctx.font = `bold 10px ${UI_FONT}`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    const w = ctx.measureText(pet.name).width + 10;
    ctx.fillStyle = 'rgba(255,255,255,.75)'; rr(ctx, x - w / 2, y + 13, w, 13, 6); ctx.fill();
    ctx.fillStyle = '#7a5a40'; ctx.fillText(pet.name, x, y + 20);
  }
}
function drawDesk() {
  const x = C.DESK.x * T + T / 2, y = C.DESK.y * T + T / 2;
  ctx.fillStyle = '#b07a4f'; rr(ctx, x - 17, y - 6, 34, 18, 4); ctx.fill();
  ctx.fillStyle = '#8a5a3a'; ctx.fillRect(x - 15, y + 12, 4, 6); ctx.fillRect(x + 11, y + 12, 4, 6);
  emoji('📔', x - 4, y - 8, 20); emoji('🖊️', x + 10, y - 6, 12);
  const mine = S.diaryDay && S.diaryDay.date === todayKey() && S.diaryDay.by[me.name];
  if (!mine) emoji('✨', x + 14, y - 18 + Math.sin(performance.now() / 300) * 2, 11);
}
function drawSwing(p, t) {
  const x0 = p.x * T + 4, x1 = (p.x + p.w) * T - 4, top = p.y * T - 34, base = (p.y + 1) * T - 4;
  ctx.strokeStyle = '#8a5a3a'; ctx.lineWidth = 5; ctx.lineCap = 'round';
  ctx.beginPath(); ctx.moveTo(x0 - 6, base); ctx.lineTo(x0, top); ctx.lineTo(x1, top); ctx.lineTo(x1 + 6, base); ctx.stroke();
  ctx.beginPath(); ctx.moveTo(x0 + 6, base); ctx.lineTo(x0, top); ctx.moveTo(x1 - 6, base); ctx.lineTo(x1, top); ctx.stroke();
  emoji('🌸', x0 + 4, top - 2, 14); emoji('🌸', x1 - 4, top - 2, 14);
  const k = (now() - (S.swingAt || 0)) / 7000;
  const ang = k < 1 ? Math.sin(t * 3.2) * 0.55 * (1 - k) : Math.sin(t * 0.9) * 0.04;
  const cx = (x0 + x1) / 2, len = base - top - 14;
  ctx.save(); ctx.translate(cx, top); ctx.rotate(ang);
  ctx.strokeStyle = '#c9a77a'; ctx.lineWidth = 2;
  ctx.beginPath(); ctx.moveTo(-18, 0); ctx.lineTo(-18, len); ctx.moveTo(18, 0); ctx.lineTo(18, len); ctx.stroke();
  ctx.fillStyle = '#d98b5f'; rr(ctx, -24, len - 2, 48, 7, 3); ctx.fill();
  if (k < 1) { emoji('💗', 0, len - 16, 14, 1 - k); }
  ctx.restore(); ctx.lineCap = 'butt';
}
function drawMat(p) {
  const x = p.x * T + 4, y = p.y * T + 8, w = p.w * T - 8, h = T - 12;
  ctx.save(); ctx.beginPath(); rr(ctx, x, y, w, h, 6); ctx.clip();
  for (let i = 0; i < 8; i++) for (let j = 0; j < 3; j++) { ctx.fillStyle = (i + j) % 2 ? '#fff' : '#ef6f7c'; ctx.fillRect(x + i * w / 8, y + j * h / 3, w / 8 + 1, h / 3 + 1); }
  ctx.restore();
  emoji('🧺', x + 14, y + 4, 20); emoji('🍓', x + w - 18, y + 10, 14); emoji('🥪', x + w / 2, y + 12, 14);
}
function drawProp(p, t) {
  if (p.swing) return drawSwing(p, t);
  if (p.mat) return drawMat(p);
  if (!p.size) return;
  const cx = p.x * T + (p.w || 1) * T / 2, by = p.y * T + (p.h || 1) * T - 4;
  if (p.block) { ctx.globalAlpha = 0.16; ctx.fillStyle = '#000'; ctx.beginPath(); ctx.ellipse(cx, by - 2, p.size * 0.38, p.size * 0.12, 0, 0, 7); ctx.fill(); ctx.globalAlpha = 1; }
  const sway = p.tree ? Math.sin(t * 1.1 + p.x) * 0.03 : 0;
  ctx.save(); ctx.translate(cx, by); ctx.rotate(sway);
  emoji(p.icon, 0, -p.size / 2 + 4, p.size);
  ctx.restore();
  if (p.kind === 'wish') for (let k = 0; k < 3; k++) emoji('💧', cx + Math.sin(t * 2 + k * 2) * 22, by - 50 - Math.abs(Math.sin(t * 3 + k)) * 14, 10, 0.8);
  if (p.kind === 'campfire') emoji('✨', cx + Math.sin(t * 5) * 8, by - 40 - (t * 30 % 20), 10, 0.7);
}
let lastDraw = 0;
function draw(t) {
  const dt = lastDraw ? Math.min(0.05, t - lastDraw) : 0; lastDraw = t;
  const map = self.map, home = map === 'home';
  if (home) { buildBg(); ctx.drawImage(bg, 0, 0); }
  else ctx.drawImage(mapBg(map), 0, 0);
  if (home) {
    for (const o of S.items) if (C.ITEMS[o.kind] && C.ITEMS[o.kind].layer !== 'furn') drawItem(o);
    for (let i = 0; i < plotsOpen(); i++) drawPlot(i, t);
  }
  if (map === 'beach') {
    // 파도
    const sy = C.MAPS.beach.seaY * T;
    ctx.strokeStyle = 'rgba(255,255,255,.75)'; ctx.lineWidth = 3;
    ctx.beginPath();
    for (let x = 0; x <= W; x += 8) ctx.lineTo(x, sy - 4 + Math.sin(x / 40 + t * 2) * 3 + Math.sin(t * 1.3) * 3);
    ctx.stroke();
    ctx.strokeStyle = 'rgba(255,255,255,.35)'; ctx.lineWidth = 2;
    for (let k = 0; k < 3; k++) { ctx.beginPath(); for (let x = 0; x <= W; x += 10) ctx.lineTo(x, sy + 34 + k * 40 + Math.sin(x / 55 + t * 1.5 + k) * 4); ctx.stroke(); }
    C.shellSpots(todayKey()).forEach((s, i) => {
      if (!shellReady(i)) return;
      emoji('🐚', s.x * T + T / 2, s.y * T + T / 2 + 4, 18);
      if (Math.sin(t * 3 + i * 1.7) > 0.5) emoji('✨', s.x * T + T - 8, s.y * T + 10, 10);
    });
  }
  if (C.MAPS[map] && C.MAPS[map].forage) {
    C.MAPS[map].forage.forEach((s, i) => {
      const x = s.x * T + T / 2, y = s.y * T + T / 2, ok = forageReady(i, map);
      emoji(map === 'hill' ? '☘️' : '🌿', x, y + 4, ok ? 30 : 20, ok ? 1 : 0.5);
      if (ok) { emoji(C.FORAGE[s.k].icon, x + 3, y - 2 + Math.sin(t * 2 + i) * 1.5, 16); }
    });
  }
  // 깜짝 선물 (상대 것은 반짝반짝, 내 것은 흐리게)
  for (const g of S.surprises) {
    if (g.map !== map) continue;
    const x = g.x * T, y = g.y * T, mine = g.by === me.name;
    if (mine) { emoji('🎁', x, y, 18, 0.45); ctx.fillStyle = 'rgba(255,255,255,.75)'; ctx.font = `bold 9px ${UI_FONT}`; ctx.textAlign = 'center'; ctx.fillText('숨김', x, y + 16); }
    else { emoji('🎁', x, y + Math.sin(t * 4) * 2, 22); if (Math.sin(t * 5 + g.id) > 0.2) emoji('✨', x + 12, y - 12, 12); }
  }

  // 깊이 순서대로 (y가 작은 것부터)
  const people = others.filter(p => p.pid !== pid && mapOf(p) === map).map(p => ({ ...p, isMe: false }));
  const mine = { ...self, name: me.name, color: me.color, acc: me.acc, isMe: true, fishing: !!fishing };
  const srv = others.find(p => p.pid === pid);
  if (srv) Object.assign(mine, { say: srv.say, sayAt: srv.sayAt, emote: srv.emote, emoteAt: srv.emoteAt });
  people.push(mine);
  const sprites = [];
  if (home) {
    for (const o of S.items) if (C.ITEMS[o.kind] && C.ITEMS[o.kind].layer === 'furn') sprites.push({ y: o.y + 0.9, d: () => drawItem(o) });
    sprites.push({ y: C.TREE.y + 0.95, d: () => drawTree(t) });
    sprites.push({ y: C.MAILBOX.y + 0.9, d: () => drawMailbox(t) });
    sprites.push({ y: C.DESK.y + 0.9, d: () => drawDesk() });
    if (C.weather(todayKey()) === 'snow' && S.snowDay !== todayKey()) sprites.push({ y: C.SNOW_SPOT.y + 0.8, d: () => {
      const x = C.SNOW_SPOT.x * T + T / 2, y = C.SNOW_SPOT.y * T + T / 2;
      ctx.fillStyle = '#fbfdff'; ctx.beginPath(); ctx.ellipse(x, y + 8, 18, 9, 0, 0, 7); ctx.fill();
      ctx.beginPath(); ctx.arc(x - 6, y + 2, 8, 0, 7); ctx.arc(x + 7, y + 4, 6, 0, 7); ctx.fill();
      if (Math.sin(t * 3) > 0.3) emoji('✨', x + 14, y - 8, 10);
    } });
  } else {
    for (const p of C.MAPS[map].props) sprites.push({ y: p.y + (p.h || 1) - 0.1, d: () => drawProp(p, t) });
  }
  for (const p of people) sprites.push({ y: p.y + 0.3, d: () => { drawCharacter(p, t, p.isMe); if (p.fishing) drawRod(p, t, p.isMe ? fishing : null); if (p.chill && C.CHILL[p.chill]) emoji(C.CHILL[p.chill].icon + '💭', p.x * T + 16, p.y * T - 40, 13); } });
  for (const pet of S.pets) {
    if (!C.PETS[pet.kind]) continue;
    const v = petView(pet);
    if (v.map !== map) continue;
    sprites.push({ y: v.y + 0.2, d: () => drawPet(pet, v, t) });
  }
  (CRITTERS[map] || []).forEach((c, i) => {
    const p = critterPos(c, i);
    sprites.push({ y: c.fly ? 99 : p.y, d: () => {
      const hop = p.moving ? Math.abs(Math.sin(t * (c.fly ? 16 : 12) + i)) * (c.fly ? 6 : 3) : 0;
      ctx.save(); ctx.translate(p.x * T, p.y * T - hop - (c.fly ? 10 : 0)); if (p.dir === 'r') ctx.scale(-1, 1);
      emoji(c.icon, 0, 0, c.fly ? 16 : 20); ctx.restore();
    } });
  });
  sprites.sort((a, b) => a.y - b.y).forEach(s => s.d());

  // 꾸미기 미리보기
  if (home && tab === 'deco' && hover) {
    if (selItem) {
      const err = C.placeError(selItem, hover.x, hover.y, S.items);
      ctx.fillStyle = err ? 'rgba(255,80,80,.25)' : 'rgba(120,220,140,.3)';
      ctx.fillRect(hover.x * T, hover.y * T, T, T);
      drawItem({ kind: selItem, x: hover.x, y: hover.y }, 0.6);
    } else if (S.items.some(o => o.x === hover.x && o.y === hover.y)) {
      ctx.strokeStyle = '#ff8fab'; ctx.lineWidth = 2; ctx.setLineDash([5, 4]);
      ctx.strokeRect(hover.x * T + 2, hover.y * T + 2, T - 4, T - 4); ctx.setLineDash([]);
    }
  }
  // 가까운 대상 표시
  const nb = fishing ? null : nearest();
  if (nb && nb.kind !== 'pond') {
    ctx.strokeStyle = 'rgba(255,255,255,.9)'; ctx.lineWidth = 2;
    ctx.beginPath(); ctx.arc(nb.x * T, nb.y * T, 21 + Math.sin(t * 5) * 2, 0, 7); ctx.stroke();
  }
  drawNight(people);
  drawWeather(dt);
  drawBanner();
  if (fishing && fishing.phase === 'reel') drawReel(fishing);
  for (const p of particles) {
    const a = Math.max(0, Math.min(1, p.life));
    if (p.dust) {
      ctx.globalAlpha = a * 0.55; ctx.fillStyle = self.map === 'beach' ? '#f3dca6' : '#fff';
      ctx.beginPath(); ctx.arc(p.x * T, p.y * T, 3 + (0.45 - p.life) * 12, 0, 7); ctx.fill(); ctx.globalAlpha = 1;
    } else if (p.ring) {
      const k = 1 - p.life / 0.6;
      ctx.globalAlpha = Math.max(0, 1 - k); ctx.strokeStyle = p.color; ctx.lineWidth = 3;
      ctx.beginPath(); ctx.arc(p.x * T, p.y * T, 8 + k * 30, 0, 7); ctx.stroke(); ctx.globalAlpha = 1;
    } else if (p.text) {
      ctx.globalAlpha = a; ctx.fillStyle = '#c77a00'; ctx.font = `bold 15px ${UI_FONT}`; ctx.textAlign = 'center';
      ctx.fillText(p.text, p.x * T, p.y * T); ctx.globalAlpha = 1;
    } else emoji(p.emoji, p.x * T, p.y * T, 16 * (p.life > 0.9 ? 1 + (p.life - 0.9) * 2 : 1), a);
  }
  drawConfetti(ctx);
  if (fadeAt) {
    const k = (performance.now() - fadeAt) / 450;
    if (k >= 1) fadeAt = 0;
    else { ctx.fillStyle = `rgba(30,24,40,${(1 - k) * 0.85})`; ctx.fillRect(0, 0, W, H); }
  }
}

// ---------- 패널 ----------
const cache = {};
function renderIf(id, key, fn) { if (cache[id] === key) return; cache[id] = key; fn($('#' + id)); }
function el(tag, cls, html) { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; }
function esc(s) { return String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }
function fmtDur(ms) {
  if (ms >= 3600e3) { const h = Math.floor(ms / 3600e3), m = Math.round((ms % 3600e3) / 60e3); return m ? `${h}시간 ${m}분` : `${h}시간`; }
  return `${Math.max(1, Math.round(ms / 60e3))}분`;
}
function fmtWhen(ts) {
  const d = new Date(ts), n = new Date(now());
  const hm = d.toLocaleTimeString('ko-KR', { hour: 'numeric', minute: '2-digit' });
  return d.toDateString() === n.toDateString() ? hm : `${d.getMonth() + 1}/${d.getDate()} ${hm}`;
}
const loveLv = () => C.loveLevel(S.love || 0) + 1;

let annivNow = [];
function renderPanels() {
  if (!S) return;
  if (shownCoins == null) $('#coins').textContent = S.coins;
  $('#days').textContent = S.days.length;
  annivNow = C.annivToday(S.anniv, now());
  renderTop(); renderSeeds(); renderPlots(); renderStorage(); renderShop(); renderInventory(); renderSwatches();
  renderPets(); renderUs(); renderLetters(); renderAlbum(); renderChat(); renderDiaryGame(); renderPlay();
}
function renderTop() {
  const lvIdx = C.loveLevel(S.love), lv = C.LOVE_LEVELS[lvIdx], next = C.LOVE_LEVELS[lvIdx + 1];
  $('#loveLv').textContent = `Lv${lvIdx + 1}`;
  $('#loveName').textContent = lv.name;
  $('#loveBar').style.width = next ? `${Math.floor((S.love - lv.at) / (next.at - lv.at) * 100)}%` : '100%';
  $('#lovePill').title = next ? `애정 ${S.love} · 다음 레벨까지 ${next.at - S.love}` : `애정 ${S.love} · 최고 레벨!`;
  const w = C.WEATHERS[C.weather(todayKey())];
  $('#weatherPill').textContent = `${w.icon} ${w.name}`;
  $('#weatherPill').title = w.desc || '오늘의 날씨';
  const parts = [];
  const met = C.daysSince(S.anniv.met, now());
  if (met && met > 0) parts.push(`💑 ${met}일`);
  const wed = C.daysSince(S.anniv.wedding, now());
  if (wed != null) parts.push(wed < 1 ? `💍 D-${1 - wed}` : wed === 1 ? '💍 결혼식 날!' : `💍 결혼 ${wed}일째`);
  if (annivNow.length) parts.unshift('🎉 ' + annivNow.map(a => a.text).join(' · '));
  $('#ddayPill').textContent = parts.join(' · ');
  $('#ddayPill').style.display = parts.length ? '' : 'none';
  const mp = C.MAPS[self.map];
  $('#mapPill').textContent = `${mp.icon} ${mp.name}`;
}
function renderSeeds() {
  renderIf('seeds', `${S.coins}|${selSeed}`, box => {
    box.innerHTML = '';
    for (const [k, s] of Object.entries(C.SEEDS)) {
      const b = el('button', 'cardbtn' + (k === selSeed ? ' sel' : ''), `<span class="ic">${s.icon}</span>${s.name}<span class="sub">${s.cost}→${s.sell}🪙</span><span class="sub">${fmtDur(s.grow)}</span>`);
      b.onclick = () => { selSeed = k; localStorage.setItem('ourhome.seed', k); renderSeeds(); };
      box.appendChild(b);
    }
  });
}
function renderPlots() {
  const n = now();
  const rows = S.plots.slice(0, plotsOpen()).map((pl, i) => {
    if (!pl || !C.SEEDS[pl.seed]) return `<div class="plotrow"><span class="ic">🟫</span>${i + 1}번 밭 <span class="muted">비어 있음</span></div>`;
    const s = C.SEEDS[pl.seed], st = C.plotStage(pl), pct = Math.floor(pl.growth / s.grow * 100);
    const coop = C.isCoop(pl, n), wet = pl.wetUntil > n;
    const state = st === 3 ? '<b style="color:#e86d8c">수확 가능!</b>' : (wet ? (coop ? '💕💧' : '💧') : '<span class="muted">목말라요</span>');
    return `<div class="plotrow"><span class="ic">${s.icon}</span>${s.name}<div class="bar ${coop ? 'coop' : ''}"><i style="width:${pct}%"></i></div>${state}</div>`;
  }).join('');
  renderIf('plotList', rows, b => { b.innerHTML = rows; });
  const hv = Object.entries(S.harvested).map(([k, v]) => `${C.SEEDS[k] ? C.SEEDS[k].icon : ''} ${v}`).join(' · ') || '아직 없어요';
  renderIf('harvested', hv, b => { b.textContent = hv; });
}
function renderStorage() {
  renderIf('goods', JSON.stringify(S.storage), box => {
    box.innerHTML = '';
    const keys = Object.keys(S.storage).filter(k => S.storage[k] > 0 && C.goodInfo(k));
    if (!keys.length) { box.innerHTML = '<p class="muted small">창고가 비었어요. 수확하거나 낚시해 보세요!</p>'; return; }
    for (const k of keys) {
      const g = C.goodInfo(k);
      const card = el('div', 'cardbtn', `<span class="cnt">${S.storage[k]}</span><span class="ic">${g.icon}</span>${g.name}`);
      if (g.sell != null) {
        card.insertAdjacentHTML('beforeend', `<span class="sub">개당 ${g.sell}🪙</span>`);
        const row = el('div', 'goodrow');
        const one = el('button', '', '1개 팔기'); one.onclick = () => act('sell', { what: 'good', key: k });
        const all = el('button', '', '모두'); all.onclick = () => act('sell', { what: 'good', key: k, all: true });
        row.append(one, all); card.appendChild(row);
      } else card.insertAdjacentHTML('beforeend', `<span class="sub">${g.desc}</span>`);
      box.appendChild(card);
    }
  });
  renderIf('recipes', JSON.stringify(S.storage), box => {
    box.innerHTML = '';
    for (const [k, r] of Object.entries(C.RECIPES)) {
      let can = true;
      const need = Object.entries(r.need).map(([g, n]) => {
        const have = S.storage[g] || 0, info = C.goodInfo(g);
        if (have < n) can = false;
        return `<span class="${have < n ? 'lack' : ''}">${info.icon}${info.name} <b>${have}</b>/${n}</span>`;
      }).join(' · ');
      const row = el('div', 'recipe', `<span class="ic">${r.icon}</span><div class="need"><b>${r.name}</b> <span class="muted">${r.sell}🪙 · 💗${r.love}</span><br>${need}</div>`);
      const b = el('button', '', '만들기'); b.disabled = !can;
      b.onclick = async () => { if (await act('cook', { recipe: k })) SFX.cook(); };
      row.appendChild(b); box.appendChild(row);
    }
  });
  renderIf('dishes', JSON.stringify(S.dishes), box => {
    box.innerHTML = '';
    const keys = Object.keys(S.dishes).filter(k => S.dishes[k] > 0 && C.RECIPES[k]);
    if (!keys.length) { box.innerHTML = '<p class="muted small">아직 만든 요리가 없어요</p>'; return; }
    for (const k of keys) {
      const r = C.RECIPES[k];
      const card = el('div', 'cardbtn', `<span class="cnt">${S.dishes[k]}</span><span class="ic">${r.icon}</span>${r.name}`);
      const row = el('div', 'goodrow');
      const eat = el('button', '', '💗 함께 먹기'); eat.onclick = async () => { if (await act('eat', { recipe: k })) { SFX.harvest(); burst(self.x, self.y - 1, '💗', 8); } };
      const sell = el('button', '', `팔기 ${r.sell}`); sell.onclick = () => act('sell', { what: 'dish', key: k });
      row.append(eat, sell); card.appendChild(row);
      box.appendChild(card);
    }
  });
  renderIf('dex', JSON.stringify(S.fishCaught), box => {
    box.innerHTML = '';
    for (const [k, f] of Object.entries(C.FISH)) {
      const n = S.fishCaught[k] || 0, where = f.where === 'sea' ? '🌊 바다' : '🪷 연못';
      box.appendChild(el('div', 'cardbtn', n
        ? `<span class="ic">${f.icon}</span>${f.name}<span class="sub">${f.release ? `${n}번 만남` : `${n}마리`} · ${where}</span>`
        : `<span class="ic" style="filter:grayscale(1) brightness(0);opacity:.25">${f.icon}</span>???<span class="sub">${where}</span>`));
    }
  });
}
function itemIcon(k) {
  const it = C.ITEMS[k];
  if (it.layer === 'rug') return `<span class="rug" style="background:${it.color}">${it.heart ? '♥' : ''}</span>`;
  return `<span class="ic">${it.icon}</span>`;
}
function renderShop() {
  renderIf('shop', `${S.coins}|${S.pets.length}|${loveLv()}|${JSON.stringify(S.up)}|${todayKey()}`, box => {
    box.innerHTML = '';
    const lv = loveLv();
    const season = C.season(todayKey());
    const ups = el('div', 'shopcat', '<h3>🔧 업그레이드 <span class="muted small">(둘이 함께 쓰는 장비)</span></h3>');
    for (const [k, u] of Object.entries(C.UPGRADES)) {
      const cur = C.upLv(S, k), max = u.prices.length, price = u.prices[cur];
      const locked = u.lv && lv < u.lv;
      const row = el('div', 'upg', `<span class="ic">${u.icon}</span><div class="info"><b>${u.name}</b> <span class="stars">${'★'.repeat(cur)}${'☆'.repeat(max - cur)}</span><br>
        <span class="muted small">${u.desc}<br>지금: ${u.fmt(u.val[cur])}${cur < max ? ` → <b>${u.fmt(u.val[cur + 1])}</b>` : ' (최고 단계)'}</span></div>`);
      const b = el('button', '', cur >= max ? '최고 ✨' : locked ? `🔒 Lv${u.lv}` : `${price}🪙`);
      b.disabled = cur >= max || locked || S.coins < price;
      b.onclick = async () => { if (await act('upgrade', { key: k })) { SFX.coin(); burst(self.x, self.y - 1, u.icon, 6); bgKey = ''; } };
      row.appendChild(b); ups.appendChild(row);
    }
    box.appendChild(ups);
    const tools = el('div', 'shopcat', '<h3>정원 도구</h3>');
    const tg = el('div', 'cards');
    for (const [k, t] of Object.entries(C.TOOLS)) {
      const b = el('button', 'cardbtn', `<span class="ic">${t.icon}</span>${t.name}<span class="sub">${t.price}🪙</span>`);
      b.title = t.desc; b.disabled = S.coins < t.price;
      b.onclick = async () => { if (await act('buy', { kind: k })) SFX.buy(); };
      tg.appendChild(b);
    }
    tools.appendChild(tg); box.appendChild(tools);
    const cats = {};
    for (const [k, it] of Object.entries(C.ITEMS)) if (!it.craft) (cats[it.cat] = cats[it.cat] || []).push(k);
    for (const [cat, list] of Object.entries(cats)) {
      const sec = el('div', 'shopcat', `<h3>${cat === '겨울 한정' ? '❄️ ' : ''}${cat}${cat === '특별' ? ' <span class="muted small">(애정 레벨이 오르면 열려요)</span>' : cat === '겨울 한정' ? ' <span class="muted small">(12~2월에만)</span>' : ''}</h3>`);
      const grid = el('div', 'cards');
      for (const k of list) {
        const it = C.ITEMS[k];
        const off = it.season && it.season !== season;
        const locked = (it.lv && lv < it.lv) || off;
        const b = el('button', 'cardbtn', `${off ? '<span class="locked">❄️겨울</span>' : locked ? `<span class="locked">🔒Lv${it.lv}</span>` : ''}${itemIcon(k)}${it.name}<span class="sub">${it.price}🪙</span>`);
        b.disabled = locked || S.coins < it.price;
        if (off) b.title = '겨울(12~2월)에만 팔아요'; else if (locked) b.title = `애정 레벨 ${it.lv}부터 살 수 있어요`;
        b.onclick = async () => { if (await act('buy', { kind: k })) SFX.buy(); };
        grid.appendChild(b);
      }
      sec.appendChild(grid); box.appendChild(sec);
    }
    box.appendChild(el('p', 'muted small', '🐾 펫 입양은 <b>펫</b> 탭에서 해요'));
  });
}
const petLabel = pet => pet.name || (C.PETS[pet.kind] || {}).name || '친구';
function hearts(lv) { return '❤️'.repeat(lv) + '🤍'.repeat(5 - lv); }
function renderPets() {
  const n = now();
  const key = JSON.stringify(S.pets) + JSON.stringify(S.petFed) + S.coins + '|' + (S.storage.treat || 0) + '|' + loveLv() + '|' + Math.floor(n / 30000) + '|' + others.map(o => o.name + mapOf(o)).join();
  renderIf('petList', key, box => {
    box.innerHTML = '';
    if (!S.pets.length) box.innerHTML = '<p class="muted small">아직 펫이 없어요. 아래에서 가족을 데려와요 🐾</p>';
    for (const pet of S.pets) {
      const info = C.PETS[pet.kind];
      if (!info) continue;
      const lv = C.petLevel(pet.fr), next = C.PET_LEVELS[lv + 1];
      const pct = next ? Math.floor(((pet.fr || 0) - C.PET_LEVELS[lv]) / (next - C.PET_LEVELS[lv]) * 100) : 100;
      const fed = S.petFed[pet.id] === todayKey();
      const treated = pet.treatDay === todayKey();
      const playLeft = (pet.playAt || 0) + C.PET_PLAY_MS - n;
      const likes = { fish: '🐟 물고기', crop: '🥕 작물', forage: '🫐 숲 열매' }[info.likes] || '🥕 작물';
      const v = petView(pet), where = v.walking ? `🦮 ${esc(pet.follow)}님과 ${C.MAPS[v.map].icon} ${C.MAPS[v.map].name} 산책 중` : (sleepy() ? '💤 자는 중' : (info.home === 'in' ? '🏠 집 안' : '🌿 마당'));
      const card = el('div', 'petcard');
      card.innerHTML = `<div class="pethead"><span class="peticon">${info.icon}${pet.acc ? `<i>${pet.acc}</i>` : ''}</span>
        <div class="petname"><b>${esc(petLabel(pet))}</b> <button class="link" data-a="rename">✏️</button><br>
        <span class="muted small">${esc(info.name)} · 좋아하는 것 ${likes}</span></div></div>
        <div class="small">${hearts(lv)} <span class="muted">친밀도 ${pet.fr || 0}${next ? ` · 다음 하트까지 ${next - (pet.fr || 0)}` : ' · 단짝!'}</span></div>
        <div class="bar"><i style="width:${pct}%"></i></div>
        <div class="small muted">${fed ? '😋 오늘 밥 먹었어요' : '🍚 배고파요'} · ${where}</div>
        <div class="petbtns">
          <button data-a="feed" ${fed ? 'disabled' : ''}>🍚 밥 주기</button>
          <button data-a="treat" ${treated || !(S.storage.treat > 0) ? 'disabled' : ''} title="상점에서 🦴 간식을 사요">🦴 간식 (${S.storage.treat || 0})</button>
          <button data-a="play" ${playLeft > 0 ? 'disabled' : ''}>🎾 ${playLeft > 0 ? `${Math.ceil(playLeft / 60000)}분 뒤` : '놀아 주기'}</button>
          <button data-a="walk" class="${pet.follow === me.name ? 'on' : ''}">${pet.follow === me.name ? '🏡 집에 보내기' : '🦮 산책 가기'}</button>
          <button data-a="trick" ${lv < 2 ? 'disabled title="친밀도 하트 2개부터"' : ''} style="grid-column: span 2">🎪 재주 보여 줘! ${lv < 2 ? '(하트 2개부터)' : ''}</button>
        </div>
        <div class="petacc">${C.PET_ACC.map(a => `<button data-acc="${a.icon}" class="${(pet.acc || '') === a.icon ? 'sel' : ''}" ${lv < a.lv ? `disabled title="하트 ${a.lv}개부터"` : ''}>${a.icon || '✕'}</button>`).join('')}</div>`;
      card.querySelectorAll('button[data-a]').forEach(b => {
        b.onclick = async () => {
          const a = b.dataset.a;
          if (a === 'rename') {
            const name = prompt(`${info.icon} 이름을 지어 주세요 (10자까지)`, pet.name || '');
            if (name != null) act('petName', { id: pet.id, name });
            return;
          }
          const r = await act(a, { id: pet.id });
          if (!r) return;
          const vv = petView(pet);
          if (a === 'feed') { SFX.harvest(); burst(vv.x, vv.y - 0.5, '🎁', 4); }
          else if (a === 'treat') { SFX.pet(); burst(vv.x, vv.y - 0.5, '🦴', 4); }
          else if (a === 'play') { SFX.pet(); burst(vv.x, vv.y - 0.5, r.data.toy, 5); }
          else if (a === 'walk') SFX.step();
          else if (a === 'trick') { beep([523, 659, 784, 1047], 'triangle'); burst(vv.x, vv.y - 0.6, '⭐', 8); }
        };
      });
      card.querySelectorAll('button[data-acc]').forEach(b => { b.onclick = () => act('petAcc', { id: pet.id, acc: b.dataset.acc }); });
      box.appendChild(card);
    }
  });
  renderIf('adopt', `${S.coins}|${loveLv()}|${S.pets.length}`, box => {
    box.innerHTML = '';
    const lvNow = loveLv();
    for (const [k, p] of Object.entries(C.PETS)) {
      const locked = p.lv && lvNow < p.lv;
      const b = el('button', 'cardbtn', `${locked ? `<span class="locked">🔒Lv${p.lv}</span>` : ''}<span class="ic">${p.icon}</span>${p.name}<span class="sub">${p.price}🪙 · ${p.home === 'in' ? '집 안' : '마당'}</span>`);
      b.disabled = locked || S.coins < p.price;
      if (locked) b.title = `애정 레벨 ${p.lv}부터 데려올 수 있어요`;
      b.onclick = async () => {
        const name = prompt(`${p.icon} ${p.name}의 이름을 지어 주세요 (비워 두면 '${p.name}')`, '');
        if (name == null) return;
        if (await act('adopt', { kind: k, name })) SFX.buy();
      };
      box.appendChild(b);
    }
  });
}
function renderInventory() {
  if (!S) return;
  const cz = C.cozy(S), lv = C.cozyLevel(cz), cur = C.COZY[lv], next = C.COZY[lv + 1];
  const pct = next ? Math.floor((cz - (cur ? cur.at : 0)) / (next.at - (cur ? cur.at : 0)) * 100) : 100;
  const czHtml = `<div class="lv">🏠 ${cur ? cur.name : '텅 빈 집'}</div><div class="muted small">아늑함 ${cz}${next ? ` · 다음 '${next.name}'까지 ${next.at - cz} (보상 ${next.reward}코인)` : ' · 최고 단계!'}<br>값진 물건, 여러 종류를 놓을수록 올라가요</div><div class="bar"><i style="width:${pct}%"></i></div>`;
  renderIf('cozyCard', czHtml, b => { b.innerHTML = czHtml; });
  if (selItem && !(S.inventory[selItem] > 0)) selItem = null;
  renderIf('inventory', JSON.stringify(S.inventory) + '|' + selItem, box => {
    box.innerHTML = '';
    const ks = Object.keys(S.inventory).filter(k => S.inventory[k] > 0 && C.ITEMS[k] && !C.ITEMS[k].yard);
    if (!ks.length) { box.innerHTML = '<p class="muted small">가방이 비었어요. 상점에서 사 오세요!</p>'; return; }
    for (const k of ks) {
      const it = C.ITEMS[k];
      const b = el('button', 'cardbtn' + (k === selItem ? ' sel' : ''), `<span class="cnt">${S.inventory[k]}</span>${itemIcon(k)}${it.name}<span class="sub">${it.layer === 'wall' ? '윗벽에 걸기' : it.layer === 'rug' ? '바닥 깔개' : ''}</span>`);
      b.onclick = () => { selItem = selItem === k ? null : k; renderInventory(); };
      box.appendChild(b);
    }
  });
}
function renderSwatches() {
  for (const [id, list, what, cur] of [['wallColors', C.WALL_COLORS, 'wall', S.wall], ['floorColors', C.FLOOR_COLORS, 'floor', S.floor]]) {
    renderIf(id, String(cur), box => {
      box.innerHTML = '';
      list.forEach((c, i) => {
        const b = el('button', i === cur ? 'sel' : '');
        b.style.background = c;
        b.onclick = () => act('paint', { what, idx: i });
        box.appendChild(b);
      });
    });
  }
}
function questsNow() {
  return S.quests && S.quests.date === todayKey() ? S.quests : { list: C.questsFor(todayKey()), bonus: false };
}
function renderUs() {
  const lvIdx = C.loveLevel(S.love), lv = C.LOVE_LEVELS[lvIdx], next = C.LOVE_LEVELS[lvIdx + 1];
  const pct = next ? Math.floor((S.love - lv.at) / (next.at - lv.at) * 100) : 100;
  renderIf('loveCard', `${S.love}`, b => {
    b.innerHTML = `<div class="lv">💗 Lv${lvIdx + 1} ${lv.name}</div>
      <div class="muted small">애정 ${S.love}${next ? ` · 다음 '${next.name}'까지 ${next.at - S.love}` : ' · 최고 레벨이에요!'}</div>
      <div class="bar"><i style="width:${pct}%"></i></div>`;
  });
  const dd = S.diaryDay && S.diaryDay.date === todayKey() ? S.diaryDay.by : {};
  const ppl = [...new Set([me.name, ...others.map(o => o.name), ...Object.keys(dd)])];
  const moodHtml = ppl.map(nm => { const m = C.moodOf(dd[nm]); return `<span class="moodchip">${esc(nm)} ${m ? `${m.icon} ${m.name}` : '<span class="muted">아직 일기 안 씀</span>'}</span>`; }).join('')
    + (Object.values(dd).includes('힘듦') ? '<div class="small" style="margin-top:4px">😢 오늘 힘든 하루였대요. 가까이 가서 🤗(8번 키) 안아 주세요</div>' : '');
  renderIf('moods', moodHtml, b => { b.innerHTML = moodHtml; });
  const q = questsNow();
  const left = q.list.filter(x => !x.done).length;
  const badge = $('#usBadge');
  badge.textContent = left; badge.classList.toggle('show', left > 0 && tab !== 'us');
  renderIf('quests', JSON.stringify(q), b => {
    b.innerHTML = q.list.map(x => `<div class="quest ${x.done ? 'done' : ''}"><span class="chk">${x.done ? '✅' : '⬜'}</span><span class="txt">${esc(x.text)}</span>
      <div class="bar" style="max-width:70px"><i style="width:${Math.floor(x.p / x.n * 100)}%"></i></div><span class="muted small">${x.p}/${x.n}</span></div>`).join('')
      + `<p class="muted small">미션마다 +${C.QUEST_REWARD.coins}코인 💗+${C.QUEST_REWARD.love} · 3개 모두 하면 +${C.QUEST_REWARD.allBonus}코인${q.bonus ? ' (받음 🎉)' : ''}</p>`;
  });
  if (document.activeElement !== $('#metIn')) $('#metIn').value = S.anniv.met || '';
  if (document.activeElement !== $('#wedIn')) $('#wedIn').value = S.anniv.wedding || '';
  const info = [];
  const met = C.daysSince(S.anniv.met, now());
  if (met && met > 0) {
    const n100 = Math.ceil((met + 1) / 100) * 100;
    info.push(`만난 지 ${met}일 · ${n100}일까지 ${n100 - met}일`);
  }
  const wed = C.daysSince(S.anniv.wedding, now());
  if (wed != null) info.push(wed < 1 ? `결혼식까지 ${1 - wed}일` : `결혼한 지 ${wed}일`);
  info.push('100일마다, 해마다 기념일에 🎉 축하 보너스가 있어요');
  renderIf('annivInfo', info.join('<br>'), b => { b.innerHTML = info.join('<br>'); });
  renderIf('bucket', JSON.stringify(S.bucket), box => {
    box.innerHTML = '';
    if (!S.bucket.length) { box.innerHTML = '<p class="muted small">둘이 함께 하고 싶은 일을 적어 보세요. 이루면 💗+10</p>'; return; }
    const list = [...S.bucket].sort((a, b) => (a.done - b.done) || (a.at - b.at));
    for (const it of list) {
      const row = el('div', 'bk' + (it.done ? ' done' : ''));
      const chk = el('input'); chk.type = 'checkbox'; chk.checked = it.done;
      chk.onchange = () => act('bucketToggle', { id: it.id });
      const t = el('span', 't'); t.textContent = it.text;
      const by = el('span', 'by'); by.textContent = it.by;
      const x = el('button', 'x', '✕'); x.title = '지우기';
      x.onclick = () => { if (confirm(`'${it.text}'을(를) 지울까요?`)) act('bucketDel', { id: it.id }); };
      row.append(chk, t, by, x); box.appendChild(row);
    }
  });
  renderIf('achv', JSON.stringify(S.achv) + JSON.stringify(S.stats) + S.days.length + S.pets.length + S.items.length + S.love, box => {
    box.innerHTML = C.ACHIEVEMENTS.map(a => {
      const got = S.achv[a.id], v = Math.min(a.n, C.statValue(S, a.stat));
      return `<div class="ach ${got ? '' : 'lock'}" title="보상 ${a.reward}코인"><span class="ic">${a.icon}</span>${esc(a.name)}<div class="sub">${got ? '달성 ✔' : `${v}/${a.n}`}</div></div>`;
    }).join('');
  });
}
function lastReadKey() { return 'ourhome.read.' + me.name; }
function unreadLetters() {
  if (!S) return 0;
  const last = Number(localStorage.getItem(lastReadKey()) || 0);
  return S.letters.filter(l => l.id > last && l.from !== me.name).length;
}
function renderLetters() {
  const unread = unreadLetters();
  const badge = $('#letterBadge');
  badge.textContent = unread; badge.classList.toggle('show', unread > 0 && tab !== 'letters');
  const last = Number(localStorage.getItem(lastReadKey()) || 0);
  renderIf('letterList', `${S.letters.length}|${S.letters.length && S.letters[S.letters.length - 1].id}|${tab === 'letters'}`, box => {
    if (!S.letters.length) { box.innerHTML = '<p class="muted small" style="margin-top:12px">아직 편지가 없어요. 첫 편지를 써 보세요 💌</p>'; return; }
    box.innerHTML = [...S.letters].reverse().map(l =>
      `<div class="letter ${l.id > last && l.from !== me.name ? 'new' : ''}"><div class="from" style="color:${esc(l.color || '#4a3b36')}">💌 ${esc(l.from)}<span class="when">${fmtWhen(l.at)}</span></div>${esc(l.text)}</div>`).join('');
  });
  if (tab === 'letters' && S.letters.length) {
    const maxId = S.letters[S.letters.length - 1].id;
    if (Number(localStorage.getItem(lastReadKey()) || 0) < maxId) setTimeout(() => { localStorage.setItem(lastReadKey(), maxId); renderLetters(); }, 1500);
  }
}
let viewing = null;
function renderAlbum() {
  renderIf('album', S.photos.map(p => p.id).join(','), box => {
    if (!S.photos.length) { box.innerHTML = '<p class="muted small">아직 사진이 없어요</p>'; return; }
    box.innerHTML = '';
    for (const ph of [...S.photos].reverse()) {
      const f = el('figure');
      const img = el('img'); img.loading = 'lazy'; img.src = '/photos/' + ph.file;
      const cap = el('figcaption'); cap.textContent = `${fmtWhen(ph.at)} · ${(ph.with || [ph.by]).join(' ♥ ')}`;
      f.append(img, cap);
      f.onclick = () => openViewer(ph);
      box.appendChild(f);
    }
  });
}
function openViewer(ph) {
  viewing = ph;
  $('#viewerImg').src = '/photos/' + ph.file;
  $('#viewerInfo').textContent = `${new Date(ph.at).toLocaleString('ko-KR')} · 찍은 사람 ${ph.by}`;
  $('#viewer').classList.remove('hide');
}
function closeViewer() { $('#viewer').classList.add('hide'); viewing = null; }
$('#viewerClose').onclick = closeViewer;
$('#viewer').addEventListener('click', e => { if (e.target.id === 'viewer') closeViewer(); });
$('#viewerDel').onclick = async () => {
  if (!viewing || !confirm('이 사진을 지울까요? 되돌릴 수 없어요.')) return;
  if (await act('delphoto', { id: viewing.id })) closeViewer();
};
function renderChat() {
  renderIf('chatLog', `${S.chat.length}|${S.chat.length && S.chat[S.chat.length - 1].at}`, box => {
    box.innerHTML = S.chat.map(m => m.sys
      ? `<div class="msg sys">${esc(m.text)}<span class="when">${fmtWhen(m.at)}</span></div>`
      : `<div class="msg"><b style="color:${esc(m.color)}">${esc(m.from)}</b>${esc(m.text)}<span class="when">${fmtWhen(m.at)}</span></div>`).join('') || '<p class="muted small">아직 대화가 없어요</p>';
    box.parentElement.scrollTop = box.parentElement.scrollHeight;
  });
}
function renderOnline() {
  const names = new Map();
  for (const p of others) names.set(p.name, [p.color, (C.MAPS[mapOf(p)] || C.MAPS.home).icon]);
  const html = [...names].map(([n, [c, ic]]) => `<span style="background:${esc(c)}" title="지금 있는 곳">● ${esc(n)} ${ic}</span>`).join('');
  renderIf('online', html, b => { b.innerHTML = html; });
}
function setTab(t) {
  tab = t;
  document.querySelectorAll('#tabs button').forEach(b => b.classList.toggle('on', b.dataset.tab === t));
  document.querySelectorAll('.tab').forEach(s => s.classList.toggle('on', s.id === 'tab-' + t));
  if (t !== 'deco') { selItem = null; renderInventory(); }
  if (S) { renderLetters(); renderUs(); renderPlay(); }
  if (t === 'diary') loadDiary();
}
document.querySelectorAll('#tabs button').forEach(b => { b.onclick = () => setTab(b.dataset.tab); });
$('#letterSend').onclick = async () => {
  const t = $('#letterIn').value.trim();
  if (!t) return;
  if (await act('letter', { text: t })) { $('#letterIn').value = ''; toast('💌 편지를 보냈어요'); SFX.letter(); }
};
$('#annivSave').onclick = () => act('anniv', { met: $('#metIn').value, wedding: $('#wedIn').value });
$('#bucketAdd').onclick = async () => {
  const t = $('#bucketIn').value.trim();
  if (!t) return;
  if (await act('bucketAdd', { text: t })) $('#bucketIn').value = '';
};
$('#photoBtn').onclick = takePhoto;
C.EMOTES.forEach((e, i) => {
  const b = el('button', '', e); b.title = `${i + 1}번 키`;
  b.onclick = () => act('emote', { e });
  $('#emotes').appendChild(b);
});
$('#soundBtn').textContent = soundOn ? '🔊' : '🔇';
$('#soundBtn').onclick = () => { soundOn = !soundOn; localStorage.setItem('ourhome.sound', soundOn ? 'on' : 'off'); $('#soundBtn').textContent = soundOn ? '🔊' : '🔇'; if (soundOn && chillScene) startAmbience(chillScene); else if (!soundOn) stopAmbience(); };
$('#musicBtn').onclick = () => setMusic(!musicOn);
for (const [k, tr] of Object.entries(TRACKS)) { const o = document.createElement('option'); o.value = k; o.textContent = tr.name; $('#trackSel').appendChild(o); }
$('#trackSel').value = track;
$('#trackSel').onchange = e => { track = e.target.value; localStorage.setItem('ourhome.track', track); musicStep = 0; setMusic(true); toast(`${TRACKS[track].name} 틀었어요`); };
$('#musicBtn').style.opacity = musicOn ? 1 : 0.45;
setInterval(() => {
  $('#clock').textContent = new Date(now()).toLocaleTimeString('ko-KR', { hour: 'numeric', minute: '2-digit' });
  if (S) { renderPlots(); renderTop(); renderPets(); }
}, 1000);

// ---------- 놀이: 출석 · 커플 퀴즈 · 깜짝 선물 ----------
const quizSel = { date: '', self: [], guess: [] };
function quizNow() { return S.quiz && S.quiz.date === todayKey() ? S.quiz : { ans: {} }; }
function renderPlay() {
  if (!S || !me) return;
  const q = quizNow(), mine = q.ans[me.name];
  const badge = $('#playBadge');
  badge.textContent = mine ? '' : '1';
  badge.classList.toggle('show', !mine && tab !== 'play');
  // 출석
  const people = [...new Set([me.name, ...others.map(o => o.name), ...Object.keys(S.attend || {})])];
  const attHtml = people.filter(n => S.attend[n]).map(n => {
    const a = S.attend[n], d = new Date(now());
    const alive = a.last === todayKey() || a.last === C.prevDay(todayKey());
    const streak = alive ? a.streak : 0;
    const days = new Set(a.days || []);
    let dots = '';
    for (let i = 13; i >= 0; i--) { const k = C.dateKey(new Date(d.getFullYear(), d.getMonth(), d.getDate() - i).getTime()); dots += `<i class="${days.has(k) ? 'on' : ''}" title="${k}">${days.has(k) ? '✓' : ''}</i>`; }
    const toGift = 7 - (streak % 7);
    return `<div class="att"><b>${esc(n)}</b> · 🔥 ${streak}일 연속 <span class="muted small">· 내일 오면 +${C.attendCoins(streak + 1)}코인 · 7일 선물까지 ${toGift}일</span><div class="dots">${dots}</div></div>`;
  }).join('') || '<p class="muted small">아직 출석 기록이 없어요</p>';
  renderIf('attend', attHtml, b => { b.innerHTML = attHtml; });
  // 퀴즈
  const qs = C.quizFor(todayKey());
  if (quizSel.date !== todayKey()) { quizSel.date = todayKey(); quizSel.self = []; quizSel.guess = []; }
  const partner = Object.keys(q.ans).find(n => n !== me.name);
  const key = JSON.stringify(q) + JSON.stringify(quizSel) + others.map(o => o.name).join();
  renderIf('quiz', key, box => {
    const other = partner || others.map(o => o.name).find(n => n !== me.name) || '상대';
    if (!mine) {
      box.innerHTML = qs.map((qi, i) => {
        const [text, opts] = C.QUIZ[qi];
        const row = (arr, g) => `<div class="opts ${g ? 'g' : ''}">${opts.map((o, j) => `<button data-i="${i}" data-j="${j}" data-g="${g ? 1 : 0}" class="${arr[i] === j ? 'sel' : ''}">${esc(o)}</button>`).join('')}</div>`;
        return `<div class="qz"><div class="q">Q${i + 1}. ${esc(text)}</div><div class="lab">🙋 나는?</div>${row(quizSel.self)}<div class="lab">💭 ${esc(other)}님은? (맞혀 보기)</div>${row(quizSel.guess, true)}</div>`;
      }).join('') + `<button id="quizGo" class="primary" style="width:100%">🎯 답 내기</button>
        <p class="muted small">둘 다 내면 결과가 나와요. 맞힌 만큼 +10코인 💗+3${partner ? ` · <b>${esc(partner)}님은 벌써 냈어요!</b>` : ''}</p>`;
      box.querySelectorAll('.opts button').forEach(b => {
        b.onclick = () => { (b.dataset.g === '1' ? quizSel.guess : quizSel.self)[+b.dataset.i] = +b.dataset.j; renderPlay(); };
      });
      $('#quizGo').onclick = async () => {
        const full = a => qs.every((_, i) => Number.isInteger(a[i]));
        if (!full(quizSel.self) || !full(quizSel.guess)) { toast('모든 문제에 나와 상대 답을 골라 주세요', true); return; }
        if (await act('quiz', { self: quizSel.self.slice(0, qs.length), guess: quizSel.guess.slice(0, qs.length) })) { SFX.coin(); burst(self.x, self.y - 1, '🎯', 6); }
      };
      return;
    }
    if (!partner) {
      box.innerHTML = qs.map((qi, i) => { const [text, opts] = C.QUIZ[qi]; return `<div class="qz"><div class="q">Q${i + 1}. ${esc(text)}</div><div class="res"><span>🙋 나: <b>${esc(opts[mine.self[i]])}</b></span><span>💭 내 예상: ${esc(opts[mine.guess[i]])}</span></div></div>`; }).join('')
        + '<p class="muted small">⏳ 상대가 풀면 결과가 나와요. 살짝 알려 줘요 😉</p>';
      return;
    }
    const his = q.ans[partner];
    let mineRight = 0, hisRight = 0;
    box.innerHTML = qs.map((qi, i) => {
      const [text, opts] = C.QUIZ[qi];
      const a = mine.guess[i] === his.self[i], b = his.guess[i] === mine.self[i];
      mineRight += a; hisRight += b;
      return `<div class="qz"><div class="q">Q${i + 1}. ${esc(text)}</div>
        <div class="res"><span>🙋 나: <b>${esc(opts[mine.self[i]])}</b></span><span>${b ? '✅' : '❌'} ${esc(partner)}님 예상: ${esc(opts[his.guess[i]])}</span></div>
        <div class="res"><span>💞 ${esc(partner)}: <b>${esc(opts[his.self[i]])}</b></span><span>${a ? '✅' : '❌'} 내 예상: ${esc(opts[mine.guess[i]])}</span></div></div>`;
    }).join('') + `<p class="small"><b>나 ${mineRight}/${qs.length} · ${esc(partner)}님 ${hisRight}/${qs.length}</b> ${mineRight + hisRight === qs.length * 2 ? '💞 이심전심!' : ''} <span class="muted">내일 새 문제가 나와요</span></p>`;
  });
  // 깜짝 선물
  const mineG = S.surprises.filter(g => g.by === me.name), theirs = S.surprises.filter(g => g.by !== me.name);
  const where = list => [...new Set(list.map(g => `${C.MAPS[g.map].icon} ${C.MAPS[g.map].name}`))].join(', ');
  const gHtml = (theirs.length ? `<div class="att">✨ 상대가 숨긴 선물 <b>${theirs.length}개</b>가 있어요 · ${where(theirs)} 어딘가!</div>` : '<div class="att muted">상대가 숨긴 선물은 지금 없어요</div>')
    + `<div class="att">🤫 내가 숨긴 선물 ${mineG.length}/3${mineG.length ? ` · ${where(mineG)}` : ''}</div>`;
  renderIf('gifts', gHtml, b => { b.innerHTML = gHtml; });
  const ra = S.rally && S.rally.date === todayKey() ? S.rally : { maps: {} };
  const stHtml = `<div class="att"><div class="dots" style="gap:6px">${C.MAP_IDS.map(m => `<span title="${C.MAPS[m].name}" style="font-family:var(--emoji);font-size:22px;${ra.maps[m] ? '' : 'filter:grayscale(1);opacity:.35'}">${C.MAPS[m].icon}</span>`).join('')}</div>
    <div class="small" style="margin-top:4px">${ra.done ? '🏅 오늘 스탬프 완성!' : `둘이 같은 곳에 함께 있으면 스탬프 쾅 · ${Object.keys(ra.maps).length}/${C.MAP_IDS.length} · 다 모으면 +80코인 💗+10`}</div></div>`;
  renderIf('stamps', stHtml, b => { b.innerHTML = stHtml; });
  const wk = S.walk || { views: {}, day: {}, hand: {} };
  const wGot = wk.day && wk.day.date === todayKey() ? ((wk.day.got || {})[me.name] || []).length : 0;
  const wHtml = `<div class="upg"><span class="ic">🌳</span><div class="info"><b>힐링 산책 (3D)</b><br><span class="muted small">골짜기·바닷가·해바라기 들판·눈꽃 마을을 걸으며 낚시·곤충·열매·화석, 동물 주민과 대화 · <kbd>J</kbd> 키로도 열려요<br>📸 전망 ${Object.keys(wk.views || {}).length}/${C.WALK.views.length} · 🍀 오늘 ${wGot}/${C.WALK.clovers * 4} · 📖 도감 ${Object.keys(wk.dex || {}).length}/${Object.keys(C.LIFE || {}).length} · 🤝 오늘 손잡고 ${wk.hand && wk.hand.date === todayKey() ? wk.hand.n : 0}분</span></div></div><button id="walkGo" class="walk-cta wide"><span class="em">🌳</span> 힐링 산책 떠나기</button>`;
  renderIf('walkInfo', wHtml, b => { b.innerHTML = wHtml; $('#walkGo').onclick = () => window.openWalk && window.openWalk(); });
  const other = [...new Set([...others.map(o => o.name), ...Object.values((S.arcade && S.arcade.best) || {}).flatMap(o => Object.keys(o))])].find(n => n !== me.name);
  const aHtml = Object.entries(C.ARCADE).map(([k, g]) => `<div class="upg"><span class="ic">${g.icon}</span><div class="info"><b>${g.name}</b><br><span class="muted small">${g.desc}<br>🏆 나 ${arcBest(k, me.name)}점${other ? ` · ${esc(other)} ${arcBest(k, other)}점` : ''}</span></div><button data-arc="${k}">하기</button></div>`).join('')
    + `<p class="muted small">오늘 받은 코인 ${arcToday(me.name)}/${C.ARCADE_CAP} · 둘이 동시에 하면 1.5배 · <kbd>O</kbd> 키로도 열려요</p>`;
  renderIf('arcList', aHtml, b => { b.innerHTML = aHtml; b.querySelectorAll('button[data-arc]').forEach(x => { x.onclick = () => openArcade(x.dataset.arc); }); });
}
async function hideGift() {
  if (!S || chillScene) return;
  const m = C.MAPS[self.map];
  const t = prompt(`🎁 ${m.icon} ${m.name}의 지금 자리에 깜짝 선물을 숨겨요.\n상대가 찾았을 때 읽을 쪽지를 적어 주세요 (200자까지)`, '');
  if (t == null || !t.trim()) return;
  if (await act('hide', { text: t })) { SFX.place(); burst(self.x, self.y - 0.5, '🎁', 5); }
}
function showNote(from, text) {
  $('#noteFrom').textContent = `🎁 ${from}님이 숨겨 둔 쪽지`;
  $('#noteText').textContent = text;
  $('#note').classList.remove('hide');
}
$('#noteClose').onclick = () => $('#note').classList.add('hide');
$('#giftBtn').onclick = hideGift;

// ---------- 일기 (HomeManager 앱의 일기장과 연결) ----------
// 앱(WebView2) 안에서 열렸을 때만 연결됨. 글은 이 PC의 HomeManager 일기장(diary.json)에 저장되고 동기화로 상대 기기에도 가요.
const bridge = window.chrome && window.chrome.webview;
let reqId = 0;
const waits = new Map();
if (bridge) bridge.addEventListener('message', e => {
  const m = e.data;
  const w = m && waits.get(m.id);
  if (w) { waits.delete(m.id); w(m); }
});
function host(type, data = {}) {
  return new Promise(res => {
    const id = ++reqId;
    waits.set(id, res);
    bridge.postMessage({ id, type, ...data });
    setTimeout(() => { if (waits.has(id)) { waits.delete(id); res({ ok: false, error: '앱이 응답하지 않아요' }); } }, 6000);
  });
}
let diary = null;          // 앱에서 받은 일기 정보
let dMood = '', dWeather = '', dDirty = false, diaryMonth = '';
function gameWeatherToDiary() {
  return { sunny: '맑음', cloudy: '흐림', rain: '비', snow: '눈' }[C.weather(todayKey())] || '';
}
async function loadDiary() {
  if (!bridge) return;
  const d = new Date(now());
  diaryMonth = diaryMonth || `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`;
  const r = await host('diary.get', { month: diaryMonth });
  if (!r.ok) { $('#dStatus').textContent = r.error || '일기를 읽지 못했어요'; return; }
  diary = r;
  if (!dDirty) {
    const t = r.today || {};
    $('#dTitle').value = t.title || '';
    $('#dBody').value = t.body || '';
    dMood = t.mood || ''; dWeather = t.weather || gameWeatherToDiary();
  }
  renderDiaryApp();
}
function renderDiaryGame() {
  // 게임 쪽 정보(오늘 쓴 사람)만 — 앱 정보는 renderDiaryApp
  if (!bridge) { $('#diaryOff').classList.remove('hide'); $('#diaryOn').classList.add('hide'); return; }
  $('#diaryOff').classList.add('hide'); $('#diaryOn').classList.remove('hide');
}
function renderDiaryApp() {
  if (!diary) return;
  $('#dWho').textContent = `${diary.me}의 일기 · ${diary.todayText}`;
  $('#dStreak').textContent = diary.streak || '';
  $('#dBody').placeholder = diary.prompt || '오늘 있었던 일을 적어 보세요';
  const mb = $('#dMoods'); mb.innerHTML = '';
  for (const m of C.MOODS) {
    const b = el('button', m.name === dMood ? 'sel' : '', `${m.icon}<span>${m.name}</span>`);
    b.style.setProperty('--mc', m.color);
    b.onclick = () => { dMood = m.name; dDirty = true; renderDiaryApp(); };
    mb.appendChild(b);
  }
  const wb = $('#dWeather'); wb.innerHTML = '';
  for (const w of C.DIARY_WEATHERS) {
    const b = el('button', w === dWeather ? 'sel' : '', w);
    b.onclick = () => { dWeather = dWeather === w ? '' : w; dDirty = true; renderDiaryApp(); };
    wb.appendChild(b);
  }
  // 이번 달 기분 달력
  const [yy, mm] = diaryMonth.split('-').map(Number);
  $('#dMonth').textContent = `${yy}년 ${mm}월`;
  const first = new Date(yy, mm - 1, 1).getDay(), days = new Date(yy, mm, 0).getDate();
  const byDay = {};
  for (const x of diary.month || []) (byDay[x.day] = byDay[x.day] || {})[x.author] = x.mood;
  let html = ['일', '월', '화', '수', '목', '금', '토'].map(d => `<b>${d}</b>`).join('');
  for (let i = 0; i < first; i++) html += '<span></span>';
  const todayD = new Date(now());
  for (let d = 1; d <= days; d++) {
    const e = byDay[d] || {};
    const dot = a => { const m = C.moodOf(e[a]); return `<i style="background:${m ? m.color : '#eee'}" title="${a} ${m ? m.name : '없음'}"></i>`; };
    const isToday = todayD.getFullYear() === yy && todayD.getMonth() + 1 === mm && todayD.getDate() === d;
    html += `<span class="${isToday ? 'today' : ''}">${d}<em>${dot('남편')}${dot('아내')}</em></span>`;
  }
  $('#dCal').innerHTML = html;
  $('#dMem').innerHTML = (diary.memories || []).length
    ? diary.memories.map(x => `<div class="dentry"><div class="dhead">${esc(x.label)} ${C.moodOf(x.mood) ? C.moodOf(x.mood).icon : ''}</div>${x.title ? `<b>${esc(x.title)}</b><br>` : ''}${esc(x.body)}</div>`).join('')
    : '<p class="muted small">작년 오늘의 일기는 없어요</p>';
  $('#dList').innerHTML = (diary.recent || []).length
    ? diary.recent.map(x => `<div class="dentry ${x.author === diary.me ? 'mine' : ''}"><div class="dhead">${esc(x.date)} · ${esc(x.author)} ${C.moodOf(x.mood) ? C.moodOf(x.mood).icon + ' ' + x.mood : ''}${x.weather ? ' · ' + esc(x.weather) : ''}</div>${x.title ? `<b>${esc(x.title)}</b><br>` : ''}${esc(x.body)}</div>`).join('')
    : '<p class="muted small">아직 일기가 없어요</p>';
}
async function saveDiary() {
  if (!bridge) return;
  const title = $('#dTitle').value.trim(), body = $('#dBody').value;
  if (!dMood) { toast('오늘 기분을 골라 주세요', true); return; }
  if (!body.trim() && !title) { toast('한 줄이라도 적어 주세요 ✍️', true); return; }
  $('#dSave').disabled = true;
  const r = await host('diary.save', { title, body, mood: dMood, weather: dWeather });
  $('#dSave').disabled = false;
  if (!r.ok) { toast(r.error || '저장하지 못했어요', true); return; }
  dDirty = false;
  $('#dStatus').textContent = `${r.savedAt} 저장됨 · HomeManager 일기장에도 들어갔어요`;
  SFX.letter();
  burst(self.x, self.y - 1, '📔', 5);
  if (S) await act('diary', { mood: dMood });
  loadDiary();
}
if (bridge) {
  $('#dSave').onclick = saveDiary;
  for (const id of ['dTitle', 'dBody']) $('#' + id).addEventListener('input', () => { dDirty = true; });
  $('#dPrev').onclick = () => { const [y, m] = diaryMonth.split('-').map(Number); const d = new Date(y, m - 2, 1); diaryMonth = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`; loadDiary(); };
  $('#dNext').onclick = () => { const [y, m] = diaryMonth.split('-').map(Number); const d = new Date(y, m, 1); diaryMonth = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`; loadDiary(); };
  setInterval(() => { if (tab === 'diary' && !dDirty) loadDiary(); }, 60000);
}

// ---------- 힐링 모드 (불멍·파도멍·빗소리·별멍·오로라) ----------
// 둘이 같은 장면에 있으면 서로 옆에 앉은 모습이 보이고, 1분마다 애정 +1 (서버)
let chillScene = '', breathOn = false;
let chillVol = Number(localStorage.getItem('ourhome.chillVol') || 60);
const ccv = $('#chillCv'); ccv.width = W; ccv.height = H;
const cctx = ccv.getContext('2d');
const flames = [], cflakes = [], drops = [];
let shooting = null, lastChill = 0;
const STARS = Array.from({ length: 220 }, (_, i) => ({ x: rand(i * 1.3) * W, y: rand(i * 2.7) * H * 0.75, r: 0.4 + rand(i * 5.1) * 1.5, p: rand(i * 9.3) * 6 }));
const MILKY = Array.from({ length: 500 }, (_, i) => { const k = rand(i * 3.7); return { x: k * W, y: H * 0.62 - k * H * 0.5 + (rand(i * 8.1) - 0.5) * 90, a: 0.05 + rand(i * 4.4) * 0.25 }; });

function enterChill(scene) {
  if (!C.CHILL[scene] || !S) return;
  if (arc) { arc = null; $('#arcade').classList.add('hide'); }
  const was = chillScene;
  chillScene = scene;
  path = []; pending = null; fishing = null; keys.clear();
  $('#chill').classList.remove('hide');
  flames.length = 0; drops.length = 0;
  act('chill', { scene });
  if (was !== scene) startAmbience(scene);
  renderChillUI();
  if (!was) toast(`${C.CHILL[scene].icon} ${C.CHILL[scene].desc} · 상대도 같은 장면에 오면 함께 앉아요`);
}
function exitChill() {
  if (!chillScene) return;
  chillScene = '';
  $('#chill').classList.add('hide');
  act('chill', { scene: '' });
  stopAmbience();
  document.activeElement && document.activeElement.blur();
}
function renderChillUI() {
  const box = $('#chillScenes'); box.innerHTML = '';
  for (const [k, s] of Object.entries(C.CHILL)) {
    const b = el('button', k === chillScene ? 'on' : '', `${s.icon} ${s.name}`);
    b.title = s.desc;
    b.onclick = () => enterChill(k);
    box.appendChild(b);
  }
  $('#breathBtn').classList.toggle('on', breathOn);
  $('#chillVol').value = chillVol;
  renderChillWith();
}
function chillMates() {
  const seen = new Set([me.name]), out = [];
  for (const o of others) if (o.chill === chillScene && !seen.has(o.name)) { seen.add(o.name); out.push(o); }
  return out;
}
function renderChillWith() {
  if (!chillScene) return;
  const mates = chillMates();
  let html;
  if (mates.length) {
    const mine = others.find(o => o.pid === pid);
    const since = Math.max(mine ? mine.chillAt : 0, ...mates.map(m => m.chillAt || 0));
    const min = since ? Math.max(0, Math.floor((now() - since) / 60000)) : 0;
    html = `💞 ${mates.map(m => esc(m.name)).join(', ')}님과 함께 ${min}분째 · 1분마다 💗`;
  } else html = `혼자 쉬는 중 <button id="inviteBtn">💌 같이 하자고 부르기</button>`;
  if ($('#chillWith').dataset.h === html) return;
  $('#chillWith').dataset.h = html;
  $('#chillWith').innerHTML = html;
  const ib = $('#inviteBtn');
  if (ib) ib.onclick = () => act('chillInvite', { scene: chillScene });
}
function inviteToast(d) {
  const s = C.CHILL[d.scene];
  if (!s) return;
  const t = document.createElement('div');
  t.className = 'toast';
  t.textContent = `${s.icon} ${d.from}님이 같이 ${s.name} 하재요`;
  const b = el('button', 'tbtn', '같이 하기');
  b.onclick = () => { enterChill(d.scene); t.remove(); };
  t.appendChild(b);
  $('#toasts').appendChild(t);
  setTimeout(() => t.remove(), 12000);
  SFX.letter();
}

// --- 소리 (전부 즉석에서 만든 소리) ---
let amb = null, noiseB = null;
function noiseBuf(a) {
  if (noiseB) return noiseB;
  const b = a.createBuffer(1, a.sampleRate * 2, a.sampleRate), d = b.getChannelData(0);
  for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
  return (noiseB = b);
}
function startAmbience(scene) {
  stopAmbience();
  if (!soundOn || !scene) return;
  let a;
  try { a = audio(); } catch (e) { return; }
  const master = a.createGain();
  master.gain.value = 0;
  master.gain.setTargetAtTime(chillVol / 100, a.currentTime, 0.8);
  master.connect(a.destination);
  const nodes = [];
  const noise = (type, freq, q, vol) => {
    const s = a.createBufferSource(); s.buffer = noiseBuf(a); s.loop = true;
    const f = a.createBiquadFilter(); f.type = type; f.frequency.value = freq; f.Q.value = q;
    const g = a.createGain(); g.gain.value = vol;
    s.connect(f); f.connect(g); g.connect(master); s.start(0, Math.random() * 1.5); nodes.push(s);
    return g;
  };
  const lfo = (param, rate, depth) => {
    const o = a.createOscillator(); o.frequency.value = rate;
    const g = a.createGain(); g.gain.value = depth;
    o.connect(g); g.connect(param); o.start(); nodes.push(o);
  };
  const pad = (f, vol) => {
    const o = a.createOscillator(); o.type = 'sine'; o.frequency.value = f;
    const g = a.createGain(); g.gain.value = vol;
    o.connect(g); g.connect(master); o.start(); nodes.push(o);
    return g;
  };
  const blip = (f, len, vol, type = 'sine') => {
    const t = a.currentTime, o = a.createOscillator(), g = a.createGain();
    o.type = type; o.frequency.value = f;
    g.gain.setValueAtTime(0.0001, t); g.gain.exponentialRampToValueAtTime(vol, t + 0.02); g.gain.exponentialRampToValueAtTime(0.0001, t + len);
    o.connect(g); g.connect(master); o.start(t); o.stop(t + len + 0.05);
  };
  const crack = () => {
    const t = a.currentTime, s = a.createBufferSource(); s.buffer = noiseBuf(a);
    const f = a.createBiquadFilter(); f.type = 'highpass'; f.frequency.value = 1200 + Math.random() * 3000;
    const g = a.createGain(), v = 0.08 + Math.random() * 0.3, len = 0.015 + Math.random() * 0.05;
    g.gain.setValueAtTime(v, t); g.gain.exponentialRampToValueAtTime(0.0001, t + len);
    s.connect(f); f.connect(g); g.connect(master); s.start(t, Math.random() * 1.8, len + 0.02);
  };
  let timer = null;
  if (scene === 'fire') {
    const g = noise('lowpass', 380, 0.7, 0.4); lfo(g.gain, 0.3, 0.08);
    noise('bandpass', 1400, 0.9, 0.04);
    timer = setInterval(() => { if (Math.random() < 0.55) crack(); if (Math.random() < 0.08) { crack(); setTimeout(crack, 40); } }, 90);
  } else if (scene === 'sea') {
    const g = noise('lowpass', 650, 0.6, 0.28); lfo(g.gain, 0.11, 0.24);
    const g2 = noise('highpass', 2600, 0.5, 0.04); lfo(g2.gain, 0.11, 0.035);
    timer = setInterval(() => { if (Math.random() < 0.06) blip(1800 + Math.random() * 900, 0.18, 0.012, 'triangle'); }, 700);  // 갈매기 느낌
  } else if (scene === 'rain') {
    noise('bandpass', 2600, 0.35, 0.2); noise('lowpass', 450, 0.5, 0.1);
    timer = setInterval(() => { if (Math.random() < 0.5) blip(1600 + Math.random() * 1600, 0.06, 0.02); }, 300);
  } else if (scene === 'country') {
    timer = countryNight(a, master, noise, lfo);
  } else {
    const g = noise('lowpass', 260, 0.5, scene === 'aurora' ? 0.1 : 0.05); lfo(g.gain, 0.06, 0.05);
    const chord = scene === 'aurora' ? [110, 164.8, 220, 329.6] : [130.8, 196, 261.6];
    chord.forEach((f, i) => { const pg = pad(f, 0.016); lfo(pg.gain, 0.05 + i * 0.027, 0.012); });
    timer = setInterval(() => { if (Math.random() < 0.55) blip(SCALE[Math.floor(Math.random() * SCALE.length)] * (scene === 'aurora' ? 1 : 2), 2.4, 0.028, 'triangle'); }, 1600);
  }
  amb = { master, nodes, timer, a };
}
// 시골 밤 소리: 풀벌레(여치) 울음 + 귀뚜라미 + 논 개구리 + 멀리 소쩍새·부엉이 + 산들바람
function countryNight(a, master, noise, lfo) {
  const g0 = noise('lowpass', 320, 0.5, 0.1); lfo(g0.gain, 0.05, 0.06);            // 바람
  const drone = noise('bandpass', 6200, 9, 0.05); lfo(drone.gain, 31, 0.045);         // 여치 '찌르르르'
  lfo(drone.gain, 0.09, 0.02);
  const out = pan => {
    if (!a.createStereoPanner) return master;
    const p = a.createStereoPanner(); p.pan.value = pan; p.connect(master); return p;
  };
  // 새 소리는 골짜기 메아리처럼
  const birdBus = a.createGain(); birdBus.connect(master);
  const dl = a.createDelay(1); dl.delayTime.value = 0.42;
  const fb = a.createGain(); fb.gain.value = 0.32;
  const lp = a.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = 1700;
  birdBus.connect(dl); dl.connect(lp); lp.connect(fb); fb.connect(dl); lp.connect(master);
  const tone = (at, f0, f1, len, vol, dest, type = 'sine') => {
    const o = a.createOscillator(), g = a.createGain();
    o.type = type; o.frequency.setValueAtTime(f0, at); o.frequency.linearRampToValueAtTime(f1, at + len);
    g.gain.setValueAtTime(0.0001, at); g.gain.exponentialRampToValueAtTime(vol, at + 0.03);
    g.gain.setValueAtTime(vol, at + len * 0.6); g.gain.exponentialRampToValueAtTime(0.0001, at + len);
    o.connect(g); g.connect(dest); o.start(at); o.stop(at + len + 0.05);
  };
  // 귀뚜라미 '귀뚤귀뚤': 짧은 맥박 여러 번
  const chirp = (at, f, n, pan, vol) => {
    const o = a.createOscillator(), g = a.createGain();
    o.frequency.value = f; g.gain.setValueAtTime(0, at);
    for (let k = 0; k < n; k++) {
      const on = at + k * 0.048;
      g.gain.setValueAtTime(0, on); g.gain.linearRampToValueAtTime(vol, on + 0.007); g.gain.linearRampToValueAtTime(0, on + 0.032);
    }
    o.connect(g); g.connect(out(pan)); o.start(at); o.stop(at + n * 0.048 + 0.05);
  };
  // 개구리 '개굴개굴'
  const frog = (at, f, pan, vol) => {
    const o = a.createOscillator(), fl = a.createBiquadFilter(), g = a.createGain();
    o.type = 'square'; o.frequency.value = f;
    fl.type = 'bandpass'; fl.frequency.value = f * 2.2; fl.Q.value = 3;
    g.gain.setValueAtTime(0, at);
    const reps = 3 + Math.floor(Math.random() * 3);
    for (let r = 0; r < reps; r++) for (let k = 0; k < 2; k++) {
      const on = at + r * 0.3 + k * 0.1;
      g.gain.setValueAtTime(0, on); g.gain.linearRampToValueAtTime(vol, on + 0.012); g.gain.linearRampToValueAtTime(0, on + 0.065);
      o.frequency.setValueAtTime(f * (k ? 0.85 : 1), on);
    }
    o.connect(fl); fl.connect(g); g.connect(out(pan)); o.start(at); o.stop(at + reps * 0.3 + 0.1);
  };
  const crickets = [0, 1, 2, 3].map(i => ({ f: 4300 + i * 260 + Math.random() * 120, pan: [-0.7, 0.6, -0.2, 0.3][i], per: 0.55 + Math.random() * 0.4, n: 3 + (i % 2), vol: 0.04 + Math.random() * 0.03, next: a.currentTime + Math.random(), rest: 0 }));
  const bird = { next: a.currentTime + 4, left: 0 };
  let frogNext = a.currentTime + 2, owlNext = a.currentTime + 25 + Math.random() * 20;
  return setInterval(() => {
    const now = a.currentTime, ahead = now + 0.35;
    for (const c of crickets) {
      while (c.next < ahead) {
        if (c.rest > now) { c.next = c.rest; break; }
        chirp(c.next, c.f, c.n, c.pan, c.vol);
        c.next += c.per * (0.92 + Math.random() * 0.16);
        if (Math.random() < 0.03) c.rest = c.next + 2 + Math.random() * 5;
      }
    }
    if (frogNext < ahead) {
      const k = 1 + Math.floor(Math.random() * 3);
      for (let i = 0; i < k; i++) frog(frogNext + i * 0.17, 420 + Math.random() * 260, Math.random() * 1.6 - 0.8, 0.04 + Math.random() * 0.03);
      frogNext += 3 + Math.random() * 6;
    }
    // 소쩍새 '소쩍—소쩍' 몇 번 울고 한동안 쉼
    if (bird.next < ahead) {
      if (bird.left > 0) {
        tone(bird.next, 1260, 1210, 0.14, 0.09, birdBus);
        tone(bird.next + 0.25, 1110, 1060, 0.26, 0.1, birdBus);
        bird.left--; bird.next += 2.1 + Math.random() * 0.4;
      } else { bird.left = 4 + Math.floor(Math.random() * 5); bird.next += 10 + Math.random() * 18; }
    }
    // 아주 가끔 부엉이 '부-엉'
    if (owlNext < ahead) {
      tone(owlNext, 400, 380, 0.3, 0.1, birdBus); tone(owlNext + 0.45, 360, 330, 0.55, 0.1, birdBus);
      owlNext += 40 + Math.random() * 40;
    }
  }, 100);
}
function stopAmbience() {
  if (!amb) return;
  const { master, nodes, timer, a } = amb;
  amb = null;
  clearInterval(timer);
  try { master.gain.setTargetAtTime(0, a.currentTime, 0.25); } catch (e) { }
  setTimeout(() => { for (const n of nodes) { try { n.stop(); } catch (e) { } } try { master.disconnect(); } catch (e) { } }, 900);
}

// --- 장면 그리기 ---
function starField(c, t, n, maxY, alpha = 1) {
  for (let i = 0; i < n; i++) {
    const s = STARS[i];
    if (s.y > maxY) continue;
    const tw = 0.5 + 0.5 * Math.sin(t * 1.7 + s.p * 3);
    c.globalAlpha = (0.35 + tw * 0.65) * alpha;
    c.fillStyle = '#fff'; c.beginPath(); c.arc(s.x, s.y, s.r, 0, 7); c.fill();
  }
  c.globalAlpha = 1;
}
function hills(c, base, amp, col, seed) {
  c.fillStyle = col; c.beginPath(); c.moveTo(0, H);
  for (let x = 0; x <= W; x += 20) c.lineTo(x, base - Math.sin(x / 140 + seed) * amp - Math.sin(x / 57 + seed * 2) * amp * 0.35);
  c.lineTo(W, H); c.closePath(); c.fill();
}
function pines(c, base, col, seed) {
  c.fillStyle = col;
  for (let i = 0; i < 16; i++) {
    const x = rand(i * 7 + seed) * W, h = 40 + rand(i * 13 + seed) * 70;
    if (x > W * 0.3 && x < W * 0.7) continue;
    c.beginPath(); c.moveTo(x, base - h); c.lineTo(x - h * 0.28, base); c.lineTo(x + h * 0.28, base); c.closePath(); c.fill();
  }
}
function sceneFire(c, t, dt) {
  let g = c.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, '#060818'); g.addColorStop(0.6, '#181331'); g.addColorStop(1, '#231814');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  starField(c, t, 120, H * 0.55);
  pines(c, H * 0.74, '#0a0d18', 3);
  c.fillStyle = '#1b1310'; c.beginPath(); c.ellipse(W / 2, H * 0.95, W * 0.75, H * 0.32, 0, 0, 7); c.fill();
  const cx = W / 2, cy = H * 0.76;
  const flick = 0.88 + Math.sin(t * 13) * 0.05 + Math.sin(t * 7.3) * 0.05 + Math.random() * 0.03;
  g = c.createRadialGradient(cx, cy - 30, 0, cx, cy - 30, 360 * flick);
  g.addColorStop(0, 'rgba(255,150,60,.42)'); g.addColorStop(0.4, 'rgba(255,110,40,.14)'); g.addColorStop(1, 'rgba(255,100,40,0)');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  // 돌 + 장작
  for (let k = 0; k < 9; k++) { const a = Math.PI + k / 8 * Math.PI; c.fillStyle = k % 2 ? '#4a4048' : '#3a3238'; c.beginPath(); c.ellipse(cx + Math.cos(a) * 70, cy + 12 + Math.sin(a) * -10 + 8, 16, 9, 0, 0, 7); c.fill(); }
  c.save(); c.translate(cx, cy + 6);
  for (const r of [-0.35, 0.35, 0]) { c.save(); c.rotate(r); c.fillStyle = '#5a3a26'; rr(c, -58, -9, 116, 18, 9); c.fill(); c.fillStyle = '#7a5236'; c.fillRect(-54, -3, 108, 3); c.restore(); }
  c.restore();
  // 불꽃
  const n = Math.min(12, dt * 110 + (Math.random() < (dt * 110) % 1 ? 1 : 0));
  for (let i = 0; i < n; i++) flames.push({ x: cx + (Math.random() - 0.5) * 70, y: cy - 4, vx: (Math.random() - 0.5) * 24, vy: -(70 + Math.random() * 90), life: 0, max: 0.55 + Math.random() * 0.75, r: 14 + Math.random() * 18, s: Math.random() * 6, spark: Math.random() < 0.05 });
  c.globalCompositeOperation = 'lighter';
  for (let i = flames.length - 1; i >= 0; i--) {
    const p = flames[i];
    p.life += dt;
    if (p.life >= p.max * (p.spark ? 3 : 1)) { flames.splice(i, 1); continue; }
    p.x += (p.vx + Math.sin(t * 8 + p.s) * 14) * dt + (cx - p.x) * dt * (p.spark ? 0.2 : 1.6);
    p.y += p.vy * dt * (p.spark ? 1.6 : 1);
    if (p.spark) { c.fillStyle = `rgba(255,220,120,${1 - p.life / (p.max * 3)})`; c.fillRect(p.x, p.y, 2, 2); continue; }
    const k = p.life / p.max, rad = p.r * (1 - k * 0.8);
    const col = k < 0.25 ? '255,236,170' : k < 0.55 ? '255,160,50' : '220,70,30';
    c.fillStyle = `rgba(${col},${(1 - k) * 0.42})`;
    c.beginPath(); c.arc(p.x, p.y, rad, 0, 7); c.fill();
  }
  c.globalCompositeOperation = 'source-over';
  return { cx, seatY: H * 0.8, gap: 270 };
}
function sceneSea(c, t) {
  const hz = H * 0.52;
  let g = c.createLinearGradient(0, 0, 0, hz);
  g.addColorStop(0, '#2a2c6b'); g.addColorStop(0.55, '#c46a98'); g.addColorStop(1, '#ffb468');
  c.fillStyle = g; c.fillRect(0, 0, W, hz);
  starField(c, t, 50, hz * 0.4, 0.6);
  // 해
  const sx = W / 2, sy = hz + 18 - ((t * 0.4) % 30);
  g = c.createRadialGradient(sx, sy, 10, sx, sy, 200); g.addColorStop(0, 'rgba(255,220,140,.75)'); g.addColorStop(1, 'rgba(255,170,120,0)');
  c.fillStyle = g; c.fillRect(0, 0, W, hz);
  c.save(); c.beginPath(); c.rect(0, 0, W, hz); c.clip();
  c.fillStyle = '#ffd98a'; c.beginPath(); c.arc(sx, sy, 48, 0, 7); c.fill(); c.restore();
  // 구름
  c.fillStyle = 'rgba(255,190,200,.35)';
  for (let i = 0; i < 4; i++) { const x = ((i * 260 + t * 6) % (W + 300)) - 150, y = 60 + i * 38; c.beginPath(); c.ellipse(x, y, 90, 12, 0, 0, 7); c.ellipse(x + 50, y - 8, 60, 12, 0, 0, 7); c.fill(); }
  // 바다
  g = c.createLinearGradient(0, hz, 0, H); g.addColorStop(0, '#f39a83'); g.addColorStop(0.35, '#6d5a9c'); g.addColorStop(1, '#283e78');
  c.fillStyle = g; c.fillRect(0, hz, W, H - hz);
  // 해 그림자 반짝임
  for (let i = 0; i < 16; i++) {
    const y = hz + 6 + i * 9, w = 70 - i * 3 + Math.sin(t * 3 + i) * 12;
    c.fillStyle = `rgba(255,220,150,${0.55 - i * 0.03})`; c.fillRect(sx - w / 2 + Math.sin(t * 2 + i * 1.3) * 6, y, w, 2);
  }
  c.strokeStyle = 'rgba(255,255,255,.18)'; c.lineWidth = 1.5;
  for (let k = 0; k < 6; k++) { c.beginPath(); for (let x = 0; x <= W; x += 12) c.lineTo(x, hz + 30 + k * 26 + Math.sin(x / 50 + t * (0.8 + k * 0.1) + k) * 3); c.stroke(); }
  // 모래사장 + 밀려오는 파도
  const wash = Math.sin(t * 0.69) * 14;
  c.fillStyle = '#e7c19a'; c.beginPath(); c.moveTo(0, H);
  for (let x = 0; x <= W; x += 16) c.lineTo(x, H * 0.84 + Math.sin(x / 120) * 8);
  c.lineTo(W, H); c.fill();
  c.fillStyle = 'rgba(255,255,255,.55)'; c.beginPath(); c.moveTo(0, H);
  for (let x = 0; x <= W; x += 16) c.lineTo(x, H * 0.84 + Math.sin(x / 120) * 8 + wash - 4 + Math.sin(x / 30 + t * 2) * 2);
  for (let x = W; x >= 0; x -= 16) c.lineTo(x, H * 0.84 + Math.sin(x / 120) * 8 + wash + 4);
  c.fill();
  // 새
  c.strokeStyle = 'rgba(60,40,70,.6)'; c.lineWidth = 1.5;
  for (let i = 0; i < 3; i++) { const x = ((t * 18 + i * 90) % (W + 100)) - 50, y = 120 + i * 18 + Math.sin(t + i) * 6, f = Math.sin(t * 6 + i) * 4; c.beginPath(); c.moveTo(x - 8, y - f); c.lineTo(x, y); c.lineTo(x + 8, y - f); c.stroke(); }
  return { cx: W / 2, seatY: H * 0.93, gap: 160 };
}
function sceneRain(c, t, dt) {
  c.fillStyle = '#3b2f3c'; c.fillRect(0, 0, W, H);
  const wx = W * 0.18, wy = H * 0.07, ww = W * 0.64, wh = H * 0.56;
  let g = c.createLinearGradient(0, wy, 0, wy + wh); g.addColorStop(0, '#1b2440'); g.addColorStop(1, '#2d3a5c');
  c.fillStyle = g; c.fillRect(wx, wy, ww, wh);
  c.save(); c.beginPath(); c.rect(wx, wy, ww, wh); c.clip();
  // 바깥 불빛 (흐릿한 동그라미)
  for (let i = 0; i < 18; i++) {
    const x = wx + rand(i * 3.3) * ww, y = wy + wh * 0.55 + rand(i * 5.9) * wh * 0.45, r = 8 + rand(i * 2.2) * 18;
    const cols = ['255,200,120', '255,150,170', '150,200,255'];
    g = c.createRadialGradient(x, y, 0, x, y, r); g.addColorStop(0, `rgba(${cols[i % 3]},.45)`); g.addColorStop(1, `rgba(${cols[i % 3]},0)`);
    c.fillStyle = g; c.beginPath(); c.arc(x, y, r, 0, 7); c.fill();
  }
  c.strokeStyle = 'rgba(190,210,255,.35)'; c.lineWidth = 1;
  c.beginPath();
  for (let i = 0; i < 90; i++) { const x = wx + ((rand(i * 1.7) * ww + t * 40) % ww), y = wy + ((rand(i * 4.1) * wh + t * 520 * (0.7 + rand(i) * 0.5)) % wh); c.moveTo(x, y); c.lineTo(x - 3, y + 14); }
  c.stroke();
  // 유리에 맺혀 흘러내리는 물방울
  if (drops.length < 60 && Math.random() < dt * 25) drops.push({ x: wx + Math.random() * ww, y: wy + Math.random() * wh * 0.6, r: 1.5 + Math.random() * 3, v: 0, st: Math.random() < 0.3 });
  for (let i = drops.length - 1; i >= 0; i--) {
    const d = drops[i];
    if (d.st) { d.v = Math.min(90, d.v + dt * 40 * d.r); d.y += d.v * dt; }
    if (d.y > wy + wh) { drops.splice(i, 1); continue; }
    c.fillStyle = 'rgba(210,225,255,.35)'; c.beginPath(); c.arc(d.x, d.y, d.r, 0, 7); c.fill();
    c.fillStyle = 'rgba(255,255,255,.6)'; c.fillRect(d.x - d.r * 0.4, d.y - d.r * 0.5, 1, 1);
    if (d.st) { c.fillStyle = 'rgba(210,225,255,.12)'; c.fillRect(d.x - 0.5, d.y - 30, 1, 30); }
  }
  c.restore();
  // 창틀
  c.strokeStyle = '#6b4a3a'; c.lineWidth = 12; c.strokeRect(wx, wy, ww, wh);
  c.lineWidth = 6; c.beginPath(); c.moveTo(wx + ww / 2, wy); c.lineTo(wx + ww / 2, wy + wh); c.moveTo(wx, wy + wh / 2); c.lineTo(wx + ww, wy + wh / 2); c.stroke();
  c.fillStyle = '#7d5947'; c.fillRect(wx - 16, wy + wh + 2, ww + 32, 12);
  // 스탠드 불빛
  g = c.createRadialGradient(W * 0.9, H * 0.45, 0, W * 0.9, H * 0.45, 330);
  g.addColorStop(0, 'rgba(255,200,120,.38)'); g.addColorStop(1, 'rgba(255,200,120,0)');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  emoji2(c, '🛋️', W / 2, H * 0.86, 210, 1);
  emoji2(c, '🪴', W * 0.08, H * 0.72, 60, 1);
  emoji2(c, '💡', W * 0.9, H * 0.42, 38, 1);
  // 따뜻한 차
  const mx = W / 2 + 4, my = H * 0.73;
  emoji2(c, '☕', mx, my, 24, 1);
  for (let k = 0; k < 3; k++) { c.strokeStyle = `rgba(255,255,255,${0.25 - k * 0.06})`; c.lineWidth = 2; c.beginPath(); for (let y = 0; y < 26; y += 2) c.lineTo(mx - 4 + k * 4 + Math.sin(y / 5 + t * 2 + k) * 3, my - 16 - y); c.stroke(); }
  return { cx: W / 2, seatY: H * 0.8, gap: 130 };
}
function sceneStars(c, t, dt) {
  const g = c.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, '#02030f'); g.addColorStop(0.6, '#0d1440'); g.addColorStop(1, '#2a1f4f');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  for (const m of MILKY) { c.fillStyle = `rgba(220,210,255,${m.a})`; c.fillRect(m.x, m.y, 1.2, 1.2); }
  starField(c, t, 220, H * 0.8);
  // 별똥별
  if (!shooting && Math.random() < dt / 6) shooting = { x: Math.random() * W * 0.7 + W * 0.15, y: Math.random() * H * 0.3, vx: 420 + Math.random() * 200, vy: 170 + Math.random() * 90, life: 0 };
  if (shooting) {
    const s = shooting; s.life += dt; s.x += s.vx * dt; s.y += s.vy * dt;
    const gr = c.createLinearGradient(s.x, s.y, s.x - s.vx * 0.25, s.y - s.vy * 0.25);
    gr.addColorStop(0, 'rgba(255,255,255,.95)'); gr.addColorStop(1, 'rgba(255,255,255,0)');
    c.strokeStyle = gr; c.lineWidth = 2; c.beginPath(); c.moveTo(s.x, s.y); c.lineTo(s.x - s.vx * 0.25, s.y - s.vy * 0.25); c.stroke();
    if (s.life > 1.3) shooting = null;
  }
  hills(c, H * 0.82, 26, '#11163a', 1); hills(c, H * 0.9, 16, '#090c24', 4);
  return { cx: W / 2, seatY: H * 0.86, gap: 160, wish: true };
}
function sceneAurora(c, t, dt) {
  let g = c.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, '#010613'); g.addColorStop(0.55, '#061c34'); g.addColorStop(1, '#0d2a3d');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  starField(c, t, 160, H * 0.7, 0.8);
  // 오로라 커튼
  c.globalCompositeOperation = 'lighter';
  const bands = [
    { base: 0.2, amp: 46, col: [90, 255, 170], h: 150, sp: 0.16, ph: 0 },
    { base: 0.3, amp: 34, col: [60, 220, 210], h: 120, sp: -0.12, ph: 2 },
    { base: 0.16, amp: 30, col: [190, 110, 255], h: 80, sp: 0.09, ph: 4 },
  ];
  for (const b of bands) {
    for (let x = 0; x <= W; x += 7) {
      const y0 = H * b.base + Math.sin(x * 0.0045 + t * b.sp + b.ph) * b.amp + Math.sin(x * 0.012 - t * b.sp * 1.7) * b.amp * 0.4;
      const hh = b.h * (0.7 + 0.3 * Math.sin(x * 0.02 + t * 0.6 + b.ph));
      const a = Math.max(0, 0.1 + 0.08 * Math.sin(x * 0.03 + t * 0.9 + b.ph) + 0.05 * Math.sin(x * 0.007 - t * 0.4));
      const gr = c.createLinearGradient(0, y0, 0, y0 + hh);
      gr.addColorStop(0, `rgba(${b.col},0)`); gr.addColorStop(0.25, `rgba(${b.col},${a})`); gr.addColorStop(1, `rgba(${b.col},0)`);
      c.fillStyle = gr; c.fillRect(x, y0, 7, hh);
    }
  }
  c.globalCompositeOperation = 'source-over';
  // 눈 덮인 산 + 나무 + 오두막
  c.fillStyle = '#0d1b2a'; c.beginPath(); c.moveTo(0, H * 0.72);
  for (const [x, y] of [[0.1, 0.55], [0.22, 0.66], [0.38, 0.5], [0.55, 0.66], [0.7, 0.53], [0.86, 0.64], [1, 0.58]]) c.lineTo(W * x, H * y);
  c.lineTo(W, H); c.lineTo(0, H); c.fill();
  c.fillStyle = 'rgba(220,235,255,.55)';
  for (const [x, y] of [[0.1, 0.55], [0.38, 0.5], [0.7, 0.53]]) { c.beginPath(); c.moveTo(W * x, H * y); c.lineTo(W * x - 24, H * y + 26); c.lineTo(W * x + 24, H * y + 26); c.fill(); }
  g = c.createLinearGradient(0, H * 0.72, 0, H); g.addColorStop(0, '#c9d9ec'); g.addColorStop(1, '#8fa7c6');
  c.fillStyle = g; c.beginPath(); c.moveTo(0, H);
  for (let x = 0; x <= W; x += 20) c.lineTo(x, H * 0.76 + Math.sin(x / 160) * 10);
  c.lineTo(W, H); c.fill();
  pines(c, H * 0.78, '#0a1622', 9);
  // 오두막 불빛
  const hx = W * 0.82, hy = H * 0.74;
  c.fillStyle = '#3b2a22'; c.fillRect(hx - 34, hy - 30, 68, 32);
  c.fillStyle = '#e8eef7'; c.beginPath(); c.moveTo(hx - 44, hy - 28); c.lineTo(hx, hy - 58); c.lineTo(hx + 44, hy - 28); c.fill();
  c.fillStyle = '#ffcf7a'; c.fillRect(hx - 12, hy - 22, 14, 12);
  g = c.createRadialGradient(hx - 5, hy - 16, 0, hx - 5, hy - 16, 70); g.addColorStop(0, 'rgba(255,200,110,.35)'); g.addColorStop(1, 'rgba(255,200,110,0)');
  c.fillStyle = g; c.fillRect(hx - 80, hy - 90, 160, 160);
  // 눈송이
  if (cflakes.length < 70) cflakes.push({ x: Math.random() * W, y: -5, r: 0.8 + Math.random() * 1.8, s: 14 + Math.random() * 20, w: Math.random() * 6 });
  c.fillStyle = 'rgba(255,255,255,.8)';
  for (let i = cflakes.length - 1; i >= 0; i--) { const f = cflakes[i]; f.y += f.s * dt; f.w += dt; if (f.y > H) { cflakes.splice(i, 1); continue; } c.beginPath(); c.arc(f.x + Math.sin(f.w) * 8, f.y, f.r, 0, 7); c.fill(); }
  return { cx: W * 0.42, seatY: H * 0.9, gap: 160, wish: true };
}
const BUGS = Array.from({ length: 26 }, (_, i) => ({ x: rand(i * 4.7) * W, y: H * 0.5 + rand(i * 6.3) * H * 0.35, p: rand(i * 2.9) * 6 }));
function sceneCountry(c, t, dt) {
  const fy = H * 0.58;
  let g = c.createLinearGradient(0, 0, 0, fy);
  g.addColorStop(0, '#040920'); g.addColorStop(0.7, '#121d47'); g.addColorStop(1, '#27315f');
  c.fillStyle = g; c.fillRect(0, 0, W, fy + 2);
  starField(c, t, 180, H * 0.45, 0.9);
  // 보름달
  const mx = W * 0.78, my = H * 0.15;
  g = c.createRadialGradient(mx, my, 20, mx, my, 150); g.addColorStop(0, 'rgba(255,240,200,.28)'); g.addColorStop(1, 'rgba(255,240,200,0)');
  c.fillStyle = g; c.fillRect(mx - 150, my - 150, 300, 300);
  c.fillStyle = '#fff4d2'; c.beginPath(); c.arc(mx, my, 26, 0, 7); c.fill();
  c.fillStyle = 'rgba(220,205,160,.35)'; c.beginPath(); c.arc(mx - 8, my - 5, 6, 0, 7); c.arc(mx + 9, my + 7, 4, 0, 7); c.fill();
  // 달 앞을 지나는 얇은 구름
  c.fillStyle = 'rgba(160,170,210,.14)';
  for (let i = 0; i < 3; i++) { const x = ((i * 330 + t * 5) % (W + 300)) - 150, y = 70 + i * 34; c.beginPath(); c.ellipse(x, y, 110, 9, 0, 0, 7); c.fill(); }
  // 먼 산
  hills(c, H * 0.5, 30, '#1a2147', 2); hills(c, H * 0.56, 18, '#131a37', 5);
  // 물 댄 논 + 달그림자
  g = c.createLinearGradient(0, fy, 0, H * 0.8); g.addColorStop(0, '#22305c'); g.addColorStop(1, '#0e1630');
  c.fillStyle = g; c.fillRect(0, fy, W, H * 0.8 - fy);
  for (let i = 0; i < 11; i++) {
    const y = fy + 6 + i * 8, w = 46 - i * 2.5 + Math.sin(t * 2 + i) * 7;
    c.fillStyle = `rgba(255,240,200,${0.34 - i * 0.025})`; c.fillRect(mx - w / 2 + Math.sin(t * 1.4 + i * 1.3) * 3, y, w, 1.6);
  }
  c.fillStyle = '#121a2c';                       // 논두렁
  c.fillRect(0, fy + 34, W, 5); c.fillRect(0, fy + 82, W, 6);
  c.strokeStyle = '#2d4a3c'; c.lineWidth = 1.5;   // 모
  c.beginPath();
  for (let r = 0; r < 6; r++) {
    const y = fy + 14 + r * 15, hgt = 5 + r * 1.6;
    for (let x = (r % 2) * 12 + 6; x < W; x += 24) {
      const sw = Math.sin(t * 0.9 + x * 0.05 + r) * 1.5;
      c.moveTo(x, y); c.lineTo(x - 2 + sw, y - hgt); c.moveTo(x, y); c.lineTo(x + 2 + sw, y - hgt);
    }
  }
  c.stroke();
  // 시골집 (창문에 불)
  const hx = W * 0.12, hy = fy + 6;
  g = c.createRadialGradient(hx + 20, hy - 22, 0, hx + 20, hy - 22, 120); g.addColorStop(0, 'rgba(255,200,110,.3)'); g.addColorStop(1, 'rgba(255,200,110,0)');
  c.fillStyle = g; c.fillRect(hx - 110, hy - 140, 260, 240);
  c.fillStyle = '#21180f'; c.fillRect(hx - 60, hy - 46, 140, 46);
  c.fillStyle = '#ffcf7a'; c.fillRect(hx + 6, hy - 36, 28, 20);
  c.fillStyle = '#21180f'; c.fillRect(hx + 19, hy - 36, 2, 20); c.fillRect(hx + 6, hy - 27, 28, 2);
  c.fillStyle = '#151524'; c.beginPath();           // 기와지붕 (끝이 살짝 들림)
  c.moveTo(hx - 86, hy - 58); c.quadraticCurveTo(hx + 10, hy - 40, hx + 106, hy - 58);
  c.lineTo(hx + 72, hy - 82); c.lineTo(hx - 52, hy - 82); c.closePath(); c.fill();
  // 감나무
  c.fillStyle = '#0c1220'; c.fillRect(hx + 132, hy - 70, 6, 72);
  c.beginPath(); c.arc(hx + 135, hy - 86, 34, 0, 7); c.arc(hx + 112, hy - 72, 22, 0, 7); c.arc(hx + 160, hy - 70, 22, 0, 7); c.fill();
  c.fillStyle = '#e8873a';
  for (const [dx, dy] of [[-14, -96], [10, -78], [22, -94], [-26, -70], [30, -68]]) { c.beginPath(); c.arc(hx + 135 + dx, hy + dy, 3.4, 0, 7); c.fill(); }
  // 전봇대 + 전깃줄
  const px = W * 0.4;
  c.strokeStyle = '#0b0f1c'; c.lineWidth = 5; c.beginPath(); c.moveTo(px, fy + 10); c.lineTo(px, fy - 150); c.stroke();
  c.lineWidth = 3; c.beginPath(); c.moveTo(px - 18, fy - 138); c.lineTo(px + 18, fy - 138); c.stroke();
  c.strokeStyle = 'rgba(10,14,26,.8)'; c.lineWidth = 1;
  for (const s of [-16, 16]) {
    c.beginPath(); c.moveTo(-10, fy - 120 + s * 0.3); c.quadraticCurveTo(px / 2, fy - 100, px + s, fy - 138);
    c.quadraticCurveTo((px + W) / 2, fy - 112, W + 10, fy - 128 + s * 0.3); c.stroke();
  }
  // 반딧불이
  c.globalCompositeOperation = 'lighter';
  for (const b of BUGS) {
    const x = (b.x + Math.sin(t * 0.35 + b.p) * 50 + W) % W, y = b.y + Math.cos(t * 0.27 + b.p * 2) * 26;
    const s = Math.max(0, Math.sin(t * 1.6 + b.p * 3));
    if (s < 0.05) continue;
    g = c.createRadialGradient(x, y, 0, x, y, 9); g.addColorStop(0, `rgba(210,255,120,${0.75 * s})`); g.addColorStop(1, 'rgba(210,255,120,0)');
    c.fillStyle = g; c.fillRect(x - 9, y - 9, 18, 18);
  }
  c.globalCompositeOperation = 'source-over';
  // 앞마당 풀밭
  c.fillStyle = '#0b120e'; c.fillRect(0, H * 0.8, W, H * 0.2);
  c.strokeStyle = '#0b120e'; c.lineWidth = 2; c.beginPath();
  for (let x = 0; x < W; x += 7) { const h = 10 + rand(x) * 16, sw = Math.sin(t * 1.1 + x * 0.03) * 3; c.moveTo(x, H * 0.8 + 1); c.quadraticCurveTo(x + sw * 0.5, H * 0.8 - h / 2, x + sw, H * 0.8 - h); }
  c.stroke();
  // 평상 + 수박 + 모기향
  const cx = W / 2, seat = Math.min(H * 0.86, H - 140), py = seat + 22;
  c.fillStyle = '#4a3222'; c.fillRect(cx - 214, py + 14, 10, 46); c.fillRect(cx + 204, py + 14, 10, 46); c.fillRect(cx - 6, py + 14, 10, 40);
  c.fillStyle = '#7a5538'; rr(c, cx - 230, py, 460, 16, 4); c.fill();
  c.fillStyle = '#5f412b'; for (let x = cx - 222; x < cx + 226; x += 28) c.fillRect(x, py + 2, 2, 12);
  emoji2(c, '🍉', cx, py - 6, 26, 1);
  const kx = cx + 196, ky = py - 6;
  emoji2(c, '🌀', kx, ky, 18, 0.9);
  for (let k = 0; k < 2; k++) {
    c.strokeStyle = `rgba(220,220,235,${0.22 - k * 0.08})`; c.lineWidth = 1.5; c.beginPath();
    for (let y = 0; y < 50; y += 2) c.lineTo(kx + Math.sin(y / 7 + t * 1.3 + k * 2) * (3 + y / 10), ky - 10 - y);
    c.stroke();
  }
  return { cx, seatY: seat, gap: 150 };
}
function emoji2(c, ch, x, y, size, alpha) {
  emojiOn(c, ch, x, y, size, alpha);
}
// 고마움 등불: 최근 것들이 천천히 떠오름
function drawLanterns(c, t) {
  const list = (S.lanterns || []).slice(-9);
  c.font = `12px ${UI_FONT}`;
  list.forEach((l, i) => {
    const seed = l.id;
    const span = H + 140, age = (now() - l.at) / 1000;
    const y = H + 30 - ((age < 60 ? age * 9 : (t * 9 + rand(seed) * span)) % span);
    const x = 70 + rand(seed * 1.7) * (W - 140) + Math.sin(t * 0.5 + seed) * 18;
    const g = c.createRadialGradient(x, y, 0, x, y, 42); g.addColorStop(0, 'rgba(255,180,90,.35)'); g.addColorStop(1, 'rgba(255,180,90,0)');
    c.fillStyle = g; c.beginPath(); c.arc(x, y, 42, 0, 7); c.fill();
    emoji2(c, '🏮', x, y, 22, 0.95);
    c.fillStyle = 'rgba(255,245,230,.85)'; c.textAlign = 'center'; c.textBaseline = 'top';
    c.fillText(l.text.length > 16 ? l.text.slice(0, 16) + '…' : l.text, x, y + 16);
  });
}
// 함께 숨쉬기: 서버 시계 기준이라 둘이 같은 박자
function drawBreath(c) {
  const cyc = 14000, k = ((now() % cyc) + cyc) % cyc / 1000;
  let s, txt;
  if (k < 4) { s = 0.45 + 0.55 * (k / 4); txt = '들이쉬고…'; }
  else if (k < 8) { s = 1; txt = '잠깐 멈추고…'; }
  else { s = 1 - 0.55 * ((k - 8) / 6); txt = '천천히 내쉬고…'; }
  const x = W / 2, y = H * 0.34, r = 78 * s;
  const g = c.createRadialGradient(x, y, 0, x, y, r);
  g.addColorStop(0, 'rgba(255,255,255,.22)'); g.addColorStop(1, 'rgba(255,255,255,.04)');
  c.fillStyle = g; c.beginPath(); c.arc(x, y, r, 0, 7); c.fill();
  c.strokeStyle = 'rgba(255,255,255,.55)'; c.lineWidth = 2; c.beginPath(); c.arc(x, y, r, 0, 7); c.stroke();
  c.fillStyle = 'rgba(255,255,255,.9)'; c.font = `bold 17px ${UI_FONT}`; c.textAlign = 'center'; c.textBaseline = 'middle';
  c.fillText(txt, x, y);
}
function drawChill(tMs) {
  const t = tMs / 1000;
  const dt = lastChill ? Math.min(0.05, t - lastChill) : 0.016; lastChill = t;
  const c = cctx;
  const fn = { fire: sceneFire, sea: sceneSea, rain: sceneRain, stars: sceneStars, aurora: sceneAurora, country: sceneCountry }[chillScene];
  const lay = fn(c, t, dt);
  if (chillScene !== 'rain') drawLanterns(c, t);
  // 둘이 나란히 앉은 모습 (2배 크기)
  const mates = chillMates();
  const srv = others.find(p => p.pid === pid);
  const people = [{ ...self, name: me.name, color: me.color, acc: me.acc, moving: false, say: srv && srv.say, sayAt: srv && srv.sayAt, emote: srv && srv.emote, emoteAt: srv && srv.emoteAt }]
    .concat(mates.map(m => ({ ...m, moving: false })));
  const real = ctx; ctx = c;
  people.forEach((p, i) => {
    const n = people.length, off = n === 1 ? -lay.gap / 2 : (i - (n - 1) / 2) * lay.gap;
    const x = lay.cx + off;
    c.save(); c.translate(x, Math.min(lay.seatY, H - 140)); c.scale(2, 2);
    drawCharacter({ ...p, x: 0, y: 0, dir: off < 0 ? 'r' : 'l' }, t * 0.3, p.name === me.name);
    c.restore();
  });
  // 둘 사이 하트
  if (people.length > 1 && Math.sin(t * 1.4) > 0.2) emoji2(c, '💗', lay.cx, Math.min(lay.seatY, H - 140) - 110 - Math.sin(t * 1.4) * 8, 20, 0.85);
  ctx = real;
  if (chillScene === 'rain') drawLanterns(c, t);
  if (breathOn) drawBreath(c);
  if (lay.wish && shooting) { c.fillStyle = 'rgba(255,255,255,.75)'; c.font = `13px ${UI_FONT}`; c.textAlign = 'center'; c.fillText('🌠 지금 눌러서 소원 빌기', W / 2, H * 0.12); }
}
$('#chillBtn').onclick = () => (chillScene ? exitChill() : enterChill(self.map === 'beach' ? 'sea' : self.map === 'forest' ? 'fire' : C.weather(todayKey()) === 'snow' ? 'aurora' : 'fire'));
$('#chillExit').onclick = exitChill;
$('#breathBtn').onclick = () => { breathOn = !breathOn; renderChillUI(); };
$('#chillVol').oninput = e => {
  chillVol = Number(e.target.value); localStorage.setItem('ourhome.chillVol', chillVol);
  if (amb) amb.master.gain.setTargetAtTime(chillVol / 100, amb.a.currentTime, 0.1);
};
$('#lanternBtn').onclick = async () => {
  const t = $('#lanternIn').value.trim();
  if (!t) { $('#lanternIn').focus(); return; }
  if (await act('lantern', { text: t })) { $('#lanternIn').value = ''; SFX.letter(); }
};
ccv.addEventListener('click', () => {
  if (shooting && (chillScene === 'stars' || chillScene === 'aurora')) { shooting = null; toast('🌠 소원을 빌었어요. 꼭 이루어지길 ✨'); SFX.coin(); }
});
setInterval(renderChillWith, 1000);

// ---------- 🕹️ 오락실 (별똥별 받기 · 짝 맞추기 · 하트 리듬) ----------
// 우리집과 다른 느낌의 짧은 게임. 둘이 동시에 하면 서로 점수가 보이고 코인 1.5배 (서버)
let arc = null, arcLoop = false, arcLast = 0, arcLiveAt = 0, walkOn = false;
const acv = $('#arcCv'); acv.width = W; acv.height = H;
const ac = acv.getContext('2d');
const arcKeys = new Set();
const ARC_STARS = Array.from({ length: 120 }, (_, i) => ({ x: rand(i * 2.1) * W, y: rand(i * 4.3) * H, r: 0.5 + rand(i * 7.7) * 1.6, p: rand(i * 3.9) * 6, z: 0.3 + rand(i * 1.7) }));
const MELODY = [523.3, 587.3, 659.3, 784.0, 880.0, 784.0, 659.3, 587.3, 523.3, 659.3, 784.0, 1046.5, 880.0, 784.0, 659.3, 784.0];

function openArcade(game) {
  if (!S) return;
  if (chillScene) exitChill();
  path = []; pending = null; fishing = null; keys.clear();
  arc = { game: C.ARCADE[game] ? game : (arc && arc.game) || 'stars', phase: 'menu' };
  $('#arcade').classList.remove('hide');
  renderArcUI();
  if (!arcLoop) { arcLoop = true; arcLast = performance.now(); requestAnimationFrame(arcFrame); }
}
function closeArcade() {
  if (!arc) return;
  if (arc.phase === 'play' && !confirm('게임을 그만둘까요? 점수는 저장되지 않아요')) return;
  arc = null;
  $('#arcade').classList.add('hide');
  arcKeys.clear();
}
function renderArcUI() {
  const box = $('#arcGames'); box.innerHTML = '';
  for (const [k, g] of Object.entries(C.ARCADE)) {
    const b = el('button', arc && k === arc.game ? 'on' : '', `${g.icon} ${g.name}`);
    b.title = g.desc;
    b.onclick = () => { if (arc && arc.phase === 'play') return; arc = { game: k, phase: 'menu' }; renderArcUI(); };
    box.appendChild(b);
  }
}
function arcMate() {
  if (!me) return null;
  return others.find(o => o.name !== me.name && o.arc && now() - o.arc.at < 8000) || null;
}
function arcBest(game, name) { return ((S.arcade && S.arcade.best && S.arcade.best[game]) || {})[name] || 0; }
function arcToday(name) { const d = S.arcade && S.arcade.day; return d && d.date === todayKey() ? (d.n[name] || 0) : 0; }

function arcStart() {
  const g = arc.game;
  const base = { game: g, phase: 'play', score: 0, combo: 0, best: 0, pops: [], shake: 0, clock: 0 };
  if (g === 'stars') Object.assign(base, { bx: W / 2, items: [], spawn: 0.4, time: 60, lives: 3, slow: 0, mx: null });
  if (g === 'cards') {
    const pool = ['🐈', '🐕', '🐰', '🦊', '🐼', '🐧', '🍓', '🌻', '🍰', '🎁', '🌙', '⭐', '🐳', '🍄', '🎈', '🦄', '🐢', '🍩'];
    for (let i = pool.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [pool[i], pool[j]] = [pool[j], pool[i]]; }
    const deck = pool.slice(0, 8).flatMap(e => [e, e]);
    for (let i = deck.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [deck[i], deck[j]] = [deck[j], deck[i]]; }
    Object.assign(base, { cards: deck.map(e => ({ e, open: false, done: false, f: 0, doneAt: 0 })), sel: [], moves: 0, lock: 0, peek: 1.6 });
    base.cards.forEach(c => { c.open = true; });   // 처음 1.6초 살짝 보여 주기
  }
  if (g === 'puzzle') {
    const n = 3, tiles = [...Array(n * n).keys()];   // 마지막(8)이 빈칸
    let empty = n * n - 1;
    for (let k = 0; k < 160; k++) {   // 풀 수 있게 빈칸을 무작위로 움직여 섞음
      const ex = empty % n, ey = Math.floor(empty / n), nb = [];
      if (ex > 0) nb.push(empty - 1); if (ex < n - 1) nb.push(empty + 1); if (ey > 0) nb.push(empty - n); if (ey < n - 1) nb.push(empty + n);
      const j = nb[Math.floor(Math.random() * nb.length)];
      [tiles[empty], tiles[j]] = [tiles[j], tiles[empty]]; empty = j;
    }
    Object.assign(base, { n, tiles, moves: 0, img: puzzleImage(), anim: {} });
  }
  if (g === 'tower') Object.assign(base, { layers: [{ x: W / 2 - 110, w: 220, c: 0 }], cur: null, cam: 0, crumbs: [], perfect: 0, speed: 190 });
  if (g === 'balloon') Object.assign(base, { balloons: [], spawn: 0.3, time: 45, lives: 3, darts: [] });
  if (g === 'hearts') Object.assign(base, { hearts: [], nextBeat: 1.2, lives: 5, time: 60, mi: 0, pulse: 0, judge: null, travel: 1.7 });
  arc = base;
  beep([523, 659, 784], 'triangle');
}
async function arcEnd(reason) {
  if (arc.phase !== 'play') return;
  arc.phase = 'over'; arc.reason = reason; arc.result = null; arc.overAt = performance.now();
  const score = Math.max(0, Math.floor(arc.score));
  const r = await act('arcade', { game: arc.game, score, fever: !!arc.hadFever });
  if (arc && arc.phase === 'over') arc.result = r ? r.data : { coins: 0 };
  if (r && r.data && r.data.newBest) celebrate(`${C.ARCADE[arc.game].icon} 최고 기록 ${score}점!`);
}
function arcPop(x, y, text, color = '#fff', size = 20) { arc.pops.push({ x, y, text, color, size, life: 0.9 }); }

// --- 입력 ---
// --- 우리 사진 퍼즐 ---
function puzzleImage() {
  const ph = S.photos && S.photos[S.photos.length - 1];
  const src = document.createElement('canvas'); src.width = 420; src.height = 420;
  const g = src.getContext('2d');
  // 사진이 없거나 아직 안 불러왔으면 지금 우리집 그림
  const sz = Math.min(cv.width, cv.height);
  g.drawImage(cv, (cv.width - sz) / 2, 0, sz, sz, 0, 0, 420, 420);
  if (ph) {
    const im = new Image();
    im.onload = () => { const s2 = Math.min(im.width, im.height); g.drawImage(im, (im.width - s2) / 2, (im.height - s2) / 2, s2, s2, 0, 0, 420, 420); };
    im.src = '/photos/' + ph.file;
  }
  return src;
}
const PZ = { size: 420 };
function puzzleRect() { return { x: (W - PZ.size) / 2, y: (H - PZ.size) / 2 + 10 }; }
function puzzleClick(x, y) {
  const a = arc, n = a.n, r = puzzleRect(), cs = PZ.size / n;
  const cx = Math.floor((x - r.x) / cs), cy = Math.floor((y - r.y) / cs);
  if (cx < 0 || cy < 0 || cx >= n || cy >= n) return;
  const i = cy * n + cx, e = a.tiles.indexOf(n * n - 1), ex = e % n, ey = Math.floor(e / n);
  if (Math.abs(ex - cx) + Math.abs(ey - cy) !== 1) return;
  [a.tiles[i], a.tiles[e]] = [a.tiles[e], a.tiles[i]];
  a.anim[a.tiles[e]] = { from: i, at: a.clock };
  a.moves++;
  if (soundOn) beep([660 + (a.moves % 5) * 60], 'triangle');
  if (a.tiles.every((v, k) => v === k)) {
    a.score = Math.max(40, 300 - a.moves * 3 - Math.floor(a.clock));
    a.solved = a.clock;
    setTimeout(() => arcEnd('clear'), 900);
  }
}
function puzzleUpdate(dt) { if (!arc.solved) arc.clock += dt; arc.score = Math.max(40, 300 - arc.moves * 3 - Math.floor(arc.clock)); }
function puzzleDraw(t) {
  const c = ac, a = arc;
  const g = c.createLinearGradient(0, 0, W, H); g.addColorStop(0, '#fdf1e6'); g.addColorStop(1, '#f6e3f1');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  if (a.phase !== 'play') return;
  const n = a.n, r = puzzleRect(), cs = PZ.size / n, ss = a.img.width / n;
  c.fillStyle = 'rgba(120,90,80,.15)'; rr(c, r.x - 8, r.y - 8, PZ.size + 16, PZ.size + 16, 14); c.fill();
  // 오른쪽 아래 작은 완성 그림
  c.globalAlpha = 0.9; c.drawImage(a.img, W - 130, H - 130, 110, 110); c.globalAlpha = 1;
  a.tiles.forEach((v, i) => {
    if (v === n * n - 1 && !a.solved) return;
    let px = r.x + (i % n) * cs, py = r.y + Math.floor(i / n) * cs;
    const an = a.anim[v];
    if (an && a.clock - an.at < 0.15) { const k = (a.clock - an.at) / 0.15, fx = r.x + (an.from % n) * cs, fy = r.y + Math.floor(an.from / n) * cs; px = fx + (px - fx) * k; py = fy + (py - fy) * k; }
    c.drawImage(a.img, (v % n) * ss, Math.floor(v / n) * ss, ss, ss, px + 2, py + 2, cs - 4, cs - 4);
    if (!a.solved) { c.strokeStyle = 'rgba(255,255,255,.8)'; c.lineWidth = 2; c.strokeRect(px + 2, py + 2, cs - 4, cs - 4); }
  });
  if (a.solved) { const k = Math.min(1, (a.clock - a.solved + 0.01) * 2); c.strokeStyle = `rgba(255,210,90,${k})`; c.lineWidth = 6; rr(c, r.x - 4, r.y - 4, PZ.size + 8, PZ.size + 8, 12); c.stroke(); }
}

// --- 케이크 탑 쌓기 ---
const CAKE = ['#ffd1dc', '#fff1c1', '#c9f0d8', '#d6e4ff', '#ffe0c2', '#e8d5ff', '#ffc8c8'];
const TOWER_H = 34, TOWER_BASE = H - 70;
function towerNext() {
  const a = arc, top = a.layers[a.layers.length - 1];
  const fromLeft = a.layers.length % 2 === 0;
  a.cur = { x: fromLeft ? -top.w : W, w: top.w, dir: fromLeft ? 1 : -1, c: a.layers.length };
  a.speed = Math.min(520, 190 + a.layers.length * 14);
}
function towerUpdate(dt) {
  const a = arc;
  a.clock += dt;
  if (!a.cur) towerNext();
  const cu = a.cur;
  cu.x += cu.dir * a.speed * dt;
  if (cu.x > W - cu.w + 40) { cu.x = W - cu.w + 40; cu.dir = -1; }
  if (cu.x < -40) { cu.x = -40; cu.dir = 1; }
  const want = Math.max(0, (a.layers.length - 8) * TOWER_H);
  a.cam += (want - a.cam) * Math.min(1, dt * 4);
  for (const k of a.crumbs) { k.vy += 900 * dt; k.y += k.vy * dt; k.x += k.vx * dt; k.r += k.vr * dt; }
  a.crumbs = a.crumbs.filter(k => k.y < H + a.cam + 200);
}
function towerDrop() {
  const a = arc;
  if (!a || a.phase !== 'play' || !a.cur) return;
  const top = a.layers[a.layers.length - 1], cu = a.cur;
  const y = TOWER_BASE - a.layers.length * TOWER_H;
  let x0 = Math.max(cu.x, top.x), x1 = Math.min(cu.x + cu.w, top.x + top.w);
  if (Math.abs(cu.x - top.x) < 6) { x0 = top.x; x1 = top.x + top.w; }   // 거의 맞으면 딱 맞춘 걸로
  if (x1 - x0 <= 2) {
    a.crumbs.push({ x: cu.x, y, w: cu.w, c: cu.c, vx: cu.dir * 60, vy: 0, r: 0, vr: cu.dir * 2 });
    a.cur = null; a.shake = 0.3; if (soundOn) beep([330, 220], 'sawtooth');
    arcEnd('lives'); return;
  }
  const perfect = x0 === top.x && x1 === top.x + top.w;
  if (!perfect) {   // 잘린 조각은 떨어짐
    if (cu.x < x0) a.crumbs.push({ x: cu.x, y, w: x0 - cu.x, c: cu.c, vx: -80, vy: -60, r: 0, vr: -3 });
    if (cu.x + cu.w > x1) a.crumbs.push({ x: x1, y, w: cu.x + cu.w - x1, c: cu.c, vx: 80, vy: -60, r: 0, vr: 3 });
    a.combo = 0;
  } else { a.combo++; a.perfect++; }
  let w = x1 - x0;
  if (perfect && a.combo >= 3) { w = Math.min(220, w + 8); x0 -= 4; }   // 연속 딱 맞추면 조금 넓어짐
  a.layers.push({ x: x0, w, c: cu.c, at: a.clock });
  const pts = perfect ? 10 + a.combo * 2 : Math.max(2, Math.round(10 * w / top.w));
  a.score += pts;
  arcPop(x0 + w / 2, y - a.cam * 0 - 10 + a.cam, perfect ? `✨ 딱! +${pts}` : `+${pts}`, perfect ? '#ff8fab' : '#9a8a83', perfect ? 24 : 18);
  if (soundOn) beep([MELODY[(a.layers.length) % MELODY.length] * (perfect ? 1 : 0.5)], 'triangle');
  a.cur = null;
}
function towerDraw(t) {
  const c = ac, a = arc;
  const k = Math.min(1, ((a.layers && a.layers.length) || 1) / 40);
  const g = c.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, `hsl(${205 - k * 150},70%,${88 - k * 30}%)`); g.addColorStop(1, '#fff6ec');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  for (let i = 0; i < 5; i++) { const cx = (i * 211 + t * 12 * (i % 2 ? 1 : -1)) % (W + 160) - 80; emoji2(c, '☁️', cx, 70 + i * 60 + (a.cam || 0) * 0.3 % 60, 40, 0.6); }
  if (a.phase !== 'play' && !a.layers) { c.fillStyle = '#f3dcc6'; c.fillRect(W / 2 - 140, TOWER_BASE, 280, 20); return; }
  c.save(); c.translate(0, a.cam || 0);
  c.fillStyle = '#e9d3c0'; rr(c, W / 2 - 150, TOWER_BASE + TOWER_H - 6, 300, 18, 9); c.fill();   // 접시
  const cake = (x, y, w, col, hop) => {
    c.fillStyle = CAKE[col % CAKE.length]; rr(c, x, y - hop, w, TOWER_H - 4, 8); c.fill();
    c.fillStyle = 'rgba(255,255,255,.75)'; rr(c, x, y - hop, w, 8, 6); c.fill();
    c.fillStyle = 'rgba(0,0,0,.05)'; c.fillRect(x + 3, y - hop + TOWER_H - 10, w - 6, 4);
  };
  a.layers.forEach((l, i) => {
    const hop = l.at != null ? Math.max(0, 1 - (a.clock - l.at) * 6) * 8 : 0;
    cake(l.x, TOWER_BASE - i * TOWER_H + TOWER_H, l.w, l.c, hop);
    if (i && i % 5 === 0) emoji2(c, '🍓', l.x + l.w / 2, TOWER_BASE - i * TOWER_H + TOWER_H - 6, 16);
  });
  if (a.cur) cake(a.cur.x, TOWER_BASE - a.layers.length * TOWER_H + TOWER_H, a.cur.w, a.cur.c, 0);
  for (const k2 of a.crumbs) { c.save(); c.translate(k2.x + k2.w / 2, k2.y + TOWER_H); c.rotate(k2.r); c.fillStyle = CAKE[k2.c % CAKE.length]; rr(c, -k2.w / 2, -14, k2.w, TOWER_H - 4, 8); c.fill(); c.restore(); }
  if (a.layers.length > 1) { const top = a.layers[a.layers.length - 1]; emoji2(c, '🕯️', top.x + top.w / 2, TOWER_BASE - (a.layers.length - 1) * TOWER_H + 4 + Math.sin(t * 6) * 1.5, 20); }
  c.restore();
}

// --- 풍선 터뜨리기 ---
const BALLOON_COLORS = ['#ff7b9c', '#7bc8ff', '#ffd25a', '#9be38a', '#c59bff'];
function balloonUpdate(dt) {
  const a = arc;
  a.time -= dt; a.clock += dt;
  if (a.time <= 0) { a.time = 0; arcEnd('time'); return; }
  a.spawn -= dt;
  const hard = Math.min(1, a.clock / 45);
  if (a.spawn <= 0) {
    a.spawn = 0.62 - hard * 0.34;
    const r = Math.random();
    const kind = r < 0.1 + hard * 0.08 ? 'bomb' : r < 0.14 + hard * 0.08 ? 'clock' : r < 0.2 + hard * 0.08 ? 'gold' : 'normal';
    a.balloons.push({ x: 60 + Math.random() * (W - 120), y: H + 50, vy: 70 + Math.random() * 60 + hard * 90, sw: Math.random() * 6, r: kind === 'gold' ? 24 : 30, kind, col: Math.floor(Math.random() * BALLOON_COLORS.length) });
  }
  for (const b of a.balloons) { b.y -= b.vy * dt; b.sw += dt * 2; if (b.pop != null) b.pop += dt; }
  a.balloons = a.balloons.filter(b => {
    if (b.pop != null) return b.pop < 0.35;
    if (b.y < -60) { if (b.kind === 'normal' || b.kind === 'gold') a.combo = 0; return false; }
    return true;
  });
}
function balloonClick(x, y) {
  const a = arc;
  for (let i = a.balloons.length - 1; i >= 0; i--) {
    const b = a.balloons[i];
    if (b.pop != null) continue;
    const bx = b.x + Math.sin(b.sw) * 14;
    if (Math.hypot(x - bx, y - b.y) > b.r + 8) continue;
    b.pop = 0;
    if (b.kind === 'bomb') {
      a.lives--; a.combo = 0; a.shake = 0.35; arcPop(bx, b.y, '💥 앗!', '#ff6b6b', 26); if (soundOn) beep([200, 120], 'sawtooth');
      if (a.lives <= 0) arcEnd('lives');
      return;
    }
    if (b.kind === 'clock') { a.time = Math.min(60, a.time + 5); arcPop(bx, b.y, '⏰ +5초', '#4aa3ff', 22); if (soundOn) beep([880, 1175], 'triangle'); return; }
    const same = a.lastCol === b.col;
    a.lastCol = b.col;
    a.combo++;
    const pts = (b.kind === 'gold' ? 15 : 5) + (same ? 3 : 0) + Math.min(10, Math.floor(a.combo / 3));
    a.score += pts;
    arcPop(bx, b.y, `${same ? '🎨 ' : ''}+${pts}`, b.kind === 'gold' ? '#f0b400' : BALLOON_COLORS[b.col], b.kind === 'gold' ? 26 : 20);
    if (soundOn) beep([MELODY[a.combo % MELODY.length]], 'triangle');
    return;
  }
  a.combo = 0;   // 허공 클릭
}
function balloonDraw(t) {
  const c = ac, a = arc;
  const g = c.createLinearGradient(0, 0, 0, H); g.addColorStop(0, '#bfe6ff'); g.addColorStop(1, '#fff3f8');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  for (let i = 0; i < 4; i++) emoji2(c, '☁️', (i * 260 + t * 15) % (W + 120) - 60, 80 + i * 90, 46, 0.7);
  c.fillStyle = '#bfe3a6'; c.beginPath(); c.ellipse(W / 2, H + 120, W, 170, 0, 0, 7); c.fill();
  if (!a.balloons) return;
  for (const b of a.balloons) {
    const bx = b.x + Math.sin(b.sw) * 14;
    if (b.pop != null) {   // 터지는 조각
      const k = b.pop / 0.35;
      c.globalAlpha = 1 - k;
      for (let j = 0; j < 8; j++) { const an = j * Math.PI / 4; c.fillStyle = b.kind === 'bomb' ? '#555' : BALLOON_COLORS[b.col]; c.beginPath(); c.arc(bx + Math.cos(an) * k * 50, b.y + Math.sin(an) * k * 50, 5 * (1 - k) + 1, 0, 7); c.fill(); }
      c.globalAlpha = 1; continue;
    }
    c.strokeStyle = 'rgba(90,80,80,.5)'; c.lineWidth = 1.2; c.beginPath(); c.moveTo(bx, b.y + b.r); c.quadraticCurveTo(bx + Math.sin(b.sw * 2) * 8, b.y + b.r + 25, bx, b.y + b.r + 50); c.stroke();
    const col = b.kind === 'bomb' ? '#4b4b55' : b.kind === 'gold' ? '#ffcc33' : b.kind === 'clock' ? '#ffffff' : BALLOON_COLORS[b.col];
    c.fillStyle = col; c.beginPath(); c.ellipse(bx, b.y, b.r * 0.86, b.r, 0, 0, 7); c.fill();
    c.fillStyle = 'rgba(255,255,255,.45)'; c.beginPath(); c.ellipse(bx - b.r * 0.3, b.y - b.r * 0.35, b.r * 0.18, b.r * 0.3, -0.5, 0, 7); c.fill();
    if (b.kind !== 'normal') emoji2(c, b.kind === 'bomb' ? '💣' : b.kind === 'gold' ? '⭐' : '⏰', bx, b.y, b.r * 0.9);
  }
}

function arcKeyDown(e) {
  const k = e.key.toLowerCase();
  if (e.key === 'Escape') { closeArcade(); return; }
  if (e.key === ' ' || e.key === 'Enter') {
    e.preventDefault();
    if (e.repeat) return;
    if (arc.phase === 'menu') arcStart();
    else if (arc.phase === 'over') { if (performance.now() - arc.overAt > 700) { arc = { game: arc.game, phase: 'menu' }; } }
    else if (arc.game === 'hearts') heartPress();
    else if (arc.game === 'tower') towerDrop();
    return;
  }
  if (['arrowleft', 'arrowright', 'a', 'd'].includes(k)) { arcKeys.add(k); e.preventDefault(); arc.mx = null; }
}
addEventListener('keyup', e => arcKeys.delete(e.key.toLowerCase()));
function arcPoint(e) { const r = acv.getBoundingClientRect(); return { x: (e.clientX - r.left) / r.width * W, y: (e.clientY - r.top) / r.height * H }; }
acv.addEventListener('mousemove', e => { if (arc && arc.game === 'stars' && arc.phase === 'play') arc.mx = arcPoint(e).x; });
acv.addEventListener('click', e => {
  if (!arc) return;
  const p = arcPoint(e);
  if (arc.phase === 'menu') { arcStart(); return; }
  if (arc.phase === 'over') { if (performance.now() - arc.overAt > 700) arc = { game: arc.game, phase: 'menu' }; return; }
  if (arc.game === 'cards') cardClick(p.x, p.y);
  else if (arc.game === 'puzzle') puzzleClick(p.x, p.y);
  else if (arc.game === 'hearts') heartPress();
  else if (arc.game === 'tower') towerDrop();
  else if (arc.game === 'balloon') balloonClick(p.x, p.y);
});

// --- 별똥별 받기 ---
const STAR_KINDS = [['⭐', 1], ['🌟', 3], ['💗', 5], ['💣', -1], ['🍀', 0]];
function starsUpdate(dt) {
  const a = arc;
  a.time -= dt; a.clock += dt;
  if (a.time <= 0) return arcEnd('time');
  if (a.lives <= 0) return arcEnd('lives');
  a.slow = Math.max(0, a.slow - dt);
  let dir = 0;
  if (arcKeys.has('arrowleft') || arcKeys.has('a')) dir -= 1;
  if (arcKeys.has('arrowright') || arcKeys.has('d')) dir += 1;
  if (dir) a.bx += dir * 560 * dt;
  else if (a.mx != null) a.bx += (a.mx - a.bx) * Math.min(1, dt * 14);
  a.bx = Math.max(50, Math.min(W - 50, a.bx));
  const el2 = a.clock;
  a.spawn -= dt;
  if (a.spawn <= 0) {
    a.spawn = Math.max(0.26, 0.72 - el2 * 0.008);
    const w = [55, 14, 7, el2 > 4 ? 16 + el2 * 0.3 : 0, 3];
    let r = Math.random() * w.reduce((x, y) => x + y, 0), k = 0;
    while (r > w[k]) { r -= w[k]; k++; }
    a.items.push({ k, x: 40 + Math.random() * (W - 80), y: -20, vy: 150 + el2 * 4 + Math.random() * 70, rot: Math.random() * 6, vr: (Math.random() - 0.5) * 4 });
  }
  const sl = a.slow > 0 ? 0.45 : 1;
  for (let i = a.items.length - 1; i >= 0; i--) {
    const it = a.items[i];
    it.y += it.vy * dt * sl; it.rot += it.vr * dt;
    if (it.y > H - 92 && it.y < H - 46 && Math.abs(it.x - a.bx) < 54) {
      a.items.splice(i, 1);
      const [icon, pts] = STAR_KINDS[it.k];
      if (pts < 0) {
        a.lives--; a.combo = 0; a.shake = 0.35;
        arcPop(it.x, it.y - 20, '💥 앗!', '#ff6b6b', 26);
        if (soundOn) beep([196, 147], 'square');
      } else if (pts === 0) {
        a.slow = 4; arcPop(it.x, it.y - 20, '🍀 느릿느릿~', '#8cff9a', 22);
        if (soundOn) beep([659, 523, 392], 'sine');
      } else {
        a.combo++;
        const mult = Math.min(3, 1 + Math.floor(a.combo / 10));
        a.score += pts * mult;
        arcPop(it.x, it.y - 20, `+${pts * mult}${mult > 1 ? ` ×${mult}` : ''}`, pts >= 5 ? '#ffb3c6' : '#fff3a8', pts >= 3 ? 24 : 18);
        if (soundOn) tone(MELODY[a.combo % MELODY.length] * (pts >= 3 ? 1.5 : 1), audio().currentTime, 0.18, 0.06, 'triangle');
        if (a.combo % 10 === 0) arcPop(a.bx, H - 140, `${a.combo} 콤보! 🔥`, '#ffd25a', 28);
      }
      continue;
    }
    if (it.y > H + 30) {
      a.items.splice(i, 1);
      if (STAR_KINDS[it.k][1] > 0 && a.combo) { a.combo = 0; }
    }
  }
}
function starsDraw(t) {
  const c = ac, a = arc;
  const g = c.createLinearGradient(0, 0, 0, H); g.addColorStop(0, '#141a3e'); g.addColorStop(1, '#43306b');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  for (const s of ARC_STARS) { const tw = (Math.sin(t * 2 + s.p) + 1) / 2; c.globalAlpha = 0.3 + tw * 0.6; c.fillStyle = '#fff'; c.beginPath(); c.arc(s.x, (s.y + t * 12 * s.z) % H, s.r, 0, 7); c.fill(); }
  c.globalAlpha = 1;
  emoji2(c, '🌙', W - 90, 80, 54);
  // 언덕
  c.fillStyle = '#2b2350'; c.beginPath(); c.moveTo(0, H); c.quadraticCurveTo(W * 0.3, H - 80, W * 0.6, H - 40); c.quadraticCurveTo(W * 0.85, H - 10, W, H - 50); c.lineTo(W, H); c.fill();
  if (a.phase !== 'play') return;
  c.save();
  if (a.shake > 0) { c.translate((Math.random() - 0.5) * 14 * a.shake / 0.35, (Math.random() - 0.5) * 14 * a.shake / 0.35); }
  for (const it of a.items) {
    const icon = STAR_KINDS[it.k][0];
    if (it.k <= 2) { c.globalAlpha = 0.25; c.strokeStyle = '#fff6c8'; c.lineWidth = 3; c.beginPath(); c.moveTo(it.x, it.y); c.lineTo(it.x - it.vr * 4, it.y - 40); c.stroke(); c.globalAlpha = 1; }
    c.save(); c.translate(it.x, it.y); c.rotate(it.k === 3 ? Math.sin(t * 8) * 0.2 : it.rot);
    emoji2(c, icon, 0, 0, it.k === 2 ? 30 : 34); c.restore();
  }
  // 나 + 바구니
  const real = ctx; ctx = c;
  c.save(); c.translate(a.bx, H - 104); c.scale(1.5, 1.5);
  drawCharacter({ x: 0, y: 0, dir: arcKeys.has('arrowleft') || arcKeys.has('a') ? 'l' : 'r', moving: arcKeys.size > 0, name: me.name, color: me.color, acc: me.acc }, t, true);
  c.restore(); ctx = real;
  emoji2(c, '🧺', a.bx, H - 64, 64);
  if (a.slow > 0) { c.fillStyle = 'rgba(140,255,160,.12)'; c.fillRect(0, 0, W, H); }
  c.restore();
}

// --- 짝 맞추기 ---
const CARD = { cw: 90, ch: 100, gap: 12 };
function cardRect(i) {
  const col = i % 4, row = Math.floor(i / 4);
  const tw = 4 * CARD.cw + 3 * CARD.gap, th = 4 * CARD.ch + 3 * CARD.gap;
  return { x: (W - tw) / 2 + col * (CARD.cw + CARD.gap), y: (H - th) / 2 + 10 + row * (CARD.ch + CARD.gap), w: CARD.cw, h: CARD.ch };
}
function cardClick(x, y) {
  const a = arc;
  if (a.peek > 0 || a.lock > 0) return;
  const i = a.cards.findIndex((_, k) => { const r = cardRect(k); return x >= r.x && x <= r.x + r.w && y >= r.y && y <= r.y + r.h; });
  if (i < 0) return;
  const cd = a.cards[i];
  if (cd.open || cd.done) return;
  cd.open = true; a.sel.push(i);
  if (soundOn) beep([880], 'triangle');
  if (a.sel.length === 2) {
    a.moves++;
    const [p, q] = a.sel.map(k => a.cards[k]);
    if (p.e === q.e) {
      p.done = q.done = true; p.doneAt = q.doneAt = a.clock; a.sel = [];
      a.combo++;
      const r = cardRect(a.sel.length ? 0 : a.cards.indexOf(q));
      arcPop(r.x + r.w / 2, r.y, a.combo > 1 ? `짝! ${a.combo}연속 💕` : '짝! 💕', '#ff6f91', 22);
      if (soundOn) beep([659, 880, 1175], 'triangle');
      if (a.cards.every(c => c.done)) {
        const sec = Math.floor(a.clock);
        a.score = Math.max(30, 320 - a.moves * 8 - sec * 2) + (a.moves <= 10 ? 60 : 0);
        setTimeout(() => arcEnd('clear'), 600);
      }
    } else {
      a.combo = 0;
      a.lock = 0.75;
    }
  }
}
function cardsUpdate(dt) {
  const a = arc;
  if (a.peek > 0) { a.peek -= dt; if (a.peek <= 0) a.cards.forEach(c => { c.open = false; }); return; }
  a.clock += dt;
  if (a.lock > 0) { a.lock -= dt; if (a.lock <= 0) { for (const k of a.sel) a.cards[k].open = false; a.sel = []; } }
  for (const c of a.cards) { const tgt = c.open || c.done ? 1 : 0; c.f += Math.sign(tgt - c.f) * Math.min(Math.abs(tgt - c.f), dt * 5); }
  a.score = Math.max(30, 320 - a.moves * 8 - Math.floor(a.clock) * 2);
}
function cardsDraw(t) {
  const c = ac, a = arc;
  const g = c.createLinearGradient(0, 0, W, H); g.addColorStop(0, '#fff0f4'); g.addColorStop(1, '#eaf2ff');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  for (let i = 0; i < 18; i++) emoji2(c, i % 2 ? '💗' : '✨', rand(i * 3.1) * W, (rand(i * 5.7) * H + t * 14 * (0.5 + rand(i))) % H, 14, 0.25);
  if (a.phase !== 'play') return;
  a.cards.forEach((cd, i) => {
    const r = cardRect(i);
    const f = a.peek > 0 ? 1 : cd.f;
    const sx = Math.abs(Math.cos(f * Math.PI)), face = f > 0.5;
    const bob = cd.done ? Math.sin(t * 3 + i) * 2 : 0;
    c.save(); c.translate(r.x + r.w / 2, r.y + r.h / 2 + bob); c.scale(Math.max(0.04, sx), 1);
    c.shadowColor = 'rgba(120,80,100,.18)'; c.shadowBlur = 10; c.shadowOffsetY = 4;
    c.fillStyle = face ? (cd.done ? '#fff7d6' : '#fff') : '#ff9fb5';
    rr(c, -r.w / 2, -r.h / 2, r.w, r.h, 14); c.fill();
    c.shadowColor = 'transparent';
    if (face) emoji2(c, cd.e, 0, 2, 46);
    else {
      c.strokeStyle = 'rgba(255,255,255,.7)'; c.lineWidth = 2; rr(c, -r.w / 2 + 7, -r.h / 2 + 7, r.w - 14, r.h - 14, 10); c.stroke();
      c.fillStyle = 'rgba(255,255,255,.9)'; c.font = `26px ${UI_FONT}`; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText('♥', 0, 2);
    }
    c.restore();
    if (cd.done && a.clock - cd.doneAt < 0.6) { const k = (a.clock - cd.doneAt) / 0.6; c.globalAlpha = 1 - k; c.strokeStyle = '#ffd25a'; c.lineWidth = 4; rr(c, r.x - k * 10, r.y - k * 10, r.w + k * 20, r.h + k * 20, 16); c.stroke(); c.globalAlpha = 1; }
  });
  if (a.peek > 0) { c.fillStyle = 'rgba(74,59,54,.85)'; c.font = `bold 20px ${UI_FONT}`; c.textAlign = 'center'; c.fillText('👀 잘 봐 두세요!', W / 2, 36); }
}

// --- 하트 리듬 ---
function heartsUpdate(dt) {
  const a = arc;
  a.clock += dt; a.time -= dt;
  if (a.time <= 0) return arcEnd('time');
  if (a.lives <= 0) return arcEnd('lives');
  a.pulse = Math.max(0, a.pulse - dt * 3);
  const bpm = Math.min(150, 92 + a.clock * 0.9), beat = 60 / bpm;
  while (a.nextBeat - a.clock <= a.travel) {
    const r = Math.random();
    if (r > 0.22) a.hearts.push({ tb: a.nextBeat, side: Math.random() < 0.5 ? -1 : 1, gold: Math.random() < 0.1 });
    if (r > 0.9 && a.clock > 15) a.hearts.push({ tb: a.nextBeat + beat / 2, side: Math.random() < 0.5 ? -1 : 1, gold: false });
    a.nextBeat += beat;
  }
  // 박자마다 쿵 (배경 박자)
  if (Math.floor(a.clock / beat) !== a.lastBeat) {
    a.lastBeat = Math.floor(a.clock / beat);
    a.pulse = 1;
    if (soundOn) { try { tone(110, audio().currentTime, 0.12, 0.05, 'sine'); } catch (e) { } }
  }
  for (let i = a.hearts.length - 1; i >= 0; i--) {
    const h = a.hearts[i];
    if (a.clock - h.tb > 0.16) {
      a.hearts.splice(i, 1);
      a.lives--; a.combo = 0;
      a.judge = { text: '놓쳤어요 💦', color: '#9aa7c7', at: a.clock };
    }
  }
}
function heartPress() {
  const a = arc;
  if (!a || a.phase !== 'play') return;
  let best = -1, bd = 9;
  a.hearts.forEach((h, i) => { const d = Math.abs(h.tb - a.clock); if (d < bd) { bd = d; best = i; } });
  if (best < 0 || bd > 0.16) { a.combo = 0; a.judge = { text: '앗, 너무 빨라요', color: '#9aa7c7', at: a.clock }; return; }
  const h = a.hearts.splice(best, 1)[0];
  const perfect = bd < 0.06;
  a.combo++;
  const mult = Math.min(4, 1 + Math.floor(a.combo / 8));
  const pts = (perfect ? 10 : 5) * (h.gold ? 2 : 1) * mult;
  a.score += pts;
  a.judge = { text: perfect ? `Perfect! +${pts}` : `Good +${pts}`, color: perfect ? '#ff4f84' : '#f29b38', at: a.clock };
  a.pulse = 1.4;
  if (soundOn) { try { tone(MELODY[a.mi++ % MELODY.length], audio().currentTime, 0.32, 0.09, 'triangle'); if (perfect) tone(MELODY[(a.mi + 2) % MELODY.length] / 2, audio().currentTime, 0.4, 0.04, 'sine'); } catch (e) { } }
  if (a.combo && a.combo % 8 === 0) arcPop(W / 2, H / 2 - 120, `${a.combo} 콤보! ×${Math.min(4, 1 + Math.floor(a.combo / 8))}`, '#ff6f91', 26);
}
function heartsDraw(t) {
  const c = ac, a = arc;
  const g = c.createRadialGradient(W / 2, H / 2, 40, W / 2, H / 2, W * 0.7);
  g.addColorStop(0, '#ffe3ec'); g.addColorStop(1, '#c9b8f5');
  c.fillStyle = g; c.fillRect(0, 0, W, H);
  if (a.phase !== 'play') return;
  const cx = W / 2, cy = H / 2 + 30, sp = (W / 2 - 70) / a.travel;
  // 길
  c.fillStyle = 'rgba(255,255,255,.45)'; rr(c, 40, cy - 34, W - 80, 68, 34); c.fill();
  // 가운데 원 (박자에 맞춰 두근)
  const pr = 40 + a.pulse * 6;
  c.strokeStyle = '#ff6f91'; c.lineWidth = 5; c.beginPath(); c.arc(cx, cy, pr, 0, 7); c.stroke();
  c.fillStyle = 'rgba(255,111,145,.12)'; c.beginPath(); c.arc(cx, cy, pr, 0, 7); c.fill();
  for (const h of a.hearts) {
    const x = cx + h.side * (h.tb - a.clock) * sp;
    c.globalAlpha = 0.25; emoji2(c, h.gold ? '💛' : '💗', x + h.side * 16, cy, 26); c.globalAlpha = 1;
    emoji2(c, h.gold ? '💛' : '💗', x, cy, 40);
  }
  // 둘이 춤추기
  const real = ctx; ctx = c;
  const mate = arcMate() || null;
  const dancers = [{ name: me.name, color: me.color, acc: me.acc }];
  if (mate) dancers.push({ name: mate.name, color: mate.color, acc: mate.acc });
  dancers.forEach((p, i) => {
    const x = cx + (dancers.length === 1 ? 0 : (i ? 70 : -70)), y = cy + 150 - Math.abs(Math.sin(a.clock * Math.PI * (a.pulse > 0.5 ? 2 : 1))) * 8;
    c.save(); c.translate(x, y); c.scale(1.6, 1.6);
    drawCharacter({ x: 0, y: 0, dir: i ? 'l' : 'r', moving: true, name: p.name, color: p.color, acc: p.acc }, a.clock * 0.6, i === 0);
    c.restore();
  });
  ctx = real;
  if (a.judge && a.clock - a.judge.at < 0.6) {
    const k = (a.clock - a.judge.at) / 0.6;
    c.globalAlpha = 1 - k; c.fillStyle = a.judge.color; c.font = `bold ${28 + (1 - k) * 8}px ${UI_FONT}`; c.textAlign = 'center';
    c.fillText(a.judge.text, cx, cy - 80 - k * 20); c.globalAlpha = 1;
  }
  c.fillStyle = 'rgba(74,59,54,.6)'; c.font = `13px ${UI_FONT}`; c.textAlign = 'center';
  c.fillText('하트가 가운데 원에 닿을 때 Space 또는 클릭', cx, H - 22);
}

// --- 공통 화면 (메뉴 · 결과 · 점수판) ---
function arcPanel(c, x, y, w, h, alpha = 0.92) { c.fillStyle = `rgba(255,255,255,${alpha})`; rr(c, x, y, w, h, 22); c.fill(); }
function arcText(c, text, x, y, size, color = '#4a3b36', bold = true, align = 'center') {
  c.fillStyle = color; c.font = `${bold ? 'bold ' : ''}${size}px ${UI_FONT}, ${EMOJI_FONT}`; c.textAlign = align; c.textBaseline = 'middle'; c.fillText(text, x, y);
}
function arcMenuDraw(t) {
  const c = ac, g = C.ARCADE[arc.game], mate = arcMate();
  arcPanel(c, W / 2 - 230, 90, 460, 380);
  const bob = Math.sin(t * 3) * 6;
  emoji2(c, g.icon, W / 2, 150 + bob, 64);
  arcText(c, g.name, W / 2, 215, 28);
  arcText(c, g.desc, W / 2, 248, 15, '#9a8a83', false);
  const other = [...new Set([...Object.keys(((S.arcade || {}).best || {})[arc.game] || {}), ...others.map(o => o.name)])].find(n => n !== me.name);
  arcText(c, `🏆 내 최고 ${arcBest(arc.game, me.name)}점${other ? `   ·   ${other} 최고 ${arcBest(arc.game, other)}점` : ''}`, W / 2, 290, 15, '#4a3b36', false);
  arcText(c, `오늘 받은 코인 ${arcToday(me.name)}/${C.ARCADE_CAP} · ${g.per}점마다 1코인`, W / 2, 316, 13, '#9a8a83', false);
  arcText(c, mate ? `👫 ${mate.name}님이 지금 ${C.ARCADE[mate.arc.g].icon} 하는 중! 같이 하면 코인 1.5배` : '👫 둘이 동시에 하면 코인 1.5배 · 서로 점수가 보여요', W / 2, 344, 13.5, mate ? '#e86d8c' : '#9a8a83', !!mate);
  const pulse = 1 + Math.sin(t * 5) * 0.04;
  c.save(); c.translate(W / 2, 410); c.scale(pulse, pulse);
  c.fillStyle = '#ff8fab'; rr(c, -110, -26, 220, 52, 26); c.fill();
  arcText(c, '▶ 시작 (Space)', 0, 1, 20, '#fff');
  c.restore();
  const help = { tower: 'Space 또는 클릭으로 떨어뜨리기 · 삐져나온 부분은 잘려요', balloon: '풍선을 클릭 · 💣 3번이면 끝 · 같은 색 연속이면 콤보', stars: '← → 또는 마우스로 바구니 움직이기 · 💣 3번이면 끝', cards: '카드를 눌러 뒤집어요 · 적게 뒤집을수록 높은 점수', hearts: 'Space 또는 클릭 · 하트를 5번 놓치면 끝', puzzle: '빈칸 옆 조각을 눌러 옮겨요 · 오른쪽 아래가 완성 그림' }[arc.game];
  arcText(c, help, W / 2, 448, 12.5, '#9a8a83', false);
}
function arcHudDraw() {
  const c = ac, a = arc, dark = a.game === 'stars';
  if (a.game === 'tower') a.moves = a.layers.length - 1;
  const ink = dark ? '#fff' : '#4a3b36';
  arcText(c, `${Math.floor(a.score)}점`, 20, 28, 24, ink, true, 'left');
  if (a.combo > 1) arcText(c, `🔥 ${a.combo} 콤보`, 20, 56, 14, dark ? '#ffd25a' : '#e86d8c', true, 'left');
  if (a.time != null) {
    c.fillStyle = dark ? 'rgba(255,255,255,.2)' : 'rgba(0,0,0,.08)'; rr(c, W / 2 - 120, 16, 240, 10, 5); c.fill();
    c.fillStyle = a.time < 10 ? '#ff6b6b' : '#7ad48a'; rr(c, W / 2 - 120, 16, 240 * Math.max(0, a.time / 60), 10, 5); c.fill();
    arcText(c, `${Math.ceil(a.time)}초`, W / 2, 40, 12, ink, false);
  } else arcText(c, a.game === 'tower' ? `🎂 ${a.moves}층 · ✨ 딱 맞춤 ${a.perfect}번` : `⏱ ${Math.floor(a.clock)}초 · ${a.moves}번 ${a.game === 'puzzle' ? '옮김' : '뒤집음'}`, W / 2, 26, 14, ink, false);
  if (a.lives != null) arcText(c, '❤️'.repeat(Math.max(0, a.lives)) + '🤍'.repeat(Math.max(0, (a.game === 'hearts' ? 5 : 3) - a.lives)), W - 20, 28, 18, ink, false, 'right');
  const mate = arcMate();
  if (mate) arcText(c, `👫 ${mate.name} ${C.ARCADE[mate.arc.g].icon} ${mate.arc.s}점`, W - 20, 56, 13, dark ? '#ffb3c6' : '#e86d8c', true, 'right');
  for (const p of a.pops) { c.globalAlpha = Math.min(1, p.life * 1.6); arcText(c, p.text, p.x, p.y - (0.9 - p.life) * 50, p.size, p.color); }
  c.globalAlpha = 1;
}
function arcOverDraw(t) {
  const c = ac, a = arc, g = C.ARCADE[a.game];
  c.fillStyle = 'rgba(30,24,40,.35)'; c.fillRect(0, 0, W, H);
  const k = Math.min(1, (performance.now() - a.overAt) / 400), s = 0.85 + 0.15 * (1 - Math.pow(1 - k, 3));
  c.save(); c.translate(W / 2, H / 2); c.scale(s, s); c.globalAlpha = k;
  arcPanel(c, -210, -150, 420, 300, 0.96);
  arcText(c, a.reason === 'clear' ? '🎉 다 맞췄어요!' : a.reason === 'lives' ? '아쉽다! 💦' : '⏰ 끝!', 0, -105, 24);
  arcText(c, `${g.icon} ${Math.floor(a.score)}점`, 0, -55, 40, '#e86d8c');
  const r = a.result;
  arcText(c, r ? `+${r.coins}코인${r.together ? ' · 👫 같이 해서 1.5배' : ''}${r.newBest ? ' · 🏆 최고 기록!' : ''}` : '저장하는 중…', 0, 0, 16, '#4a3b36', false);
  arcText(c, `내 최고 ${arcBest(a.game, me.name)}점`, 0, 30, 14, '#9a8a83', false);
  arcText(c, 'Space 또는 클릭: 다시 하기', 0, 100, 15, '#9a8a83', false);
  c.restore(); c.globalAlpha = 1;
}
function arcFrame(tMs) {
  if (!arc) { arcLoop = false; return; }
  const t = tMs / 1000, dt = Math.min(0.05, (tMs - arcLast) / 1000); arcLast = tMs;
  const a = arc;
  if (a.phase === 'play') {
    const before = a.score;
    if (a.game === 'stars') starsUpdate(dt);
    else if (a.game === 'tower') towerUpdate(dt);
    else if (a.game === 'balloon') balloonUpdate(dt);
    else if (a.game === 'cards') cardsUpdate(dt);
    else if (a.game === 'puzzle') puzzleUpdate(dt);
    else heartsUpdate(dt);
    if (arc === a && a.phase === 'play') {
      if (a.fever > 0) { a.fever -= dt; if (a.score > before) a.score += a.score - before; }
      const step = Math.floor((a.combo || 0) / 10);
      if (step > (a.feverStep || 0)) { a.feverStep = step; a.fever = 5; a.hadFever = true; arcPop(W / 2, H / 2 - 40, '🔥 피버! 점수 2배', '#ff7a45', 34); beep([784, 988, 1175, 1568], 'square'); a.shake = 0.25; }
      if (!a.combo) a.feverStep = 0;
    }
    if (arc && arc.pops) for (let i = arc.pops.length - 1; i >= 0; i--) { arc.pops[i].life -= dt; if (arc.pops[i].life <= 0) arc.pops.splice(i, 1); }
    if (arc && arc.shake > 0) arc.shake = Math.max(0, arc.shake - dt);
    if (arc && arc.phase === 'play' && tMs - arcLiveAt > 1000) { arcLiveAt = tMs; act('arcadeLive', { game: arc.game, score: Math.floor(arc.score) }); }
  }
  if (!arc) { arcLoop = false; return; }
  const game = arc.game;
  $('#arcade').classList.toggle('playing', arc.phase === 'play');
  ac.save();
  if (arc.shake > 0) ac.translate((Math.random() - 0.5) * 10 * arc.shake * 4, (Math.random() - 0.5) * 10 * arc.shake * 4);
  if (game === 'stars') starsDraw(t); else if (game === 'cards') cardsDraw(t); else if (game === 'puzzle') puzzleDraw(t);
  else if (game === 'tower') towerDraw(t); else if (game === 'balloon') balloonDraw(t); else heartsDraw(t);
  ac.restore();
  if (arc.phase === 'play' && arc.fever > 0) {   // 피버 테두리 무지개
    const h = (t * 240) % 360; ac.strokeStyle = `hsla(${h},90%,65%,.85)`; ac.lineWidth = 10; ac.strokeRect(5, 5, W - 10, H - 10);
    arcText(ac, `🔥 피버 ×2 · ${Math.ceil(arc.fever)}`, W / 2, 64, 16, `hsl(${h},85%,55%)`);
  }
  if (arc.phase === 'menu') arcMenuDraw(t);
  else if (arc.phase === 'play') arcHudDraw();
  else { if (arc.game === 'stars' || arc.game === 'hearts') { /* 바탕만 */ } arcOverDraw(t); }
  requestAnimationFrame(arcFrame);
}
$('#arcBtn').onclick = () => (arc ? closeArcade() : openArcade());
$('#arcExit').onclick = closeArcade;

// 3D 산책(walk.js)이 쓰는 다리
window.OurHome = {
  act: (t, d) => act(t, d), toast: (m, e) => toast(m, e), me: () => me, others: () => others, pid: () => pid, S: () => S,
  sound: () => soundOn, audio: () => audio(), tone: (...a) => tone(...a), now: () => now(), today: () => todayKey(),
  seed: () => selSeed, setSeed(k) { if (C.SEEDS[k]) { selSeed = k; localStorage.setItem('ourhome.seed', k); } },
  setWalk(v) {
    walkOn = v;
    if (v) { if (arc) { arc = null; $('#arcade').classList.add('hide'); } if (chillScene) exitChill(); path = []; pending = null; keys.clear(); }
  },
};
$('#walkBtn').onclick = () => window.openWalk && window.openWalk();

// ---------- 입장 ----------
const pick = { color: (me && me.color) || C.PLAYER_COLORS[0], acc: (me && me.acc) || '' };
function renderLogin() {
  const cp = $('#colorPick'); cp.innerHTML = '';
  C.PLAYER_COLORS.forEach(c => { const b = el('button', c === pick.color ? 'sel' : ''); b.style.background = c; b.onclick = () => { pick.color = c; renderLogin(); }; cp.appendChild(b); });
  const ap = $('#accPick'); ap.innerHTML = '';
  C.ACCESSORIES.forEach(a => { const b = el('button', a === pick.acc ? 'sel' : '', a || '✕'); b.onclick = () => { pick.acc = a; renderLogin(); }; ap.appendChild(b); });
  // 미리보기: 같은 캐릭터 그리기 함수를 작은 캔버스에 잠깐 빌려 씀
  const pc = $('#preview'), real = ctx;
  ctx = pc.getContext('2d');
  ctx.clearRect(0, 0, pc.width, pc.height);
  ctx.save(); ctx.scale(1.6, 1.6);
  drawCharacter({ x: 37.5 / T, y: 37 / T, dir: 'r', moving: false, name: $('#nameIn').value.trim() || '이름', color: pick.color, acc: pick.acc }, 0, true);
  ctx.restore();
  ctx = real;
}

$('#nameIn').value = (me && me.name) || '';
$('#nameIn').addEventListener('input', renderLogin);
$('#nameIn').addEventListener('keydown', e => { if (e.key === 'Enter') $('#enterBtn').click(); });
$('#enterBtn').onclick = () => {
  const name = $('#nameIn').value.trim().slice(0, 12);
  if (!name) { $('#nameIn').focus(); toast('이름을 적어 주세요', true); return; }
  const changed = !me || me.name !== name || me.color !== pick.color || me.acc !== pick.acc;
  me = { name, color: pick.color, acc: pick.acc };
  localStorage.setItem('ourhome.me', JSON.stringify(me));
  $('#login').classList.add('hide');
  if (musicOn) setMusic(true);
  if (changed || !es) connect();
};
$('#meBtn').onclick = () => { $('#login').classList.remove('hide'); renderLogin(); $('#nameIn').focus(); };

renderLogin();
if (me && me.name) { $('#login').classList.add('hide'); connect(); if (musicOn) addEventListener('pointerdown', () => setMusic(true), { once: true }); }
else $('#nameIn').focus();
requestAnimationFrame(frame);
})();
