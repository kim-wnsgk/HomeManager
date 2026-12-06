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
  for (const o of players.values()) if (o.name !== p.name && Math.hypot(o.x - p.x, o.y - p.y) <= dist) return o;
  return null;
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
    if (a.name !== b.name && Math.hypot(a.x - b.x, a.y - b.y) <= 1.3) near = true;
  }
  state.holdSec = near ? (state.holdSec || 0) + 1 : 0;
  if (state.holdSec >= 60) {
    state.holdSec = 0;
    if (addLove(1, 'hand', 30)) { broadcastState(); save(); }
  }
}, 1000);

// ---------- 정원 성장 ----------
setInterval(() => {
  const now = Date.now();
  const from = Math.min(state.lastTick || now, now);
  const rain = C.weather(today()) === 'rain';
  let changed = false;
  for (const p of state.plots) {
    if (!p) continue;
    const s = C.SEEDS[p.seed];
    if (!s || p.growth >= s.grow) continue;
    // 비 오는 날은 저절로 촉촉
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
const plotIndex = b => { const i = Number(b.plot); return Number.isInteger(i) && i >= 0 && i < C.PLOTS.length ? i : -1; };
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
    p.fishing = !!b.fishing;
    dirtyPlayers = true;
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
    pl.wetUntil = now + C.WET_MS;
    pl.waterers[p.name] = now;
    bump('water');
    if (!wasCoop && C.isCoop(pl, now)) {
      bump('coop');
      addLove(3, 'coop', 30);
      return { msg: '💕 둘이 함께 물을 줬어요! 1.5배로 자라요' };
    }
    return { msg: '💧 물을 줬어요 (3시간 촉촉)' };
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
    give(state.storage, pl.seed);
    state.harvested[pl.seed] = (state.harvested[pl.seed] || 0) + 1;
    state.plots[i] = null;
    bump('harvest');
    return { msg: `${s.icon} ${s.name} 수확! 창고에 넣었어요`, data: { icon: s.icon } };
  },
  // 낚시: 입질 → 서버가 물고기를 정함 → 끌어올리기 성공하면 창고로
  bite(p) {
    if (!C.nearPond(p.x, p.y)) return '연못 가까이 가야 해요';
    const list = Object.entries(C.FISH);
    let r = Math.random() * list.reduce((a, [, f]) => a + f.w, 0);
    let key = list[0][0];
    for (const [k, f] of list) { r -= f.w; if (r <= 0) { key = k; break; } }
    p.pendingFish = key; p.pendingAt = Date.now();
    return { quiet: true, data: { w: C.FISH[key].w } };
  },
  reel(p, b) {
    const key = p.pendingFish;
    p.pendingFish = null;
    if (!key || Date.now() - p.pendingAt > 20000) return '놓쳤어요';
    if (!b.ok) return { quiet: true };
    const f = C.FISH[key];
    give(state.storage, key);
    state.fishCaught[key] = (state.fishCaught[key] || 0) + 1;
    bump('fish');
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
    else { const g = C.SEEDS[b.key] || C.FISH[b.key]; if (!g) return '팔 수 없는 물건이에요'; price = g.sell; map = state.storage; label = g; }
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
    const pet = state.pets.find(x => x.id === Number(b.id));
    if (!pet) return '없는 친구예요';
    p.emote = '🥰'; p.emoteAt = Date.now(); dirtyPlayers = true;
    addLove(1, 'pet', 10);
    bump('pet');
  },
  feed(p, b) {
    const pet = state.pets.find(x => x.id === Number(b.id));
    if (!pet) return '없는 친구예요';
    const info = C.PETS[pet.kind];
    if (state.petFed[pet.id] === today()) return `${josa(info.name, '은', '는')} 오늘 이미 배불러요`;
    const crops = Object.keys(state.storage).filter(k => C.SEEDS[k]).sort((a, b2) => C.SEEDS[a].sell - C.SEEDS[b2].sell);
    if (!crops.length) return '먹일 작물이 창고에 없어요';
    const food = crops[0];
    take(state.storage, food);
    state.petFed[pet.id] = today();
    addLove(2);
    bump('feed');
    let gift;
    if (Math.random() < 0.5) {
      const c = 10 + Math.floor(Math.random() * 31);
      state.coins += c; gift = `🪙 ${c}코인`;
    } else {
      const k = C.PET_GIFTS[Math.floor(Math.random() * C.PET_GIFTS.length)];
      give(state.inventory, k); gift = `${C.ITEMS[k].icon} ${C.ITEMS[k].name}`;
    }
    return { msg: `${info.icon} ${C.SEEDS[food].icon} 냠냠! 고맙다고 선물을 물어 왔어요: ${gift}` };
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
    if (!it) return '없는 물건이에요';
    if (it.lv && C.loveLevel(state.love) + 1 < it.lv) return `애정 레벨 ${it.lv}부터 살 수 있어요`;
    if (state.coins < it.price) return `코인이 부족해요 (${it.price}코인 필요)`;
    state.coins -= it.price;
    give(state.inventory, b.kind);
    return { msg: `${it.icon || '🧶'} ${josa(it.name, '을', '를')} 샀어요. 꾸미기 탭에서 놓아 보세요` };
  },
  adopt(p, b) {
    const pet = C.PETS[b.kind];
    if (!pet) return '없는 친구예요';
    if (state.pets.length >= 8) return '친구는 8마리까지만 키울 수 있어요';
    if (state.coins < pet.price) return `코인이 부족해요 (${pet.price}코인 필요)`;
    state.coins -= pet.price;
    state.pets.push({ id: state.nextId++, kind: b.kind, at: Date.now() });
    checkAchievements();
    return { msg: `${pet.icon} ${josa(pet.name, '이', '가')} 가족이 되었어요!` };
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
    res.writeHead(200, { 'Content-Type': 'text/event-stream', 'Cache-Control': 'no-cache', Connection: 'keep-alive' });
    res.write('retry: 2000\n\n');
    const old = streams.get(pid);
    if (old) old.end();
    streams.set(pid, res);
    const wasHere = names().has(name);
    players.set(pid, {
      pid, name, color, acc,
      x: isFinite(x) && x > 0 ? x : C.SPAWN.x, y: isFinite(y) && y > 0 ? y : C.SPAWN.y,
      dir: 'r', moving: false, fishing: false, emote: '', emoteAt: 0, say: '', sayAt: 0,
    });
    dirtyPlayers = true;
    ensureQuests();
    send(res, 'state', publicState());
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
      const r = fn(p, b);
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
      fs.writeFileSync(path.join(PHOTOS, file), Buffer.from(m[1], 'base64'));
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
