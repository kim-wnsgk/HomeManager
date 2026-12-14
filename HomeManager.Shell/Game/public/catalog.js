// 서버와 브라우저가 함께 쓰는 게임 데이터 (지도, 씨앗, 가구, 펫, 낚시, 요리, 미션, 업적)
(function (root) {
  const MIN = 60 * 1000, HOUR = 60 * MIN;

  const C = {
    COLS: 22,
    ROWS: 14,
    HOUSE: { x0: 1, y0: 1, x1: 11, y1: 9 }, // 벽 포함 범위
    DOOR: { x: 6, y: 9 },
    SPAWN: { x: 6.5, y: 10.5 },
    // 앞 9칸은 처음부터, 뒤 6칸은 '밭 넓히기' 업그레이드로 열림
    PLOTS: [[14, 2], [16, 2], [18, 2], [14, 4], [16, 4], [18, 4], [14, 6], [16, 6], [18, 6], [20, 2], [20, 4], [20, 6], [14, 8], [18, 8], [20, 8]],
    TREE: { x: 19, y: 10 },
    MAILBOX: { x: 8, y: 11 },
    DESK: { x: 10, y: 8 },
    SNOW_SPOT: { x: 9, y: 12 },   // 눈 오는 날 둘이 눈사람 만드는 곳  // 집 안 일기장 책상 (HomeManager 일기와 연결)
    POND: [[2, 11], [3, 11], [2, 12], [3, 12], [4, 12]],
    POND_CENTER: { x: 3.2, y: 12 },
    FORAGE_SLOT: 3 * HOUR,  // 숲 열매가 다시 열리는 간격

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

    // 낚시. w = 잘 잡히는 정도(클수록 흔함), where = pond(우리집 연못) / sea(바닷가)
    FISH: {
      crucian: { name: '붕어', icon: '🐟', w: 40, sell: 8, where: 'pond' },
      shrimp: { name: '새우', icon: '🦐', w: 22, sell: 12, where: 'pond' },
      tropical: { name: '열대어', icon: '🐠', w: 14, sell: 20, where: 'pond' },
      crab: { name: '게', icon: '🦀', w: 10, sell: 28, where: 'pond' },
      puffer: { name: '복어', icon: '🐡', w: 6, sell: 45, where: 'pond' },
      boot: { name: '헌 장화', icon: '👢', w: 4, sell: 1, where: 'pond' },
      octopus: { name: '문어', icon: '🐙', w: 3, sell: 80, where: 'pond' },
      turtle: { name: '거북이', icon: '🐢', w: 1.5, sell: 150, where: 'pond' },
      ring: { name: '반짝이는 반지', icon: '💍', w: 0.5, sell: 500, where: 'pond' },
      mackerel: { name: '고등어', icon: '🐟', w: 40, sell: 12, where: 'sea' },
      squid: { name: '오징어', icon: '🦑', w: 22, sell: 25, where: 'sea' },
      can: { name: '빈 깡통', icon: '🥫', w: 6, sell: 1, where: 'sea' },
      lobster: { name: '랍스터', icon: '🦞', w: 8, sell: 70, where: 'sea' },
      dolphin: { name: '돌고래 인사', icon: '🐬', w: 3, sell: 0, where: 'sea', release: true },
      shark: { name: '상어', icon: '🦈', w: 1.2, sell: 320, where: 'sea' },
      gem: { name: '바다 보석', icon: '💎', w: 0.4, sell: 700, where: 'sea' },
    },

    // 숲·바닷가에서 줍는 것
    FORAGE: {
      berry: { name: '블루베리', icon: '🫐', sell: 9 },
      mushroom: { name: '숲 버섯', icon: '🍄', sell: 14 },
      acorn: { name: '도토리', icon: '🌰', sell: 6 },
      herb: { name: '허브', icon: '🌿', sell: 11 },
      shell: { name: '조개껍데기', icon: '🐚', sell: 15 },
      apple: { name: '사과', icon: '🍎', sell: 20 },
      daisy: { name: '데이지', icon: '🌼', sell: 8 },
      lavender: { name: '라벤더', icon: '🪻', sell: 16 },
      clover: { name: '네잎클로버', icon: '🍀', sell: 60 },
      coral: { name: '산호', icon: '🪸', sell: 40 },
      oyster: { name: '진주 굴', icon: '🦪', sell: 90 },
    },
    SHELL_W: { shell: 70, coral: 22, oyster: 8 },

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
      jam: { name: '블루베리 잼', icon: '🍯', need: { berry: 3 }, sell: 50, love: 5 },
      creamsoup: { name: '버섯 수프', icon: '🥘', need: { mushroom: 2, herb: 1 }, sell: 95, love: 7 },
      muk: { name: '도토리묵', icon: '🍮', need: { acorn: 4 }, sell: 60, love: 5 },
      herbtea: { name: '허브차', icon: '🍵', need: { herb: 2 }, sell: 45, love: 6 },
      squidbbq: { name: '오징어 구이', icon: '🍢', need: { squid: 2 }, sell: 85, love: 6 },
      seabento: { name: '바다 도시락', icon: '🍱', need: { mackerel: 1, lobster: 1, carrot: 1 }, sell: 270, love: 12 },
      applepie: { name: '사과 파이', icon: '🥧', need: { apple: 2, strawberry: 1 }, sell: 110, love: 8 },
      crown: { name: '꽃 화관', icon: '💮', need: { daisy: 3, lavender: 1 }, sell: 90, love: 10 },
      lavtea: { name: '라벤더 차', icon: '🫖', need: { lavender: 2, herb: 1 }, sell: 80, love: 7 },
      luckbox: { name: '행운 도시락', icon: '🍙', need: { clover: 1, corn: 1, carrot: 1 }, sell: 260, love: 14 },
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
      // 겨울(12~2월)에만 파는 것
      sock: { name: '양말 장식', icon: '🧦', price: 20, layer: 'wall', cat: '겨울 한정', season: 'winter' },
      bell: { name: '종 장식', icon: '🔔', price: 20, layer: 'wall', cat: '겨울 한정', season: 'winter' },
      bigstar: { name: '큰 별', icon: '🌟', price: 35, layer: 'wall', cat: '겨울 한정', season: 'winter', light: 0.8 },
      globe: { name: '스노우볼', icon: '🔮', price: 40, layer: 'furn', cat: '겨울 한정', season: 'winter', light: 0.4 },
      sled: { name: '썰매', icon: '🛷', price: 60, layer: 'furn', cat: '겨울 한정', season: 'winter', scale: 1.2 },
      deer: { name: '루돌프', icon: '🦌', price: 90, layer: 'furn', cat: '겨울 한정', season: 'winter', scale: 1.3 },
      santa: { name: '산타 인형', icon: '🎅', price: 70, layer: 'furn', cat: '겨울 한정', season: 'winter' },
      // 🔨 3D 세상에서 재료로 만드는 가구 (상점에선 안 팔아요)
      logbench: { name: '통나무 벤치', icon: '🪵', price: 30, layer: 'furn', cat: '만든 가구', craft: 1, scale: 1.2 },
      woodbox: { name: '나무 상자', icon: '📦', price: 25, layer: 'furn', cat: '만든 가구', craft: 1 },
      moai: { name: '돌 조각상', icon: '🗿', price: 60, layer: 'furn', cat: '만든 가구', craft: 1, scale: 1.3 },
      anvil: { name: '대장간 모루', icon: '⚒️', price: 80, layer: 'furn', cat: '만든 가구', craft: 1 },
      crown: { name: '금관 장식', icon: '👑', price: 300, layer: 'furn', cat: '만든 가구', craft: 1 },
      crystallamp: { name: '수정 램프', icon: '🔮', price: 120, layer: 'furn', cat: '만든 가구', craft: 1, light: 1 },
      geode: { name: '수정 바위', icon: '💎', price: 200, layer: 'furn', cat: '만든 가구', craft: 1, scale: 1.3, light: 0.5 },
      jellylamp: { name: '젤리 램프', icon: '🟢', price: 90, layer: 'furn', cat: '만든 가구', craft: 1, light: 1 },
      // 🗝️ 고대 유적 보물 (상자·마지막 방)
      relic_vase: { name: '고대 항아리', icon: '🏺', price: 300, layer: 'furn', cat: '유적 보물', craft: 1 },
      relic_scroll: { name: '옛 지도', icon: '📜', price: 250, layer: 'wall', cat: '유적 보물', craft: 1 },
      relic_cup: { name: '황금 성배', icon: '🏆', price: 900, layer: 'furn', cat: '유적 보물', craft: 1, light: 0.4 },
      relic_mask: { name: '고대 가면', icon: '🎭', price: 800, layer: 'wall', cat: '유적 보물', craft: 1 },
      relic_urn: { name: '별빛 단지', icon: '⚱️', price: 1000, layer: 'furn', cat: '유적 보물', craft: 1, light: 0.6 },
      // 🏡 마당 (3D 마당에만 놓아요)
      y_fence: { name: '나무 울타리', icon: '🪵', price: 30, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_flower: { name: '꽃밭', icon: '🌷', price: 40, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_hedge: { name: '동글 덤불', icon: '🌳', price: 45, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_stone: { name: '디딤돌', icon: '🪨', price: 15, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_lamp: { name: '정원등', icon: '🏮', price: 80, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_bench: { name: '정원 벤치', icon: '🪑', price: 90, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_swing: { name: '나무 그네', icon: '🎠', price: 220, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_pond: { name: '작은 연못', icon: '💧', price: 260, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_parasol: { name: '파라솔 테이블', icon: '⛱️', price: 150, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_birdhouse: { name: '새집', icon: '🐦', price: 70, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_well: { name: '돌 우물', icon: '🪣', price: 300, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      y_snowman: { name: '눈사람', icon: '⛄', price: 60, layer: 'yard', cat: '마당', craft: 1, yard: 1 },
      woodsign: { name: '나무 팻말', icon: '🪧', price: 20, layer: 'wall', cat: '만든 가구', craft: 1 },
      rug_pink: { name: '분홍 러그', color: '#f6b8c8', price: 15, layer: 'rug', cat: '러그' },
      rug_blue: { name: '하늘 러그', color: '#a9c8f0', price: 15, layer: 'rug', cat: '러그' },
      rug_green: { name: '풀잎 러그', color: '#b8e0b0', price: 15, layer: 'rug', cat: '러그' },
      rug_cream: { name: '크림 러그', color: '#f5e6c8', price: 15, layer: 'rug', cat: '러그' },
      rug_heart: { name: '하트 러그', color: '#ff9fb5', price: 30, layer: 'rug', cat: '러그', heart: true, lv: 2 },
    },

    // 업그레이드 (둘이 함께 쓰는 지갑으로). val[레벨] = 효과, prices[레벨] = 다음 레벨 값
    UPGRADES: {
      can: { name: '물뿌리개', icon: '🚿', desc: '물을 준 뒤 촉촉한 시간이 길어져요', prices: [120, 320, 700], val: [3, 4.5, 6, 9], fmt: v => `촉촉 ${v}시간` },
      rod: { name: '낚싯대', icon: '🎣', desc: '초록 칸이 넓어지고 귀한 물고기가 잘 잡혀요', prices: [100, 280, 650], val: [1, 1.25, 1.5, 1.8], fmt: v => `초록 칸 ×${v}` },
      shoes: { name: '운동화', icon: '👟', desc: '더 빨리 걸어요', prices: [80, 240], val: [3.4, 4.1, 4.8], fmt: v => `속도 ${v}` },
      basket: { name: '수확 바구니', icon: '🧺', desc: '수확할 때 2개 나올 수 있어요', prices: [150, 420, 900], val: [0, 0.15, 0.3, 0.45], fmt: v => `2개 확률 ${Math.round(v * 100)}%` },
      field: { name: '밭 넓히기', icon: '🟫', desc: '밭이 3칸씩 늘어나요', prices: [250, 700], val: [9, 12, 15], fmt: v => `밭 ${v}칸` },
      sprinkler: { name: '스프링클러', icon: '💦', desc: '밭이 늘 촉촉해요 (둘이 물 주면 1.5배는 그대로)', prices: [1200], val: [0, 1], lv: 3, fmt: v => v ? '설치됨' : '없음' },
    },
    GOLD_CHANCE: 0.25,      // 둘이 함께 키운 작물이 황금 작물이 될 확률 (코인 3배)

    // 창고에 들어가는 소모품
    TOOLS: {
      fert: { name: '비료', icon: '🧪', price: 15, desc: '자라는 중인 밭에 주면 30% 바로 자라요' },
      treat: { name: '펫 간식', icon: '🦴', price: 12, desc: '펫에게 주면 친밀도 +5 (펫마다 하루 1번)' },
    },

    // 펫. likes = 좋아하는 먹이(crop 작물 / fish 물고기 / forage 숲 열매), lv = 필요한 애정 레벨
    PETS: {
      cat: { name: '치즈냥이', icon: '🐈', price: 100, home: 'in', likes: 'fish', sound: '야옹~' },
      blackcat: { name: '까만 고양이', icon: '🐈‍⬛', price: 120, home: 'in', likes: 'fish', sound: '냐앙' },
      dog: { name: '강아지', icon: '🐕', price: 120, home: 'out', likes: 'crop', sound: '멍멍!' },
      poodle: { name: '푸들', icon: '🐩', price: 150, home: 'in', likes: 'crop', sound: '왈왈' },
      hamster: { name: '햄스터', icon: '🐹', price: 50, home: 'in', likes: 'forage', sound: '찍찍' },
      rabbit: { name: '토끼', icon: '🐇', price: 80, home: 'out', likes: 'crop', sound: '깡총' },
      chick: { name: '병아리', icon: '🐥', price: 40, home: 'out', likes: 'forage', sound: '삐약' },
      duck: { name: '오리', icon: '🦆', price: 70, home: 'out', likes: 'fish', sound: '꽥꽥' },
      penguin: { name: '펭귄', icon: '🐧', price: 220, home: 'out', likes: 'fish', sound: '뀨', lv: 3 },
      fox: { name: '여우', icon: '🦊', price: 260, home: 'out', likes: 'forage', sound: '캥', lv: 4 },
      panda: { name: '판다', icon: '🐼', price: 420, home: 'out', likes: 'forage', sound: '냠냠', lv: 5 },
      unicorn: { name: '유니콘', icon: '🦄', price: 800, home: 'out', likes: 'crop', sound: '히잉~', lv: 6 },
    },
    PET_GIFTS: ['tulip', 'mushroom', 'rock', 'gift', 'balloon', 'coffee', 'cactus'],
    PET_RARE_GIFTS: ['teddy', 'lantern', 'vase', 'star', 'guitar', 'telescope'],
    // 친밀도 단계 (하트 0~5)
    PET_LEVELS: [0, 10, 30, 60, 100, 160],
    // 펫 액세서리: lv = 필요한 친밀도 하트 수
    PET_ACC: [{ icon: '', lv: 0 }, { icon: '🎀', lv: 1 }, { icon: '🌸', lv: 2 }, { icon: '🧣', lv: 3 }, { icon: '🎩', lv: 4 }, { icon: '👑', lv: 5 }],
    PET_PLAY_MS: 30 * MIN,   // 놀아주기 쉬는 시간

    QUESTS: [
      { k: 'water', n: 3, text: '밭에 물 3번 주기' },
      { k: 'fish3d', n: 2, text: '🌳 산책길에서 물고기 2마리 낚기' },
      { k: 'bug3d', n: 2, text: '🌳 산책길에서 곤충 2마리 잡기' },
      { k: 'fruit3d', n: 3, text: '🌳 나무 흔들어 열매 3개 얻기' },
      { k: 'talk3d', n: 2, text: '🌳 동물 주민 2명과 이야기하기' },
      { k: 'request3d', n: 1, text: '🌳 주민 부탁 1개 들어주기' },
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
      { k: 'walk', n: 3, text: '펫과 3분 산책하기' },
      { k: 'play', n: 1, text: '펫과 놀아 주기' },
      { k: 'forage', n: 3, text: '숲에서 3번 채집하기' },
      { k: 'shell', n: 2, text: '바닷가에서 조개 2개 줍기' },
      { k: 'wish', n: 1, text: '마을 분수에 소원 빌기' },
      { k: 'cafe', n: 1, text: '마을 카페에서 데이트하기' },
      { k: 'diary', n: 1, text: '오늘 일기 쓰기 (📔 책상)' },
      { k: 'chill', n: 5, text: '둘이 함께 5분 힐링하기 (불멍·파도멍…)' },
      { k: 'lantern', n: 1, text: '고마운 것 한 줄 등불 띄우기' },
      { k: 'quiz', n: 1, text: '커플 퀴즈 풀기 (🎮 놀이 탭)' },
      { k: 'surprise', n: 1, text: '상대에게 깜짝 선물 숨기기 (🎁 버튼)' },
      { k: 'swing', n: 1, text: '꽃 언덕 그네 같이 타기' },
      { k: 'picnic', n: 1, text: '꽃 언덕에서 피크닉 하기' },
      { k: 'arcade', n: 2, text: '🕹️ 오락실 게임 2판 하기' },
      { k: 'stamp', n: 3, text: '둘이 함께 3곳 다니며 스탬프 찍기 (🎮 놀이 탭)' },
    ],
    QUEST_REWARD: { coins: 15, love: 5, allBonus: 20 },

    ACHIEVEMENTS: [
      { id: 'harvest1', name: '첫 수확', icon: '🌱', stat: 'harvest', n: 1, reward: 10 },
      { id: 'harvest50', name: '농부 부부', icon: '🧺', stat: 'harvest', n: 50, reward: 100 },
      { id: 'fish1', name: '첫 입질', icon: '🎣', stat: 'fish', n: 1, reward: 10 },
      { id: 'fish30', name: '낚시왕', icon: '🐟', stat: 'fish', n: 30, reward: 80 },
      { id: 'dex5', name: '물고기 5종 발견', icon: '📖', stat: 'dex', n: 5, reward: 50 },
      { id: 'dexall', name: '물고기 도감 완성', icon: '🏆', stat: 'dex', n: 16, reward: 500 },
      { id: 'sea1', name: '바다의 사나이', icon: '🌊', stat: 'seafish', n: 10, reward: 60 },
      { id: 'walk30', name: '산책 30분', icon: '🦮', stat: 'walk', n: 30, reward: 60 },
      { id: 'petbff', name: '단짝 친구', icon: '🐾', stat: 'petmax', n: 5, reward: 150 },
      { id: 'pets3', name: '북적북적 가족', icon: '🏠', stat: 'pets', n: 3, reward: 60 },
      { id: 'forage30', name: '숲의 요정', icon: '🧚', stat: 'forage', n: 30, reward: 80 },
      { id: 'shell20', name: '조개 수집가', icon: '🐚', stat: 'shell', n: 20, reward: 80 },
      { id: 'explore', name: '동네 한 바퀴', icon: '🗺️', stat: 'visited', n: 4, reward: 40 },
      { id: 'wish10', name: '소원 10번', icon: '⛲', stat: 'wish', n: 10, reward: 70 },
      { id: 'cafe5', name: '단골 카페', icon: '☕', stat: 'cafe', n: 5, reward: 60 },
      { id: 'diary7', name: '일기 7번', icon: '📔', stat: 'diary', n: 7, reward: 70 },
      { id: 'diary30', name: '기록하는 부부', icon: '📚', stat: 'diary', n: 30, reward: 200 },
      { id: 'chill30', name: '불멍 30분', icon: '🔥', stat: 'chill', n: 30, reward: 60 },
      { id: 'chill180', name: '평온한 부부', icon: '🧘', stat: 'chill', n: 180, reward: 200 },
      { id: 'lantern10', name: '고마움 등불 10개', icon: '🏮', stat: 'lantern', n: 10, reward: 70 },
      { id: 'aurora', name: '오로라를 함께 봤어요', icon: '🌌', stat: 'aurora', n: 1, reward: 50 },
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
      { id: 'gold1', name: '황금 작물', icon: '🌟', stat: 'gold', n: 1, reward: 30 },
      { id: 'gold20', name: '황금 농장', icon: '👑', stat: 'gold', n: 20, reward: 150 },
      { id: 'up5', name: '업그레이드 5번', icon: '🔧', stat: 'uplv', n: 5, reward: 80 },
      { id: 'upall', name: '최고급 장비', icon: '⚙️', stat: 'uplv', n: 14, reward: 400 },
      { id: 'surprise5', name: '깜짝 선물 5번', icon: '🎁', stat: 'surpriseFound', n: 5, reward: 70 },
      { id: 'quiz10', name: '척하면 척', icon: '🎯', stat: 'quizRight', n: 10, reward: 80 },
      { id: 'quizall', name: '이심전심', icon: '💞', stat: 'quizPerfect', n: 1, reward: 60 },
      { id: 'attend7', name: '7일 연속 출석', icon: '📆', stat: 'attendBest', n: 7, reward: 70 },
      { id: 'attend30', name: '30일 연속 출석', icon: '🗓️', stat: 'attendBest', n: 30, reward: 300 },
      { id: 'explore5', name: '꽃 언덕까지', icon: '🌸', stat: 'visited', n: 5, reward: 40 },
      { id: 'swing10', name: '그네 10번', icon: '🎠', stat: 'swing', n: 10, reward: 70 },
      { id: 'santa', name: '산타가 다녀갔어요', icon: '🎅', stat: 'santa', n: 1, reward: 30 },
      { id: 'rally1', name: '데이트 스탬프 완성', icon: '🗺️', stat: 'rally', n: 1, reward: 50 },
      { id: 'rally10', name: '동네 데이트 장인', icon: '🏅', stat: 'rally', n: 10, reward: 200 },
      { id: 'snowman', name: '함께 만든 눈사람', icon: '⛄', stat: 'snowman', n: 1, reward: 40 },
      { id: 'arc10', name: '오락실 단골', icon: '🕹️', stat: 'arcade', n: 10, reward: 60 },
      { id: 'arcTogether', name: '같이 하니까 더 재밌어', icon: '👫', stat: 'arcadeTogether', n: 5, reward: 80 },
      { id: 'star300', name: '별똥별 사냥꾼', icon: '🌠', stat: 'best_stars', n: 300, reward: 100 },
      { id: 'heart300', name: '박자 천재', icon: '💓', stat: 'best_hearts', n: 300, reward: 100 },
      { id: 'cards250', name: '기억력 왕', icon: '🃏', stat: 'best_cards', n: 250, reward: 80 },
      { id: 'walk1', name: '첫 산책', icon: '🌳', stat: 'walkview', n: 1, reward: 20 },
      { id: 'walkall', name: '여행 사진가', icon: '📸', stat: 'walkviews', n: 9, reward: 150 },
      { id: 'beach1', name: '바다 보러 왔어요', icon: '🌊', stat: 'beachvisit', n: 1, reward: 20 },
      { id: 'hand10', name: '손잡고 10분', icon: '🤝', stat: 'handwalk', n: 10, reward: 60 },
      { id: 'hand60', name: '손잡고 한 시간', icon: '💞', stat: 'handwalk', n: 60, reward: 200 },
      { id: 'clover50', name: '행운 수집가', icon: '🍀', stat: 'clover3d', n: 50, reward: 80 },
      { id: 'tower300', name: '하늘까지 케이크', icon: '🎂', stat: 'best_tower', n: 300, reward: 80 },
      { id: 'balloon300', name: '풍선 사냥꾼', icon: '🎈', stat: 'best_balloon', n: 300, reward: 80 },
      { id: 'fever1', name: '피버 타임!', icon: '🔥', stat: 'fever', n: 1, reward: 20 },
      { id: 'puzzle200', name: '퍼즐 장인', icon: '🧩', stat: 'best_puzzle', n: 200, reward: 80 },
      { id: 'fish3d1', name: '첫 손맛', icon: '🎣', stat: 'fish3d', n: 1, reward: 20 },
      { id: 'fish3d50', name: '산책길 낚시꾼', icon: '🎣', stat: 'fish3d', n: 50, reward: 150 },
      { id: 'bug3d30', name: '곤충 채집가', icon: '🦋', stat: 'bug3d', n: 30, reward: 100 },
      { id: 'fruit30', name: '열매 부자', icon: '🍎', stat: 'fruit3d', n: 30, reward: 60 },
      { id: 'dig10', name: '보물 사냥꾼', icon: '🦴', stat: 'dig3d', n: 10, reward: 100 },
      { id: 'lifedex20', name: '도감 20종', icon: '📖', stat: 'lifedex', n: 20, reward: 150 },
      { id: 'lifedexall', name: '도감 완성', icon: '🏆', stat: 'lifedex', n: 44, reward: 1000 },
      { id: 'friend30', name: '산책길 단짝', icon: '🐾', stat: 'friendmax', n: 30, reward: 120 },
      { id: 'request10', name: '친절한 이웃', icon: '📦', stat: 'request3d', n: 10, reward: 100 },
      { id: 'travel4', name: '네 곳 모두 여행', icon: '🧳', stat: 'placevisit', n: 4, reward: 120 },
      { id: 'wish10', name: '별똥별 소원 10번', icon: '🌠', stat: 'wish3d', n: 10, reward: 100 },
      { id: 'expand1', name: '집을 넓혔어요', icon: '🏡', stat: 'expand3d', n: 1, reward: 100 },
      { id: 'travel5', name: '산골까지 다섯 곳', icon: '⛰️', stat: 'placevisit', n: 5, reward: 150 },
      { id: 'slime30', name: '젤리 사냥꾼', icon: '🟢', stat: 'slime3d', n: 30, reward: 150 },
      { id: 'dgnchest', name: '보물 사냥꾼', icon: '🎁', stat: 'dgnchest', n: 20, reward: 200 },
      { id: 'treasure5', name: '보물 사냥꾼', icon: '🗺️', stat: 'treasure3d', n: 5, reward: 300 },
      { id: 'deliv5', name: '친절한 배달부', icon: '📦', stat: 'deliv3d', n: 5, reward: 200 },
      { id: 'kingjelly', name: '킹 젤리 물리치기', icon: '👑', stat: 'kingjelly', n: 1, reward: 300 },
      { id: 'dance20', name: '춤추는 우리', icon: '💃', stat: 'dance3d', n: 20, reward: 150 },
      { id: 'dgnclear', name: '유적 정복', icon: '🗝️', stat: 'dgnclear', n: 1, reward: 500 },
      { id: 'yard10', name: '마당 정원사', icon: '🏡', stat: 'yard3d', n: 10, reward: 100 },
      { id: 'vmail10', name: '주민 펜팔', icon: '💌', stat: 'vreply', n: 10, reward: 100 },
      { id: 'donate10', name: '전시관 후원자', icon: '🏛️', stat: 'donate3d', n: 10, reward: 100 },
      { id: 'donateall', name: '전시관 완성', icon: '🏆', stat: 'donate3d', n: 44, reward: 1000 },
      { id: 'roast10', name: '모닥불 요리사', icon: '🔥', stat: 'roast3d', n: 10, reward: 60 },
      { id: 'gather100', name: '부지런한 나무꾼', icon: '🪓', stat: 'gather3d', n: 100, reward: 100 },
      { id: 'craft10', name: '손재주 좋은 우리', icon: '🔨', stat: 'craft3d', n: 10, reward: 120 },
      { id: 'walkall2', name: '여행 사진 15곳', icon: '🖼️', stat: 'walkviews', n: 15, reward: 200 },
    ],

    WALL_COLORS: ['#f3e3d3', '#fde2e4', '#e2ece9', '#dfe7fd', '#fff1c1', '#e8dff5', '#d6e5c3', '#c9b8a8'],
    FLOOR_COLORS: ['#d8b48a', '#c49a6c', '#e8d3b8', '#b88a5e', '#efe6dd', '#a7c4bc', '#9e7b65', '#d9c2e0'],
    PLAYER_COLORS: ['#ff8fab', '#6ca0f6', '#7dcf8a', '#f6b25c', '#b18cf0', '#5cc8c8'],
    ACCESSORIES: ['', '🎀', '👑', '🌸', '🧢', '🎩'],
    EMOTES: ['❤️', '😊', '😂', '😴', '👋', '🥰', '😋', '🤗'],
    MOODS: [
      { name: '최고', icon: '🥰', color: '#E5484D' }, { name: '좋음', icon: '😊', color: '#F0A500' },
      { name: '보통', icon: '🙂', color: '#12A26B' }, { name: '별로', icon: '😕', color: '#3D63DD' },
      { name: '힘듦', icon: '😢', color: '#6B7280' },
    ],
    DIARY_WEATHERS: ['맑음', '흐림', '비', '눈', '바람'],
    // 힐링 모드: 둘이 같은 장면에 있으면 1분마다 애정 +1 (하루 20까지)
    CHILL: {
      fire: { name: '불멍', icon: '🔥', desc: '타닥타닥 모닥불 앞에서' },
      sea: { name: '파도멍', icon: '🌊', desc: '노을 지는 바닷가에서' },
      rain: { name: '빗소리', icon: '🌧️', desc: '비 오는 창가에서' },
      stars: { name: '별멍', icon: '✨', desc: '별이 쏟아지는 언덕에서' },
      aurora: { name: '오로라', icon: '🌌', desc: '눈 덮인 밤, 오로라 아래에서' },
      country: { name: '시골멍', icon: '🌾', desc: '풀벌레 우는 시골 평상에서' },
    },
    CHILL_LOVE_CAP: 20,
    // 오락실 미니게임. per = 몇 점에 1코인, 하루에 사람마다 받을 수 있는 코인은 ARCADE_CAP
    ARCADE: {
      stars: { name: '별똥별 받기', icon: '🌠', desc: '바구니로 별을 받아요. 폭탄은 피하고!', per: 5 },
      cards: { name: '짝 맞추기', icon: '🃏', desc: '같은 그림 두 장을 찾아요', per: 6 },
      hearts: { name: '하트 리듬', icon: '💓', desc: '하트가 원에 닿을 때 박자 맞춰 눌러요', per: 5 },
      tower: { name: '케이크 탑 쌓기', icon: '🎂', desc: '움직이는 층을 딱 맞춰 쌓아요 · 딱 맞으면 보너스', per: 5 },
      balloon: { name: '풍선 터뜨리기', icon: '🎈', desc: '떠오르는 풍선을 콕! 💣 풍선은 피하고 ⏰ 풍선은 시간 +5초', per: 5 },
      puzzle: { name: '우리 사진 퍼즐', icon: '🧩', desc: '앨범의 최근 사진을 맞춰요 (사진이 없으면 우리집 그림)', per: 6 },
    },
    ARCADE_CAP: 150,
    // 🌳 3D 힐링 산책
    WALK: { clovers: 14, cloverCoins: 3, viewFirst: 25, views: ['우리집 앞 오솔길', '벚꽃 언덕', '소나무 숲길', '단풍 쉼터', '호숫가 벤치', '별 보는 언덕', '파도 소리 벤치', '등대가 보이는 끝', '바닷가 마을 골목', '해바라기 길', '풍차 언덕', '연못 쉼터', '눈꽃 오두막', '얼음 호수', '별빛 설원', '단풍 계곡 다리', '김 나는 온천', '옛 광산 입구'] },
    ARCADE_TOGETHER: 1.5,   // 둘이 동시에 하면 코인 1.5배
    // 🌳 3D 산책 생활: 낚시 · 곤충 · 열매 · 화석 (pl: 나오는 곳, when: day/night/*, sz: 크기 cm, w: 잘 나오는 정도)
    LIFE: {
      // 물고기
      f_crucian: { cat: 'fish', name: '붕어', icon: '🐟', sell: 30, w: 30, pl: ['valley', 'field'], when: '*', sz: [12, 30] },
      f_minnow: { cat: 'fish', name: '피라미', icon: '🐟', sell: 20, w: 34, pl: ['valley', 'field', 'snow', 'mount'], when: 'day', sz: [6, 14] },
      f_carp: { cat: 'fish', name: '잉어', icon: '🐠', sell: 110, w: 10, pl: ['valley', 'field'], when: '*', sz: [35, 80] },
      f_catfish: { cat: 'fish', name: '메기', icon: '🐟', sell: 140, w: 8, pl: ['valley', 'field'], when: 'night', sz: [40, 90] },
      f_trout: { cat: 'fish', name: '무지개송어', icon: '🐠', sell: 200, w: 6, pl: ['valley', 'snow', 'mount'], when: '*', sz: [30, 60] },
      f_smelt: { cat: 'fish', name: '빙어', icon: '🐟', sell: 60, w: 30, pl: ['snow'], when: '*', sz: [8, 15] },
      f_salmon: { cat: 'fish', name: '연어', icon: '🍣', sell: 260, w: 7, pl: ['snow', 'mount'], when: '*', sz: [50, 90] },
      f_gold: { cat: 'fish', name: '황금 잉어', icon: '✨', sell: 900, w: 1, pl: ['valley', 'field'], when: '*', sz: [40, 70] },
      f_mackerel: { cat: 'fish', name: '고등어', icon: '🐟', sell: 40, w: 30, pl: ['beach'], when: '*', sz: [25, 45] },
      f_horse: { cat: 'fish', name: '전갱이', icon: '🐟', sell: 35, w: 30, pl: ['beach'], when: 'day', sz: [15, 35] },
      f_bream: { cat: 'fish', name: '도미', icon: '🐠', sell: 150, w: 10, pl: ['beach'], when: '*', sz: [30, 60] },
      f_puffer: { cat: 'fish', name: '복어', icon: '🐡', sell: 90, w: 12, pl: ['beach'], when: '*', sz: [15, 35] },
      f_squid: { cat: 'fish', name: '오징어', icon: '🦑', sell: 110, w: 12, pl: ['beach'], when: 'night', sz: [20, 50] },
      f_octopus: { cat: 'fish', name: '문어', icon: '🐙', sell: 160, w: 8, pl: ['beach'], when: '*', sz: [30, 90] },
      f_ray: { cat: 'fish', name: '가오리', icon: '🐟', sell: 320, w: 4, pl: ['beach'], when: '*', sz: [60, 150] },
      f_tuna: { cat: 'fish', name: '참치', icon: '🐟', sell: 650, w: 2, pl: ['beach'], when: '*', sz: [100, 220] },
      f_boot: { cat: 'fish', name: '낡은 장화', icon: '👢', sell: 5, w: 6, pl: ['valley', 'beach', 'field', 'snow', 'mount'], when: '*', sz: [26, 29] },
      // 곤충 (m: fly 날아다님 / tree 나무에 붙음 / ground 땅에서 기어감)
      b_white: { cat: 'bug', name: '배추흰나비', icon: '🦋', sell: 25, w: 30, pl: ['valley', 'field'], when: 'day', m: 'fly', c: [1, 1, 0.95] },
      b_swallow: { cat: 'bug', name: '호랑나비', icon: '🦋', sell: 90, w: 8, pl: ['valley', 'field', 'beach', 'mount'], when: 'day', m: 'fly', c: [1, 0.8, 0.25] },
      b_bee: { cat: 'bug', name: '꿀벌', icon: '🐝', sell: 45, w: 16, pl: ['field', 'valley'], when: 'day', m: 'fly', c: [1, 0.85, 0.2] },
      b_ladybug: { cat: 'bug', name: '무당벌레', icon: '🐞', sell: 30, w: 20, pl: ['valley', 'field'], when: 'day', m: 'ground', c: [0.95, 0.2, 0.15] },
      b_cater: { cat: 'bug', name: '애벌레', icon: '🐛', sell: 15, w: 18, pl: ['valley', 'field', 'mount'], when: 'day', m: 'tree', c: [0.5, 0.85, 0.3] },
      b_beetle: { cat: 'bug', name: '장수풍뎅이', icon: '🪲', sell: 260, w: 6, pl: ['valley', 'mount'], when: 'night', m: 'tree', c: [0.35, 0.2, 0.12] },
      b_stag: { cat: 'bug', name: '사슴벌레', icon: '🪲', sell: 300, w: 5, pl: ['valley', 'field', 'mount'], when: 'night', m: 'tree', c: [0.25, 0.15, 0.1] },
      b_cricket: { cat: 'bug', name: '귀뚜라미', icon: '🦗', sell: 35, w: 22, pl: ['valley', 'field'], when: 'night', m: 'ground', c: [0.4, 0.3, 0.2] },
      b_firefly: { cat: 'bug', name: '반딧불이', icon: '✨', sell: 120, w: 14, pl: ['valley', 'field'], when: 'night', m: 'fly', c: [0.85, 1, 0.45] },
      b_snail: { cat: 'bug', name: '달팽이', icon: '🐌', sell: 20, w: 12, pl: ['valley', 'field', 'snow', 'mount'], when: '*', m: 'ground', c: [0.75, 0.6, 0.45] },
      b_hermit: { cat: 'bug', name: '소라게', icon: '🐚', sell: 50, w: 26, pl: ['beach'], when: '*', m: 'ground', c: [0.95, 0.7, 0.6] },
      b_crab: { cat: 'bug', name: '꽃게', icon: '🦀', sell: 75, w: 18, pl: ['beach'], when: '*', m: 'ground', c: [0.95, 0.35, 0.25] },
      b_moth: { cat: 'bug', name: '눈나방', icon: '🦋', sell: 140, w: 10, pl: ['snow'], when: '*', m: 'fly', c: [0.9, 0.95, 1] },
      b_spider: { cat: 'bug', name: '거미', icon: '🕷️', sell: 60, w: 8, pl: ['valley', 'snow', 'field', 'mount'], when: 'night', m: 'tree', c: [0.2, 0.2, 0.22] },
      // 열매 (나무를 흔들면 떨어져요)
      r_apple: { cat: 'fruit', name: '사과', icon: '🍎', sell: 30, c: [0.9, 0.15, 0.15] },
      r_peach: { cat: 'fruit', name: '복숭아', icon: '🍑', sell: 40, c: [1, 0.65, 0.55] },
      r_pear: { cat: 'fruit', name: '배', icon: '🍐', sell: 35, c: [0.75, 0.85, 0.3] },
      r_orange: { cat: 'fruit', name: '귤', icon: '🍊', sell: 30, c: [1, 0.55, 0.1] },
      r_coconut: { cat: 'fruit', name: '코코넛', icon: '🥥', sell: 60, c: [0.45, 0.3, 0.18] },
      // 땅에서 캔 것 (✕ 자리를 파요)
      d_bone: { cat: 'dig', name: '공룡 뼈 화석', icon: '🦴', sell: 400, w: 8 },
      d_ammo: { cat: 'dig', name: '암모나이트', icon: '🐚', sell: 220, w: 14 },
      d_trilo: { cat: 'dig', name: '삼엽충 화석', icon: '🪨', sell: 160, w: 16 },
      d_amber: { cat: 'dig', name: '호박 보석', icon: '🟠', sell: 300, w: 8 },
      d_coin: { cat: 'dig', name: '옛날 동전', icon: '🪙', sell: 100, w: 18 },
      d_marble: { cat: 'dig', name: '유리구슬', icon: '🔮', sell: 60, w: 20 },
      d_gem: { cat: 'dig', name: '반짝이는 보석', icon: '💎', sell: 500, w: 4 },
      d_letter: { cat: 'dig', name: '유리병 편지', icon: '💌', sell: 80, w: 12 },
    },
    LIFE_CAT: { fish: '🎣 물고기', bug: '🦋 곤충', fruit: '🍎 열매', dig: '🦴 화석·보물' },
    LIFE_DAY_CAP: 400,   // 하루에 잡을 수 있는 수 (실수 방지)
    LIFE_DIG: 4,         // 여행지마다 하루에 파는 자리
    PLACE_IDS: ['valley', 'beach', 'field', 'snow', 'mount', 'cave', 'muse', 'dgn'],   // muse = 전시관 안, dgn = 고대 유적
    SPECIAL_PL: ['cave', 'muse', 'dgn'],   // 3D 여행지 (cave = 산골 광산 안, 여행 메뉴엔 없음)
    // 🪵 채집 재료 (3D 세상: G로 나무 베기·돌 캐기) — state.walk.mat
    MATS: {
      wood: { name: '나무', icon: '🪵', sell: 5 }, stone: { name: '돌', icon: '🪨', sell: 6 },
      iron: { name: '철광석', icon: '🔩', sell: 30 }, gold: { name: '금덩이', icon: '🥇', sell: 150 },
      clay: { name: '찰흙', icon: '🟤', sell: 12 }, sap: { name: '나무 수액', icon: '🍯', sell: 20 },
      crystal: { name: '수정', icon: '🔮', sell: 80 },
      jelly: { name: '말랑 젤리', icon: '🟢', sell: 15 },
    },
    GATHER: { perNode: 3, dayCap: 80 },
    // 🏠 3D 집 넓히기: 2D 집 칸(x 2~10, y 2~8)은 그대로, 넓힌 칸은 state.room3.items에 따로 (y -99 = 뒷벽 장식)
    ROOM3: [
      { x0: 2, x1: 10, y0: 2, name: '처음 우리집' },
      { x0: 0, x1: 12, y0: 2, name: '양옆으로 넓은 집', coins: 800, need: { wood: 30, stone: 20 } },
      { x0: 0, x1: 12, y0: -1, name: '뒤로도 넓은 집', coins: 2000, need: { wood: 60, stone: 40, iron: 5 } },
      { x0: -2, x1: 14, y0: -1, name: '커다란 우리집', coins: 4000, need: { wood: 100, stone: 80, iron: 10, gold: 2 } },
    ],   // 나무·바위 하나에 하루 3번, 하루 전체 80번
    // 🔨 만들기: tool = 3D 도구(하나만), item = 우리집 가구 (가방으로)
    CRAFT: {
      axe: { tool: 1, name: '튼튼한 도끼', icon: '🪓', need: { wood: 5, stone: 3 }, desc: '나무를 한 번에 2개씩 베요' },
      pick: { tool: 1, name: '튼튼한 곡괭이', icon: '⛏️', need: { wood: 4, stone: 6, iron: 1 }, desc: '돌 2개씩 · 철광석·금이 더 잘 나와요' },
      net: { tool: 1, name: '고급 잠자리채', icon: '🥅', need: { wood: 6, sap: 1 }, desc: '곤충을 덜 놓쳐요' },
      bike: { tool: 1, name: '나무 자전거', icon: '🚲', need: { wood: 10, iron: 4, stone: 2 }, desc: 'K 키로 타고 씽씽 달려요 (밖에서만)' },
      rod: { tool: 1, name: '고급 낚싯대', icon: '🎣', need: { wood: 8, iron: 2 }, desc: '물고기가 더 크게 잡혀요' },
      logbench: { item: 'logbench', need: { wood: 6 } },
      woodbox: { item: 'woodbox', need: { wood: 5 } },
      chair: { item: 'chair', need: { wood: 4 } },
      dining: { item: 'dining', need: { wood: 8, stone: 2 } },
      woodsign: { item: 'woodsign', need: { wood: 3, sap: 1 } },
      rock: { item: 'rock', need: { stone: 3 } },
      lantern: { item: 'lantern', need: { wood: 2, stone: 4, sap: 1 } },
      campfire: { item: 'campfire', need: { wood: 10, stone: 4 } },
      plant: { item: 'plant', need: { clay: 2, wood: 1 } },
      vase: { item: 'vase', need: { clay: 3 } },
      moai: { item: 'moai', need: { stone: 15, clay: 2 } },
      anvil: { item: 'anvil', need: { stone: 6, iron: 4 } },
      fountain: { item: 'fountain', need: { stone: 20, iron: 3, clay: 4 } },
      crown: { item: 'crown', need: { gold: 3, iron: 2 } },
      crystallamp: { item: 'crystallamp', need: { crystal: 3, iron: 1 } },
      geode: { item: 'geode', need: { crystal: 5, stone: 10 } },
      jellylamp: { item: 'jellylamp', need: { jelly: 6, crystal: 1 } },
      y_fence: { item: 'y_fence', need: { wood: 4 } },
      y_stone: { item: 'y_stone', need: { stone: 3 } },
      y_well: { item: 'y_well', need: { stone: 20, wood: 6, iron: 1 } },
    },
    // 🐾 산책길 주민 (shop: 물건 사 주는 가게)
    VILLAGERS: [
      { id: 'bori', name: '보리', kind: 'bear', pl: 'valley', home: [-16, 30], body: [0.62, 0.45, 0.32], acc: [0.95, 0.8, 0.5], hi: '느긋한 곰',
        lines: ['오늘도 천천히 걷는 게 최고야~', '호수에서 낚시하면 마음이 편해져', '배고프다… 꿀 있으면 좋겠다', '{mate}랑 같이 걷는 거 보기 좋다!'] },
      { id: 'kongi', name: '콩이', kind: 'rabbit', pl: 'valley', home: [34, 22], body: [1, 0.86, 0.9], acc: [1, 0.55, 0.7], hi: '활발한 토끼',
        lines: ['깡총! 오늘 나비 봤어?', '벚꽃 언덕 가 봤어? 꽃잎이 막 날려!', '뛰어다니면 곤충이 도망가~ 살금살금!', '나 당근 좋아하는데 여긴 사과만 열려 ㅎㅎ'] },
      { id: 'dotori', name: '도토리', kind: 'squirrel', pl: 'valley', home: [10, 41], body: [0.78, 0.5, 0.3], acc: [1, 0.92, 0.8], shop: true, hi: '다람쥐 상점 주인',
        lines: ['어서 와! 잡은 거 있으면 사 줄게', '도감 채우는 재미가 쏠쏠하지?', '화석은 비싸게 쳐 줄게!'] },
      { id: 'sogeum', name: '소금', kind: 'cat', pl: 'beach', home: [-20, 22], body: [0.98, 0.98, 0.96], acc: [0.4, 0.6, 0.9], hi: '새침한 고양이',
        lines: ['흥, 생선 냄새 나는데? …좋아', '바닷바람이 기분 좋다냥', '밤바다에선 오징어가 잘 잡혀', '{mate}랑 바다 보러 왔구나?'] },
      { id: 'pado', name: '파도', kind: 'penguin', pl: 'beach', home: [40, 20], body: [0.2, 0.22, 0.3], acc: [1, 0.75, 0.2], hi: '수영 좋아하는 펭귄',
        lines: ['파도타기 하고 싶다!', '잔교 끝에서 낚시하면 큰 게 와', '소라게는 모래밭을 잘 봐야 해'] },
      { id: 'galmae', name: '갈매', kind: 'gull', pl: 'beach', home: [-40, 34], body: [0.95, 0.95, 0.95], acc: [1, 0.7, 0.2], shop: true, hi: '바닷가 상점 주인',
        lines: ['끼룩! 뭐든 사 줄게!', '참치 잡으면 꼭 가져와~', '코코넛은 야자수를 흔들어 봐'] },
      { id: 'monggeul', name: '몽글', kind: 'sheep', pl: 'field', home: [-20, 30], body: [0.98, 0.97, 0.94], acc: [0.95, 0.82, 0.75], hi: '포근한 양',
        lines: ['음매~ 아니 메에~ 햇살이 포근하다', '풍차 소리 들으면 졸려…', '해바라기 밭에 꿀벌이 많아', '{mate}랑 들판 산책이라니, 부럽다!'] },
      { id: 'haeba', name: '해바', kind: 'squirrel', pl: 'field', home: [30, -10], body: [0.95, 0.72, 0.3], acc: [1, 0.95, 0.75], hi: '부지런한 다람쥐',
        lines: ['도토리… 아니 해바라기씨가 최고야!', '연못에 황금 잉어가 산대!', '밤엔 사슴벌레가 나무에 붙어 있어'] },
      { id: 'bodeul', name: '보들', kind: 'rabbit', pl: 'field', home: [8, 34], body: [0.98, 0.95, 0.88], acc: [1, 0.7, 0.55], shop: true, hi: '들판 상점 주인',
        lines: ['어서 와요~ 뭐든 사 드려요!', '꿀벌은 살살 다가가야 해요', '오늘도 좋은 하루!'] },
      { id: 'cocoa', name: '코코아', kind: 'bear', pl: 'snow', home: [-25, 20], body: [0.97, 0.97, 0.98], acc: [0.75, 0.55, 0.4], hi: '추위 안 타는 흰곰',
        lines: ['으아 시원하다~ 눈 오는 날이 제일 좋아', '얼음 호수에선 빙어가 잘 잡혀', '오두막 굴뚝 연기 보이지? 따뜻하겠다', '{mate}랑 손잡으면 하나도 안 춥지?'] },
      { id: 'nunsong', name: '눈송', kind: 'penguin', pl: 'snow', home: [20, 10], body: [0.25, 0.3, 0.45], acc: [1, 0.55, 0.3], hi: '눈 굴리기 좋아하는 펭귄',
        lines: ['눈사람 같이 만들래?', '연어는 크고 힘이 세!', '눈나방은 하얘서 잘 안 보여'] },
      { id: 'moka', name: '모카', kind: 'cat', pl: 'snow', home: [10, 34], body: [0.75, 0.55, 0.4], acc: [0.85, 0.3, 0.35], shop: true, hi: '눈마을 상점 주인',
        lines: ['따뜻한 데 들어와요~ 사 줄게요', '빙어 튀김 해 먹으면 맛있다냥', '눈 오는 날엔 장사가 잘 돼요'] },
      { id: 'bau', name: '바우', kind: 'bear', pl: 'mount', home: [-36, -18], body: [0.55, 0.38, 0.26], acc: [1, 0.8, 0.2], hi: '광산에서 일하는 곰',
        lines: ['반짝이 박힌 바위를 캐 봐! 철광석이 나와', '곡괭이가 튼튼하면 금덩이도 잘 나와', '일 끝나고 온천에 들어가면 최고지', '{mate}랑 같이 캐면 금방 모을걸?'] },
      { id: 'danpung', name: '단풍', kind: 'squirrel', pl: 'mount', home: [30, 18], body: [0.9, 0.42, 0.2], acc: [1, 0.9, 0.7], hi: '단풍잎 모으는 다람쥐',
        lines: ['빨간 잎이 제일 예뻐!', '계곡 물이 엄청 차가워', '밤엔 산에서 장수풍뎅이가 나와'] },
      { id: 'gureum', name: '구름', kind: 'sheep', pl: 'mount', home: [6, 36], body: [0.96, 0.96, 0.98], acc: [0.6, 0.75, 0.95], shop: true, hi: '산골 상점 주인',
        lines: ['산까지 오느라 고생했어요~ 사 드릴게요', '재료도 사요! 나무·돌·광석 다요', '온천 달걀은 서비스예요'] },
    ],
    FRIEND_STEP: 10,     // 친해짐 10마다 선물
    // 🛍️ 떠돌이 상인: 날마다 다른 여행지에 나타나 특별한 가구를 팔아요
    MERCHANT: { id: 'bangul', name: '방울', kind: 'cat', body: [0.96, 0.95, 0.98], acc: [0.6, 0.42, 0.9], hi: '떠돌이 상인',
      lines: ['어머, 손님! 오늘은 여기 들렀어요~', '내일은 또 다른 곳에 가 있을 거예요', '좋은 물건은 금방 떠나요, 후훗'] },
    MERCHANT_POOL: ['telescope', 'guitar', 'fountain', 'tent', 'campfire', 'globe', 'lantern', 'teddy', 'piano', 'carousel', 'ferris', 'chapel', 'castle', 'clock', 'mirror', 'radio', 'coffee', 'frame', 'tulip', 'parasol'],
    // 💌 주민이 보내는 편지 (날마다 1~2통)
    VMAIL: ['오늘 아침에 문득 너희 생각이 나서 편지 써! 요즘 잘 지내지?', '어제 산책하다가 너희 집 앞을 지나갔는데 정말 예쁘더라~', '날씨가 좋아서 기분이 좋아! 이 좋은 기분 나눠 줄게.', '요즘 낚시가 잘 돼? 나는 어제 큰 거 놓쳤어 ㅠㅠ', '너희 둘이 손잡고 걷는 거 봤어. 보기 좋더라!', '선물 하나 넣었어. 별건 아니지만 마음에 들었으면 좋겠다!', '밤하늘 별이 정말 예쁘더라. 너희도 봤어?', '다음에 우리 동네 놀러 와! 맛있는 거 해 줄게.', '요즘 고대 유적 이야기가 돌던데… 조심해서 다녀!', '전시관에 새 전시품 들어왔다면서? 구경 갈게!', '모닥불 앞에서 구운 사과 먹어 봤어? 진짜 맛있어!', '오늘은 아무 일 없이 그냥 편지 쓰고 싶었어. 헤헤.'],
    FRIEND_GIFTS: ['plant', 'vase', 'teddy', 'lantern', 'guitar', 'telescope', 'campfire', 'tent', 'globe', 'fountain'],
  };

  // ---------- 지도 (우리집 · 마을 · 바닷가 · 숲) ----------
  // exits: 그 칸에 들어서면 다른 지도로 (sx, sy = 도착 위치)
  // props: 지도에 놓인 것. block = 못 지나감, kind = 상호작용, r = 상호작용 거리, light = 밤에 불빛
  C.MAPS = {
    home: {
      name: '우리집', icon: '🏡',
      exits: [
        { x: 21, y: 11, to: 'town', sx: 1.5, sy: 11.5, arrow: '➡' },
        { x: 12, y: 0, to: 'forest', sx: 12.5, sy: 12.5, arrow: '⬆' },
      ],
      props: [],
    },
    town: {
      name: '마을 광장', icon: '⛲',
      exits: [
        { x: 0, y: 11, to: 'home', sx: 20.5, sy: 11.5, arrow: '⬅' },
        { x: 11, y: 13, to: 'beach', sx: 11.5, sy: 1.5, arrow: '⬇' },
        { x: 21, y: 7, to: 'hill', sx: 1.5, sy: 7.5, arrow: '➡' },
      ],
      buildings: [
        { x0: 1, y0: 0, x1: 5, y1: 2, name: '카페 달콤', roof: '#d9776f', wall: '#fff3e6', icon: '☕' },
        { x0: 16, y0: 0, x1: 20, y1: 2, name: '시장', roof: '#5f9e6e', wall: '#fffbe8', icon: '🏪' },
      ],
      props: [
        { x: 10, y: 6, w: 2, h: 2, icon: '⛲', size: 64, block: true, kind: 'wish', r: 2.1 },
        { x: 3, y: 3, icon: '☕', size: 0, kind: 'cafe', r: 1.6 },
        { x: 18, y: 3, icon: '🏪', size: 0, kind: 'market', r: 1.6 },
        { x: 7, y: 3, icon: '📋', size: 30, block: true, kind: 'board' },
        { x: 15, y: 9, icon: '💒', size: 40, kind: 'photozone', r: 1.2 },
        { x: 1, y: 5, icon: '🌳', size: 44, block: true }, { x: 1, y: 8, icon: '🌳', size: 44, block: true },
        { x: 20, y: 5, icon: '🌳', size: 44, block: true }, { x: 20, y: 9, icon: '🌳', size: 44, block: true },
        { x: 5, y: 12, icon: '🌳', size: 44, block: true }, { x: 17, y: 12, icon: '🌳', size: 44, block: true },
        { x: 8, y: 9, icon: '🪑', size: 26 }, { x: 13, y: 9, icon: '🪑', size: 26 },
        { x: 5, y: 4, icon: '🏮', size: 24, light: 1 }, { x: 16, y: 4, icon: '🏮', size: 24, light: 1 },
        { x: 5, y: 10, icon: '🏮', size: 24, light: 1 }, { x: 16, y: 10, icon: '🏮', size: 24, light: 1 },
        { x: 8, y: 5, icon: '🌷', size: 20 }, { x: 13, y: 5, icon: '🌷', size: 20 }, { x: 8, y: 8, icon: '🌼', size: 20 },
        { x: 13, y: 8, icon: '🌼', size: 20 }, { x: 3, y: 9, icon: '🌻', size: 22 }, { x: 19, y: 7, icon: '🌻', size: 22 },
      ],
    },
    beach: {
      name: '바닷가', icon: '🏖️',
      exits: [{ x: 11, y: 0, to: 'town', sx: 11.5, sy: 12.5, arrow: '⬆' }],
      seaY: 10, // 이 줄부터 바다
      props: [
        { x: 2, y: 2, icon: '🌴', size: 50, block: true }, { x: 16, y: 1, icon: '🌴', size: 50, block: true },
        { x: 19, y: 3, icon: '🌴', size: 50, block: true }, { x: 4, y: 7, icon: '🌴', size: 46, block: true },
        { x: 7, y: 5, icon: '⛱️', size: 40 }, { x: 14, y: 6, icon: '🏰', size: 30, block: true },
        { x: 20, y: 8, icon: '🪨', size: 30, block: true }, { x: 9, y: 4, icon: '🏐', size: 18 },
        { x: 17, y: 7, icon: '🛟', size: 22 }, { x: 1, y: 6, icon: '🦩', size: 30 },
        { x: 12, y: 8, icon: '🪑', size: 28, kind: 'chill_sea' },
      ],
    },
    forest: {
      name: '숲', icon: '🌲',
      exits: [{ x: 12, y: 13, to: 'home', sx: 12.5, sy: 1.5, arrow: '⬇' }],
      props: [
        { x: 11, y: 5, icon: '🔥', size: 34, block: true, kind: 'campfire', r: 1.9, light: 1.3 },
        { x: 9, y: 5, icon: '🪵', size: 24, kind: 'chill_fire', r: 1.1 }, { x: 13, y: 5, icon: '🪵', size: 24, kind: 'chill_fire', r: 1.1 },
        { x: 6, y: 6, icon: '⛺', size: 50, block: true },
        { x: 16, y: 7, icon: '🍄', size: 18 }, { x: 4, y: 4, icon: '🌼', size: 18 }, { x: 15, y: 2, icon: '🌸', size: 18 },
      ],
      // 채집 자리 (3시간마다 다시 열림)
      forage: [
        { x: 3, y: 3, k: 'berry' }, { x: 8, y: 2, k: 'mushroom' }, { x: 17, y: 3, k: 'acorn' }, { x: 19, y: 9, k: 'herb' },
        { x: 6, y: 9, k: 'mushroom' }, { x: 15, y: 10, k: 'berry' }, { x: 4, y: 11, k: 'herb' }, { x: 18, y: 6, k: 'acorn' },
        { x: 9, y: 11, k: 'berry' }, { x: 14, y: 4, k: 'herb' },
      ],
    },
  };
  // 꽃 언덕: 그네(둘이 같이), 망원경(별멍), 피크닉 돗자리, 꽃 따기
  C.MAPS.hill = {
    name: '꽃 언덕', icon: '🌸',
    exits: [{ x: 0, y: 7, to: 'town', sx: 20.5, sy: 7.5, arrow: '⬅' }],
    props: [
      { x: 10, y: 4, w: 2, h: 1, icon: '', size: 0, kind: 'swing', r: 1.9, swing: true },
      { x: 18, y: 2, icon: '🔭', size: 34, block: true, kind: 'scope', r: 1.6 },
      { x: 6, y: 9, w: 2, h: 1, icon: '', size: 0, kind: 'picnic', r: 1.8, mat: true },
      { x: 15, y: 10, icon: '🎐', size: 22 }, { x: 13, y: 2, icon: '🦋', size: 16 },
      { x: 3, y: 2, icon: '🌸', size: 52, block: true, tree: true }, { x: 7, y: 1, icon: '🌸', size: 46, block: true, tree: true },
      { x: 14, y: 5, icon: '🌸', size: 50, block: true, tree: true }, { x: 19, y: 8, icon: '🌸', size: 54, block: true, tree: true },
      { x: 2, y: 11, icon: '🌸', size: 48, block: true, tree: true }, { x: 11, y: 11, icon: '🌸', size: 46, block: true, tree: true },
      { x: 20, y: 12, icon: '🌳', size: 46, block: true, tree: true }, { x: 16, y: 12, icon: '🌷', size: 20 }, { x: 8, y: 6, icon: '🌷', size: 20 },
      { x: 4, y: 6, icon: '🪨', size: 26, block: true }, { x: 17, y: 6, icon: '🌻', size: 24 }, { x: 9, y: 12, icon: '🌻', size: 24 },
      { x: 9, y: 4, icon: '🏮', size: 24, light: 1 }, { x: 12, y: 5, icon: '🏮', size: 24, light: 1 }, { x: 5, y: 8, icon: '🏮', size: 24, light: 1 },
      { x: 16, y: 2, icon: '🏮', size: 24, light: 0.8 }, { x: 2, y: 6, icon: '🏮', size: 24, light: 0.8 },
    ],
    // 꽃 자리 (3시간마다 다시 핌). 가끔 네잎클로버
    forage: [
      { x: 5, y: 4, k: 'daisy' }, { x: 12, y: 8, k: 'lavender' }, { x: 16, y: 3, k: 'daisy' }, { x: 9, y: 2, k: 'lavender' },
      { x: 3, y: 8, k: 'daisy' }, { x: 14, y: 11, k: 'daisy' }, { x: 18, y: 10, k: 'lavender' }, { x: 7, y: 12, k: 'daisy' },
    ],
  };
  // 숲 나무 (테두리 + 군데군데)
  (function () {
    const f = C.MAPS.forest, taken = new Set(f.forage.map(s => s.x + ',' + s.y).concat(f.props.map(p => p.x + ',' + p.y)));
    const open = (x, y) => (x === 12 && y >= 7) || (y >= 3 && y <= 8 && x >= 8 && x <= 14) || taken.has(x + ',' + y);
    for (let y = 0; y < 14; y++) for (let x = 0; x < 22; x++) {
      const edge = x === 0 || y === 0 || x === 21 || y === 13;
      const r = C_hash('tree' + x + ',' + y) % 100;
      if (open(x, y)) continue;
      if (edge || r < 11) f.props.push({ x, y, icon: r % 3 === 0 ? '🌳' : '🌲', size: 40 + (r % 4) * 4, block: true, tree: true });
    }
  })();
  function C_hash(s) {
    let h = 2166136261;
    for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); }
    return h >>> 0;
  }
  // 막힌 칸 미리 계산
  for (const id in C.MAPS) {
    const m = C.MAPS[id];
    m.block = new Set();
    for (const p of m.props) if (p.block) for (let dy = 0; dy < (p.h || 1); dy++) for (let dx = 0; dx < (p.w || 1); dx++) m.block.add((p.x + dx) + ',' + (p.y + dy));
    for (const b of m.buildings || []) for (let y = b.y0; y <= b.y1; y++) for (let x = b.x0; x <= b.x1; x++) m.block.add(x + ',' + y);
  }
  C.MAP_IDS = Object.keys(C.MAPS);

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
  C.isBlocked = function (x, y, map) {
    if (x < 0 || y < 0 || x >= C.COLS || y >= C.ROWS) return true;
    if (map && map !== 'home') {
      const m = C.MAPS[map];
      if (!m) return true;
      if (m.seaY && y >= m.seaY) return true;
      return m.block.has(x + ',' + y);
    }
    if (C.isWall(x, y) || C.isPond(x, y)) return true;
    if (x === C.TREE.x && y === C.TREE.y) return true;
    if (x === C.MAILBOX.x && y === C.MAILBOX.y) return true;
    if (x === C.DESK.x && y === C.DESK.y) return true;
    return false;
  };
  // 우리집 오솔길 (마을·숲으로 이어짐)
  C.isPath = function (x, y) {
    return (y === 10 && x >= 6 && x <= 18) || (x === 16 && y >= 7 && y <= 10) || (x === 6 && y === 9)
      || (y === 11 && x >= 18 && x <= 21) || (x === 12 && y <= 10);
  };
  // 연못 옆(낚시할 수 있는 곳)인지
  C.nearPond = (x, y) => C.POND.some(p => Math.hypot(p[0] + 0.5 - x, p[1] + 0.5 - y) < 1.25);
  // 그 지도에서 낚시할 수 있는 곳인지 → 'pond' / 'sea' / null
  C.waterAt = function (map, x, y) {
    if (!map || map === 'home') return C.nearPond(x, y) ? 'pond' : null;
    const m = C.MAPS[map];
    if (m && m.seaY && y >= m.seaY - 1 + 0.15) return 'sea';
    return null;
  };
  // 찌를 던질 곳
  C.waterSpot = function (map, x, y) {
    if (!map || map === 'home') {
      let best = C.POND[0], bd = 99;
      for (const p of C.POND) { const d = Math.hypot(p[0] + 0.5 - x, p[1] + 0.5 - y); if (d < bd) { bd = d; best = p; } }
      return { x: best[0] + 0.5, y: best[1] + 0.5 };
    }
    return { x, y: C.MAPS[map].seaY + 1.2 };
  };
  C.exitAt = function (map, tx, ty) {
    const m = C.MAPS[map || 'home'];
    return m ? m.exits.find(e => e.x === tx && e.y === ty) || null : null;
  };
  // 오늘 바닷가에 떠밀려 온 조개 자리 (날마다 바뀜)
  C.shellSpots = function (dateKey) {
    const out = [];
    let h = C.hash('shell' + dateKey), guard = 0;
    while (out.length < 6 && guard++ < 200) {
      const x = 1 + (h % 20), y = 3 + (Math.floor(h / 20) % 6);
      h = C.hash(String(h));
      if (C.isBlocked(x, y, 'beach') || out.some(s => s.x === x && s.y === y) || (x === 11 && y < 3)) continue;
      out.push({ x, y });
    }
    return out;
  };
  C.forageSlot = t => Math.floor(t / C.FORAGE_SLOT);
  // 채집 자리 기록 열쇠 (숲은 예전 저장과 맞추려고 번호만)
  C.forageKey = (map, i) => map === 'forest' ? String(i) : `${map}:${i}`;

  // ---------- 업그레이드 ----------
  C.upLv = (state, k) => Math.min(((state && state.up) || {})[k] || 0, C.UPGRADES[k].prices.length);
  C.upVal = (state, k) => C.UPGRADES[k].val[C.upLv(state, k)];
  C.plotCount = state => C.upVal(state, 'field');
  C.wetMs = state => C.upVal(state, 'can') * HOUR;

  // ---------- 계절 ----------
  C.season = function (dateKey) {
    const m = Number(dateKey.slice(5, 7));
    return m === 12 || m <= 2 ? 'winter' : m <= 5 ? 'spring' : m <= 8 ? 'summer' : 'autumn';
  };
  C.isXmas = dateKey => dateKey.slice(5) === '12-24' || dateKey.slice(5) === '12-25';

  // ---------- 출석 ----------
  // 이어서 n일째 출석하면 받는 코인 (7일마다 선물)
  C.attendCoins = n => Math.min(10 + n * 3, 40);
  C.prevDay = function (dateKey) {
    const [y, m, d] = dateKey.split('-').map(Number);
    return C.dateKey(new Date(y, m - 1, d - 1).getTime());
  };

  // ---------- 커플 퀴즈: 나에 대해 답하고, 상대의 답을 맞혀요 ----------
  C.QUIZ = [
    ['제일 좋아하는 계절은?', ['봄', '여름', '가을', '겨울']],
    ['쉬는 날 제일 하고 싶은 건?', ['집에서 뒹굴', '맛집 탐방', '여행', '운동']],
    ['스트레스 받을 때 나는?', ['잠', '먹기', '수다', '혼자 있기']],
    ['제일 좋아하는 음식 종류는?', ['한식', '양식', '중식', '일식']],
    ['아침형? 저녁형?', ['완전 아침형', '조금 아침형', '조금 저녁형', '완전 올빼미']],
    ['데이트로 제일 좋은 곳은?', ['카페', '영화관', '공원 산책', '놀이공원']],
    ['더 좋아하는 동물은?', ['강아지', '고양이', '둘 다', '둘 다 무서워']],
    ['여행 가면 나는?', ['계획 꼼꼼히', '대충 정하고', '그때그때', '따라만 감']],
    ['제일 받고 싶은 선물은?', ['손편지', '꽃', '맛있는 거', '필요한 물건']],
    ['기분 좋을 때 나는?', ['노래 흥얼', '말이 많아짐', '애교 폭발', '티 안 남']],
    ['좋아하는 디저트는?', ['케이크', '아이스크림', '빵', '떡']],
    ['비 오는 날 하고 싶은 건?', ['부침개', '낮잠', '영화', '빗속 산책']],
    ['우리 집에서 제일 좋아하는 곳은?', ['침대', '소파', '식탁', '베란다']],
    ['커피는 어떻게?', ['아이스 아메리카노', '따뜻한 라떼', '달달한 거', '커피 안 마심']],
    ['싸웠을 때 나는?', ['바로 풀고 싶음', '시간이 필요함', '먹으면 풀림', '안아 주면 풀림']],
    ['가장 가고 싶은 여행지는?', ['제주도', '유럽', '동남아', '일본']],
    ['주말 아침 메뉴는?', ['밥', '빵', '브런치 카페', '굶고 점심']],
    ['나를 제일 설레게 하는 건?', ['깜짝 선물', '다정한 말', '스킨십', '챙겨 주기']],
    ['영화 장르는?', ['로맨스', '액션', '공포', '애니메이션']],
    ['요리할 때 나는?', ['요리사', '보조', '설거지 담당', '배달 담당']],
    ['노래방 가면?', ['발라드', '댄스', '트로트', '듣기만']],
    ['제일 좋아하는 시간은?', ['아침', '점심', '해 질 녘', '한밤중']],
    ['아플 때 받고 싶은 건?', ['죽', '약', '옆에 있어 주기', '혼자 푹 자기']],
    ['우리 첫인상은?', ['설렜다', '편했다', '별 느낌 없었다', '기억 안 남']],
    ['로또 되면 제일 먼저?', ['집', '여행', '저금', '부모님 선물']],
    ['잘 때 나는?', ['이불 꼭 덮음', '발 내놓음', '이리저리 굴러다님', '꼭 안고 잠']],
    ['군것질 하나만 고르면?', ['과자', '초콜릿', '젤리', '아이스크림']],
    ['기념일에 하고 싶은 건?', ['멋진 저녁', '여행', '집에서 조용히', '사진 찍기']],
    ['나의 숨은 매력은?', ['웃음', '배려', '엉뚱함', '성실함']],
    ['10년 뒤 우리는?', ['여전히 깨볶기', '아이와 북적', '세계 여행 중', '시골에서 여유']],
  ];
  C.QUIZ_N = 3;
  C.quizFor = function (dateKey) {
    const pool = C.QUIZ.map((_, i) => i), out = [];
    let h = C.hash('quiz' + dateKey);
    while (out.length < C.QUIZ_N) { out.push(pool.splice(h % pool.length, 1)[0]); h = C.hash(String(h)); }
    return out;
  };
  // 오늘 시장에서 두 배로 사 주는 것
  C.marketDeal = function (dateKey) {
    const list = Object.keys(C.SEEDS).concat(Object.keys(C.FORAGE), ['crucian', 'mackerel', 'squid', 'shrimp']);
    return list[C.hash('market' + dateKey) % list.length];
  };
  C.MARKET_MULT = 2;
  C.petLevel = function (fr) {
    let lv = 0;
    C.PET_LEVELS.forEach((n, i) => { if ((fr || 0) >= n) lv = i; });
    return lv;
  };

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
  // 🛍️ 오늘 떠돌이 상인이 있는 곳과 파는 물건
  C.merchantToday = function (dateKey) {
    let h = C.hash('merchant' + dateKey);
    const pool = C.MERCHANT_POOL.filter(k => C.ITEMS[k]), items = [];
    while (items.length < 3 && pool.length) { items.push(pool.splice(h % pool.length, 1)[0]); h = C.hash(String(h)); }
    const pls = C.PLACE_IDS.filter(p => !C.SPECIAL_PL.includes(p));
    return { pl: pls[C.hash('mpl' + dateKey) % pls.length], items: items.map(k => ({ k, price: Math.max(10, Math.round(C.ITEMS[k].price * 0.8)) })) };
  };
  // 🐾 주민의 오늘 부탁 (그 여행지에서 흔히 잡히는 것)
  C.lifeRequest = function (vid, dateKey) {
    const v = C.VILLAGERS.find(x => x.id === vid); if (!v || v.shop) return null;
    const pool = Object.entries(C.LIFE).filter(([k, it]) => (it.cat === 'fruit' ? v.pl === 'beach' ? k === 'r_coconut' : v.pl !== 'snow' && ['r_apple', 'r_peach', 'r_pear', 'r_orange'].includes(k) : (it.pl || []).includes(v.pl) && it.when === '*' && it.w >= 6 && k !== 'f_boot')).map(([k]) => k);
    return pool[C.hash('req' + vid + dateKey) % pool.length];
  };
  // 🗺️ 오늘의 보물 지도가 가리키는 곳 · 📦 오늘의 배달 부탁 (둘 다 같은 날엔 같아요)
  C.TREASURE_PL = ['valley', 'beach', 'field', 'snow', 'mount'];
  C.treasurePl = dateKey => C.TREASURE_PL[C.hash('trpl' + dateKey) % C.TREASURE_PL.length];
  C.delivOf = function (dateKey) {
    const vs = C.VILLAGERS.filter(v => !v.shop && !v.merchant); if (vs.length < 2) return null;
    const a = vs[C.hash('dvf' + dateKey) % vs.length], rest = vs.filter(v => v.pl !== a.pl), pool = rest.length ? rest : vs.filter(v => v !== a);
    const b = pool[C.hash('dvt' + dateKey) % pool.length];
    return { from: a.id, fromName: a.name, fromPl: a.pl, to: b.id, toName: b.name, toPl: b.pl };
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
      case 'lifedex': return Object.keys((state.walk && state.walk.dex) || {}).length;
      case 'friendmax': return Object.values((state.walk && state.walk.friend) || {}).reduce((a, b) => Math.max(a, b), 0);
      case 'ring': return (state.fishCaught || {}).ring || 0;
      case 'days': return state.days.length;
      case 'pets': return state.pets.length;
      case 'placed': return state.items.length;
      case 'lovelv': return C.loveLevel(state.love || 0) + 1;
      case 'bucket': return (state.bucket || []).filter(b => b.done).length;
      case 'seafish': return Object.entries(state.fishCaught || {}).reduce((a, [k, n]) => a + (C.FISH[k] && C.FISH[k].where === 'sea' ? n : 0), 0);
      case 'petmax': return (state.pets || []).reduce((a, p) => Math.max(a, C.petLevel(p.fr)), 0);
      case 'visited': return Object.keys(state.visited || {}).length;
      case 'best_stars': case 'best_cards': case 'best_hearts': case 'best_puzzle': case 'best_tower': case 'best_balloon': return Math.max(0, ...Object.values(((state.arcade || {}).best || {})[stat.slice(5)] || {}));
      case 'walkviews': return Object.keys((state.walk && state.walk.views) || {}).length;
      case 'uplv': return Object.keys(C.UPGRADES).reduce((a, k) => a + C.upLv(state, k), 0);
      default: return s[stat] || 0;
    }
  };
  // 창고 물건 이름·아이콘
  C.goodInfo = function (key) {
    return C.SEEDS[key] || C.FISH[key] || C.FORAGE[key] || C.TOOLS[key] || null;
  };
  // 집 아늑함: 놓인 물건 값 + 종류가 다양할수록. 단계마다 한 번 보상
  C.COZY = [
    { at: 50, name: '새 보금자리', reward: 30 }, { at: 120, name: '포근한 집', reward: 60 }, { at: 250, name: '아늑한 집', reward: 120 },
    { at: 450, name: '사랑스러운 집', reward: 200 }, { at: 800, name: '꿈의 집', reward: 400 }, { at: 1300, name: '우리만의 궁전', reward: 700 },
  ];
  // 🏡 3D 마당: 골짜기 우리집 왼쪽 (x -17~-5, z 42~57)
  C.YARD = { x0: -17, x1: -5, z0: 42, z1: 57 };
  C.inYard = (x, z) => x >= C.YARD.x0 && x <= C.YARD.x1 && z >= C.YARD.z0 && z <= C.YARD.z1;
  C.room3 = state => C.ROOM3[Math.max(0, Math.min(C.ROOM3.length - 1, ((state && state.room3) || {}).lv || 0))];
  // 넓힌 집에서만 생긴 칸인지 (2D 집 안 칸은 아님)
  C.room3Extra = function (state, x, y) {
    const r = C.room3(state);
    return Number.isInteger(x) && Number.isInteger(y) && x >= r.x0 && x <= r.x1 && y >= r.y0 && y <= 8 && !C.isInside(x, y);
  };
  C.cozy = function (state) {
    const items = (state.items || []).concat((state.room3 && state.room3.items) || []);
    const kinds = new Set(items.map(o => o.kind)).size;
    return Math.floor(items.reduce((a, o) => a + ((C.ITEMS[o.kind] || {}).price || 0), 0) / 10) + kinds * 3;
  };
  C.cozyLevel = function (score) { let lv = -1; C.COZY.forEach((c, i) => { if (score >= c.at) lv = i; }); return lv; };
  C.moodOf = name => C.MOODS.find(m => m.name === name) || null;

  if (typeof module !== 'undefined' && module.exports) module.exports = C;
  else root.C = C;
})(this);
