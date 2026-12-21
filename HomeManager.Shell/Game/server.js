'use strict';
// 우리집 — 같은 공유기(내부망)에서 둘이 함께하는 집 꾸미기 + 정원 게임 서버
// 실행: node server.js   (추가 설치 필요 없음)
// 환경변수: PORT(기본 8787), OURHOME_DATA(저장 폴더, 기본 ./data)
const http = require('http');
const fs = require('fs');
const path = require('path');
const os = require('os');
const C = require('./public/catalog.js');

const PORT = Number(process.env.PORT) || 8787;
const PUB = path.join(__dirname, 'public');
const DATA = process.env.OURHOME_DATA || path.join(__dirname, 'data');
const FILE = path.join(DATA, 'state.json');
const BACKUPS = path.join(DATA, 'backups');
const PHOTOS = path.join(DATA, 'photos');
const KEEP_BACKUPS = 30;
const MAX_PHOTOS = 300;
fs.mkdirSync(BACKUPS, { recursive: true });
fs.mkdirSync(PHOTOS, { recursive: true });

// ---------- 저장 ----------
function fresh() {
  return {
    v: 2, coins: C.START.coins, wall: 0, floor: 0,
    // 처음엔 기본 가구가 놓인 채로 시작 (꾸미기 탭에서 옮길 수 있음)
    items: C.START.placed.map((o, i) => ({ id: i + 1, ...o })),
    inventory: { ...C.START.inventory }, pets: [],
    plots: C.PLOTS.map(() => null),
    letters: [], chat: [], days: [], harvested: {},
    storage: {}, dishes: {}, fishCaught: {}, stats: {}, achv: {},
    love: 0, loveDaily: { date: '', n: {} },
    quests: { date: '', list: [], bonus: false },
    photos: [], anniv: { met: '', wedding: '' }, annivDone: {},
    bucket: [], petFed: {},
    visited: { home: 1 }, forage: {}, shells: { date: '', taken: [] }, wishDay: {}, diaryDay: { date: '', by: {} },
    lanterns: [],
    arcade: { best: {}, day: { date: '', n: {} } },
    walk: { day: { date: '', got: {} }, views: {}, hand: { date: '', n: 0 }, bag: {}, dex: {}, friend: {} }, room3: { lv: 0, items: [] },
    up: {}, attend: {}, surprises: [], quiz: { date: '', ans: {} }, swingAt: 0, treeDay: '', santaDay: {},
    nextId: C.START.placed.length + 1, lastTick: Date.now(),
  };
}
function stamp() {
  const d = new Date(), p = n => String(n).padStart(2, '0');
  return `${d.getFullYear()}${p(d.getMonth() + 1)}${p(d.getDate())}-${p(d.getHours())}${p(d.getMinutes())}${p(d.getSeconds())}`;
}
function backup() {
  if (!fs.existsSync(FILE)) return;
  fs.copyFileSync(FILE, path.join(BACKUPS, `state-${stamp()}.json`));
  const files = fs.readdirSync(BACKUPS).filter(f => f.startsWith('state-')).sort();
  while (files.length > KEEP_BACKUPS) fs.unlinkSync(path.join(BACKUPS, files.shift()));
}

let state;
try {
  state = Object.assign(fresh(), JSON.parse(fs.readFileSync(FILE, 'utf8')));
} catch (e) {
  if (fs.existsSync(FILE)) {
    const bad = `${FILE}.broken-${stamp()}`;
    fs.copyFileSync(FILE, bad);
    console.log('⚠ state.json을 읽지 못해 새로 시작합니다. 원본 보관:', bad);
  }
  state = fresh();
}
while (state.plots.length < C.PLOTS.length) state.plots.push(null);
backup();
setInterval(backup, 3 * 60 * 60 * 1000);

let saveTimer = null;
function writeNow() {
  const tmp = FILE + '.tmp';
  fs.writeFileSync(tmp, JSON.stringify(state));
  fs.renameSync(tmp, FILE);
}
function save(delay = 800) {
  if (saveTimer) return;
  saveTimer = setTimeout(() => { saveTimer = null; writeNow(); }, delay);
}
function flushSave() {
  if (saveTimer) { clearTimeout(saveTimer); saveTimer = null; }
  writeNow();
}
for (const sig of ['SIGINT', 'SIGTERM', 'SIGBREAK']) {
  process.on(sig, () => { try { flushSave(); } catch (e) { } process.exit(0); });
}
// 앱(HomeManager)이 켠 서버: 앱이 꺼지면 같이 끔
if (process.env.OURHOME_PARENT) {
  process.stdin.on('end', () => { try { flushSave(); } catch (e) { } process.exit(0); });
  process.stdin.resume();
}

// ---------- 접속자 ----------
const players = new Map(); // pid -> player
const streams = new Map(); // pid -> res
let dirtyPlayers = false;

function send(res, ev, data) { res.write(`event: ${ev}\ndata: ${JSON.stringify(data)}\n\n`); }
function broadcast(ev, data) { for (const res of streams.values()) send(res, ev, data); }
function publicState() { return { ...state, now: Date.now() }; }
function broadcastState() { broadcast('state', publicState()); }
function notice(text, except) {
  for (const [pid, res] of streams) if (pid !== except) send(res, 'notice', { text });
}
function sysChat(text) { pushChat({ from: '', text, at: Date.now(), sys: true }); }
function pushChat(msg) {
  state.chat.push(msg);
  if (state.chat.length > 80) state.chat.splice(0, state.chat.length - 80);
}
const today = () => C.dateKey(Date.now());
function names() { return new Set([...players.values()].map(p => p.name)); }
function partnerNear(p, dist) {
  for (const o of players.values()) if (o.name !== p.name && (o.map || 'home') === (p.map || 'home') && Math.hypot(o.x - p.x, o.y - p.y) <= dist) return o;
  return null;
}
// 그 지도의 그 물건 가까이에 있는지
function nearProp(p, map, kind) {
  if ((p.map || 'home') !== map) return null;
  const pr = C.MAPS[map].props.find(o => o.kind === kind);
  if (!pr) return null;
  const cx = pr.x + (pr.w || 1) / 2, cy = pr.y + (pr.h || 1) / 2;
  return Math.hypot(cx - p.x, cy - p.y) <= (pr.r || 1.45) + 0.6 ? pr : null;
}
const findPet = id => state.pets.find(x => x.id === Number(id));
// 펫 친밀도 올리기 (하루에 오를 수 있는 양이 정해진 것은 src별로)
function petFr(pet, n, src, cap) {
  if (cap) {
    if (!pet.day || pet.day.date !== today()) pet.day = { date: today() };
    const used = pet.day[src] || 0;
    n = Math.min(n, cap - used);
    if (n <= 0) return 0;
    pet.day[src] = used + n;
  }
  const before = C.petLevel(pet.fr);
  pet.fr = (pet.fr || 0) + n;
  const after = C.petLevel(pet.fr);
  if (after > before) {
    const info = C.PETS[pet.kind] || {};
    const text = `🐾 ${josa(petName(pet), '과', '와')} 더 친해졌어요! 친밀도 ${'❤️'.repeat(after)}` + (C.PET_ACC.some(a => a.lv === after && a.icon) ? ` · 새 액세서리 ${C.PET_ACC.find(a => a.lv === after).icon}` : '');
    sysChat(text); notice(text);
    if (info) checkAchievements();
  }
  return n;
}
const petName = pet => pet.name || (C.PETS[pet.kind] || {}).name || '친구';
function weightedPick(entries) {
  let r = Math.random() * entries.reduce((a, [, w]) => a + w, 0);
  for (const [k, w] of entries) { r -= w; if (r <= 0) return k; }
  return entries[0][0];
}

// ---------- 출석 (사람마다 하루 한 번, 이어서 오면 더 많이) ----------
function attend(name) {
  const d = today();
  const a = state.attend[name] || (state.attend[name] = { last: '', streak: 0, days: [] });
  if (a.last === d) return null;
  a.streak = a.last === C.prevDay(d) ? a.streak + 1 : 1;
  a.last = d;
  a.days.push(d);
  if (a.days.length > 62) a.days.splice(0, a.days.length - 62);
  const coins = C.attendCoins(a.streak);
  state.coins += coins;
  let extra = '';
  if (a.streak % 7 === 0) { give(state.storage, 'fert', 2); give(state.storage, 'treat', 2); extra = ' · 🎁 7일 선물: 🧪 비료 2 · 🦴 간식 2'; }
  state.stats.attendBest = Math.max(state.stats.attendBest || 0, a.streak);
  checkAchievements();
  return `📆 ${name}님 출석 ${a.streak}일째! +${coins}코인${extra}`;
}

// ---------- 애정·미션·업적 ----------
function addLove(n, src, cap) {
  if (cap) {
    if (state.loveDaily.date !== today()) state.loveDaily = { date: today(), n: {} };
    const used = state.loveDaily.n[src] || 0;
    n = Math.min(n, cap - used);
    if (n <= 0) return 0;
    state.loveDaily.n[src] = used + n;
  }
  const before = C.loveLevel(state.love);
  state.love += n;
  const after = C.loveLevel(state.love);
  if (after > before) {
    const text = `💗 애정 레벨 ${after + 1} '${C.LOVE_LEVELS[after].name}'이 되었어요! 상점에 새 물건이 열렸을 수 있어요`;
    sysChat(text); notice(text);
  }
  checkAchievements();
  return n;
}
function ensureQuests() {
  if (state.quests.date === today()) return;
  state.quests = { date: today(), list: C.questsFor(today()), bonus: false };
}
function bump(stat, n = 1) {
  state.stats[stat] = (state.stats[stat] || 0) + n;
  ensureQuests();
  for (const q of state.quests.list) {
    if (q.k !== stat || q.done) continue;
    q.p = Math.min(q.n, q.p + n);
    if (q.p >= q.n) {
      q.done = true;
      state.coins += C.QUEST_REWARD.coins;
      const text = `📋 오늘의 미션 완료: ${q.text} (+${C.QUEST_REWARD.coins}코인 💗+${C.QUEST_REWARD.love})`;
      sysChat(text); notice(text);
      addLove(C.QUEST_REWARD.love);
    }
  }
  if (!state.quests.bonus && state.quests.list.every(q => q.done)) {
    state.quests.bonus = true;
    state.coins += C.QUEST_REWARD.allBonus;
    const text = `🎉 오늘의 미션 3개 모두 완료! 보너스 +${C.QUEST_REWARD.allBonus}코인`;
    sysChat(text); notice(text);
  }
  checkAchievements();
}
function checkAchievements() {
  for (const a of C.ACHIEVEMENTS) {
    if (state.achv[a.id]) continue;
    if (C.statValue(state, a.stat) < a.n) continue;
    state.achv[a.id] = Date.now();
    state.coins += a.reward;
    const text = `🏆 업적 달성: ${a.icon} ${a.name} (+${a.reward}코인)`;
    sysChat(text); notice(text);
  }
}
function checkTogether() {
  if (names().size < 2) return;
  const d = today();
  if (state.days.includes(d)) return;
  state.days.push(d);
  state.coins += C.TOGETHER_BONUS;
  const text = `💕 오늘도 둘이 함께! 함께한 날 ${state.days.length}일째 · 보너스 +${C.TOGETHER_BONUS}코인`;
  sysChat(text);
  addLove(10);
  checkAchievements();
  broadcastState();
  notice(text);
  save();
}
function checkAnniv() {
  for (const a of C.annivToday(state.anniv, Date.now())) {
    if (state.annivDone[a.id]) continue;
    state.annivDone[a.id] = Date.now();
    state.coins += 50;
    const text = `🎉 오늘은 ${a.text}! 축하해요 (+50코인 💗+20)`;
    sysChat(text); notice(text);
    addLove(20);
    broadcastState(); save();
  }
}
setInterval(checkAnniv, 60 * 1000);
setTimeout(checkAnniv, 3000);

setInterval(() => {
  if (!dirtyPlayers) return;
  dirtyPlayers = false;
  broadcast('players', [...players.values()].map(({ pendingFish, pendingAt, holdSec, ...p }) => p));
}, 66);

// 둘이 가까이 붙어 있으면 1분마다 애정 +1 (하루 30까지)
setInterval(() => {
  const list = [...players.values()];
  let near = false;
  for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) {
    const a = list[i], b = list[j];
    if (a.name !== b.name && (a.map || 'home') === (b.map || 'home') && Math.hypot(a.x - b.x, a.y - b.y) <= 1.3) near = true;
  }
  state.holdSec = near ? (state.holdSec || 0) + 1 : 0;
  if (state.holdSec >= 60) {
    state.holdSec = 0;
    if (addLove(1, 'hand', 30)) { broadcastState(); save(); }
  }
}, 1000);

// 힐링 모드: 둘이 같은 장면에 1분 있으면 애정 +1 (하루 20까지)
setInterval(() => {
  const by = {};
  for (const p of players.values()) if (p.chill) (by[p.chill] = by[p.chill] || new Set()).add(p.name);
  let changed = false;
  for (const [scene, set] of Object.entries(by)) {
    if (set.size < 2) continue;
    bump('chill');
    if (scene === 'aurora') bump('aurora');
    addLove(1, 'chill', C.CHILL_LOVE_CAP);
    changed = true;
  }
  if (changed) { broadcastState(); save(); }
}, 60 * 1000);

// 펫 산책: 데리고 다니며 1분 동안 걸으면 친밀도 +1 (펫마다 하루 10까지)
setInterval(() => {
  let changed = false;
  for (const pet of state.pets) {
    if (!pet.follow) continue;
    const p = [...players.values()].find(o => o.name === pet.follow);
    if (!p) continue;
    if (!(Date.now() - (p.lastMoveAt || 0) < 60 * 1000)) continue;
    bump('walk');
    if (petFr(pet, 1, 'walk', 10)) changed = true;
    changed = true;
  }
  if (changed) { broadcastState(); save(); }
}, 60 * 1000);

// 데이트 스탬프: 둘이 같은 곳에 함께 있으면 그날 그곳 스탬프 (5곳 다 찍으면 보너스)
setInterval(() => {
  const list = [...players.values()];
  const d = today();
  if (!state.rally || state.rally.date !== d) state.rally = { date: d, maps: {}, done: false };
  let changed = false;
  for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) {
    const a = list[i], b = list[j], m = a.map || 'home';
    if (a.name === b.name || m !== (b.map || 'home') || state.rally.maps[m]) continue;
    state.rally.maps[m] = Date.now();
    bump('stamp');
    const t = `🗺️ 데이트 스탬프 쾅! ${C.MAPS[m].icon} ${C.MAPS[m].name} (${Object.keys(state.rally.maps).length}/${C.MAP_IDS.length})`;
    sysChat(t); notice(t);
    changed = true;
  }
  if (!state.rally.done && C.MAP_IDS.every(m => state.rally.maps[m])) {
    state.rally.done = true;
    state.coins += 80; bump('rally'); addLove(10);
    const t = '🏅 오늘 데이트 스탬프 5곳 완성! +80코인 💗+10';
    sysChat(t); notice(t);
    changed = true;
  }
  if (changed) { broadcastState(); save(); }
}, 3000);

// ---------- 정원 성장 ----------
setInterval(() => {
  const now = Date.now();
  const from = Math.min(state.lastTick || now, now);
  const rain = C.weather(today()) === 'rain' || C.upLv(state, 'sprinkler') > 0;
  let changed = false;
  for (const p of state.plots) {
    if (!p) continue;
    const s = C.SEEDS[p.seed];
    if (!s || p.growth >= s.grow) continue;
    // 비 오는 날(또는 스프링클러)은 저절로 촉촉
    if (rain && p.wetUntil < now + 5 * 60 * 1000) { p.wetUntil = now + 30 * 60 * 1000; changed = true; }
    const wetEnd = Math.min(now, p.wetUntil);
    const active = wetEnd - from;
    if (active <= 0) continue;
    const mult = C.isCoop(p, now) ? C.COOP_BONUS : 1;
    p.growth = Math.min(s.grow, p.growth + active * mult);
    changed = true;
  }
  state.lastTick = now;
  if (changed) { broadcastState(); save(3000); }
}, 2000);

// ---------- 행동 ----------
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
const plotIndex = b => { const i = Number(b.plot); return Number.isInteger(i) && i >= 0 && i < C.plotCount(state) ? i : -1; };
// 받침에 따라 조사 고르기: josa('딸기','을','를') -> '딸기를'
function josa(word, withBatchim, without) {
  const c = word.charCodeAt(word.length - 1);
  const has = c >= 0xAC00 && c <= 0xD7A3 && (c - 0xAC00) % 28 !== 0;
  return word + (has ? withBatchim : without);
}
function take(map, key, n = 1) {
  if (!((map[key] || 0) >= n)) return false;
  map[key] -= n;
  if (map[key] <= 0) delete map[key];
  return true;
}
function give(map, key, n = 1) { map[key] = (map[key] || 0) + n; }
const isDate = v => v === '' || /^\d{4}-\d{2}-\d{2}$/.test(v);

const ACTIONS = {
  move(p, b) {
    const x = Number(b.x), y = Number(b.y);
    if (!isFinite(x) || !isFinite(y)) return '잘못된 위치';
    p.x = clamp(x, 0.3, C.COLS - 0.3);
    p.y = clamp(y, 0.3, C.ROWS - 0.3);
    p.dir = b.dir === 'l' ? 'l' : 'r';
    p.moving = !!b.moving;
    if (p.moving) p.lastMoveAt = Date.now();
    p.fishing = !!b.fishing;
    dirtyPlayers = true;
    const map = C.MAPS[b.map] ? b.map : 'home';
    if (map !== (p.map || 'home')) {
      p.map = map;
      const m = C.MAPS[map];
      for (const [opid, res] of streams) if (opid !== p.pid && players.get(opid) && players.get(opid).name !== p.name) send(res, 'notice', { text: `${m.icon} ${p.name}님이 ${m.name}에 갔어요` });
      if (!state.visited[map]) { state.visited[map] = Date.now(); checkAchievements(); broadcastState(); save(); }
    }
    return { quiet: true };
  },
  emote(p, b) {
    if (!C.EMOTES.includes(b.e)) return '없는 감정표현';
    p.emote = b.e; p.emoteAt = Date.now();
    dirtyPlayers = true;
    return { quiet: true };
  },
  chat(p, b) {
    const text = String(b.text || '').trim().slice(0, 80);
    if (!text) return '내용이 비었어요';
    p.say = text; p.sayAt = Date.now();
    dirtyPlayers = true;
    pushChat({ from: p.name, color: p.color, text, at: Date.now() });
    bump('chat');
  },
  letter(p, b) {
    const text = String(b.text || '').trim().slice(0, 500);
    if (!text) return '편지 내용이 비었어요';
    state.letters.push({ id: state.nextId++, from: p.name, color: p.color, text, at: Date.now() });
    if (state.letters.length > 300) state.letters.splice(0, state.letters.length - 300);
    notice(`💌 ${p.name}님이 편지를 보냈어요`, p.pid);
    addLove(5, 'letter', 15);
    bump('letter');
  },
  plant(p, b) {
    const i = plotIndex(b);
    if (i < 0) return '없는 밭이에요';
    if (state.plots[i]) return '이미 무언가 자라고 있어요';
    const s = C.SEEDS[b.seed];
    if (!s) return '없는 씨앗이에요';
    if (state.coins < s.cost) return `코인이 부족해요 (${s.cost}코인 필요)`;
    state.coins -= s.cost;
    state.plots[i] = { seed: b.seed, growth: 0, wetUntil: 0, waterers: {}, by: p.name, at: Date.now() };
    bump('plant');
    return { msg: `${s.icon} ${josa(s.name, '을', '를')} 심었어요. 물을 주세요!` };
  },
  water(p, b) {
    const i = plotIndex(b);
    const pl = state.plots[i];
    if (!pl) return '빈 밭이에요';
    if (C.plotStage(pl) === 3) return '다 자랐어요! 수확하세요';
    const now = Date.now();
    const wasCoop = C.isCoop(pl, now);
    pl.wetUntil = Math.max(pl.wetUntil, now + C.wetMs(state));
    pl.waterers[p.name] = now;
    bump('water');
    if (C.isCoop(pl, now)) pl.coop = true;
    if (!wasCoop && C.isCoop(pl, now)) {
      bump('coop');
      addLove(3, 'coop', 30);
      return { msg: '💕 둘이 함께 물을 줬어요! 1.5배로 자라요' };
    }
    return { msg: `💧 물을 줬어요 (${C.upVal(state, 'can')}시간 촉촉)` };
  },
  fert(p, b) {
    const i = plotIndex(b);
    const pl = state.plots[i];
    if (!pl) return '빈 밭이에요';
    if (C.plotStage(pl) === 3) return '이미 다 자랐어요';
    if (!take(state.storage, 'fert')) return '비료가 없어요. 상점에서 사 오세요';
    const s = C.SEEDS[pl.seed];
    pl.growth = Math.min(s.grow, pl.growth + s.grow * C.FERT_BOOST);
    return { msg: `🧪 비료를 줬어요! ${josa(s.name, '이', '가')} 쑥 자랐어요` };
  },
  harvest(p, b) {
    const i = plotIndex(b);
    const pl = state.plots[i];
    if (!pl) return '빈 밭이에요';
    if (C.plotStage(pl) !== 3) return '아직 덜 자랐어요';
    const s = C.SEEDS[pl.seed];
    const n = Math.random() < C.upVal(state, 'basket') ? 2 : 1;
    give(state.storage, pl.seed, n);
    state.harvested[pl.seed] = (state.harvested[pl.seed] || 0) + n;
    state.plots[i] = null;
    bump('harvest');
    // 둘이 함께 키운 작물은 가끔 황금 작물 (그 자리에서 코인 3배)
    if (pl.coop && Math.random() < C.GOLD_CHANCE) {
      const bonus = s.sell * 3;
      state.coins += bonus;
      bump('gold');
      const t = `🌟 황금 ${s.name}! 둘이 정성껏 키워서 반짝반짝 · +${bonus}코인`;
      sysChat(t); notice(t, p.pid);
      return { msg: t, data: { icon: '🌟', gold: true } };
    }
    return { msg: `${s.icon} ${s.name}${n > 1 ? ' 2개' : ''} 수확! 창고에 넣었어요${n > 1 ? ' 🧺✨' : ''}`, data: { icon: s.icon } };
  },
  // 낚시: 입질 → 서버가 물고기를 정함 → 끌어올리기 성공하면 창고로
  bite(p) {
    const where = C.waterAt(p.map, p.x, p.y);
    if (!where) return '물가 가까이 가야 해요';
    // 좋은 낚싯대일수록 귀한 것(잘 안 잡히는 것)이 더 잘 물어요
    const boost = 1 + (C.upVal(state, 'rod') - 1) * 1.6;
    const key = weightedPick(Object.entries(C.FISH).filter(([, f]) => f.where === where).map(([k, f]) => [k, f.w < 6 ? f.w * boost : f.w]));
    p.pendingFish = key; p.pendingAt = Date.now();
    return { quiet: true, data: { w: C.FISH[key].w } };
  },
  reel(p, b) {
    const key = p.pendingFish;
    p.pendingFish = null;
    if (!key || Date.now() - p.pendingAt > 20000) return '놓쳤어요';
    if (!b.ok) return { quiet: true };
    const f = C.FISH[key];
    state.fishCaught[key] = (state.fishCaught[key] || 0) + 1;
    bump('fish');
    if (f.release) {
      addLove(3, 'dolphin', 9);
      const t = `🐬 ${p.name}님 앞에 돌고래가 나타나 인사했어요! (도감 등록 · 💗+3)`;
      sysChat(t); notice(t, p.pid);
      return { msg: t, data: { icon: f.icon, key } };
    }
    give(state.storage, key);
    if (key === 'ring') { const t = `💍 ${p.name}님이 연못에서 반짝이는 반지를 낚았어요!`; sysChat(t); notice(t, p.pid); }
    return { msg: `${f.icon} ${josa(f.name, '을', '를')} 낚았어요! 창고에 넣었어요`, data: { icon: f.icon, key } };
  },
  cook(p, b) {
    const r = C.RECIPES[b.recipe];
    if (!r) return '없는 요리예요';
    for (const [k, n] of Object.entries(r.need)) if (!((state.storage[k] || 0) >= n)) return `재료가 부족해요 (${C.goodInfo(k).name} ${n}개 필요)`;
    for (const [k, n] of Object.entries(r.need)) take(state.storage, k, n);
    give(state.dishes, b.recipe);
    bump('cook');
    return { msg: `${r.icon} ${josa(r.name, '을', '를')} 만들었어요!` };
  },
  sell(p, b) {
    const all = !!b.all;
    let price, map, label;
    if (b.what === 'dish') { const r = C.RECIPES[b.key]; if (!r) return '없는 요리예요'; price = r.sell; map = state.dishes; label = r; }
    else { const g = C.SEEDS[b.key] || C.FISH[b.key] || C.FORAGE[b.key]; if (!g) return '팔 수 없는 물건이에요'; price = g.sell; map = state.storage; label = g; }
    const n = all ? (map[b.key] || 0) : 1;
    if (!n || !take(map, b.key, n)) return '창고에 없어요';
    state.coins += price * n;
    return { msg: `${label.icon} ${label.name} ${n}개를 팔았어요 +${price * n}코인` };
  },
  eat(p, b) {
    const r = C.RECIPES[b.recipe];
    if (!r) return '없는 요리예요';
    if (!state.dishes[b.recipe]) return '그 요리가 없어요';
    const o = partnerNear(p, 2.5);
    if (!o) return '상대가 옆에 있어야 함께 먹을 수 있어요 (지도에서 가까이 가 보세요)';
    take(state.dishes, b.recipe);
    const now = Date.now();
    p.emote = '😋'; p.emoteAt = now; o.emote = '😋'; o.emoteAt = now; dirtyPlayers = true;
    addLove(r.love);
    bump('eat');
    const text = `${r.icon} ${p.name}님과 ${o.name}님이 함께 ${josa(r.name, '을', '를')} 먹었어요! 💗+${r.love}`;
    sysChat(text); notice(text, p.pid);
    return { msg: text };
  },
  pet(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    const info = C.PETS[pet.kind] || {};
    p.emote = '🥰'; p.emoteAt = Date.now(); dirtyPlayers = true;
    pet.happyAt = Date.now();
    addLove(1, 'pet', 10);
    petFr(pet, 1, 'pet', 5);
    bump('pet');
    return { msg: `${info.icon} ${petName(pet)}: "${info.sound || '♪'}"` };
  },
  feed(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    const info = C.PETS[pet.kind];
    if (state.petFed[pet.id] === today()) return `${josa(petName(pet), '은', '는')} 오늘 이미 배불러요`;
    // 좋아하는 먹이 먼저, 없으면 작물 (싼 것부터)
    const cats = {
      crop: k => C.SEEDS[k],
      fish: k => C.FISH[k] && C.FISH[k].sell > 1,
      forage: k => C.FORAGE[k] && !C.SHELL_W[k],
    };
    const pickFrom = test => Object.keys(state.storage).filter(k => state.storage[k] > 0 && test(k)).sort((a, b2) => C.goodInfo(a).sell - C.goodInfo(b2).sell)[0];
    const liked = pickFrom(cats[info.likes] || cats.crop);
    const food = liked || pickFrom(cats.crop) || pickFrom(cats.forage) || pickFrom(cats.fish);
    if (!food) return '먹일 것이 창고에 없어요 (작물·물고기·열매)';
    take(state.storage, food);
    state.petFed[pet.id] = today();
    pet.fedAt = Date.now(); pet.happyAt = Date.now();
    addLove(2);
    petFr(pet, liked ? 5 : 3);
    bump('feed');
    // 친할수록 좋은 선물
    const lv = C.petLevel(pet.fr);
    let gift;
    const r = Math.random();
    if (lv >= 3 && r < 0.15 + lv * 0.03) {
      const k = C.PET_RARE_GIFTS[Math.floor(Math.random() * C.PET_RARE_GIFTS.length)];
      give(state.inventory, k); gift = `✨ ${C.ITEMS[k].icon} ${C.ITEMS[k].name}`;
    } else if (r < 0.6) {
      const c = 10 + lv * 6 + Math.floor(Math.random() * 31);
      state.coins += c; gift = `🪙 ${c}코인`;
    } else {
      const k = C.PET_GIFTS[Math.floor(Math.random() * C.PET_GIFTS.length)];
      give(state.inventory, k); gift = `${C.ITEMS[k].icon} ${C.ITEMS[k].name}`;
    }
    const g = C.goodInfo(food);
    return { msg: `${info.icon} ${g.icon} 냠냠!${liked ? ' 제일 좋아하는 먹이예요 💕' : ''} 고맙다고 선물을 물어 왔어요: ${gift}` };
  },
  treat(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    if (pet.treatDay === today()) return `${josa(petName(pet), '은', '는')} 오늘 간식을 이미 먹었어요`;
    if (!take(state.storage, 'treat')) return '간식이 없어요. 상점에서 🦴 펫 간식을 사 오세요';
    pet.treatDay = today(); pet.happyAt = Date.now();
    petFr(pet, 5);
    return { msg: `🦴 ${petName(pet)}: "${(C.PETS[pet.kind] || {}).sound || '♪'}" 간식 최고! (친밀도 +5)` };
  },
  play(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    const left = (pet.playAt || 0) + C.PET_PLAY_MS - Date.now();
    if (left > 0) return `${josa(petName(pet), '은', '는')} 지금 쉬는 중이에요 (${Math.ceil(left / 60000)}분 뒤에 다시)`;
    pet.playAt = Date.now(); pet.happyAt = Date.now();
    petFr(pet, 3);
    addLove(1, 'pet', 10);
    bump('play');
    const toys = ['🎾', '🧶', '🪀', '🥏'];
    return { msg: `${toys[pet.id % toys.length]} ${josa(petName(pet), '과', '와')} 신나게 놀았어요! (친밀도 +3)`, data: { toy: toys[pet.id % toys.length] } };
  },
  walk(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    if (pet.follow === p.name) { pet.follow = ''; return { msg: `🏡 ${josa(petName(pet), '이', '가')} 집으로 돌아갔어요` }; }
    for (const o of state.pets) if (o.follow === p.name) o.follow = '';   // 한 번에 한 마리
    pet.follow = p.name;
    return { msg: `🦮 ${josa(petName(pet), '이', '가')} 따라와요! 같이 걸으면 친해져요` };
  },
  petName(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    const name = String(b.name || '').trim().slice(0, 10);
    pet.name = name;
    return { msg: name ? `${(C.PETS[pet.kind] || {}).icon} 이제 이름은 '${name}'이에요` : '이름을 지웠어요' };
  },
  // 재주 부리기 (친밀도 하트 2개부터, 펫마다 10분에 한 번)
  trick(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    if (C.petLevel(pet.fr) < 2) return `친밀도 하트 2개부터 재주를 부려요`;
    const left = (pet.trickAt || 0) + 10 * 60 * 1000 - Date.now();
    if (left > 0) return `${josa(petName(pet), '은', '는')} 숨 고르는 중이에요 (${Math.ceil(left / 60000)}분 뒤에)`;
    const tricks = ['빙글빙글 돌기', '점프', '하이파이브', '데굴데굴 구르기', '두 발로 서기'];
    const t = tricks[Math.floor(Math.random() * tricks.length)];
    pet.trickAt = Date.now(); pet.trick = t; pet.happyAt = Date.now();
    petFr(pet, 2, 'trick', 6);
    addLove(1, 'pet', 10);
    return { msg: `🎪 ${josa(petName(pet), '이', '가')} ${t}를 했어요! 👏👏`, data: { trick: t } };
  },
  petAcc(p, b) {
    const pet = findPet(b.id);
    if (!pet) return '없는 친구예요';
    const a = C.PET_ACC.find(x => x.icon === b.acc);
    if (!a) return '없는 액세서리예요';
    if (C.petLevel(pet.fr) < a.lv) return `친밀도 하트 ${a.lv}개부터 쓸 수 있어요`;
    pet.acc = a.icon;
  },
  // 숲에서 채집 (3시간마다 다시 열림)
  forage(p, b) {
    const map = p.map || 'home', m = C.MAPS[map];
    if (!m || !m.forage) return '숲이나 꽃 언덕에서만 할 수 있어요';
    const i = Number(b.idx), spot = m.forage[i];
    if (!spot) return '없는 자리예요';
    if (Math.hypot(spot.x + 0.5 - p.x, spot.y + 0.5 - p.y) > 2) return '더 가까이 가야 해요';
    const slot = C.forageSlot(Date.now()), fk = C.forageKey(map, i);
    if (state.forage[fk] === slot) return '이미 따 갔어요. 조금 뒤에 다시 열려요';
    state.forage[fk] = slot;
    const n = Math.random() < 0.25 ? 2 : 1;
    const k = map === 'hill' && Math.random() < 0.08 ? 'clover' : spot.k;
    give(state.storage, k, n);
    bump('forage');
    const g = C.FORAGE[k];
    if (k === 'clover') { const t = `🍀 ${p.name}님이 네잎클로버를 찾았어요! 행운이 와요`; sysChat(t); notice(t, p.pid); }
    return { msg: `${g.icon} ${g.name} ${n}개를 땄어요! 창고에 넣었어요`, data: { icon: g.icon } };
  },
  // 바닷가 조개 줍기 (날마다 새로)
  shell(p, b) {
    if ((p.map || 'home') !== 'beach') return '바닷가에서만 할 수 있어요';
    const i = Number(b.idx), spots = C.shellSpots(today()), spot = spots[i];
    if (!spot) return '없는 자리예요';
    if (Math.hypot(spot.x + 0.5 - p.x, spot.y + 0.5 - p.y) > 2) return '더 가까이 가야 해요';
    if (state.shells.date !== today()) state.shells = { date: today(), taken: [] };
    if (state.shells.taken.includes(i)) return '누가 벌써 주워 갔어요';
    state.shells.taken.push(i);
    const k = weightedPick(Object.entries(C.SHELL_W));
    give(state.storage, k);
    bump('shell');
    const g = C.FORAGE[k];
    return { msg: `${g.icon} ${josa(g.name, '을', '를')} 주웠어요!`, data: { icon: g.icon } };
  },
  // 마을 분수에 소원 빌기 (하루 한 번, 5코인)
  wish(p) {
    if (!nearProp(p, 'town', 'wish')) return '분수 가까이 가야 해요';
    if (state.wishDay[p.name] === today()) return '소원은 하루에 한 번만 빌 수 있어요. 내일 또 와요';
    if (state.coins < 5) return '동전 5코인이 필요해요';
    state.coins -= 5;
    state.wishDay[p.name] = today();
    bump('wish');
    const r = Math.random();
    let got;
    if (r < 0.4) { const c = 20 + Math.floor(Math.random() * 41); state.coins += c; got = `🪙 ${c}코인이 쏟아졌어요`; }
    else if (r < 0.65) { const k = C.PET_GIFTS.concat(['lantern', 'star', 'vase'])[Math.floor(Math.random() * 10)]; give(state.inventory, k); got = `${C.ITEMS[k].icon} ${josa(C.ITEMS[k].name, '을', '를')} 받았어요`; }
    else if (r < 0.85) { addLove(6); got = '💗 마음이 따뜻해졌어요 (애정 +6)'; }
    else { give(state.storage, 'fert', 2); give(state.storage, 'treat', 1); got = '🧪 비료 2개와 🦴 간식을 받았어요'; }
    return { msg: `⛲ 동전을 던지고 소원을 빌었어요… ✨ ${got}`, data: { icon: '✨' } };
  },
  // 마을 카페 데이트 (둘이 같이)
  cafe(p) {
    if (!nearProp(p, 'town', 'cafe')) return '카페 앞으로 가야 해요';
    const o = partnerNear(p, 3);
    if (!o) return '☕ 카페 데이트는 둘이 함께 와야 해요 (상대를 데려오세요)';
    if (state.coins < 10) return '커피 두 잔에 10코인이 필요해요';
    state.coins -= 10;
    const now = Date.now();
    p.emote = '☕'; p.emoteAt = now; o.emote = '☕'; o.emoteAt = now; dirtyPlayers = true;
    const got = addLove(6, 'cafe', 12);
    bump('cafe');
    const text = `☕ ${p.name}님과 ${o.name}님이 카페에서 데이트했어요${got ? ` 💗+${got}` : ' (오늘 애정은 다 받았어요)'}`;
    sysChat(text); notice(text, p.pid);
    return { msg: text };
  },
  // 숲 모닥불 앞에서 도란도란
  campfire(p) {
    if (!nearProp(p, 'forest', 'campfire')) return '모닥불 가까이 가야 해요';
    const o = partnerNear(p, 3.5);
    if (!o) return '🔥 따뜻해요. 둘이 같이 앉으면 더 좋을 거예요';
    const now = Date.now();
    p.emote = '🥰'; p.emoteAt = now; o.emote = '🥰'; o.emoteAt = now; dirtyPlayers = true;
    const got = addLove(4, 'campfire', 12);
    if (!got) return { msg: '🔥 모닥불이 타닥타닥… (오늘 애정은 다 받았어요)' };
    const text = `🔥 ${p.name}님과 ${o.name}님이 모닥불 앞에서 도란도란 💗+${got}`;
    sysChat(text); notice(text, p.pid);
    return { msg: text };
  },
  // 시장: 오늘의 특가 물건을 두 배로
  market(p) {
    if (!nearProp(p, 'town', 'market')) return '시장 앞으로 가야 해요';
    const key = C.marketDeal(today()), g = C.goodInfo(key);
    const n = state.storage[key] || 0;
    if (!n) return `오늘 시장은 ${g.icon} ${josa(g.name, '을', '를')} ${C.MARKET_MULT}배로 사요. 창고에 없어요`;
    take(state.storage, key, n);
    const coins = g.sell * C.MARKET_MULT * n;
    state.coins += coins;
    return { msg: `🏪 ${g.icon} ${g.name} ${n}개를 ${C.MARKET_MULT}배로 팔았어요 +${coins}코인` };
  },
  // 힐링 모드 들어가기/나오기 (scene = '' 이면 나옴)
  chill(p, b) {
    const scene = C.CHILL[b.scene] ? b.scene : '';
    if (scene === (p.chill || '')) return { quiet: true };
    p.chill = scene; p.chillAt = scene ? Date.now() : 0;
    dirtyPlayers = true;
    if (scene) {
      for (const o of players.values()) {
        if (o.name === p.name || o.chill !== scene) continue;
        const res = streams.get(o.pid);
        if (res) send(res, 'notice', { text: `${C.CHILL[scene].icon} ${p.name}님이 옆에 앉았어요` });
      }
    }
    return { quiet: true };
  },
  // 상대에게 "같이 쉬자" 부르기
  chillInvite(p, b) {
    const scene = C.CHILL[b.scene] ? b.scene : '';
    if (!scene) return '없는 장면이에요';
    let n = 0;
    for (const o of players.values()) {
      if (o.name === p.name) continue;
      const res = streams.get(o.pid);
      if (res) { send(res, 'invite', { from: p.name, scene }); n++; }
    }
    if (!n) return '지금 접속한 사람이 없어요';
    return { quiet: true, msg: `💌 같이 ${C.CHILL[scene].name} 하자고 불렀어요` };
  },
  // 고마운 것 한 줄 → 등불
  lantern(p, b) {
    const text = String(b.text || '').trim().slice(0, 40);
    if (!text) return '한 줄 적어 주세요';
    state.lanterns.push({ id: state.nextId++, from: p.name, color: p.color, text, at: Date.now() });
    if (state.lanterns.length > 200) state.lanterns.splice(0, state.lanterns.length - 200);
    const got = addLove(2, 'lantern', 10);
    bump('lantern');
    notice(`🏮 ${p.name}님이 고마움 등불을 띄웠어요: "${text}"`, p.pid);
    return { msg: `🏮 등불을 띄웠어요${got ? ` 💗+${got}` : ''}` };
  },
  // 일기를 쓴 뒤 (글은 HomeManager 일기장에 저장되고, 게임에는 기분만)
  diary(p, b) {
    const mood = C.moodOf(b.mood);
    if (!mood) return '없는 기분이에요';
    if (state.diaryDay.date !== today()) state.diaryDay = { date: today(), by: {} };
    const first = !state.diaryDay.by[p.name];
    state.diaryDay.by[p.name] = mood.name;
    if (!first) return { msg: '📔 일기를 고쳤어요' };
    state.coins += 20;
    const got = addLove(5, 'diary', 10);
    bump('diary');
    const text = `📔 ${p.name}님이 오늘 일기를 썼어요 · 기분 ${mood.icon} ${mood.name}`;
    sysChat(text); notice(text, p.pid);
    return { msg: `📔 일기 저장! +20코인${got ? ` 💗+${got}` : ''}` };
  },
  buy(p, b) {
    const tool = C.TOOLS[b.kind];
    if (tool) {
      if (state.coins < tool.price) return `코인이 부족해요 (${tool.price}코인 필요)`;
      state.coins -= tool.price;
      give(state.storage, b.kind);
      return { msg: `${tool.icon} ${josa(tool.name, '을', '를')} 샀어요 (창고)` };
    }
    const it = C.ITEMS[b.kind];
    if (!it || (it.craft && !it.yard)) return '없는 물건이에요';
    if (it.lv && C.loveLevel(state.love) + 1 < it.lv) return `애정 레벨 ${it.lv}부터 살 수 있어요`;
    if (it.season && C.season(today()) !== it.season) return '지금 계절에는 팔지 않아요';
    if (state.coins < it.price) return `코인이 부족해요 (${it.price}코인 필요)`;
    state.coins -= it.price;
    give(state.inventory, b.kind);
    return { msg: `${it.icon || '🧶'} ${josa(it.name, '을', '를')} 샀어요. 꾸미기 탭에서 놓아 보세요` };
  },
  adopt(p, b) {
    const pet = C.PETS[b.kind];
    if (!pet) return '없는 친구예요';
    if (state.pets.length >= 10) return '친구는 10마리까지만 키울 수 있어요';
    if (pet.lv && C.loveLevel(state.love) + 1 < pet.lv) return `애정 레벨 ${pet.lv}부터 데려올 수 있어요`;
    if (state.coins < pet.price) return `코인이 부족해요 (${pet.price}코인 필요)`;
    state.coins -= pet.price;
    const name = String(b.name || '').trim().slice(0, 10);
    state.pets.push({ id: state.nextId++, kind: b.kind, at: Date.now(), name, fr: 0, acc: '' });
    checkAchievements();
    return { msg: `${pet.icon} ${josa(name || pet.name, '이', '가')} 가족이 되었어요! 🐾 펫 탭에서 돌봐 주세요` };
  },
  place(p, b) {
    const kind = String(b.kind || '');
    if (!(state.inventory[kind] > 0)) return '가방에 그 물건이 없어요';
    const x = Number(b.x), y = Number(b.y);
    const err = C.placeError(kind, x, y, state.items);
    if (err) return err;
    state.items.push({ id: state.nextId++, kind, x, y });
    take(state.inventory, kind);
    bump('place');
    // 아늑함 단계 보상 (단계마다 한 번)
    state.cozyDone = state.cozyDone || {};
    const lv = C.cozyLevel(C.cozy(state));
    for (let i = 0; i <= lv; i++) {
      if (state.cozyDone[i]) continue;
      state.cozyDone[i] = Date.now();
      const c = C.COZY[i];
      state.coins += c.reward;
      const t = `🏠 집 아늑함 단계 달성: '${c.name}' (+${c.reward}코인)`;
      sysChat(t); notice(t);
    }
  },
  pickup(p, b) {
    const i = state.items.findIndex(o => o.id === Number(b.id));
    if (i < 0) return '이미 치워졌어요';
    const [o] = state.items.splice(i, 1);
    give(state.inventory, o.kind);
  },
  paint(p, b) {
    const idx = Number(b.idx);
    if (b.what === 'wall' && idx >= 0 && idx < C.WALL_COLORS.length) state.wall = idx;
    else if (b.what === 'floor' && idx >= 0 && idx < C.FLOOR_COLORS.length) state.floor = idx;
    else return '없는 색이에요';
  },
  anniv(p, b) {
    const met = String(b.met || ''), wedding = String(b.wedding || '');
    if (!isDate(met) || !isDate(wedding)) return '날짜 형식이 맞지 않아요';
    state.anniv = { met, wedding };
    setTimeout(checkAnniv, 100);
    return { msg: '📅 기념일을 저장했어요' };
  },
  bucketAdd(p, b) {
    const text = String(b.text || '').trim().slice(0, 60);
    if (!text) return '내용을 적어 주세요';
    if (state.bucket.length >= 100) return '버킷리스트는 100개까지예요';
    state.bucket.push({ id: state.nextId++, text, by: p.name, at: Date.now(), done: false });
  },
  bucketToggle(p, b) {
    const it = state.bucket.find(x => x.id === Number(b.id));
    if (!it) return '없는 항목이에요';
    it.done = !it.done;
    it.doneAt = it.done ? Date.now() : 0;
    if (it.done && !it.rewarded) {
      it.rewarded = true;
      addLove(10);
      const text = `✅ 버킷리스트 달성: ${it.text} 💗+10`;
      sysChat(text); notice(text, p.pid);
      checkAchievements();
      return { msg: text };
    }
  },
  bucketDel(p, b) {
    const i = state.bucket.findIndex(x => x.id === Number(b.id));
    if (i < 0) return '없는 항목이에요';
    state.bucket.splice(i, 1);
  },
  // 업그레이드 (물뿌리개·낚싯대·운동화·바구니·밭 넓히기·스프링클러)
  upgrade(p, b) {
    const u = C.UPGRADES[b.key];
    if (!u || !Object.prototype.hasOwnProperty.call(C.UPGRADES, b.key)) return '없는 업그레이드예요';
    const lv = C.upLv(state, b.key);
    if (lv >= u.prices.length) return '이미 최고 단계예요';
    if (u.lv && C.loveLevel(state.love) + 1 < u.lv) return `애정 레벨 ${u.lv}부터 할 수 있어요`;
    const price = u.prices[lv];
    if (state.coins < price) return `코인이 부족해요 (${price}코인 필요)`;
    state.coins -= price;
    state.up[b.key] = lv + 1;
    if (b.key === 'field') {
      // 새로 열린 밭 자리에 놓인 물건은 가방으로
      const n = C.plotCount(state);
      for (let i = state.items.length - 1; i >= 0; i--) {
        const o = state.items[i], k = C.plotAt(o.x, o.y), it = C.ITEMS[o.kind];
        if (k >= 0 && k < n && it && it.layer !== 'wall') { give(state.inventory, o.kind); state.items.splice(i, 1); }
      }
      while (state.plots.length < C.PLOTS.length) state.plots.push(null);
    }
    bump('upgrade');
    checkAchievements();
    const t = `🔧 ${p.name}님이 ${u.icon} ${u.name} ${lv + 2}단계로 올렸어요! (${u.fmt(u.val[lv + 1])})`;
    sysChat(t); notice(t, p.pid);
    return { msg: t };
  },
  // 우리 나무: 크면 하루 한 번 사과, 겨울엔 사람마다 하루 한 번 산타 선물
  tree(p) {
    const lv = C.treeLevel(state.days.length), out = [];
    if (lv >= 3 && state.treeDay !== today()) {
      state.treeDay = today();
      const n = lv - 1;
      give(state.storage, 'apple', n);
      out.push(`🍎 사과 ${n}개를 땄어요`);
    }
    if (C.season(today()) === 'winter' && state.santaDay[p.name] !== today()) {
      state.santaDay[p.name] = today();
      bump('santa');
      const r = Math.random();
      let got;
      if (r < 0.45) { const c = 15 + Math.floor(Math.random() * 36); state.coins += c; got = `🪙 ${c}코인`; }
      else if (r < 0.8) { const list = ['sock', 'bell', 'bigstar', 'globe', 'santa', 'candle', 'gift', 'snowman']; const k = list[Math.floor(Math.random() * list.length)]; give(state.inventory, k); got = `${C.ITEMS[k].icon} ${C.ITEMS[k].name}`; }
      else { give(state.storage, 'treat'); give(state.storage, 'fert'); got = '🦴 펫 간식 · 🧪 비료'; }
      if (C.isXmas(today())) { state.coins += 100; addLove(10); got += ' · 🎄 메리 크리스마스! +100코인 💗+10'; }
      out.push(`🎅 나무 아래 산타 선물: ${got}`);
    }
    if (!out.length) return { quiet: true, data: { none: true } };
    return { msg: out.join(' · '), data: { icon: out.some(x => x.startsWith('🎅')) ? '🎁' : '🍎' } };
  },
  // 깜짝 선물: 지금 서 있는 곳에 쪽지를 숨김 → 상대가 찾으면 코인·애정
  hide(p, b) {
    const text = String(b.text || '').trim().slice(0, 200);
    if (!text) return '쪽지를 적어 주세요';
    if (state.surprises.filter(x => x.by === p.name).length >= 3) return '숨겨 둔 선물은 3개까지예요. 상대가 찾으면 또 숨길 수 있어요';
    const map = p.map || 'home';
    state.surprises.push({ id: state.nextId++, by: p.name, color: p.color, map, x: +p.x.toFixed(2), y: +p.y.toFixed(2), text, at: Date.now() });
    bump('surprise');
    notice(`🎁 ${p.name}님이 어딘가에 깜짝 선물을 숨겼어요! 반짝이는 곳을 찾아보세요`, p.pid);
    return { msg: `🎁 ${C.MAPS[map].icon} ${C.MAPS[map].name}에 선물을 숨겼어요. 상대가 찾으면 알려 줄게요` };
  },
  find(p, b) {
    const s = state.surprises.find(x => x.id === Number(b.id));
    if (!s) return '이미 찾은 선물이에요';
    if (s.by === p.name) return '내가 숨긴 선물이에요. 상대가 찾을 때까지 기다려요 🤫';
    if ((p.map || 'home') !== s.map || Math.hypot(s.x - p.x, s.y - p.y) > 1.8) return '더 가까이 가야 해요';
    state.surprises = state.surprises.filter(x => x !== s);
    state.coins += 20;
    bump('surpriseFound');
    const got = addLove(5);
    state.letters.push({ id: state.nextId++, from: s.by, color: s.color, text: `🎁 (깜짝 선물 쪽지) ${s.text}`, at: Date.now() });
    if (state.letters.length > 300) state.letters.splice(0, state.letters.length - 300);
    const t = `🎁 ${p.name}님이 ${s.by}님의 깜짝 선물을 찾았어요! +20코인 💗+${got}`;
    sysChat(t); notice(t, p.pid);
    return { msg: t, data: { text: s.text, from: s.by } };
  },
  // 커플 퀴즈: 나에 대한 답(self) + 상대 답 맞히기(guess). 둘 다 내면 결과
  quiz(p, b) {
    const qs = C.quizFor(today());
    if (state.quiz.date !== today()) state.quiz = { date: today(), ans: {}, paid: false };
    const ok = a => Array.isArray(a) && a.length === qs.length && a.every(v => Number.isInteger(v) && v >= 0 && v < 4);
    if (!ok(b.self) || !ok(b.guess)) return '모든 문제에 답해 주세요';
    if (state.quiz.ans[p.name]) return '오늘 퀴즈는 이미 풀었어요';
    state.quiz.ans[p.name] = { self: b.self, guess: b.guess, at: Date.now() };
    bump('quiz');
    const names = Object.keys(state.quiz.ans);
    if (names.length >= 2 && !state.quiz.paid) {
      state.quiz.paid = true;
      const [a, c] = names, A = state.quiz.ans[a], B = state.quiz.ans[c];
      const ra = A.guess.filter((g, i) => g === B.self[i]).length, rb = B.guess.filter((g, i) => g === A.self[i]).length;
      const right = ra + rb;
      state.coins += right * 10;
      if (right) bump('quizRight', right);
      if (right === qs.length * 2) bump('quizPerfect');
      const got = right ? addLove(right * 3) : 0;
      const t = `🎯 커플 퀴즈 결과! ${a}님 ${ra}/${qs.length} · ${c}님 ${rb}/${qs.length} 맞힘 → +${right * 10}코인 💗+${got}` + (right === qs.length * 2 ? ' 💞 이심전심!' : '');
      sysChat(t); notice(t);
      return {};
    }
    notice(`🎯 ${p.name}님이 오늘 커플 퀴즈를 풀었어요. 같이 풀면 결과가 나와요!`, p.pid);
    return { msg: '🎯 답을 냈어요! 상대도 풀면 결과가 나와요' };
  },
  // 꽃 언덕 그네 (둘이 같이 타면 💗)
  swing(p) {
    if (!nearProp(p, 'hill', 'swing')) return '그네 가까이 가야 해요';
    const o = partnerNear(p, 3), now = Date.now();
    state.swingAt = now;
    if (!o) return { msg: '🎠 혼자 그네를 탔어요. 둘이 타면 더 신나요!' };
    p.emote = '🥰'; p.emoteAt = now; o.emote = '🥰'; o.emoteAt = now; dirtyPlayers = true;
    bump('swing');
    const got = addLove(4, 'swing', 12);
    const t = `🎠 ${p.name}님과 ${o.name}님이 그네를 같이 탔어요${got ? ` 💗+${got}` : ' (오늘 애정은 다 받았어요)'}`;
    sysChat(t); notice(t, p.pid);
    return { msg: t };
  },
  // 꽃 언덕 피크닉: 만든 요리를 둘이 나눠 먹으면 애정 2배
  picnic(p, b) {
    if (!nearProp(p, 'hill', 'picnic')) return '돗자리 가까이 가야 해요';
    const o = partnerNear(p, 3);
    if (!o) return '🧺 피크닉은 둘이 함께 와야 해요 (상대를 데려오세요)';
    const keys = Object.keys(state.dishes).filter(k => state.dishes[k] > 0 && C.RECIPES[k]).sort((x, y) => C.RECIPES[x].sell - C.RECIPES[y].sell);
    if (!keys.length) return '🧺 가져갈 요리가 없어요. 창고·요리 탭에서 만들어 오세요';
    const k = keys.includes(b.recipe) ? b.recipe : keys[0], r = C.RECIPES[k];
    take(state.dishes, k);
    const now = Date.now();
    p.emote = '😋'; p.emoteAt = now; o.emote = '😋'; o.emoteAt = now; dirtyPlayers = true;
    bump('picnic'); bump('eat');
    const got = addLove(r.love * 2);
    const t = `🧺 꽃 언덕 피크닉! ${p.name}님과 ${o.name}님이 ${r.icon} ${josa(r.name, '을', '를')} 나눠 먹었어요 💗+${got} (2배)`;
    sysChat(t); notice(t, p.pid);
    return { msg: t };
  },
  // 오락실: 하는 중 점수 (상대 화면에 보여요)
  // 🌳 3D 산책: 내 위치 알리기 (손잡기 판정도 여기서)
  walkLive(p, b) {
    if (b.off) { p.walk = null; dirtyPlayers = true; return { quiet: true }; }
    const num = (v, lo, hi) => Math.max(lo, Math.min(hi, Number(v) || 0));
    const now = Date.now();
    const pl = C.PLACE_IDS.includes(b.pl) ? b.pl : 'valley';
    if (pl === 'beach' && (!p.walk || p.walk.pl !== 'beach')) bump('beachvisit');
    if (!state.walk.places) state.walk.places = {};
    if (!state.walk.places[pl]) { state.walk.places[pl] = 1; bump('placevisit'); checkAchievements(); }
    p.walk = { pl, x: num(b.x, -110, 110), z: num(b.z, -100, 100), ry: num(b.ry, -1e4, 1e4), mv: b.mv === 2 ? 2 : b.mv ? 1 : 0, sit: b.sit ? 1 : 0, em: ['❤️', '😊', '👋', '😂', '🎵'].includes(b.em) ? b.em : '', j: num(b.j, 0, 3), lk: /^[0-9.]{1,15}$/.test(String(b.lk || '')) ? String(b.lk) : '', ac: /^[a-z]{1,8}$/.test(String(b.ac || '')) ? String(b.ac) : '', at: now };
    dirtyPlayers = true;
    const o = [...players.values()].find(q => q.name !== p.name && q.walk && q.walk.pl === pl && now - q.walk.at < 5000 && Math.hypot(q.walk.x - p.walk.x, q.walk.z - p.walk.z) < 3.4);
    if (o && (!p.handAt || now - p.handAt > 60000) && (!o.handAt || now - o.handAt > 55000)) {
      // 손잡고 1분마다 💗+1 (하루 20분까지)
      p.handAt = now;
      const w = state.walk;
      if (w.hand.date !== today()) w.hand = { date: today(), n: 0 };
      if (w.hand.n < 20) {
        w.hand.n++;
        bump('handwalk');
        addLove(1);
        if (w.hand.n === 1) { const t = `🤝 ${p.name}님과 ${o.name}님이 산책길에서 손을 잡았어요`; sysChat(t); notice(t); }
        save();
      }
    }
    return { quiet: true };
  },
  walk(p, b) {
    const w = state.walk;
    if (w.day.date !== today()) w.day = { date: today(), got: {} };
    if (b.kind === 'clover') {
      const id = Math.floor(Number(b.id));
      if (!(id >= 0 && id < C.WALK.clovers * C.PLACE_IDS.length)) return '없는 클로버예요';
      const pi = Math.floor(id / C.WALK.clovers), lo = pi * C.WALK.clovers;
      const got = (w.day.got[p.name] = w.day.got[p.name] || []);
      if (got.includes(id)) return { quiet: true };
      got.push(id);
      state.coins += C.WALK.cloverCoins;
      bump('clover3d');
      const mine = got.filter(i => i >= lo && i < lo + C.WALK.clovers).length;
      const all = mine === C.WALK.clovers;
      if (all) { state.coins += 20; addLove(3); }
      const what = ['🍀 네잎클로버', '🐚 조개껍데기', '🌼 들꽃', '❄️ 눈꽃 결정', '🍁 단풍잎'][pi];
      return { msg: all ? `${josa(what, '을', '를')} 오늘 다 모았어요! +${C.WALK.cloverCoins + 20}코인 💗+3` : `${what} (+${C.WALK.cloverCoins}코인 · ${mine}/${C.WALK.clovers})` };
    }
    if (b.kind === 'view') {
      const id = Math.floor(Number(b.id));
      if (!(id >= 0 && id < C.WALK.views.length)) return '없는 곳이에요';
      const first = !w.views[id];
      w.views[id] = (w.views[id] || 0) + 1;
      bump('walkview');
      if (first) { state.coins += C.WALK.viewFirst; return { msg: `📸 '${C.WALK.views[id]}' 처음 와 봤어요! +${C.WALK.viewFirst}코인`, data: { first: true } }; }
      return { quiet: true, data: { first: false } };
    }
    // ---- 🎣🦋🍎🦴 산책 생활 ----
    const L = C.LIFE, td = today();
    for (const k of ['bag', 'dex', 'friend']) if (!w[k]) w[k] = {};
    for (const k of ['talk', 'req', 'fruit', 'dig', 'cnt']) if (!w[k] || w[k].date !== td) w[k] = { date: td, got: [], by: {}, n: 0 };
    const pl = C.PLACE_IDS.includes(b.pl) ? b.pl : 'valley';
    if (b.kind === 'catch') {
      if (w.cnt.n >= C.LIFE_DAY_CAP) return '오늘은 가방이 꽉 찼어요. 내일 또 와요';
      let key = String(b.key || ''), n = 1;
      if (b.cat === 'fruit') {
        const tid = pl + ':' + Math.floor(Number(b.tree));
        if (w.fruit.got.includes(tid)) return '오늘은 이미 흔든 나무예요';
        if (!L[key] || L[key].cat !== 'fruit') return '없는 열매예요';
        w.fruit.got.push(tid); n = 3;
      } else if (b.cat === 'dig') {
        const si = Math.floor(Number(b.spot));
        if (!(si >= 0 && si < C.LIFE_DIG)) return '없는 자리예요';
        const sid = pl + ':' + si;
        if (w.dig.got.includes(sid)) return '이미 판 자리예요';
        w.dig.got.push(sid); w.cnt.n++;
        bump('dig3d');
        if (Math.random() < 0.15) { const c = 30 + Math.floor(Math.random() * 71); state.coins += c; checkAchievements(); return { data: { coins: c } }; }
        const ks = Object.keys(L).filter(k => L[k].cat === 'dig'), tot = ks.reduce((a, k) => a + L[k].w, 0);
        let r = Math.random() * tot; key = ks.find(k => (r -= L[k].w) < 0) || ks[0];
      } else {
        const it = L[key];
        if (!it || it.cat !== b.cat || !(it.pl || []).includes(pl)) return '여기선 안 잡혀요';
      }
      const it = L[key];
      const size = it.sz ? Math.max(it.sz[0], Math.min(it.sz[1], Math.round(Number(b.size) || it.sz[0]))) : 0;
      give(w.bag, key, n); w.cnt.n += b.cat === 'dig' ? 0 : n;
      const d = w.dex[key] || (w.dex[key] = { n: 0, best: 0, by: p.name, at: Date.now() });
      const first = d.n === 0; d.n += n;
      const record = size > d.best && d.n > n; if (size > d.best) d.best = size;
      if (b.cat !== 'dig') bump(it.cat === 'fish' ? 'fish3d' : it.cat === 'bug' ? 'bug3d' : 'fruit3d', n);
      let bonus = 0, done = false, love = 0;
      if (first) {
        bonus = Math.max(10, Math.round(it.sell * 0.5)); state.coins += bonus;
        if (Object.keys(L).filter(k => L[k].cat === it.cat).every(k => w.dex[k])) { done = true; state.coins += 300; addLove(10); const t = `🏆 ${C.LIFE_CAT[it.cat]} 도감을 다 채웠어요! +300코인 💗+10`; sysChat(t); notice(t); }
      }
      const mate = p.walk && [...players.values()].find(q => q.name !== p.name && q.walk && q.walk.pl === pl && Date.now() - q.walk.at < 5000 && Math.hypot(q.walk.x - p.walk.x, q.walk.z - p.walk.z) < 14);
      if (mate) { love = addLove(1, 'life', 15); if (it.sell < 250) notice(`${it.icon} ${p.name}님이 ${josa(it.name, '을', '를')} ${it.cat === 'fish' ? '낚았어요' : it.cat === 'bug' ? '잡았어요' : it.cat === 'fruit' ? '땄어요' : '캤어요'}${size ? ` (${size}cm)` : ''}`, p.pid); }
      if (it.sell >= 250) sysChat(`✨ ${p.name}님이 산책길에서 ${it.icon} ${josa(it.name, '을', '를')} 찾았어요${size ? ` (${size}cm)` : ''}!`);
      checkAchievements();
      return { data: { key, size, n, first, bonus, done, love, record, dex: Object.keys(w.dex).length } };
    }
    if (b.kind === 'gather') {
      // 🪵🪨 나무 베기·돌 캐기: 나무·바위 하나에 하루 perNode번, 하루 전체 dayCap번
      if (!w.mat) w.mat = {};
      if (!w.tools) w.tools = {};
      if (!w.gat || w.gat.date !== td) w.gat = { date: td, by: {}, n: 0 };
      const res = b.res === 'stone' ? 'stone' : 'wood', node = Math.floor(Number(b.node));
      if (!(node >= 0 && node < 5000)) return '없는 자리예요';
      if (w.gat.n >= C.GATHER.dayCap) return '오늘은 너무 많이 일했어요 · 내일 또 해요';
      const nid = pl + ':' + res[0] + node, done = w.gat.by[nid] || 0;
      if (done >= C.GATHER.perNode) return res === 'wood' ? '이 나무는 오늘 다 베었어요 · 내일 또 자라요' : '이 바위는 오늘 다 캤어요';
      w.gat.by[nid] = done + 1; w.gat.n++;
      const tool = res === 'wood' ? w.tools.axe : w.tools.pick, n = tool ? 2 : 1, got = { [res]: n };
      const r = Math.random();
      const cave = pl === 'cave' ? 2 : 1;
      if (res === 'stone' && cave > 1 && Math.random() < 0.15) got.crystal = 1;
      if (res === 'stone') { if (r < (tool ? 0.05 : 0.025) * cave) got.gold = 1; else if (r < (tool ? 0.3 : 0.15) * cave) got.iron = 1; else if (r < (tool ? 0.45 : 0.3)) got.clay = 1; }
      else if (r < 0.12) got.sap = 1;
      for (const [k, v] of Object.entries(got)) give(w.mat, k, v);
      bump('gather3d');
      return { data: { got, left: C.GATHER.perNode - done - 1, tool: !!tool } };
    }
    if (b.kind === 'craft') {
      if (!w.mat) w.mat = {};
      if (!w.tools) w.tools = {};
      const rec = C.CRAFT[b.rec];
      if (!rec || !Object.prototype.hasOwnProperty.call(C.CRAFT, b.rec)) return '없는 만들기예요';
      if (rec.tool && w.tools[b.rec]) return '이미 가지고 있어요';
      for (const [k, n] of Object.entries(rec.need)) if (!((w.mat[k] || 0) >= n)) return `재료가 부족해요 (${C.MATS[k].icon} ${C.MATS[k].name} ${n}개 필요)`;
      for (const [k, n] of Object.entries(rec.need)) take(w.mat, k, n);
      bump('craft3d');
      if (rec.tool) { w.tools[b.rec] = 1; return { msg: `🔨 ${rec.icon} ${josa(rec.name, '을', '를')} 만들었어요! ${rec.desc}`, data: { tool: b.rec } }; }
      const it = C.ITEMS[rec.item];
      give(state.inventory, rec.item);
      return { msg: `🔨 ${it.icon} ${josa(it.name, '을', '를')} 만들었어요! 우리집 꾸미기 가방에 넣었어요`, data: { item: rec.item } };
    }
    if (b.kind === 'expand' || b.kind === 'place3' || b.kind === 'pick3') {
      const r3 = state.room3 && Array.isArray(state.room3.items) ? state.room3 : (state.room3 = { lv: 0, items: [] });
      if (!w.mat) w.mat = {};
      if (b.kind === 'expand') {
        const nx = C.ROOM3[(r3.lv || 0) + 1];
        if (!nx) return '이미 가장 큰 집이에요';
        if (state.coins < nx.coins) return `코인이 부족해요 (${nx.coins}코인 필요)`;
        for (const [k, n] of Object.entries(nx.need)) if (!((w.mat[k] || 0) >= n)) return `재료가 부족해요 (${C.MATS[k].icon} ${C.MATS[k].name} ${n}개 필요)`;
        for (const [k, n] of Object.entries(nx.need)) take(w.mat, k, n);
        state.coins -= nx.coins; r3.lv = (r3.lv || 0) + 1;
        bump('expand3d');
        const t = `🏡 ${p.name}님이 우리집을 넓혔어요! '${nx.name}'`; sysChat(t); notice(t, p.pid);
        return { msg: t };
      }
      if (b.kind === 'place3') {
        const kind = String(b.item || ''), it = C.ITEMS[kind], x = Number(b.x), y = Number(b.y);
        if (!it || !(state.inventory[kind] > 0)) return '가방에 그 물건이 없어요';
        const r = C.room3(state);
        if (it.layer === 'wall') { if (!(y === -99 && Number.isInteger(x) && x >= r.x0 && x <= r.x1 && (x < 2 || x > 10))) return '넓힌 방 뒷벽에만 걸 수 있어요'; }
        else if (!C.room3Extra(state, x, y)) return '넓힌 방 칸에만 놓을 수 있어요';
        const layer = it.layer === 'rug' ? 'rug' : it.layer === 'wall' ? 'wall' : 'top';
        if (r3.items.some(o => o.x === x && o.y === y && ((C.ITEMS[o.kind] || {}).layer === 'rug' ? 'rug' : (C.ITEMS[o.kind] || {}).layer === 'wall' ? 'wall' : 'top') === layer)) return '이미 다른 물건이 있어요';
        if (r3.items.length >= 200) return '물건이 너무 많아요';
        r3.items.push({ id: state.nextId++, kind, x, y }); take(state.inventory, kind);
        return { msg: '' };
      }
      const i = r3.items.findIndex(o => o.id === Number(b.id));
      if (i < 0) return '없는 물건이에요';
      give(state.inventory, r3.items[i].kind); r3.items.splice(i, 1);
      return { msg: '' };
    }
    // 🏡 마당 꾸미기 (골짜기 우리집 왼쪽 마당)
    if (b.kind === 'yard' || b.kind === 'yardpick' || b.kind === 'yardturn') {
      const Y = state.yard3 && Array.isArray(state.yard3.items) ? state.yard3 : (state.yard3 = { items: [] });
      if (b.kind === 'yard') {
        const kind = String(b.item || ''), it = C.ITEMS[kind], x = Math.round(Number(b.x) * 2) / 2, z = Math.round(Number(b.z) * 2) / 2;
        if (!it || !(state.inventory[kind] > 0)) return '가방에 그 물건이 없어요';
        if (it.layer === 'wall' || it.layer === 'rug') return '벽장식·깔개는 집 안에 놓아요';
        if (!C.inYard(x, z)) return '마당 안에만 놓을 수 있어요';
        if (Y.items.some(o => Math.hypot(o.x - x, o.z - z) < 0.9)) return '바로 옆에 다른 물건이 있어요';
        if (Y.items.length >= 150) return '마당이 꽉 찼어요';
        Y.items.push({ id: state.nextId++, kind, x, z, r: (Number(b.r) || 0) % 4 }); take(state.inventory, kind); bump('yard3d'); checkAchievements();
        return { msg: '' };
      }
      const o = Y.items.find(q => q.id === Number(b.id)); if (!o) return '없는 물건이에요';
      if (b.kind === 'yardturn') { o.r = ((o.r || 0) + 1) % 4; return { msg: '' }; }
      give(state.inventory, o.kind); Y.items.splice(Y.items.indexOf(o), 1);
      return { msg: '' };
    }
    // 💌 주민 편지: 하루에 한 번 1~2통, 선물 받기, 답장(친해짐)
    if (b.kind === 'treasure') {
      if (String(b.pl) !== C.treasurePl(today())) return '여기엔 보물이 없어요';
      if (w.treasure === today()) return '오늘의 보물은 이미 찾았어요 · 내일 새 지도가 와요';
      w.treasure = today(); bump('treasure3d');
      if (!w.mat) w.mat = {}; const addMat = (k, n) => { w.mat[k] = (w.mat[k] || 0) + n; return `${C.MATS[k].icon}${C.MATS[k].name} ${n}`; };
      const c = 250 + Math.floor(Math.random() * 350); state.coins += c; addLove(2);
      const pool = Object.keys(C.ITEMS).filter(k => !C.ITEMS[k].craft && !C.ITEMS[k].yard && (C.ITEMS[k].price || 0) >= 200 && (C.ITEMS[k].price || 0) <= 1200);
      let extra = '';
      if (pool.length && Math.random() < 0.45) { const k = pool[Math.floor(Math.random() * pool.length)]; give(state.inventory, k); extra = ` · ${C.ITEMS[k].icon} ${C.ITEMS[k].name}`; }
      else extra = ` · ${addMat(Math.random() < 0.5 ? 'gold' : 'crystal', 1 + Math.floor(Math.random() * 2))}`;
      checkAchievements();
      const t = `🗺️ ${p.name}님이 보물 지도의 보물 상자를 파냈어요! 🪙${c}${extra} 💗+2`; sysChat(t);
      return { msg: t };
    }
    if (b.kind === 'deliv') {
      const dv = C.delivOf(today()); if (!dv) return '배달 부탁이 없어요';
      if (!w.deliv || w.deliv.date !== today()) w.deliv = { date: today(), st: 0 };
      const D = w.deliv;
      if (b.op === 'take') { if (b.vid !== dv.from) return '이 주민의 부탁이 아니에요'; if (D.st) return { msg: '' }; D.st = 1; return { msg: `📦 ${dv.fromName}의 소포를 받았어요 → ${dv.toName}에게 전해 줘요` }; }
      if (b.op === 'give') {
        if (b.vid !== dv.to || D.st !== 1) return '전해 줄 소포가 없어요';
        D.st = 2; if (!w.friend) w.friend = {}; for (const id of [dv.from, dv.to]) w.friend[id] = (w.friend[id] || 0) + 2;
        state.coins += 180; bump('deliv3d'); checkAchievements();
        const t = `📦 ${p.name}님이 ${dv.fromName}의 소포를 ${dv.toName}에게 배달했어요! 🪙180 · 둘 다 더 친해졌어요`; sysChat(t);
        return { msg: t };
      }
      return '알 수 없는 배달이에요';
    }
    // 💞 둘이 함께 (춤·커플 사진·소풍) — 하루에 조금씩 애정이 올라요
    if (b.kind === 'duo') {
      const op = String(b.op || ''); if (!['dance', 'photo', 'picnic'].includes(op)) return '모르는 함께하기예요';
      if (names().size < 2) return { msg: '' };
      const got = addLove(op === 'picnic' ? 4 : 2, 'duo_' + op, op === 'picnic' ? 8 : 6); bump('duo');
      return { msg: got ? `💗 애정 +${got}` : '' };
    }
    // 🍯 벌집 꿀 · 🎈 풍선 선물 (하루 몇 번까지)
    if (b.kind === 'honey' || b.kind === 'balloon') {
      const lim = b.kind === 'honey' ? 3 : 5; w.daily = w.daily && w.daily.date === today() ? w.daily : { date: today() }; const n = w.daily[b.kind] || 0;
      if (n >= lim) return { msg: b.kind === 'honey' ? '🍯 오늘은 꿀을 충분히 모았어요' : '🎈 오늘 풍선 선물은 다 받았어요' };
      w.daily[b.kind] = n + 1; const coins = b.kind === 'honey' ? 30 + Math.floor(Math.random() * 20) : 50 + Math.floor(Math.random() * 70); state.coins += coins; bump(b.kind);
      return { msg: b.kind === 'honey' ? `🍯 달콤한 꿀! ${coins}코인` : `🎈 풍선 선물 상자: ${coins}코인`, data: { coins } };
    }
    // 🎄 크리스마스 선물 (12월 20~26일 · 하루 한 번)
    if (b.kind === 'xmas') {
      const d = new Date(), md = (d.getMonth() + 1) * 100 + d.getDate(); if (md < 1220 || md > 1226) return '크리스마스 주간에만 열려요';
      w.xmas = w.xmas || {}; const key = today() + ':' + p.name; if (w.xmas[key]) return '오늘 선물은 이미 받았어요 · 내일 또 와요';
      w.xmas[key] = 1; for (const k of Object.keys(w.xmas)) if (!k.startsWith(today())) delete w.xmas[k];
      const coins = 60 + Math.floor(Math.random() * 60); state.coins += coins; addLove(2, 'xmas', 2); bump('xmas');
      return { msg: `🎁 트리 아래 선물: ${coins}코인${md === 1225 ? ' · 🎄 메리 크리스마스!' : ''}`, data: { coins } };
    }
    if (b.kind === 'dance') { const dd = w.danceDay === today() ? (w.dance || 0) : 0; if (dd >= 30) return { msg: '' }; w.danceDay = today(); w.dance = dd + 1; bump('dance3d'); checkAchievements(); return { msg: '' }; }
    if (b.kind === 'vmail' || b.kind === 'vmailget' || b.kind === 'vreply') {
      if (!Array.isArray(w.vmail)) w.vmail = [];
      const td = today(), vs = C.VILLAGERS.filter(v => !v.shop);
      if (b.kind === 'vmail') {
        if (w.vmailDate === td) return { quiet: true, data: { n: 0 } };
        w.vmailDate = td;
        let h = C.hash('vmail' + td), n = 1 + (h % 2);
        for (let i = 0; i < n; i++) {
          const v = vs[h % vs.length]; h = C.hash(String(h) + i);
          const f = w.friend[v.id] || 0, r = h % 100;
          const mats = ['wood', 'stone', 'clay', 'iron'], m = mats[h % (f >= 3 ? 4 : 3)];
          const furn = C.FRIEND_GIFTS.concat(['y_flower', 'y_hedge', 'y_birdhouse', 'y_stone']).filter(k => C.ITEMS[k]);
          const gift = r < 40 ? { t: 'mat', k: m, n: 3 + (h % 4) + (f >= 3 ? 3 : 0) } : r < 70 ? { t: 'coins', n: 30 + (h % 50) + f * 10 } : { t: 'item', k: furn[h % furn.length], n: 1 };
          const ps = v.lines && v.lines.length ? v.lines[h % v.lines.length].replace(/\{mate\}/g, '너희') : '';
          w.vmail.push({ id: state.nextId++, vid: v.id, text: C.VMAIL[(h >>> 3) % C.VMAIL.length] + (ps ? `\n추신: ${ps}` : ''), gift, at: Date.now(), got: 0, rep: 0 });
        }
        if (w.vmail.length > 40) w.vmail.splice(0, w.vmail.length - 40);
        return { msg: '', data: { n } };
      }
      const L0 = w.vmail.find(q => q.id === Number(b.id)); if (!L0) return '없는 편지예요';
      const v = C.VILLAGERS.find(x => x.id === L0.vid) || { name: '주민' };
      if (b.kind === 'vmailget') {
        if (L0.got) return '이미 받은 선물이에요';
        L0.got = 1; const g = L0.gift || {};
        let t = '';
        if (g.t === 'mat' && C.MATS[g.k]) { if (!w.mat) w.mat = {}; w.mat[g.k] = (w.mat[g.k] || 0) + g.n; t = `${C.MATS[g.k].icon} ${C.MATS[g.k].name} ${g.n}개`; }
        else if (g.t === 'coins') { state.coins += g.n; t = `🪙 ${g.n}코인`; }
        else if (g.t === 'item' && C.ITEMS[g.k]) { give(state.inventory, g.k); t = `${C.ITEMS[g.k].icon} ${C.ITEMS[g.k].name} (꾸미기 가방)`; }
        return { msg: `🎁 ${v.name}의 선물: ${t}` };
      }
      if (L0.rep) return '이미 답장했어요';
      L0.rep = 1; w.friend[L0.vid] = (w.friend[L0.vid] || 0) + 1; bump('vreply'); checkAchievements();
      return { msg: `✉️ ${v.name}에게 답장을 보냈어요 · 친해졌어요!` };
    }
    // 🗝️ 고대 유적 (1~5층): 상자 · 항아리 · 젤리 · 마지막 방 보물 (하루 단위로 새로)
    if (b.kind === 'dgn') {
      const td = today(), old = w.dgn || {};
      if (old.date !== td) w.dgn = { date: td, opened: [], keys: [], pot: 0, slime: 0, best: old.best || 0 };
      const D = w.dgn, fl = Math.max(1, Math.min(5, Math.floor(Number(b.fl)) || 1)), op = String(b.op || '');
      if (!w.mat) w.mat = {};
      const addMat = (k, n) => { w.mat[k] = (w.mat[k] || 0) + n; return `${C.MATS[k].icon}${C.MATS[k].name} ${n}`; };
      if (op === 'enter') { if (fl > D.best) { D.best = fl; if (fl >= 2) { const t = `🗝️ ${p.name}님이 고대 유적 ${fl}층에 들어갔어요!`; sysChat(t); } } return { msg: '' }; }
      if (op === 'chest') {
        const n = Math.max(0, Math.min(7, Math.floor(Number(b.n)) || 0)), id = fl + ':' + n;
        if (D.opened.includes(id)) return '이미 연 상자예요';
        D.opened.push(id); const got = [];
        if (n === 0 && !D.keys.includes(fl)) { D.keys.push(fl); got.push('🗝️ 다음 층 열쇠'); }
        const coins = 25 * fl + Math.floor(Math.random() * 40); state.coins += coins; got.push(`🪙${coins}`);
        got.push(addMat('iron', 1 + Math.floor(Math.random() * (1 + fl / 2))));
        if (Math.random() < 0.15 + fl * 0.08) got.push(addMat('gold', 1));
        if (Math.random() < 0.2 + fl * 0.06) got.push(addMat('crystal', 1));
        if (Math.random() < 0.08 + fl * 0.04) { const k = Math.random() < 0.5 ? 'relic_vase' : 'relic_scroll'; give(state.inventory, k); got.push(`${C.ITEMS[k].icon} ${C.ITEMS[k].name}!`); }
        bump('dgnchest'); checkAchievements();
        return { msg: `🎁 상자를 열었어요! ${got.join(' · ')}` };
      }
      if (op === 'grand') {
        if (fl !== 5 || !D.keys.includes(4)) return '아직 갈 수 없어요';
        if (D.opened.includes('5:g')) return '오늘은 이미 보물을 찾았어요 · 내일 유적이 새로 바뀌어요';
        if (!D.boss) return '👑 킹 젤리가 보물을 지키고 있어요 · 먼저 물리쳐요';
        D.opened.push('5:g');
        const pool = ['relic_cup', 'relic_mask', 'relic_urn'], k = pool[Math.floor(Math.random() * pool.length)];
        give(state.inventory, k); state.coins += 500; addLove(5); bump('dgnclear'); checkAchievements();
        const t = `🏆 ${p.name}님이 고대 유적 가장 깊은 곳에서 ${C.ITEMS[k].icon} ${C.ITEMS[k].name}을(를) 찾았어요! +500코인 💗+5`; sysChat(t); notice(t, p.pid);
        return { msg: t };
      }
      if (op === 'boss') {
        if (fl !== 5 || !D.keys.includes(4)) return '아직 갈 수 없어요';
        if (D.boss) return { msg: '' };
        D.boss = 1; state.coins += 200; bump('kingjelly'); checkAchievements();
        const t = `👑 ${p.name}님이 고대 유적 5층의 킹 젤리를 물리쳤어요! +200코인 ${addMat('jelly', 5)}`; sysChat(t);
        return { msg: t };
      }
      if (op === 'pot') {
        if (D.pot >= 40) return { msg: '' };
        D.pot++; const r = Math.random();
        if (r < 0.5) { const c = 3 + Math.floor(Math.random() * 8 * fl); state.coins += c; return { msg: `🏺 쨍그랑! 🪙${c}` }; }
        return { msg: `🏺 쨍그랑! ${addMat(r < 0.8 ? 'clay' : 'stone', 1 + Math.floor(Math.random() * 2))}` };
      }
      if (op === 'slime') {
        if (D.slime >= 80) return { msg: '' };
        D.slime++; const c = 4 * fl; state.coins += c; bump('slime3d'); checkAchievements();
        return { msg: `🟢 젤리를 물리쳤어요! ${addMat('jelly', 1 + (Math.random() < 0.3 ? 1 : 0))} · 🪙${c}` };
      }
      return '알 수 없는 행동이에요';
    }
    if (b.kind === 'roast') {
      const k = String(b.key || ''), it = L[k];
      if (!it || !(w.bag[k] > 0) || (it.cat !== 'fruit' && it.cat !== 'fish')) return '구울 수 없어요';
      w.bag[k]--; if (!w.bag[k]) delete w.bag[k];
      const food = it.cat === 'fruit' ? 45 : Math.min(90, 32 + Math.round(it.sell / 15));
      bump('roast3d');
      return { msg: `🔥 ${it.icon} 구운 ${it.name} 냠냠! (배부름 +${food} · 기운 +25)`, data: { food } };
    }
    if (b.kind === 'donate') {
      // 🏛️ 작은 전시관: 종류마다 한 번 기증
      if (!w.museum) w.museum = {};
      const k = String(b.key || ''), it = L[k];
      if (!it || !Object.prototype.hasOwnProperty.call(L, k)) return '없는 물건이에요';
      if (w.museum[k]) return '이미 전시 중이에요';
      if (!(w.bag[k] > 0)) return '가방에 없어요';
      take(w.bag, k); w.museum[k] = { by: p.name, at: Date.now() };
      const n = Object.keys(w.museum).length, coins = Math.max(15, Math.round(it.sell * 0.3));
      state.coins += coins; bump('donate3d');
      let extra = '';
      if (n % 10 === 0 || n === Object.keys(L).length) { state.coins += 200; addLove(5); extra = ` 🎉 전시 ${n}종 달성! +200코인 💗+5`; const t = `🏛️ 우리 전시관에 ${n}종이 모였어요!`; sysChat(t); notice(t, p.pid); }
      checkAchievements();
      return { msg: `🏛️ ${it.icon} ${josa(it.name, '을', '를')} 전시관에 기증했어요 +${coins}코인${extra}`, data: { n } };
    }
    if (b.kind === 'eatdish') {
      const k = String(b.key || ''), r = C.RECIPES[k];
      if (!r || !Object.prototype.hasOwnProperty.call(C.RECIPES, k) || !(state.dishes[k] > 0)) return '그 요리가 없어요';
      take(state.dishes, k);
      const food = Math.min(90, 35 + r.love * 4);
      return { msg: `😋 ${r.icon} ${r.name} 냠냠 (배부름 +${food} · 기운 +20)`, data: { food } };
    }
    if (b.kind === 'sellmat') {
      if (!w.mat) w.mat = {};
      const k = String(b.key), m = C.MATS[k];
      if (!m || !Object.prototype.hasOwnProperty.call(C.MATS, k) || !(w.mat[k] > 0)) return '팔 재료가 없어요';
      const n = b.many ? w.mat[k] : 1;
      take(w.mat, k, n); state.coins += m.sell * n;
      return { msg: `🪙 ${m.icon} ${m.name} ${n}개를 팔았어요 +${m.sell * n}코인` };
    }
    if (b.kind === 'buy') {
      const mt = C.merchantToday(td), it = mt.items.find(x => x.k === b.item);
      if (!it) return '오늘은 그 물건이 없어요';
      if (state.coins < it.price) return `코인이 부족해요 (${it.price}코인 필요)`;
      state.coins -= it.price; give(state.inventory, it.k); bump('merchant3d');
      return { msg: `🛍️ ${C.ITEMS[it.k].icon} ${josa(C.ITEMS[it.k].name, '을', '를')} 샀어요 · 꾸미기 탭에서 놓아 보세요` };
    }
    if (b.kind === 'wish') {
      const k = 'wish:' + p.name, n = w.talk.got.filter(x => x === k).length;
      if (n >= 3) return { msg: '🌠 오늘 소원은 세 번까지예요. 내일 밤에 또 빌어요' };
      w.talk.got.push(k); state.coins += 15; bump('wish3d');
      const mate = p.walk && [...players.values()].find(q => q.name !== p.name && q.walk && q.walk.pl === pl && Date.now() - q.walk.at < 5000 && Math.hypot(q.walk.x - p.walk.x, q.walk.z - p.walk.z) < 14);
      const love = mate ? addLove(2, 'life', 15) : 0;
      if (mate) notice(`🌠 ${p.name}님이 별똥별에 소원을 빌었어요`, p.pid);
      return { msg: `🌠 별똥별에 소원을 빌었어요 +15코인${love ? ` 💗+${love} (같이 봤어요)` : ''}` };
    }
    if (b.kind === 'eat') {
      const k = String(b.key || ''), it = L[k];
      if (!it || !(w.bag[k] > 0) || (it.cat !== 'fruit' && it.cat !== 'fish')) return '먹을 수 없어요';
      w.bag[k]--; if (!w.bag[k]) delete w.bag[k];
      const food = it.cat === 'fruit' ? 30 : Math.min(60, 18 + Math.round(it.sell / 25));
      return { msg: `😋 ${it.icon} ${it.name} 냠냠 (배부름 +${food})`, data: { food } };
    }
    if (b.kind === 'sell') {
      const keys = b.all ? Object.keys(w.bag).filter(k => w.bag[k] > 0 && L[k]) : [String(b.key)];
      let coins = 0, cnt = 0;
      for (const k of keys) {
        if (!L[k] || !(w.bag[k] > 0)) continue;
        const n = b.all || b.many ? w.bag[k] : 1;
        take(w.bag, k, n); coins += L[k].sell * n; cnt += n;
      }
      if (!cnt) return '팔 물건이 없어요';
      state.coins += coins;
      bump('sell3d', cnt);
      return { msg: `🪙 ${cnt}개를 팔았어요 +${coins}코인`, data: { coins, cnt } };
    }
    const v = C.VILLAGERS.find(x => x.id === b.npc);
    if (b.kind === 'talk' || b.kind === 'give') { if (!v) return '없는 주민이에요'; }
    const friendUp = (n) => {
      const before = w.friend[v.id] || 0, after = before + n; w.friend[v.id] = after;
      let gift = null;
      if (Math.floor(after / C.FRIEND_STEP) > Math.floor(before / C.FRIEND_STEP)) {
        const k = C.FRIEND_GIFTS[Math.floor(after / C.FRIEND_STEP - 1) % C.FRIEND_GIFTS.length];
        if (C.ITEMS[k]) { give(state.inventory, k); gift = `${C.ITEMS[k].icon} ${C.ITEMS[k].name}`; const t = `🐾 ${josa(v.name, '과', '와')} 더 친해졌어요! 선물로 ${gift} 받았어요 (꾸미기 가방에 있어요)`; sysChat(t); }
      }
      checkAchievements();
      return { friend: after, gift };
    };
    if (b.kind === 'talk') {
      const k = p.name + ':' + v.id;
      if (w.talk.got.includes(k)) return { quiet: true, data: { friend: w.friend[v.id] || 0, again: true } };
      w.talk.got.push(k); bump('talk3d');
      return { data: { ...friendUp(1), again: false } };
    }
    if (b.kind === 'give') {
      const want = C.lifeRequest(v.id, td);
      if (!want) return '부탁이 없어요';
      if (w.req.got.includes(v.id)) return '오늘 부탁은 벌써 들어줬어요';
      if (!(w.bag[want] > 0)) return `가방에 ${L[want].icon} ${josa(L[want].name, '이', '가')} 없어요`;
      take(w.bag, want); w.req.got.push(v.id);
      const coins = L[want].sell * 2 + 30; state.coins += coins;
      bump('request3d'); addLove(1, 'life', 15);
      return { data: { ...friendUp(3), coins, want } };
    }
    return '알 수 없는 동작이에요';
  },
  arcadeLive(p, b) {
    if (!C.ARCADE[b.game]) return { quiet: true };
    p.arc = { g: b.game, s: Math.max(0, Math.min(99999, Number(b.score) || 0)), at: Date.now() };
    dirtyPlayers = true;
    return { quiet: true };
  },
  // 오락실: 한 판 끝
  arcade(p, b) {
    const g = C.ARCADE[b.game];
    if (!g || !Object.prototype.hasOwnProperty.call(C.ARCADE, b.game)) return '없는 게임이에요';
    const score = Math.max(0, Math.min(5000, Math.floor(Number(b.score) || 0)));
    const now = Date.now();
    const mate = [...players.values()].find(o => o.name !== p.name && o.arc && o.arc.g === b.game && now - o.arc.at < 15000);
    p.arc = null; dirtyPlayers = true;
    const ar = state.arcade;
    if (ar.day.date !== today()) ar.day = { date: today(), n: {} };
    if (b.fever) bump('fever');
    let coins = Math.floor(score / g.per);
    if (mate) coins = Math.round(coins * C.ARCADE_TOGETHER);
    coins = Math.max(0, Math.min(coins, C.ARCADE_CAP - (ar.day.n[p.name] || 0)));
    ar.day.n[p.name] = (ar.day.n[p.name] || 0) + coins;
    state.coins += coins;
    const best = (ar.best[b.game] = ar.best[b.game] || {});
    const newBest = score > (best[p.name] || 0);
    if (newBest) best[p.name] = score;
    bump('arcade');
    if (mate) { bump('arcadeTogether'); addLove(2, 'arcade', 10); }
    checkAchievements();
    if (newBest && score >= 50) { const t = `${g.icon} ${p.name}님 ${g.name} 최고 기록 ${score}점!`; sysChat(t); notice(t, p.pid); }
    const capMsg = coins === 0 && score >= g.per ? ' (오늘 받을 코인은 다 받았어요)' : '';
    return { msg: `${g.icon} ${score}점${newBest ? ' 🏆 최고 기록!' : ''} · +${coins}코인${mate ? ` · 👫 ${mate.name}님과 같이 해서 1.5배` : ''}${capMsg}`, data: { coins, newBest, together: !!mate } };
  },
  // 눈 오는 날: 둘이 같이 눈을 굴려 눈사람 (하루 한 번, 가방에 ⛄)
  snowman(p) {
    if ((p.map || 'home') !== 'home' || Math.hypot(C.SNOW_SPOT.x + 0.5 - p.x, C.SNOW_SPOT.y + 0.5 - p.y) > 1.9) return '눈 더미 가까이 가야 해요';
    if (C.weather(today()) !== 'snow') return '눈이 와야 만들 수 있어요 ❄️';
    if (state.snowDay === today()) return '오늘 눈사람은 벌써 만들었어요. 꾸미기 탭에서 놓아 보세요';
    const o = partnerNear(p, 3);
    if (!o) return '⛄ 혼자 굴리기엔 눈덩이가 너무 커요. 둘이 같이 해요!';
    state.snowDay = today();
    give(state.inventory, 'snowman');
    const now = Date.now();
    p.emote = '🤗'; p.emoteAt = now; o.emote = '🤗'; o.emoteAt = now; dirtyPlayers = true;
    bump('snowman');
    const got = addLove(6);
    const t = `⛄ ${p.name}님과 ${o.name}님이 함께 눈사람을 만들었어요! 💗+${got} (가방에 ⛄)`;
    sysChat(t); notice(t, p.pid);
    return { msg: t };
  },
  delphoto(p, b) {
    const i = state.photos.findIndex(x => x.id === Number(b.id));
    if (i < 0) return '이미 지워졌어요';
    const [ph] = state.photos.splice(i, 1);
    try { fs.unlinkSync(path.join(PHOTOS, ph.file)); } catch (e) { }
  },
};

// ---------- HTTP ----------
const MIME = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8', '.json': 'application/json', '.png': 'image/png',
  '.jpg': 'image/jpeg', '.svg': 'image/svg+xml', '.ico': 'image/x-icon',
};
function json(res, code, obj) {
  res.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8', 'Access-Control-Allow-Origin': '*' });
  res.end(JSON.stringify(obj));
}
function readBody(req, limit, cb) {
  let body = '', over = false;
  req.on('data', c => { if (over) return; body += c; if (body.length > limit) { over = true; req.destroy(); } });
  req.on('end', () => { if (!over) cb(body); });
}

const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://x');

  // 같은 공유기 안에서 서버를 찾을 때 쓰는 인사 (앱이 자동으로 찾음)
  if (req.method === 'GET' && url.pathname === '/hello') {
    return json(res, 200, { app: 'ourhome', host: os.hostname(), players: [...names()], days: state.days.length });
  }

  if (req.method === 'GET' && url.pathname === '/events') {
    const pid = String(url.searchParams.get('pid') || '').slice(0, 40);
    const name = String(url.searchParams.get('name') || '').trim().slice(0, 12);
    if (!pid || !name) { res.writeHead(400); return res.end(); }
    const color = C.PLAYER_COLORS.includes(url.searchParams.get('color')) ? url.searchParams.get('color') : C.PLAYER_COLORS[0];
    const acc = C.ACCESSORIES.includes(url.searchParams.get('acc')) ? url.searchParams.get('acc') : '';
    const x = Number(url.searchParams.get('x')), y = Number(url.searchParams.get('y'));
    const map = C.MAPS[url.searchParams.get('map')] ? url.searchParams.get('map') : 'home';
    res.writeHead(200, { 'Content-Type': 'text/event-stream', 'Cache-Control': 'no-cache', Connection: 'keep-alive' });
    res.write('retry: 2000\n\n');
    const old = streams.get(pid);
    if (old) old.end();
    streams.set(pid, res);
    const wasHere = names().has(name);
    players.set(pid, {
      pid, name, color, acc, map,
      x: isFinite(x) && x > 0 ? x : C.SPAWN.x, y: isFinite(y) && y > 0 ? y : C.SPAWN.y,
      dir: 'r', moving: false, fishing: false, emote: '', emoteAt: 0, say: '', sayAt: 0, chill: '', chillAt: 0,
    });
    dirtyPlayers = true;
    ensureQuests();
    const at = attend(name);
    if (at) { sysChat(at); save(); }
    send(res, 'state', publicState());
    if (at) send(res, 'notice', { text: at });
    if (!wasHere) notice(`🏡 ${name}님이 집에 왔어요`, pid);
    checkTogether();
    const ka = setInterval(() => res.write(': ka\n\n'), 20000);
    req.on('close', () => {
      clearInterval(ka);
      if (streams.get(pid) !== res) return;
      streams.delete(pid);
      const p = players.get(pid);
      players.delete(pid);
      dirtyPlayers = true;
      if (p && !names().has(p.name)) notice(`👋 ${p.name}님이 나갔어요`);
    });
    return;
  }

  if (req.method === 'POST' && url.pathname === '/act') {
    return readBody(req, 8192, body => {
      let b;
      try { b = JSON.parse(body); } catch (e) { return json(res, 400, { ok: false, error: '잘못된 요청' }); }
      const p = players.get(String(b.pid));
      if (!p) return json(res, 409, { ok: false, error: '연결이 끊겼어요. 잠시 후 다시 해 보세요' });
      const fn = ACTIONS[b.type];
      if (!fn || !Object.prototype.hasOwnProperty.call(ACTIONS, b.type)) return json(res, 400, { ok: false, error: '모르는 행동' });
      let r;
      try { r = fn(p, b); } catch (e) { console.log('⚠ 행동 처리 중 오류 (서버는 계속 켜져 있어요):', b.type, b.kind || '', e && e.stack || e); return json(res, 500, { ok: false, error: '잠깐 문제가 생겼어요. 다시 해 보세요' }); }
      if (typeof r === 'string') return json(res, 400, { ok: false, error: r });
      if (!(r && r.quiet)) { broadcastState(); save(); }
      json(res, 200, { ok: true, msg: r && r.msg, data: r && r.data });
    });
  }

  // 기념사진 올리기 (화면을 jpg로)
  if (req.method === 'POST' && url.pathname === '/photo') {
    return readBody(req, 6 * 1024 * 1024, body => {
      let b;
      try { b = JSON.parse(body); } catch (e) { return json(res, 400, { ok: false, error: '잘못된 요청' }); }
      const p = players.get(String(b.pid));
      if (!p) return json(res, 409, { ok: false, error: '연결이 끊겼어요' });
      const m = /^data:image\/jpeg;base64,([A-Za-z0-9+/=]+)$/.exec(String(b.data || ''));
      if (!m) return json(res, 400, { ok: false, error: '사진 형식이 맞지 않아요' });
      const id = state.nextId++;
      const file = `${id}.jpg`;
      try { fs.writeFileSync(path.join(PHOTOS, file), Buffer.from(m[1], 'base64')); } catch (e) { console.log('⚠ 사진 저장 실패:', e.message); return json(res, 500, { ok: false, error: '사진을 저장하지 못했어요' }); }
      const who = [...names()];
      state.photos.push({ id, file, by: p.name, with: who, at: Date.now() });
      while (state.photos.length > MAX_PHOTOS) {
        const old = state.photos.shift();
        try { fs.unlinkSync(path.join(PHOTOS, old.file)); } catch (e) { }
      }
      bump('photo');
      broadcastState(); save();
      json(res, 200, { ok: true, msg: '📸 기념사진을 앨범에 넣었어요' });
    });
  }

  if (req.method === 'GET' && url.pathname.startsWith('/photos/')) {
    const name = url.pathname.slice(8);
    if (!/^\d+\.jpg$/.test(name)) { res.writeHead(404); return res.end(); }
    return fs.readFile(path.join(PHOTOS, name), (err, data) => {
      if (err) { res.writeHead(404); return res.end(); }
      res.writeHead(200, { 'Content-Type': 'image/jpeg', 'Cache-Control': 'max-age=31536000' });
      res.end(data);
    });
  }

  if (req.method !== 'GET') { res.writeHead(405); return res.end(); }
  let rel;
  try { rel = decodeURIComponent(url.pathname); } catch (e) { res.writeHead(400); return res.end(); }
  if (rel === '/') rel = '/index.html';
  const file = path.normalize(path.join(PUB, rel));
  if (!file.startsWith(PUB + path.sep)) { res.writeHead(403); return res.end(); }
  fs.readFile(file, (err, data) => {
    if (err) { res.writeHead(404); return res.end('not found'); }
    res.writeHead(200, { 'Content-Type': MIME[path.extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
    res.end(data);
  });
});

// 한 번의 오류로 서버가 꺼지지 않게 (기록만 남기고 계속)
process.on('uncaughtException', e => console.log('⚠ 예상 못 한 오류 (서버는 계속 켜져 있어요):', e && e.stack || e));
process.on('unhandledRejection', e => console.log('⚠ 처리 안 된 오류:', e && e.stack || e));

server.on('error', e => {
  if (e.code === 'EADDRINUSE') console.log(`⚠ ${PORT}번 포트를 이미 쓰고 있어요. 우리집 서버가 벌써 켜져 있는지 확인해 주세요.`);
  else console.log('⚠ 서버 오류:', e.message);
  process.exit(1);
});

server.listen(PORT, '0.0.0.0', () => {
  console.log('\n🏡 우리집 서버가 켜졌어요!\n');
  console.log(`  이 컴퓨터에서:   http://localhost:${PORT}`);
  for (const list of Object.values(os.networkInterfaces())) {
    for (const a of list || []) {
      if (a.family === 'IPv4' && !a.internal) console.log(`  다른 컴퓨터에서: http://${a.address}:${PORT}`);
    }
  }
  console.log(`  저장 폴더: ${DATA}`);
  console.log('\n  끄려면 이 창에서 Ctrl+C (자동 저장됨)\n');
});
