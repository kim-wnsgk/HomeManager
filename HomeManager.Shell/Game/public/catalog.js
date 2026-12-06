// 서버와 브라우저가 함께 쓰는 게임 데이터 (지도, 씨앗, 가구, 펫, 낚시, 요리, 미션, 업적)
(function (root) {
  const MIN = 60 * 1000, HOUR = 60 * MIN;

  const C = {
    COLS: 22,
    ROWS: 14,
    HOUSE: { x0: 1, y0: 1, x1: 11, y1: 9 }, // 벽 포함 범위
    DOOR: { x: 6, y: 9 },
    SPAWN: { x: 6.5, y: 10.5 },
    PLOTS: [[14, 2], [16, 2], [18, 2], [14, 4], [16, 4], [18, 4], [14, 6], [16, 6], [18, 6]],
    TREE: { x: 19, y: 10 },
    MAILBOX: { x: 8, y: 11 },
    POND: [[2, 11], [3, 11], [2, 12], [3, 12], [4, 12]],
    POND_CENTER: { x: 3.2, y: 12 },

    WET_MS: 3 * HOUR,      // 물 준 뒤 촉촉한 시간
    COOP_BONUS: 1.5,       // 둘 다 물을 주면 성장 속도
    TOGETHER_BONUS: 20,    // 하루 한 번, 둘이 동시에 접속하면 받는 코인
    FERT_BOOST: 0.3,       // 비료: 다 자라는 데 필요한 시간의 30%를 바로 채움

    START: {
      coins: 50,
      placed: [
        { kind: 'bed', x: 3, y: 3 }, { kind: 'rug_pink', x: 6, y: 5 }, { kind: 'sofa', x: 6, y: 4 },
        { kind: 'plant', x: 10, y: 2 }, { kind: 'lamp', x: 2, y: 2 }, { kind: 'window', x: 6, y: 1 },
      ],
      inventory: { rug_heart: 1, candle: 1 },
    },

    SEEDS: {
      strawberry: { name: '딸기', icon: '🍓', cost: 5, sell: 12, grow: 5 * MIN },
      carrot: { name: '당근', icon: '🥕', cost: 10, sell: 30, grow: 20 * MIN },
      grape: { name: '포도', icon: '🍇', cost: 15, sell: 45, grow: 40 * MIN },
      tomato: { name: '토마토', icon: '🍅', cost: 20, sell: 70, grow: 1 * HOUR },
      corn: { name: '옥수수', icon: '🌽', cost: 25, sell: 95, grow: 90 * MIN },
      pumpkin: { name: '호박', icon: '🎃', cost: 35, sell: 140, grow: 2 * HOUR },
      sunflower: { name: '해바라기', icon: '🌻', cost: 30, sell: 120, grow: 3 * HOUR },
      rose: { name: '장미', icon: '🌹', cost: 50, sell: 250, grow: 8 * HOUR },
    },

    // 연못 낚시. w = 잘 잡히는 정도(클수록 흔함)
    FISH: {
      crucian: { name: '붕어', icon: '🐟', w: 40, sell: 8 },
      shrimp: { name: '새우', icon: '🦐', w: 22, sell: 12 },
      tropical: { name: '열대어', icon: '🐠', w: 14, sell: 20 },
      crab: { name: '게', icon: '🦀', w: 10, sell: 28 },
      puffer: { name: '복어', icon: '🐡', w: 6, sell: 45 },
      boot: { name: '헌 장화', icon: '👢', w: 4, sell: 1 },
      octopus: { name: '문어', icon: '🐙', w: 3, sell: 80 },
      turtle: { name: '거북이', icon: '🐢', w: 1.5, sell: 150 },
      ring: { name: '반짝이는 반지', icon: '💍', w: 0.5, sell: 500 },
    },

    // 요리: 창고의 작물·물고기로 만듦. love = 함께 먹으면 오르는 애정
    RECIPES: {
      cake: { name: '딸기 케이크', icon: '🍰', need: { strawberry: 3 }, sell: 55, love: 6 },
      juice: { name: '포도 주스', icon: '🧃', need: { grape: 2 }, sell: 110, love: 5 },
      salad: { name: '채소 샐러드', icon: '🥗', need: { carrot: 1, tomato: 1 }, sell: 130, love: 6 },
      pasta: { name: '토마토 파스타', icon: '🍝', need: { tomato: 2 }, sell: 180, love: 8 },
      popcorn: { name: '팝콘', icon: '🍿', need: { corn: 2 }, sell: 220, love: 8 },
      soup: { name: '호박죽', icon: '🥣', need: { pumpkin: 1, carrot: 1 }, sell: 200, love: 8 },
      cookie: { name: '해바라기씨 쿠키', icon: '🍪', need: { sunflower: 1, strawberry: 1 }, sell: 160, love: 6 },
      sushi: { name: '초밥', icon: '🍣', need: { crucian: 2, shrimp: 1 }, sell: 60, love: 6 },
      stew: { name: '해물탕', icon: '🍲', need: { crab: 1, octopus: 1, shrimp: 1 }, sell: 220, love: 10 },
      bouquet: { name: '장미 꽃다발', icon: '💐', need: { rose: 3 }, sell: 900, love: 30 },
    },

    // 애정 레벨 (둘이 함께 한 일로 오름). 높은 레벨이 되면 특별한 물건을 살 수 있음
    LOVE_LEVELS: [
      { at: 0, name: '설렘' }, { at: 20, name: '두근두근' }, { at: 60, name: '알콩달콩' },
      { at: 150, name: '깨볶는 중' }, { at: 300, name: '찰떡궁합' }, { at: 600, name: '천생연분' },
      { at: 1000, name: '영원히 함께' },
    ],

    // layer: rug(바닥 깔개) / furn(가구·소품) / wall(벽에 거는 것). lv = 필요한 애정 레벨(1부터)
    ITEMS: {
      bed: { name: '침대', icon: '🛏️', price: 60, layer: 'furn', cat: '가구', scale: 1.45 },
      sofa: { name: '소파', icon: '🛋️', price: 50, layer: 'furn', cat: '가구', scale: 1.35 },
      chair: { name: '의자', icon: '🪑', price: 15, layer: 'furn', cat: '가구' },
      dining: { name: '식탁', icon: '🍽️', price: 25, layer: 'furn', cat: '가구' },
      stove: { name: '주방', icon: '🍳', price: 35, layer: 'furn', cat: '가구' },
      bath: { name: '욕조', icon: '🛁', price: 80, layer: 'furn', cat: '가구', scale: 1.3 },
      toilet: { name: '변기', icon: '🚽', price: 30, layer: 'furn', cat: '가구' },
      tv: { name: 'TV', icon: '📺', price: 40, layer: 'furn', cat: '가구' },
      computer: { name: '노트북', icon: '💻', price: 70, layer: 'furn', cat: '가구' },
      piano: { name: '피아노', icon: '🎹', price: 120, layer: 'furn', cat: '가구', scale: 1.3, lv: 2 },
      lamp: { name: '조명', icon: '💡', price: 20, layer: 'furn', cat: '소품', light: 1 },
      candle: { name: '양초', icon: '🕯️', price: 8, layer: 'furn', cat: '소품', light: 0.7 },
      plant: { name: '화분', icon: '🪴', price: 12, layer: 'furn', cat: '소품' },
      vase: { name: '꽃병', icon: '💐', price: 15, layer: 'furn', cat: '소품' },
      teddy: { name: '곰인형', icon: '🧸', price: 20, layer: 'furn', cat: '소품' },
      books: { name: '책', icon: '📚', price: 15, layer: 'furn', cat: '소품' },
      guitar: { name: '기타', icon: '🎸', price: 45, layer: 'furn', cat: '소품' },
      radio: { name: '라디오', icon: '📻', price: 25, layer: 'furn', cat: '소품' },
      coffee: { name: '커피', icon: '☕', price: 5, layer: 'furn', cat: '소품' },
      cake: { name: '케이크', icon: '🎂', price: 18, layer: 'furn', cat: '소품' },
      gift: { name: '선물상자', icon: '🎁', price: 10, layer: 'furn', cat: '소품' },
      balloon: { name: '하트 풍선', icon: '🎈', price: 15, layer: 'furn', cat: '소품' },
      telescope: { name: '망원경', icon: '🔭', price: 60, layer: 'furn', cat: '소품' },
      xmas: { name: '트리', icon: '🎄', price: 60, layer: 'furn', cat: '소품', scale: 1.5, light: 0.8 },
      snowman: { name: '눈사람', icon: '⛄', price: 30, layer: 'furn', cat: '야외', scale: 1.2 },
      lantern: { name: '등불', icon: '🏮', price: 20, layer: 'furn', cat: '야외', light: 1 },
      campfire: { name: '모닥불', icon: '🔥', price: 35, layer: 'furn', cat: '야외', light: 1.2 },
      mushroom: { name: '버섯', icon: '🍄', price: 8, layer: 'furn', cat: '야외' },
      rock: { name: '돌', icon: '🪨', price: 5, layer: 'furn', cat: '야외' },
      tulip: { name: '튤립', icon: '🌷', price: 6, layer: 'furn', cat: '야외' },
      cactus: { name: '선인장', icon: '🌵', price: 8, layer: 'furn', cat: '야외' },
      parasol: { name: '파라솔', icon: '⛱️', price: 40, layer: 'furn', cat: '야외', scale: 1.3 },
      tent: { name: '텐트', icon: '⛺', price: 100, layer: 'furn', cat: '야외', scale: 1.5, lv: 2 },
      fountain: { name: '분수', icon: '⛲', price: 150, layer: 'furn', cat: '야외', scale: 1.5, lv: 3 },
      carousel: { name: '회전목마', icon: '🎠', price: 300, layer: 'furn', cat: '특별', scale: 1.6, lv: 4 },
      ferris: { name: '관람차', icon: '🎡', price: 500, layer: 'furn', cat: '특별', scale: 1.8, lv: 5 },
      chapel: { name: '웨딩홀', icon: '💒', price: 800, layer: 'furn', cat: '특별', scale: 1.8, lv: 6 },
      castle: { name: '우리 성', icon: '🏰', price: 1500, layer: 'furn', cat: '특별', scale: 1.9, lv: 7 },
      frame: { name: '액자', icon: '🖼️', price: 25, layer: 'wall', cat: '벽장식' },
      clock: { name: '시계', icon: '🕰️', price: 20, layer: 'wall', cat: '벽장식' },
      mirror: { name: '거울', icon: '🪞', price: 25, layer: 'wall', cat: '벽장식' },
      window: { name: '창문', icon: '🪟', price: 30, layer: 'wall', cat: '벽장식', light: 0.6 },
      star: { name: '별 장식', icon: '⭐', price: 15, layer: 'wall', cat: '벽장식', light: 0.5 },
      heartwall: { name: '하트 장식', icon: '💝', price: 30, layer: 'wall', cat: '벽장식', lv: 2 },
      rug_pink: { name: '분홍 러그', color: '#f6b8c8', price: 15, layer: 'rug', cat: '러그' },
      rug_blue: { name: '하늘 러그', color: '#a9c8f0', price: 15, layer: 'rug', cat: '러그' },
      rug_green: { name: '풀잎 러그', color: '#b8e0b0', price: 15, layer: 'rug', cat: '러그' },
      rug_cream: { name: '크림 러그', color: '#f5e6c8', price: 15, layer: 'rug', cat: '러그' },
      rug_heart: { name: '하트 러그', color: '#ff9fb5', price: 30, layer: 'rug', cat: '러그', heart: true, lv: 2 },
    },

    // 창고에 들어가는 소모품
    TOOLS: {
      fert: { name: '비료', icon: '🧪', price: 15, desc: '자라는 중인 밭에 주면 30% 바로 자라요' },
    },

    PETS: {
      cat: { name: '고양이', icon: '🐈', price: 100, home: 'in' },
      hamster: { name: '햄스터', icon: '🐹', price: 50, home: 'in' },
      dog: { name: '강아지', icon: '🐕', price: 120, home: 'out' },
      rabbit: { name: '토끼', icon: '🐇', price: 80, home: 'out' },
      chick: { name: '병아리', icon: '🐥', price: 40, home: 'out' },
      duck: { name: '오리', icon: '🦆', price: 70, home: 'out' },
    },
    PET_GIFTS: ['tulip', 'mushroom', 'rock', 'gift', 'balloon', 'coffee', 'cactus'],

    QUESTS: [
      { k: 'water', n: 3, text: '밭에 물 3번 주기' },
      { k: 'harvest', n: 2, text: '작물 2개 수확하기' },
      { k: 'fish', n: 2, text: '물고기 2마리 낚기' },
      { k: 'cook', n: 1, text: '요리 1번 하기' },
      { k: 'letter', n: 1, text: '편지 1통 쓰기' },
      { k: 'pet', n: 2, text: '동물 2번 쓰다듬기' },
      { k: 'chat', n: 3, text: '말풍선으로 3번 이야기하기' },
      { k: 'place', n: 1, text: '물건 1개 새로 놓기' },
      { k: 'plant', n: 2, text: '씨앗 2개 심기' },
      { k: 'coop', n: 1, text: '둘이 함께 물 주기' },
      { k: 'eat', n: 1, text: '함께 음식 먹기' },
      { k: 'photo', n: 1, text: '기념사진 찍기' },
      { k: 'feed', n: 1, text: '동물에게 먹이 주기' },
    ],
    QUEST_REWARD: { coins: 15, love: 5, allBonus: 20 },

    ACHIEVEMENTS: [
      { id: 'harvest1', name: '첫 수확', icon: '🌱', stat: 'harvest', n: 1, reward: 10 },
      { id: 'harvest50', name: '농부 부부', icon: '🧺', stat: 'harvest', n: 50, reward: 100 },
      { id: 'fish1', name: '첫 입질', icon: '🎣', stat: 'fish', n: 1, reward: 10 },
      { id: 'fish30', name: '낚시왕', icon: '🐟', stat: 'fish', n: 30, reward: 80 },
      { id: 'dex5', name: '물고기 5종 발견', icon: '📖', stat: 'dex', n: 5, reward: 50 },
      { id: 'dexall', name: '물고기 도감 완성', icon: '🏆', stat: 'dex', n: 9, reward: 300 },
      { id: 'ring', name: '반지를 찾았다!', icon: '💍', stat: 'ring', n: 1, reward: 100 },
      { id: 'cook1', name: '첫 요리', icon: '🍳', stat: 'cook', n: 1, reward: 10 },
      { id: 'cook20', name: '우리집 셰프', icon: '🧑‍🍳', stat: 'cook', n: 20, reward: 100 },
      { id: 'eat5', name: '함께 먹는 밥 5번', icon: '😋', stat: 'eat', n: 5, reward: 50 },
      { id: 'letter10', name: '러브레터 10통', icon: '💌', stat: 'letter', n: 10, reward: 50 },
      { id: 'coop10', name: '함께 키우기 10번', icon: '💕', stat: 'coop', n: 10, reward: 50 },
      { id: 'days7', name: '함께한 일주일', icon: '📅', stat: 'days', n: 7, reward: 70 },
      { id: 'days30', name: '함께한 한 달', icon: '🗓️', stat: 'days', n: 30, reward: 200 },
      { id: 'pet1', name: '새 가족', icon: '🐾', stat: 'pets', n: 1, reward: 20 },
      { id: 'deco20', name: '인테리어 장인', icon: '🛋️', stat: 'placed', n: 20, reward: 60 },
      { id: 'love3', name: '알콩달콩', icon: '💗', stat: 'lovelv', n: 3, reward: 40 },
      { id: 'love5', name: '찰떡궁합', icon: '💞', stat: 'lovelv', n: 5, reward: 150 },
      { id: 'photo5', name: '추억 5장', icon: '📸', stat: 'photo', n: 5, reward: 40 },
      { id: 'bucket5', name: '버킷리스트 5개', icon: '✅', stat: 'bucket', n: 5, reward: 60 },
    ],

    WALL_COLORS: ['#f3e3d3', '#fde2e4', '#e2ece9', '#dfe7fd', '#fff1c1', '#e8dff5', '#d6e5c3', '#c9b8a8'],
    FLOOR_COLORS: ['#d8b48a', '#c49a6c', '#e8d3b8', '#b88a5e', '#efe6dd', '#a7c4bc', '#9e7b65', '#d9c2e0'],
    PLAYER_COLORS: ['#ff8fab', '#6ca0f6', '#7dcf8a', '#f6b25c', '#b18cf0', '#5cc8c8'],
    ACCESSORIES: ['', '🎀', '👑', '🌸', '🧢', '🎩'],
    EMOTES: ['❤️', '😊', '😂', '😴', '👋', '🥰', '😋'],
  };

  C.isWall = function (x, y) {
    const h = C.HOUSE;
    if (x < h.x0 || x > h.x1 || y < h.y0 || y > h.y1) return false;
    if (x === C.DOOR.x && y === C.DOOR.y) return false;
    return x === h.x0 || x === h.x1 || y === h.y0 || y === h.y1;
  };
  C.isInside = function (x, y) {
    const h = C.HOUSE;
    return x > h.x0 && x < h.x1 && y > h.y0 && y < h.y1;
  };
  C.isPond = (x, y) => C.POND.some(p => p[0] === x && p[1] === y);
  C.plotAt = (x, y) => C.PLOTS.findIndex(p => p[0] === x && p[1] === y);
  C.isBlocked = function (x, y) {
    if (x < 0 || y < 0 || x >= C.COLS || y >= C.ROWS) return true;
    if (C.isWall(x, y) || C.isPond(x, y)) return true;
    if (x === C.TREE.x && y === C.TREE.y) return true;
    if (x === C.MAILBOX.x && y === C.MAILBOX.y) return true;
    return false;
  };
  C.isPath = function (x, y) {
    return (y === 10 && x >= 6 && x <= 18) || (x === 16 && y >= 7 && y <= 10) || (x === 6 && y === 9);
  };
  // 연못 옆(낚시할 수 있는 곳)인지
  C.nearPond = (x, y) => C.POND.some(p => Math.hypot(p[0] + 0.5 - x, p[1] + 0.5 - y) < 1.25);

  // 물건을 그 칸에 놓을 수 있으면 null, 안 되면 이유(문자열)
  C.placeError = function (kind, x, y, items) {
    const it = C.ITEMS[kind];
    if (!it) return '없는 물건이에요';
    if (!Number.isInteger(x) || !Number.isInteger(y) || x < 0 || y < 0 || x >= C.COLS || y >= C.ROWS) return '지도 밖이에요';
    if (it.layer === 'wall') {
      if (!(y === C.HOUSE.y0 && x > C.HOUSE.x0 && x < C.HOUSE.x1)) return '벽장식은 집 안쪽 윗벽에만 걸 수 있어요';
    } else {
      if (C.isBlocked(x, y)) return '여기엔 놓을 수 없어요';
      if (C.plotAt(x, y) >= 0) return '밭에는 놓을 수 없어요';
      if (x === C.DOOR.x && y === C.DOOR.y) return '문 앞은 비워 둬요';
    }
    const layer = it.layer === 'rug' ? 'rug' : 'top';
    const taken = items.some(o => o.x === x && o.y === y && ((C.ITEMS[o.kind] || {}).layer === 'rug' ? 'rug' : 'top') === layer);
    if (taken) return '이미 다른 물건이 있어요';
    return null;
  };

  C.plotStage = function (plot) {
    if (!plot) return -1;
    const s = C.SEEDS[plot.seed];
    if (!s) return -1;
    const r = plot.growth / s.grow;
    if (r >= 1) return 3;
    if (r >= 0.5) return 2;
    if (r >= 0.15) return 1;
    return 0;
  };
  C.isCoop = function (plot, now) {
    if (!plot) return false;
    let n = 0;
    for (const k in plot.waterers) if (plot.waterers[k] > now - C.WET_MS) n++;
    return n >= 2 && plot.wetUntil > now;
  };
  C.treeLevel = function (days) {
    if (days >= 100) return 5;
    if (days >= 30) return 4;
    if (days >= 7) return 3;
    if (days >= 3) return 2;
    if (days >= 1) return 1;
    return 0;
  };
  C.TREE_STEPS = [1, 3, 7, 30, 100];

  C.loveLevel = function (love) {
    let lv = 0;
    C.LOVE_LEVELS.forEach((l, i) => { if (love >= l.at) lv = i; });
    return lv; // 0부터. 화면에는 lv+1
  };

  // ---------- 날짜·날씨·미션 ----------
  C.dateKey = function (t) {
    const d = new Date(t), p = n => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
  };
  C.hash = function (s) {
    let h = 2166136261;
    for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); }
    return h >>> 0;
  };
  C.WEATHERS = {
    sunny: { name: '맑음', icon: '☀️' },
    cloudy: { name: '흐림', icon: '☁️' },
    rain: { name: '비', icon: '🌧️', desc: '비가 와서 밭이 저절로 촉촉해요' },
    snow: { name: '눈', icon: '❄️' },
  };
  C.weather = function (dateKey) {
    const m = Number(dateKey.slice(5, 7)), h = C.hash('weather' + dateKey) % 100;
    if (m === 12 || m <= 2) return h < 40 ? 'snow' : h < 75 ? 'sunny' : 'cloudy';
    return h < 25 ? 'rain' : h < 45 ? 'cloudy' : 'sunny';
  };
  C.questsFor = function (dateKey) {
    const pool = C.QUESTS.map((q, i) => i);
    const out = [];
    let h = C.hash('quest' + dateKey);
    while (out.length < 3) {
      const i = pool.splice(h % pool.length, 1)[0];
      out.push(i);
      h = C.hash(String(h));
    }
    return out.map(i => ({ k: C.QUESTS[i].k, n: C.QUESTS[i].n, text: C.QUESTS[i].text, p: 0, done: false }));
  };
  // 'YYYY-MM-DD' 날짜부터 오늘까지 (그날 = 1일)
  C.daysSince = function (dateKey, now) {
    if (!dateKey) return null;
    const [y, m, d] = dateKey.split('-').map(Number);
    const a = new Date(y, m - 1, d), b = new Date(now);
    const t = new Date(b.getFullYear(), b.getMonth(), b.getDate());
    return Math.round((t - a) / 86400000) + 1;
  };
  // 오늘이 기념일이면 이름, 아니면 null (100일 단위, 해마다)
  C.annivToday = function (anniv, now) {
    const out = [];
    const d = new Date(now);
    for (const [key, label] of [['met', '만난 지'], ['wedding', '결혼']]) {
      const v = anniv && anniv[key];
      if (!v) continue;
      const n = C.daysSince(v, now);
      if (n > 1 && n % 100 === 0) out.push({ id: `${key}-${n}`, text: `${label} ${n}일` });
      const [y, m, dd] = v.split('-').map(Number);
      if (d.getMonth() + 1 === m && d.getDate() === dd && d.getFullYear() > y) {
        const years = d.getFullYear() - y;
        out.push({ id: `${key}-y${years}`, text: key === 'met' ? `만난 지 ${years}주년` : `결혼 ${years}주년` });
      }
      if (key === 'wedding' && n === 1) out.push({ id: 'wedding-day', text: '오늘은 결혼식 날' });
    }
    return out;
  };

  // 업적 진행도
  C.statValue = function (state, stat) {
    const s = state.stats || {};
    switch (stat) {
      case 'dex': return Object.keys(state.fishCaught || {}).length;
      case 'ring': return (state.fishCaught || {}).ring || 0;
      case 'days': return state.days.length;
      case 'pets': return state.pets.length;
      case 'placed': return state.items.length;
      case 'lovelv': return C.loveLevel(state.love || 0) + 1;
      case 'bucket': return (state.bucket || []).filter(b => b.done).length;
      default: return s[stat] || 0;
    }
  };
  // 창고 물건 이름·아이콘
  C.goodInfo = function (key) {
    return C.SEEDS[key] || C.FISH[key] || C.TOOLS[key] || null;
  };

  if (typeof module !== 'undefined' && module.exports) module.exports = C;
  else root.C = C;
})(this);
