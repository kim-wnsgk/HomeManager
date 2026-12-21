// 우리집 — 🌳 힐링 산책 (3D, 1인칭)
// 마우스로 둘러보고 WASD로 걷는 조용한 골짜기. 호수·벚꽃·소나무·단풍·반딧불·별.
// 둘이 같이 들어오면 서로 보이고, 가까이 있으면 손잡고 걸어요.
// 외부 라이브러리 없이 WebGL 1로 직접 그림.
(() => {
'use strict';
const OH = () => window.OurHome;
const C = window.C;

// ---------- 수학 ----------
const M = {
  mul(a, b) { const o = new Float32Array(16); for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) { let s = 0; for (let k = 0; k < 4; k++) s += a[k * 4 + r] * b[c * 4 + k]; o[c * 4 + r] = s; } return o; },
  persp(fov, asp, n, f) { const t = 1 / Math.tan(fov / 2); return new Float32Array([t / asp, 0, 0, 0, 0, t, 0, 0, 0, 0, (f + n) / (n - f), -1, 0, 0, 2 * f * n / (n - f), 0]); },
  rotX(a) { const c = Math.cos(a), s = Math.sin(a); return new Float32Array([1, 0, 0, 0, 0, c, s, 0, 0, -s, c, 0, 0, 0, 0, 1]); },
  rotY(a) { const c = Math.cos(a), s = Math.sin(a); return new Float32Array([c, 0, -s, 0, 0, 1, 0, 0, s, 0, c, 0, 0, 0, 0, 1]); },
  rotZ(a) { const c = Math.cos(a), s = Math.sin(a); return new Float32Array([c, s, 0, 0, -s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]); },
  tr(x, y, z) { return new Float32Array([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, x, y, z, 1]); },
  sc(x, y, z) { return new Float32Array([x, 0, 0, 0, 0, y, 0, 0, 0, 0, z, 0, 0, 0, 0, 1]); },
  apply(m, x, y, z) { return [m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14], m[3] * x + m[7] * y + m[11] * z + m[15]]; },
};
const lerp = (a, b, k) => a + (b - a) * k;
const sstep = (a, b, x) => { const t = Math.max(0, Math.min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
function mulberry(seed) { return () => { seed |= 0; seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
const hex = h => { const n = parseInt(String(h || '#ff8fab').replace('#', ''), 16); return [(n >> 16 & 255) / 255, (n >> 8 & 255) / 255, (n & 255) / 255]; };

// ---------- 땅 모양 ----------
const PLACES = { valley: { name: '🌳 꽃 골짜기', ic: '🌳' }, beach: { name: '🌊 바닷가 마을', ic: '🌊' }, field: { name: '🌻 해바라기 들판', ic: '🌻' }, snow: { name: '❄️ 눈꽃 마을', ic: '❄️' }, mount: { name: '⛰️ 단풍 산골', ic: '⛰️' }, cave: { name: '⛏️ 옛 광산 동굴', ic: '⛏️' }, muse: { name: '🏛️ 작은 전시관', ic: '🏛️' }, dgn: { name: '🗝️ 고대 유적', ic: '🗝️' } };
const PLACE_KEYS = ['valley', 'beach', 'field', 'snow', 'mount'];
const CLOVER_IC = { valley: '🍀', beach: '🐚', field: '🌼', snow: '❄️', mount: '🍁', cave: '⛏️', muse: '🏛️', dgn: '🗝️' };
let PL = 'valley', SEA = 'spring';
// 🌸 계절: 골짜기·들판은 진짜 계절, 산골은 늘 가을, 눈마을은 겨울, 바닷가는 여름 (window.__season3d로 시험)
const seasonOf = pl => pl === 'cave' || pl === 'muse' || pl === 'dgn' ? 'cave' : window.__season3d || (pl === 'mount' ? 'autumn' : pl === 'snow' ? 'winter' : pl === 'beach' ? 'summer' : C.season ? C.season(OH().today()) : 'spring');
const MAIL3 = { x: -3.4, z: 55 }, SHOP3 = { x: -18, z: 40 }, MUSE3 = { x: 16, z: 30 };
const CAMP_T = { valley: 0.2, beach: -0.5, field: 1.9, snow: 2.3, mount: 0.9 };
let camp = null, mineDoor = null;   // 골짜기: 우체통 · 가구점 (가구점 문은 +z 쪽)
const LAKES = { valley: { x: 20, z: -15, r: 1 }, beach: { x: 20, z: -15, r: 1 }, field: { x: -24, z: -16, r: 0.8 }, snow: { x: 8, z: -18, r: 1.1 }, mount: { x: -18, z: 6, r: 0.75 }, cave: { x: 500, z: 500, r: 0.1 }, muse: { x: 500, z: 500, r: 0.1 }, dgn: { x: 500, z: 500, r: 0.1 } };
let LAKE = LAKES.valley;
const pathPt = t => PL === 'beach'
  ? [Math.cos(t) * 70, 18 + Math.sin(t) * 12 + Math.sin(3 * t) * 2]
  : PL === 'field' ? [Math.cos(t) * (60 + 8 * Math.sin(2 * t)), Math.sin(t) * (48 + 6 * Math.cos(3 * t))]
  : PL === 'snow' ? [Math.cos(t) * (50 + 5 * Math.sin(3 * t)), Math.sin(t) * (52 + 4 * Math.cos(2 * t))]
  : PL === 'cave' ? [Math.cos(t) * 13, Math.sin(t) * 11]
  : PL === 'muse' ? [Math.cos(t) * 6, -7 + Math.sin(t) * 8]
  : PL === 'dgn' ? [Math.cos(t) * 3, Math.sin(t) * 3]
  : PL === 'mount' ? [Math.cos(t) * (54 + 7 * Math.sin(2 * t)), Math.sin(t) * (47 + 5 * Math.cos(3 * t))]
  : [Math.cos(t) * (56 + 6 * Math.sin(3 * t)), Math.sin(t) * (50 + 5 * Math.cos(2 * t))];
let PATH = [];
const makePath = () => Array.from({ length: 240 }, (_, i) => pathPt(i / 240 * Math.PI * 2));
PATH = makePath();
const waterNear = (x, z) => PL === 'beach' ? z < 6 : lakeD(x, z) < 24;
function pathDist(x, z) { let m = 1e9; for (const p of PATH) { const d = (p[0] - x) ** 2 + (p[1] - z) ** 2; if (d < m) m = d; } return Math.sqrt(m); }
// 🌲 골짜기 서쪽으로 넓힌 땅: 소나무 숲길 · 개울과 나무다리 · 언덕 전망대 · 작은 연못
const XLOBE = a => sstep(2.65, 3.0, a) * (1 - sstep(4.55, 4.85, a));
const rimR = (x, z) => { if (PL !== 'valley') return 84; let a = Math.atan2(z, x); if (a < 0) a += Math.PI * 2; return 84 + 40 * XLOBE(a); };
const TRAIL3 = [[-51, -11.5], [-60, -19], [-71, -16], [-82, -22], [-92, -31], [-100, -37]];
const STREAM3 = [[-72, -96], [-80, -72], [-87, -52], [-86, -35], [-89, -18], [-99, -4], [-108, 5]];
const LOOK3 = { x: -106, z: -40 }, POND3 = { x: -112, z: 9, r: 5.5 };
let BRIDGE3 = null;
function segD(P, x, z) { let m = 1e9; for (let i = 0; i + 1 < P.length; i++) { const [ax, az] = P[i], [bx, bz] = P[i + 1], dx = bx - ax, dz = bz - az, t = Math.max(0, Math.min(1, ((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz))); m = Math.min(m, Math.hypot(x - ax - dx * t, z - az - dz * t)); } return m; }
const trailD = (x, z) => PL === 'valley' && x < -45 ? segD(TRAIL3, x, z) : 1e9;
const streamD = (x, z) => PL === 'valley' && x < -60 ? Math.min(segD(STREAM3, x, z), Math.max(0, Math.hypot(x - POND3.x, (z - POND3.z) * 1.2) - POND3.r + 1.4)) : 1e9;
function onBridge(x, z) { const b = BRIDGE3; if (!b || PL !== 'valley') return null; const px = x - b.x, pz = z - b.z, al = px * b.ux + pz * b.uz, sd = Math.abs(-px * b.uz + pz * b.ux); return Math.abs(al) < b.len / 2 + 0.3 && sd < 1.15 ? b.y + 0.32 * Math.cos(al / b.len * Math.PI) : null; }
const lakeD = (x, z) => Math.hypot((x - LAKE.x) / 1.2, z - LAKE.z) / LAKE.r;
function height(x, z) {
  if (PL === 'muse' || PL === 'dgn') return 1.0;
  if (PL === 'cave') { const r = Math.hypot(x / 1.15, z), wob = 2.5 * Math.sin(Math.atan2(z, x) * 7 + 1) + 1.5 * Math.sin(Math.atan2(z, x) * 13); return 1.0 + 0.15 * Math.sin(x * 0.7) * Math.cos(z * 0.6) + Math.max(0, r - 24 - wob) ** 2 * 0.6; }
  if (PL === 'beach') {
    const dunes = (0.5 * Math.sin(x * 0.09) * Math.cos(z * 0.13) + 0.3 * Math.sin(x * 0.04 + z * 0.06)) * sstep(12, 32, z);
    let h = z >= 0 ? 0.6 + z * 0.045 + dunes : Math.max(-6, 0.6 + z * 0.13);
    if (z > -8) h += Math.max(0, z - 48) ** 2 * 0.012 + Math.max(0, Math.abs(x) - 84) ** 2 * 0.012;
    return h;
  }
  const sh = PL === 'field' ? 37 : PL === 'snow' ? -53 : PL === 'mount' ? 21 : 0, amp = PL === 'field' ? 0.55 : PL === 'snow' ? 1.35 : PL === 'mount' ? 1.9 : 1, X = x + sh, Z = z - sh * 0.5;
  const base = amp * (2.2 * Math.sin(X * 0.045) * Math.cos(Z * 0.04) + 1.2 * Math.sin(X * 0.11 + 1.3) * Math.sin(Z * 0.09 + 0.4) + 0.5 * Math.sin((X + Z) * 0.21));
  let h = Math.max(1.6 + 0.6 * base, 0.45);
  const k = 1 - sstep(8, 21, lakeD(x, z));
  h = h * (1 - k) - 2.4 * k;
  const r = Math.hypot(x, z);
  if (PL === 'valley' && x < -40) {
    const lk = Math.hypot(x - LOOK3.x, z - LOOK3.z); h += 6.2 * (1 - sstep(3.2, 16, lk));
    const sd = streamD(x, z); if (sd < 4.2) h = lerp(h, -0.7, 1 - sstep(1.3, 4.2, sd));
  }
  h += Math.max(0, r - rimR(x, z)) ** 2 * (PL === 'snow' ? 0.012 : PL === 'mount' ? 0.03 : 0.006);
  if (PL === 'mount') h += Math.max(0, r - 60) ** 1.5 * 0.05 * (1 + 0.6 * Math.sin(Math.atan2(z, x) * 5));   // 둘레가 산
  return h;
}

// ---------- 지오메트리 ----------
class Geo {
  constructor() { this.p = []; this.n = []; this.c = []; this.e = []; }
  tri(a, b, c, col, sway = 0, emit = 0) {
    const ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
    let nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; const l = Math.hypot(nx, ny, nz) || 1; nx /= l; ny /= l; nz /= l;
    for (const v of [a, b, c]) { this.p.push(v[0], v[1], v[2]); this.n.push(nx, ny, nz); this.c.push(col[0], col[1], col[2]); this.e.push(sway, emit); }
  }
  quad(a, b, c, d, col, sw, em) { this.tri(a, b, c, col, sw, em); this.tri(a, c, d, col, sw, em); }
  box(cx, cy, cz, sx, sy, sz, col, ry = 0, sw = 0, em = 0) {
    const cs = Math.cos(ry), sn = Math.sin(ry);
    const P = (x, y, z) => [cx + x * cs + z * sn, cy + y, cz - x * sn + z * cs];
    const x = sx / 2, y = sy / 2, z = sz / 2;
    const v = [P(-x, -y, -z), P(x, -y, -z), P(x, y, -z), P(-x, y, -z), P(-x, -y, z), P(x, -y, z), P(x, y, z), P(-x, y, z)];
    const f = [[4, 5, 6, 7], [1, 0, 3, 2], [5, 1, 2, 6], [0, 4, 7, 3], [7, 6, 2, 3], [0, 1, 5, 4]];
    for (const q of f) this.quad(v[q[0]], v[q[1]], v[q[2]], v[q[3]], col, sw, em);
  }
  cone(cx, cy, cz, r, h, seg, col, sw = 0, r2 = 0) {
    for (let i = 0; i < seg; i++) {
      const a0 = i / seg * Math.PI * 2, a1 = (i + 1) / seg * Math.PI * 2;
      const b0 = [cx + Math.cos(a0) * r, cy, cz + Math.sin(a0) * r], b1 = [cx + Math.cos(a1) * r, cy, cz + Math.sin(a1) * r];
      if (r2 > 0) { const t0 = [cx + Math.cos(a0) * r2, cy + h, cz + Math.sin(a0) * r2], t1 = [cx + Math.cos(a1) * r2, cy + h, cz + Math.sin(a1) * r2]; this.quad(b1, b0, t0, t1, col, 0, 0); }
      else this.tri(b1, b0, [cx, cy + h, cz], col, sw);
    }
  }
  // 매끈한 공 (캐릭터용): sq = 세로 비율
  sphere(cx, cy, cz, r, col, sq = 1, seg = 14, sx = 1) {
    const P = (i, j) => { const th = i / seg * Math.PI, ph = j / seg * Math.PI * 2; return [Math.sin(th) * Math.cos(ph), Math.cos(th), Math.sin(th) * Math.sin(ph)]; };
    for (let i = 0; i < seg; i++) for (let j = 0; j < seg; j++) {
      const q = [P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)];
      const V = u => [cx + u[0] * r * sx, cy + u[1] * r * sq, cz + u[2] * r];
      const L = this.n.length;
      this.tri(V(q[0]), V(q[2]), V(q[1]), col); this.tri(V(q[0]), V(q[3]), V(q[2]), col);
      [q[0], q[2], q[1], q[0], q[3], q[2]].forEach((u, k) => { const nx = u[0] / sx, ny = u[1] / sq, nz = u[2], m = Math.hypot(nx, ny, nz) || 1; this.n[L + k * 3] = nx / m; this.n[L + k * 3 + 1] = ny / m; this.n[L + k * 3 + 2] = nz / m; });
    }
  }
  blob(cx, cy, cz, r, col, rnd, sq = 1, sw = 0, em = 0) {
    // 정팔면체를 한 번 쪼개서 울퉁불퉁하게
    const V = [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]];
    const F = [[0, 2, 4], [4, 2, 1], [1, 2, 5], [5, 2, 0], [4, 3, 0], [1, 3, 4], [5, 3, 1], [0, 3, 5]];
    const jit = new Map();
    const pt = v => { const n = Math.hypot(...v); const key = v.map(a => (a / n).toFixed(3)).join(); if (!jit.has(key)) jit.set(key, 0.85 + rnd() * 0.3); const j = jit.get(key); return [cx + v[0] / n * r * j, cy + v[1] / n * r * j * sq, cz + v[2] / n * r * j]; };
    for (const f of F) {
      const a = V[f[0]], b = V[f[1]], c = V[f[2]];
      const ab = a.map((x, i) => (x + b[i]) / 2), bc = b.map((x, i) => (x + c[i]) / 2), ca = c.map((x, i) => (x + a[i]) / 2);
      for (const t of [[a, ab, ca], [ab, b, bc], [ca, bc, c], [ab, bc, ca]]) {
        const k = 0.9 + rnd() * 0.2;
        this.tri(pt(t[0]), pt(t[1]), pt(t[2]), col.map(x => Math.min(1, x * k)), sw, em);
        // 둥근 법선을 섞어서 부드럽게 (조금은 각진 느낌 남김)
        const L = this.n.length - 9;
        for (let v = 0; v < 3; v++) { const px = this.p[L + v * 3] - cx, py = (this.p[L + v * 3 + 1] - cy) / (sq * sq || 1), pz = this.p[L + v * 3 + 2] - cz, l = Math.hypot(px, py, pz) || 1;
          let nx = this.n[L + v * 3] * 0.35 + px / l * 0.65, ny = this.n[L + v * 3 + 1] * 0.35 + py / l * 0.65, nz = this.n[L + v * 3 + 2] * 0.35 + pz / l * 0.65; const m = Math.hypot(nx, ny, nz) || 1;
          this.n[L + v * 3] = nx / m; this.n[L + v * 3 + 1] = ny / m; this.n[L + v * 3 + 2] = nz / m; }
      }
    }
  }
}

// ---------- 셰이더 ----------
const VS_LIT = `
attribute vec3 aP; attribute vec3 aN; attribute vec3 aC; attribute vec2 aE;
uniform mat4 uPV; uniform mat4 uM; uniform float uT; uniform vec3 uTint;
varying vec3 vC; varying vec3 vN; varying vec3 vW; varying float vEm; varying float vSw;
uniform mat4 uLV; varying vec4 vL;
void main(){
  vec4 w = uM * vec4(aP,1.0);
  float s = aE.x; w.x += s * sin(uT*1.3 + w.x*0.35 + w.z*0.2) * 0.12; w.z += s * cos(uT*1.1 + w.z*0.3) * 0.08;
  vW = w.xyz; vN = mat3(uM) * aN; vC = aC * uTint; vEm = aE.y; vSw = aE.x; vL = uLV * w;
  gl_Position = uPV * w;
}`;
const FS_LIT = `
precision highp float;
varying vec3 vC; varying vec3 vN; varying vec3 vW; varying float vEm; varying float vSw;
uniform vec3 uSun; uniform vec3 uSunC; uniform vec3 uSky; uniform vec3 uGnd; uniform vec3 uFog; uniform vec3 uCam; uniform float uFogD; uniform float uEmit;
uniform vec4 uLamp[8]; uniform float uLampK; uniform float uAlpha;
uniform sampler2D uShadow; uniform float uShOn; uniform float uShTx; varying vec4 vL;
float shadowAt(float nd){
  vec3 p = vL.xyz / vL.w * 0.5 + 0.5;
  if (p.x < 0.0 || p.x > 1.0 || p.y < 0.0 || p.y > 1.0 || p.z > 1.0) return 1.0;
  float b = 0.0012 + 0.004 * (1.0 - clamp(abs(nd), 0.0, 1.0)), s = 0.0;
  for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) {
    vec4 e = texture2D(uShadow, p.xy + vec2(float(i), float(j)) * uShTx * 1.2);
    float dz = dot(e, vec4(1.0, 1.0/255.0, 1.0/65025.0, 1.0/16581375.0));
    s += p.z - b > dz ? 0.0 : 1.0;
  }
  float edge = smoothstep(0.0, 0.1, min(min(p.x, 1.0 - p.x), min(p.y, 1.0 - p.y)));
  return mix(1.0, s / 9.0, edge);
}
float hs(vec3 p){ return fract(sin(dot(p, vec3(127.1,311.7,74.7))) * 43758.5453); }
float vn(vec3 p){ vec3 i = floor(p), f = fract(p); f = f*f*(3.0-2.0*f);
  return mix(mix(mix(hs(i), hs(i+vec3(1,0,0)), f.x), mix(hs(i+vec3(0,1,0)), hs(i+vec3(1,1,0)), f.x), f.y),
             mix(mix(hs(i+vec3(0,0,1)), hs(i+vec3(1,0,1)), f.x), mix(hs(i+vec3(0,1,1)), hs(i+vec3(1,1,1)), f.x), f.y), f.z); }
void main(){
  vec3 n = normalize(vN);
  vec3 V = normalize(uCam - vW);
  if (dot(n, V) < 0.0) n = -n;                       // 양면: 보이는 쪽으로
  float d = length(vW - uCam);
  // 재질 결: 가까울수록 잔결이 보이는 얼룩 (흙·풀·나무·돌 느낌)
  float det = 1.0 - smoothstep(20.0, 70.0, d);
  float tex = 0.93 + 0.12 * vn(vW * 0.9) + det * (0.07 * vn(vW * 4.3) - 0.035 + 0.04 * (vn(vW * 13.0) - 0.5));
  vec3 base = vC * tex;
  float nd = dot(n, uSun);
  float sh = uShOn > 0.01 ? mix(1.0, shadowAt(nd), uShOn) : 1.0;
  float wrap = max(nd * 0.6 + 0.4, 0.0) * mix(0.42, 1.0, sh);               // 부드러운 감싸는 빛
  float ao = mix(0.72, 1.0, smoothstep(-0.6, 0.6, n.y));   // 아래쪽 면은 살짝 어둡게
  vec3 amb = mix(uGnd, uSky, n.y * 0.5 + 0.5) * ao;
  vec3 col = base * (amb * 0.95 + uSunC * wrap * wrap * 0.98);
  col += base * uSunC * 0.22 * max(-n.y, 0.0) * step(0.5, vSw);
  vec3 H = normalize(uSun + V);
  col += uSunC * pow(max(dot(n, H), 0.0), 40.0) * 0.16 * step(0.0, nd) * (0.5 + tex * 0.5) * sh;   // 은은한 반짝임
  col += uSky * pow(1.0 - max(dot(n, V), 0.0), 3.0) * 0.22;                                  // 가장자리 빛
  // 등불 · 조명 (밤에 둘레가 따뜻하게)
  if (uLampK > 0.01) for (int i = 0; i < 8; i++) {
    vec3 L = uLamp[i].xyz - vW; float d2 = dot(L, L);
    col += base * vec3(1.0, 0.7, 0.38) * uLamp[i].w * uLampK * (max(dot(n, normalize(L)), 0.0) * 0.8 + 0.2) * 3.2 / (1.0 + d2 * 0.35 + d2 * d2 * 0.004);
  }
  col += vC * vEm * uEmit * 1.6 + vec3(1.0,0.8,0.45) * vEm * uEmit * 0.5;
  // 색감: 살짝 선명하게
  float lum = dot(col, vec3(0.299, 0.587, 0.114));
  col = mix(vec3(lum), col, 1.05);
  float f = 1.0 - exp(-pow(d * uFogD, 2.0));
  vec3 fogC = uFog + uSunC * pow(max(dot(-V, uSun), 0.0), 7.0) * 0.28;
  gl_FragColor = vec4(mix(col, fogC, clamp(f,0.0,1.0)), uAlpha);
}`;
const VS_SKY = `attribute vec2 aP; varying vec2 vP; void main(){ vP = aP; gl_Position = vec4(aP, 0.9999, 1.0); }`;
const FS_SKY = `
precision highp float;
varying vec2 vP;
uniform float uYaw; uniform float uPitch; uniform float uTan; uniform float uAsp; uniform float uT; uniform float uShift;
uniform vec3 uTop; uniform vec3 uHor; uniform vec3 uSun; uniform vec3 uDisc; uniform float uStars; uniform vec3 uFog; uniform vec3 uGndM; uniform float uBow;
float h(vec3 p){ return fract(sin(dot(p, vec3(12.9898,78.233,45.164))) * 43758.5453); }
float h2(vec2 p){ return fract(sin(dot(p, vec2(127.1,311.7))) * 43758.5453); }
float n2(vec2 p){ vec2 i = floor(p), f = fract(p); f = f*f*(3.0-2.0*f); return mix(mix(h2(i), h2(i+vec2(1.0,0.0)), f.x), mix(h2(i+vec2(0.0,1.0)), h2(i+vec2(1.0,1.0)), f.x), f.y); }
void main(){
  vec3 d = normalize(vec3((vP.x + uShift)*uTan*uAsp, vP.y*uTan, -1.0));
  float c = cos(uPitch), s = sin(uPitch);
  d = vec3(d.x, d.y*c - d.z*s, d.y*s + d.z*c);
  c = cos(uYaw); s = sin(uYaw);
  d = vec3(d.x*c + d.z*s, d.y, -d.x*s + d.z*c);
  float up = max(d.y, 0.0);
  vec3 col = mix(uHor, uTop, pow(up, 0.85));
  col = mix(uFog, col, smoothstep(-0.02, 0.18, d.y));
  float az = atan(d.z, d.x);
  float mh = 0.035 + 0.03*sin(az*3.0+0.7) + 0.018*sin(az*7.0+2.1) + 0.008*sin(az*19.0);
  float mh2 = 0.02 + 0.018*sin(az*5.0+4.0) + 0.01*sin(az*13.0+1.0);
  if (d.y < mh) col = mix(col, mix(uFog, uTop, 0.35) * 0.9, 0.75);
  if (d.y < mh2) col = mix(col, mix(uFog, uGndM, 0.5), 0.7);
  // ☁️ 뭉게구름 (천천히 흘러가요)
  if (d.y > 0.0) {
    vec2 cp = d.xz / (d.y + 0.06) * 0.9 + vec2(uT * 0.01, uT * 0.004);
    float cn = 0.0, am = 0.55; vec2 q = cp;
    for (int i = 0; i < 4; i++) { cn += am * n2(q); q = q * 2.07 + vec2(3.1, 1.7); am *= 0.5; }
    float cs = 0.0; am = 0.55; q = cp + normalize(uSun.xz + vec2(0.001)) * 0.35;
    for (int i = 0; i < 3; i++) { cs += am * n2(q); q = q * 2.07 + vec2(3.1, 1.7); am *= 0.5; }
    float br = dot(uTop, vec3(0.333));
    float cov = smoothstep(0.52, 0.8, cn) * smoothstep(0.0, 0.12, d.y) * smoothstep(0.08, 0.3, br + uStars * 0.3);
    float lit = clamp(0.62 + (cn - cs) * 2.2, 0.45, 1.08);
    vec3 cc = mix(uHor, vec3(1.0), 0.55) * (0.55 + br * 0.6) * lit + uDisc * 0.35 * pow(max(dot(d, uSun), 0.0), 5.0) + uDisc * 0.25 * smoothstep(0.75, 0.0, cov) * pow(max(dot(d, uSun), 0.0), 3.0);
    col = mix(col, cc, cov * (0.85 - uStars * 0.45));
  }
  if (uBow > 0.0 && d.y > -0.02) {
    vec3 bc = normalize(vec3(-uSun.x, -0.12, -uSun.z));
    float bt = (acos(clamp(dot(d, bc), -1.0, 1.0)) - 0.68) / 0.06;
    if (bt > 0.0 && bt < 1.0) { vec3 rb = clamp(abs(mod((1.0 - bt) * 0.78 * 6.0 + vec3(0.0, 4.0, 2.0), 6.0) - 3.0) - 1.0, 0.0, 1.0); col += rb * uBow * sin(bt * 3.14159) * 0.32 * smoothstep(-0.02, 0.2, d.y); }
  }
  float sd = dot(d, uSun);
  col += uDisc * pow(max(sd, 0.0), 8.0) * 0.12;
  col += uDisc * (smoothstep(0.9985, 0.9993, sd) * 1.2 + pow(max(sd,0.0), 60.0) * 0.35);
  if (uStars > 0.0 && d.y > 0.02) {
    vec3 g = floor(d * 260.0);
    float r = h(g);
    if (r > 0.996) col += vec3(1.0,0.96,0.9) * uStars * (0.55 + 0.45*sin(uT*2.0 + r*900.0)) * smoothstep(0.02,0.2,d.y);
    float band = exp(-pow(dot(d, normalize(vec3(0.6,0.5,-0.62)))*3.2, 2.0));
    col += vec3(0.35,0.32,0.55) * band * uStars * 0.22 * (0.6 + 0.4*h(floor(d*90.0)));
  }
  gl_FragColor = vec4(col, 1.0);
}`;
const VS_WATER = `
attribute vec2 aP; uniform mat4 uPV; uniform float uT; uniform vec4 uRip[4];
varying vec3 vW; varying float vR;
void main(){
  vec3 w = vec3(aP.x, 0.0, aP.y);
  w.y = sin(w.x*0.6 + uT*1.2)*0.05 + cos(w.z*0.5 + uT*0.9)*0.05;
  float rr = 0.0;
  for (int i=0;i<4;i++){ float age = uT - uRip[i].z; if (age > 0.0 && age < 3.0){ float dd = distance(w.xz, uRip[i].xy); rr += sin((dd - age*2.5)*5.0) * exp(-abs(dd-age*2.5)*2.0) * (1.0-age/3.0); } }
  w.y += rr*0.06; vR = rr; vW = w;
  gl_Position = uPV * vec4(w,1.0);
}`;
const FS_WATER = `
precision highp float;
varying vec3 vW; varying float vR;
uniform vec3 uCam; uniform vec3 uSun; uniform vec3 uDisc; uniform vec3 uTop; uniform vec3 uHor; uniform vec3 uFog; uniform float uFogD; uniform float uT; uniform float uEmit;
float wh(vec2 p){ return fract(sin(dot(p, vec2(127.1,311.7))) * 43758.5453); }
float wn(vec2 p){ vec2 i = floor(p), f = fract(p); f = f*f*(3.0-2.0*f); return mix(mix(wh(i), wh(i+vec2(1.0,0.0)), f.x), mix(wh(i+vec2(0.0,1.0)), wh(i+vec2(1.0,1.0)), f.x), f.y); }
void main(){
  vec3 v = normalize(uCam - vW);
  vec3 n = normalize(vec3(sin(vW.x*1.7+uT*1.5)*0.05 + sin(vW.x*4.1 - vW.z*3.3 + uT*2.6)*0.025 + sin(vW.z*9.0 + vW.x*2.0 + uT*3.7)*0.012 + vR*0.3,
                          1.0, cos(vW.z*1.9+uT*1.3)*0.05 + cos(vW.z*4.7 + vW.x*2.9 - uT*2.2)*0.025 + cos(vW.x*8.3 - uT*3.1)*0.012));
  float fr = 0.04 + 0.96 * pow(1.0 - max(dot(v, n), 0.0), 4.0);
  vec3 deep = mix(vec3(0.04,0.2,0.27), uTop*0.55, 0.3);
  vec3 r = reflect(-v, n);
  vec3 sky = mix(uHor, uTop, smoothstep(0.0, 0.5, r.y));
  { vec2 cp = r.xz / (max(r.y, 0.02) + 0.06) * 0.9 + vec2(uT * 0.01, uT * 0.004); float cn = 0.55 * wn(cp) + 0.28 * wn(cp * 2.07 + vec2(3.1, 1.7)) + 0.14 * wn(cp * 4.3 + vec2(1.0, 5.0));
    float br = dot(uTop, vec3(0.333)); sky = mix(sky, mix(uHor, vec3(1.0), 0.55) * (0.55 + br * 0.6), smoothstep(0.5, 0.8, cn) * 0.75 * smoothstep(0.08, 0.3, br)); }
  vec3 col = mix(deep, sky, clamp(0.18 + fr * 0.85, 0.0, 1.0));
  col += vec3(0.05, 0.12, 0.1) * (0.5 + 0.5 * sin(vW.x * 0.3 + vW.z * 0.2 + uT * 0.4)) * (1.0 - fr);
  col += uDisc * pow(max(dot(r, uSun), 0.0), 220.0) * 2.4 + uDisc * pow(max(dot(r, uSun), 0.0), 18.0) * 0.12;
  col += vec3(1.0,0.85,0.5) * uEmit * 0.05 * (0.5+0.5*sin(vW.x*3.0+uT));
  float d = length(vW - uCam);
  float f = 1.0 - exp(-pow(d * uFogD, 2.0));
  gl_FragColor = vec4(mix(col, uFog, clamp(f,0.0,1.0)), 0.86);
}`;
const VS_PT = `
attribute vec3 aP; attribute vec4 aC; attribute float aS;
uniform mat4 uPV; uniform float uScale; varying vec4 vC;
void main(){ vec4 p = uPV * vec4(aP,1.0); gl_Position = p; gl_PointSize = clamp(aS * uScale / max(p.w, 0.5), 1.0, 64.0); vC = aC; }`;
const FS_PT = `
precision highp float; varying vec4 vC;
void main(){ vec2 d = gl_PointCoord - 0.5; float r = length(d); float a = smoothstep(0.5, 0.0, r); gl_FragColor = vec4(vC.rgb, vC.a * a); }`;

// ---------- 시간대 ----------
const MOODS = {
  day: { name: '☀️ 낮', sun: [0.4, 0.8, 0.3], sunC: [0.95, 0.9, 0.8], sky: [0.55, 0.62, 0.72], gnd: [0.33, 0.31, 0.27], fog: [0.78, 0.87, 0.95], top: [0.36, 0.6, 0.92], hor: [0.84, 0.91, 0.97], disc: [1, 0.95, 0.8], stars: 0, emit: 0.1, fogD: 0.0105 },
  sunset: { name: '🌇 노을', sun: [-0.85, 0.16, -0.3], sunC: [1.0, 0.6, 0.38], sky: [0.5, 0.42, 0.56], gnd: [0.3, 0.22, 0.22], fog: [0.95, 0.68, 0.6], top: [0.32, 0.32, 0.6], hor: [1.0, 0.64, 0.48], disc: [1, 0.7, 0.45], stars: 0.15, emit: 0.55, fogD: 0.012 },
  night: { name: '🌙 밤', sun: [0.3, 0.55, -0.6], sunC: [0.32, 0.4, 0.62], sky: [0.16, 0.2, 0.34], gnd: [0.06, 0.07, 0.1], fog: [0.07, 0.09, 0.17], top: [0.02, 0.03, 0.1], hor: [0.1, 0.13, 0.27], disc: [0.85, 0.88, 1], stars: 1, emit: 1, fogD: 0.0135 },
};
const MOOD_KEYS = ['day', 'sunset', 'night'];
const CAVE_MOOD = { name: '⛏️ 동굴', sun: [0.2, 0.9, 0.3], sunC: [0.12, 0.1, 0.1], sky: [0.2, 0.17, 0.16], gnd: [0.1, 0.08, 0.08], fog: [0.06, 0.05, 0.05], top: [0.04, 0.03, 0.03], hor: [0.07, 0.06, 0.05], disc: [0, 0, 0], stars: 0, emit: 1, fogD: 0.028 };
// ☀️ 실제 시간에 따라 부드럽게 바뀌는 하루 (T를 누르면 그 시간대로 고정)
const DAY_KEYS = [[0, 'night'], [5, 'night'], [6.2, 'sunset'], [7.5, 'day'], [16.6, 'day'], [18, 'sunset'], [19.4, 'night'], [24, 'night']];
let moodManual = false;
function timeMood() {
  const d = new Date(), h = d.getHours() + d.getMinutes() / 60;
  let i = 0; while (i < DAY_KEYS.length - 2 && h >= DAY_KEYS[i + 1][0]) i++;
  const [h0, a] = DAY_KEYS[i], [h1, b] = DAY_KEYS[i + 1], k = sstep(0, 1, (h - h0) / Math.max(0.01, h1 - h0)), A = MOODS[a], B = MOODS[b], o = {};
  for (const key of Object.keys(A)) o[key] = Array.isArray(A[key]) ? A[key].map((v, j) => lerp(v, B[key][j], k)) : typeof A[key] === 'number' ? lerp(A[key], B[key], k) : A[key];
  if (h > 6 && h < 19.2) { const f = (h - 6) / 13.2, an = f * Math.PI, sun = [Math.cos(an) * 0.85, 0.14 + Math.sin(an) * 0.8, -0.35], w = sstep(6, 7.5, h) * (1 - sstep(17.5, 19.2, h)); o.sun = o.sun.map((v, j) => lerp(v, sun[j], w)); }
  return o;
}
function moodNow() { const h = new Date().getHours(); return h >= 6 && h < 17 ? 'day' : h >= 17 && h < 19 ? 'sunset' : 'night'; }

// ---------- 전망 포인트 · 벤치 · 클로버 ----------
const VIEW_DEF = {
  valley: [{ t: Math.PI / 2 - 0.12, name: '우리집 앞 오솔길' }, { t: 2.55, name: '벚꽃 언덕' }, { t: 3.6, name: '소나무 숲길' },
    { t: 4.45, name: '단풍 쉼터' }, { t: 5.55, name: '호숫가 벤치' }, { t: 0.55, name: '별 보는 언덕' }],
  beach: [{ t: -Math.PI / 2 + 0.25, name: '파도 소리 벤치', id: 6 }, { t: 0.12, name: '등대가 보이는 끝', id: 7 }, { t: Math.PI / 2 - 0.35, name: '바닷가 마을 골목', id: 8 }],
  field: [{ t: 0.9, name: '해바라기 길', id: 9 }, { t: 2.6, name: '풍차 언덕', id: 10 }, { t: 3.95, name: '연못 쉼터', id: 11 }],
  snow: [{ t: 1.0, name: '눈꽃 오두막', id: 12 }, { t: 4.4, name: '얼음 호수', id: 13 }, { t: 5.8, name: '별빛 설원', id: 14 }],
  cave: [], muse: [], dgn: [],
  mount: [{ t: 2.9, name: '단풍 계곡 다리', id: 15 }, { t: 5.3, name: '김 나는 온천', id: 16 }, { t: 3.9, name: '옛 광산 입구', id: 17 }],
};
const makeViews = () => VIEW_DEF[PL].map((v, i) => { const p = pathPt(v.t); const q = pathPt(v.t + 0.02); const nx = -(q[1] - p[1]), nz = q[0] - p[0], l = Math.hypot(nx, nz); const sg = PL === 'beach' ? 1 : -1; return { id: v.id != null ? v.id : i, name: v.name, x: p[0] + sg * nx / l * 3.2, z: p[1] + sg * nz / l * 3.2 }; });
let VIEWS = makeViews();
const worlds = {};

// ---------- 상태 ----------
let gl, cv, hud, hc, open = false, built = false, raf = 0;
let P_LIT, P_SKY, P_WATER, P_PT;
let world, water, skyBuf, ptBuf, figs = {};
const me3 = { x: 0, z: 43, y: 3, yaw: 0, pitch: -0.05, bob: 0, sit: null, vx: 0, vz: 0, jy: 0, jv: 0, face: 0, ph: 0 };
const keys = new Set();
let mood = moodNow(), cur = JSON.parse(JSON.stringify(MOODS[mood]));
let rockList = [], pops = [], chop = null;
// 🎬 행동 애니메이션: pet 쓰다듬기 · shake 나무 흔들기 · dig 삽질 · water 물주기 · eat 먹기 · hold 잡은 것 들어 올리기 · roast 굽기 · plant 심기
let act3 = null, idleT = 0;
function doAct(k, dur, icon, tgt) { act3 = { k, t: 0, dur, icon }; if (tgt) me3.face = Math.atan2(-(tgt[0] - me3.x), -(tgt[1] - me3.z)); liveAt = 0; }
const myAc = () => bike && !act3 ? 'bike' : act3 ? act3.k : fishing ? (fishing.phase === 'bite' ? 'bite' : 'fish') : chop ? (chop.res === 'stone' ? 'chops' : 'chopw') : net ? 'net' : '';
let treeList = [], colliders = [], benches = [], lamps = [], clovers = [], cherryPts = [];
let flies = [], petals = [], ripples = [[0, 0, -99, 0], [0, 0, -99, 0], [0, 0, -99, 0], [0, 0, -99, 0]], ripI = 0;
let t0 = performance.now(), lastT = 0, liveAt = 0, msg = null, shotPending = null, hand = false, handAt = 0, mates = {};
let dragging = false, lastMX = 0, lastMY = 0, stepAcc = 0, auto = false, autoI = 0;
const wx = Array.from({ length: 500 }, () => ({ x: Math.random() * 40 - 20, y: Math.random() * 14, z: Math.random() * 40 - 20, s: Math.random() }));

function compile(vs, fs) {
  const mk = (type, src) => { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s)); return s; };
  const p = gl.createProgram(); gl.attachShader(p, mk(gl.VERTEX_SHADER, vs)); gl.attachShader(p, mk(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p));
  const u = {}, a = {};
  const nu = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); for (let i = 0; i < nu; i++) { const n = gl.getActiveUniform(p, i).name.replace('[0]', ''); u[n] = gl.getUniformLocation(p, n); }
  const na = gl.getProgramParameter(p, gl.ACTIVE_ATTRIBUTES); for (let i = 0; i < na; i++) { const n = gl.getActiveAttrib(p, i).name; a[n] = gl.getAttribLocation(p, n); }
  return { p, u, a };
}
function upload(g) {
  const mk = arr => { const b = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, b); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(arr), gl.STATIC_DRAW); return b; };
  return { p: mk(g.p), n: mk(g.n), c: mk(g.c), e: mk(g.e), count: g.p.length / 3 };
}

// 굵기가 줄어드는 가지 (a→b 아무 방향)
function frustum(g, a, b, r0, r1, col, seg = 6) {
  const ax = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], L = Math.hypot(...ax) || 1, d = ax.map(v => v / L);
  const t = Math.abs(d[1]) < 0.9 ? [0, 1, 0] : [1, 0, 0];
  let u = [d[1] * t[2] - d[2] * t[1], d[2] * t[0] - d[0] * t[2], d[0] * t[1] - d[1] * t[0]]; const ul = Math.hypot(...u); u = u.map(v => v / ul);
  const w = [d[1] * u[2] - d[2] * u[1], d[2] * u[0] - d[0] * u[2], d[0] * u[1] - d[1] * u[0]];
  const P = (c, r, k) => { const an = k / seg * Math.PI * 2, cs = Math.cos(an) * r, sn = Math.sin(an) * r; return [c[0] + u[0] * cs + w[0] * sn, c[1] + u[1] * cs + w[1] * sn, c[2] + u[2] * cs + w[2] * sn]; };
  for (let k = 0; k < seg; k++) g.quad(P(a, r0, k), P(a, r0, k + 1), P(b, r1, k + 1), P(b, r1, k), col.map(v => v * (0.92 + (k % 2) * 0.08)));
}
// ---------- 세상 만들기 ----------
function buildWorld() {
  const rnd = mulberry({ beach: 777, field: 4242, snow: 1225, mount: 1031 }[PL] || 20261210);
  SEA = seasonOf(PL);
  BRIDGE3 = null; rockList = []; treeList = []; colliders = []; benches = []; lamps = []; clovers = []; cherryPts = []; flies = []; me3.deck = null; camp = null;
  const g = new Geo();
  // 땅
  const N = PL === 'valley' ? 140 : 110, S = PL === 'valley' ? 280 : 210, step = S / N;
  const hs = [], cols = [];
  for (let j = 0; j <= N; j++) for (let i = 0; i <= N; i++) {
    const x = -S / 2 + i * step, z = -S / 2 + j * step, h = height(x, z);
    const pd = Math.min(pathDist(x, z), trailD(x, z) * 1.3), nz = 0.5 + 0.5 * Math.sin(x * 0.13 + Math.cos(z * 0.11) * 2);
    let c = [lerp(0.47, 0.36, nz), lerp(0.7, 0.58, nz), lerp(0.33, 0.27, nz)];
    const r = Math.hypot(x, z);
    { const R0 = rimR(x, z); if (r > R0) c = c.map((v, k) => lerp(v, [0.38, 0.55, 0.36][k], sstep(R0, R0 + 20, r))); }
    if (h < 0.75) c = c.map((v, k) => lerp(v, [0.84, 0.78, 0.6][k], sstep(0.75, 0.2, h)));
    if (h < -0.3) c = [0.55, 0.5, 0.38];
    if (PL === 'beach') {
      const sand = [0.94, 0.87, 0.68].map(v => v * (0.96 + nz * 0.06)), wet = [0.78, 0.7, 0.55];
      const gz = sstep(26, 36, z);
      c = c.map((v, k) => lerp(sand[k], v, gz));
      if (h < 0.55) c = c.map((v, k) => lerp(v, wet[k], sstep(0.55, 0.1, h)));
      if (h < -0.3) c = [0.6, 0.55, 0.42];
    }
    if (SEA === 'winter' && PL !== 'snow' && PL !== 'beach' && h > 0.5 && pd > 1.6) { const s = 0.9 + nz * 0.07; c = c.map((v, k) => lerp(v, [s, s + 0.02, s + 0.06][k], 0.86)); }
    if (SEA === 'autumn' && PL !== 'mount' && h > 0.75) c = c.map((v, k) => lerp(v, [0.68, 0.58, 0.3][k], 0.45 + 0.2 * nz));
    if (PL === 'muse' || PL === 'dgn') c = [0.2, 0.18, 0.17];
    if (PL === 'valley' && C.inYard(x, z) && SEA !== 'winter') c = c.map((v, k) => lerp(v, [0.46, 0.7, 0.34][k], 0.45));
    if (PL === 'cave') { const s = 0.85 + nz * 0.25; c = [0.36 * s, 0.32 * s, 0.29 * s]; if (h > 2) c = c.map(v => v * 0.8); }
    if (SEA === 'spring' && h > 0.75) c = c.map((v, k) => v * [1.03, 1.06, 0.98][k]);
    if (PL === 'mount') { c = c.map((v, k) => lerp(v, [0.62, 0.55, 0.3][k], 0.35 + 0.25 * nz)); if (h > 6) c = c.map((v, k) => lerp(v, [0.55, 0.52, 0.5][k], sstep(6, 12, h))); }
    if (PL === 'snow') { const s = 0.93 + nz * 0.05; c = h < -0.3 ? [0.62, 0.68, 0.74] : [s, s + 0.01, s + 0.05]; }
    if (PL === 'field') { const gold = sstep(0.55, 0.9, 0.5 + 0.5 * Math.sin(x * 0.06 + 1) * Math.cos(z * 0.05 - 0.5)); if (h > 0.75) c = c.map((v, k) => lerp(v * [1.08, 1.02, 0.9][k], [0.86, 0.74, 0.4][k], gold * 0.8)); }
    if (pd < 2.6) c = c.map((v, k) => lerp(v, (PL === 'beach' ? [0.72, 0.55, 0.4] : PL === 'snow' ? [0.7, 0.66, 0.63] : [0.8, 0.7, 0.53])[k], sstep(2.6, 1.4, pd)));
    hs.push(h); cols.push(c);
  }
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const id = (a, b) => (j + b) * (N + 1) + i + a;
    const V = (a, b) => [-S / 2 + (i + a) * step, hs[id(a, b)], -S / 2 + (j + b) * step];
    const c1 = cols[id(0, 0)].map((v, k) => (v + cols[id(1, 1)][k]) / 2);
    g.tri(V(0, 0), V(0, 1), V(1, 1), c1); g.tri(V(0, 0), V(1, 1), V(1, 0), cols[id(1, 0)].map((v, k) => (v + c1[k]) / 2));
  }
  // 🔥 모닥불 자리 (길에서 안쪽으로 4m)
  const camp0 = (() => { const t = CAMP_T[PL] || 0, p = pathPt(t), q = pathPt(t + 0.01), nx = -(q[1] - p[1]), nz = q[0] - p[0], l = Math.hypot(nx, nz) || 1, s = PL === 'beach' ? 1 : -1; return [p[0] + s * nx / l * 4.5, p[1] + s * nz / l * 4.5]; })();
  const free = (x, z, pad = 3) => pathDist(x, z) > pad && height(x, z) > 0.8 && Math.hypot(x, z) < rimR(x, z) + 2 && trailD(x, z) > pad * 0.8 && streamD(x, z) > 4.2 && Math.hypot(x - LOOK3.x, z - LOOK3.z) > (PL === 'valley' && x > LOOK3.x - 2 ? 15 : 7) && Math.hypot(x - 0, z - 56) > 10 && !(PL === 'valley' && x > 5 && x < 22 && z > 47 && z < 59) && !(PL === 'valley' && Math.hypot(x - SHOP3.x, z - SHOP3.z) < 8) && !(PL === 'valley' && Math.hypot(x - MUSE3.x, z - MUSE3.z) < 9) && !(camp0 && Math.hypot(x - camp0[0], z - camp0[1]) < 5) && !(PL === 'valley' && x > C.YARD.x0 - 2 && x < C.YARD.x1 + 2 && z > C.YARD.z0 - 2 && z < C.YARD.z1 + 2) && PL !== 'muse' && PL !== 'dgn';
  const biome = (x, z) => { let a = Math.atan2(z, x); if (a < 0) a += Math.PI * 2; return a > 1.7 && a < 3.1 ? 'cherry' : a >= 3.1 && a < 4.15 ? 'pine' : a >= 4.15 && a < 4.95 ? 'maple' : 'mix'; };
  // 나무
  let i3 = 0;
  const tree = (x, z, kind) => {
    const y = height(x, z) - 0.1, s = 0.8 + rnd() * 0.5;
    colliders.push([x, z, 0.55 * s]); treeList.push({ x, z, kind, y, s });
    { const sc = PL === 'snow' || (SEA === 'winter' && PL !== 'beach') ? [0.72, 0.76, 0.86] : SEA === 'autumn' ? [0.36, 0.33, 0.18] : [0.22, 0.36, 0.2], r0 = (kind === 'pine' || kind === 'snowpine' ? 1.9 : 1.7) * s; for (let q = 0; q < 10; q++) { const a0 = q / 10 * 6.283, a1 = (q + 1) / 10 * 6.283, p0 = [x + Math.cos(a0) * r0, 0, z + Math.sin(a0) * r0], p1 = [x + Math.cos(a1) * r0, 0, z + Math.sin(a1) * r0]; p0[1] = height(p0[0], p0[2]) + 0.04; p1[1] = height(p1[0], p1[2]) + 0.04; g.tri([x, y + 0.14, z], p1, p0, sc); } }
    if (kind === 'pine' && SEA === 'winter' && PL !== 'beach') kind = 'snowpine';
    if (kind === 'pine' || kind === 'snowpine') {
      const tall = 1 + rnd() * 0.35, TK = [0.36 + rnd() * 0.06, 0.25, 0.18];
      frustum(g, [x, y - 0.2, z], [x, y + 5.6 * s * tall, z], 0.3 * s, 0.05 * s, TK, 7);
      for (let k = 0; k < 4; k++) { const a = k * 1.7 + rnd(); frustum(g, [x, y + 0.05, z], [x + Math.cos(a) * 0.55 * s, y - 0.12, z + Math.sin(a) * 0.55 * s], 0.13 * s, 0.03 * s, TK, 4); }
      const gc = kind === 'snowpine' ? [0.12, 0.3, 0.24] : [0.13 + rnd() * 0.05, 0.33 + rnd() * 0.08, 0.21];
      const NT = 6;
      for (let k = 0; k < NT; k++) { const f = k / (NT - 1), ty = y + (1.0 + f * 3.9 * tall) * s, rr = (2.25 - f * 1.7) * s * (0.9 + rnd() * 0.2), ox = (rnd() - 0.5) * 0.18 * s, oz = (rnd() - 0.5) * 0.18 * s, sh = 0.82 + f * 0.3 + (rnd() - 0.5) * 0.08;
        g.cone(x + ox, ty - 0.35 * s, z + oz, rr, 1.5 * s * (1 - f * 0.25), 9, gc.map((v, i) => v * sh * (i === 1 ? 1 + (rnd() - 0.5) * 0.08 : 1)), 0.25);
        if (kind === 'snowpine') g.cone(x + ox, ty + 0.05 * s, z + oz, rr * 0.7, 1.05 * s * (1 - f * 0.25), 9, [0.95, 0.97, 1], 0.1); }
      return;
    }
    const TK = kind === 'cherry' ? [0.38, 0.27, 0.24] : [0.42 + rnd() * 0.05, 0.31, 0.22], lean = rnd() * 6.283, lx = Math.cos(lean) * 0.25 * s, lz = Math.sin(lean) * 0.25 * s;
    const top = [x + lx, y + 2.5 * s, z + lz], ends = [[top[0], y + 3.4 * s, top[2]]];
    frustum(g, [x, y - 0.2, z], [x + lx * 0.4, y + 1.4 * s, z + lz * 0.4], 0.34 * s, 0.25 * s, TK, 7); frustum(g, [x + lx * 0.4, y + 1.4 * s, z + lz * 0.4], top, 0.25 * s, 0.17 * s, TK, 7);
    for (let k = 0; k < 4; k++) { const a = k * 1.6 + rnd(); frustum(g, [x, y + 0.1, z], [x + Math.cos(a) * 0.6 * s, y - 0.1, z + Math.sin(a) * 0.6 * s], 0.16 * s, 0.04 * s, TK, 4); }
    for (let k = 0; k < 3; k++) { const a = lean + k * 2.1 + rnd() * 0.6, h0 = (1.6 + k * 0.35) * s, b0 = [x + lx * 0.5, y + h0, z + lz * 0.5], e = [b0[0] + Math.cos(a) * 1.3 * s, y + h0 + 1.25 * s, b0[2] + Math.sin(a) * 1.3 * s]; frustum(g, b0, e, 0.13 * s, 0.05 * s, TK, 5); ends.push(e); }
    const GREEN = [[0.4, 0.66, 0.32], [0.34, 0.58, 0.3], [0.48, 0.7, 0.36]], AUT = [[0.95, 0.7, 0.2], [0.92, 0.5, 0.18], [0.85, 0.32, 0.18]], SNOWY = [[0.93, 0.95, 0.99], [0.85, 0.88, 0.94], [0.97, 0.98, 1]];
    let pal = kind === 'cherry' ? [[1, 0.76, 0.84], [0.98, 0.68, 0.8], [1, 0.84, 0.9]] : kind === 'maple' ? [[0.95, 0.45, 0.2], [0.9, 0.3, 0.2], [0.98, 0.65, 0.25]] : GREEN;
    if (PL !== 'mount' && PL !== 'beach') {
      if (SEA === 'summer' && kind === 'cherry') pal = GREEN.map(c => c.map(v => v * 0.95));
      if ((SEA === 'spring' || SEA === 'summer') && kind === 'maple') pal = [[0.45, 0.68, 0.3], [0.38, 0.6, 0.28], [0.55, 0.72, 0.3]];
      if (SEA === 'spring' && kind === 'leaf') pal = [[0.55, 0.8, 0.4], [0.48, 0.75, 0.38], [1, 0.95, 0.85]];
      if (SEA === 'autumn' && kind !== 'maple') pal = kind === 'cherry' ? [[0.95, 0.5, 0.3], [0.85, 0.35, 0.25], [0.98, 0.7, 0.35]] : AUT;
      if (SEA === 'winter') pal = SNOWY;
    }
    for (let k = 0; k < ends.length; k++) {
      const e = ends[k], big = k === 0 ? 1.35 : 1.05;
      g.blob(e[0], e[1], e[2], big * (0.95 + rnd() * 0.3) * s, pal[k % 3].map(v => v * (0.94 + rnd() * 0.1)), rnd, 0.82, 1);
      for (let m = 0; m < 2; m++) { const a = rnd() * 6.283, d = big * 0.75 * s; g.blob(e[0] + Math.cos(a) * d, e[1] + (rnd() - 0.6) * 0.6 * s, e[2] + Math.sin(a) * d, big * (0.55 + rnd() * 0.25) * s, pal[(k + m + 1) % 3].map(v => v * (0.9 + rnd() * 0.12)), rnd, 0.8, 1); }
    }
    if ((kind === 'cherry' && SEA === 'spring') || ((kind === 'maple' || kind === 'leaf' || kind === 'cherry') && SEA === 'autumn' && i3++ % 2 === 0)) cherryPts.push([x, y + 3 * s, z]);
  };
  if (PL === 'beach') buildBeach(g, rnd, free, tree);
  if (PL === 'field') buildField(g, rnd, free, tree);
  if (PL === 'snow') buildSnow(g, rnd, free, tree);
  if (PL === 'mount') buildMount(g, rnd, free, tree);
  if (PL === 'cave') buildCave(g, rnd);
  if (PL === 'muse') buildMuse(g, rnd);
  if (PL === 'dgn') buildDgn(g, rnd);
  if (PL === 'valley') for (let k = 0; k < 520; k++) {
    const x = (rnd() - 0.5) * 176, z = (rnd() - 0.5) * 176;
    if (!free(x, z, 4)) continue;
    const b = biome(x, z);
    const dense = b === 'mix' ? 0.35 : 0.8;
    if (rnd() > dense) continue;
    tree(x, z, b === 'mix' ? (rnd() < 0.5 ? 'cherry' : rnd() < 0.5 ? 'pine' : 'leaf') : b);
  }
  // 🌲 서쪽 숲길 · 개울 · 다리 · 언덕 전망대
  if (PL === 'valley') {
    // 숲길 둘레 소나무 숲
    for (let k = 0; k < 700; k++) {
      const x = -128 + rnd() * 80, z = -104 + rnd() * 128;
      if (Math.hypot(x, z) < 80 || !free(x, z, 3.2)) continue;
      const td = trailD(x, z); if (rnd() > (td < 9 ? 0.9 : 0.55)) continue;
      tree(x, z, rnd() < 0.62 ? 'pine' : rnd() < 0.5 ? 'leaf' : 'maple');
    }
    // 숲길 가장자리 돌 · 덤불 · 버섯
    for (let k = 0; k < 90; k++) {
      const i = Math.floor(rnd() * (TRAIL3.length - 1)), t = rnd(), [ax, az] = TRAIL3[i], [bx, bz] = TRAIL3[i + 1], dx = bx - ax, dz = bz - az, l = Math.hypot(dx, dz), sd = rnd() < 0.5 ? -1 : 1, o = 2.2 + rnd() * 2.5;
      const x = ax + dx * t - dz / l * o * sd, z = az + dz * t + dx / l * o * sd, y = height(x, z); if (streamD(x, z) < 4) continue;
      if (k % 3 === 0) g.blob(x, y + 0.12, z, 0.25 + rnd() * 0.3, [0.56, 0.55, 0.52], rnd, 0.6);
      else if (k % 3 === 1) g.blob(x, y + 0.3, z, 0.45 + rnd() * 0.35, SEA === 'winter' ? [0.9, 0.93, 0.98] : SEA === 'autumn' ? [0.62, 0.45, 0.22] : [0.27, 0.5, 0.26], rnd, 0.7, 0.4);
      else { g.cone(x, y, z, 0.04, 0.16, 6, [0.95, 0.92, 0.85], 0, 0.04); g.sphere(x, y + 0.18, z, 0.09, [0.85, 0.3, 0.25], 0.55, 8); }
    }
    // 개울 둑 돌
    for (let k = 0; k < 70; k++) {
      const i = Math.floor(rnd() * (STREAM3.length - 1)), t = rnd(), [ax, az] = STREAM3[i], [bx, bz] = STREAM3[i + 1], dx = bx - ax, dz = bz - az, l = Math.hypot(dx, dz), sd = rnd() < 0.5 ? -1 : 1, o = 2.6 + rnd() * 1.2;
      const x = ax + dx * t - dz / l * o * sd, z = az + dz * t + dx / l * o * sd; if (trailD(x, z) < 3) continue;
      g.blob(x, height(x, z) + 0.05, z, 0.3 + rnd() * 0.45, [0.5, 0.52, 0.5].map(v => v * (0.9 + rnd() * 0.2)), rnd, 0.55);
    }
    // 연못가 갈대
    for (let k = 0; k < 40; k++) { const a = rnd() * 6.283, r = POND3.r + 0.4 + rnd() * 1.2, x = POND3.x + Math.cos(a) * r, z = POND3.z + Math.sin(a) * r / 1.2, y = height(x, z); for (let q = 0; q < 3; q++) g.box(x + (rnd() - 0.5) * 0.3, y + 0.45, z + (rnd() - 0.5) * 0.3, 0.04, 0.9 + rnd() * 0.4, 0.04, SEA === 'winter' ? [0.78, 0.72, 0.55] : [0.45, 0.6, 0.3], rnd() * 3, 0.6); g.box(x, y + 1.0, z, 0.07, 0.22, 0.07, [0.45, 0.3, 0.2], 0, 0.6); }
    // 나무다리: 숲길과 개울이 만나는 곳
    let best = null;
    for (let i = 0; i + 1 < TRAIL3.length; i++) for (let t = 0; t <= 1; t += 0.02) { const [ax, az] = TRAIL3[i], [bx, bz] = TRAIL3[i + 1], x = ax + (bx - ax) * t, z = az + (bz - az) * t, d = segD(STREAM3, x, z); if (!best || d < best.d) { const l = Math.hypot(bx - ax, bz - az); best = { d, x, z, ux: (bx - ax) / l, uz: (bz - az) / l }; } }
    if (best && best.d < 1.5) {
      const len = 11, e0 = height(best.x - best.ux * len / 2, best.z - best.uz * len / 2), e1 = height(best.x + best.ux * len / 2, best.z + best.uz * len / 2);
      const b = BRIDGE3 = { x: best.x, z: best.z, ux: best.ux, uz: best.uz, len, y: Math.max(e0, e1, 1.0) + 0.05 }, ry = Math.atan2(b.ux, b.uz), WD = [0.56, 0.4, 0.27], WD2 = [0.46, 0.32, 0.21];
      const at = (al, sd) => [b.x + b.ux * al - b.uz * sd, b.z + b.uz * al + b.ux * sd], yAt = al => b.y + 0.32 * Math.cos(al / len * Math.PI);
      for (let al = -len / 2; al <= len / 2 + 0.01; al += 0.42) { const [x, z] = at(al, 0); g.box(x, yAt(al) - 0.06, z, 2.3, 0.1, 0.38, ((al * 2.38) | 0) % 2 ? WD : WD2, ry); }
      for (const sd of [-1.15, 1.15]) {
        for (const [k, al] of [-len / 2, -len / 4, 0, len / 4, len / 2].entries()) { const [x, z] = at(al, sd), y = yAt(al); g.box(x, y + 0.42, z, 0.14, 0.95, 0.14, WD2, ry); if (k === 0 || k === 4) g.sphere(x, y + 0.95, z, 0.1, WD, 1, 8); }
        for (let q = 0; q < 4; q++) { const a0 = -len / 2 + q * len / 4, a1 = a0 + len / 4, [x0, z0] = at(a0, sd), [x1, z1] = at(a1, sd), y0 = yAt(a0) + 0.86, y1 = yAt(a1) + 0.86; const n = 6; for (let m = 0; m < n; m++) { const u = (m + 0.5) / n; g.box(x0 + (x1 - x0) * u, y0 + (y1 - y0) * u, z0 + (z1 - z0) * u, 0.08, 0.08, len / 4 / n + 0.02, WD, ry); } }
      }
      for (const sd of [-1, 1]) { const [x, z] = at(sd * (len / 2 - 0.3), 0); g.box(x, b.y - 0.6, z, 2.6, 1.2, 0.5, [0.55, 0.53, 0.5], ry); }
    }
    // 언덕 전망대
    { const x = LOOK3.x, z = LOOK3.z, y = height(x, z), ST = [0.7, 0.68, 0.64], WD = [0.52, 0.37, 0.25];
      g.cone(x, y - 0.3, z, 4.6, 0.36, 24, ST, 0, 4.4);
      for (let i = 0; i < 18; i++) { const a = i / 18 * 6.283, r = 2.6 + (i % 3) * 0.6; g.box(x + Math.cos(a) * r, y + 0.07, z + Math.sin(a) * r, 0.7, 0.03, 0.5, [0.62, 0.6, 0.57], a); }
      const open = Math.atan2(TRAIL3[TRAIL3.length - 1][1] - z, TRAIL3[TRAIL3.length - 1][0] - x);
      for (let i = 0; i < 24; i++) { const a = i / 24 * 6.283; let da = Math.abs(a - open) % 6.283; if (da > Math.PI) da = 6.283 - da; if (da < 0.45) continue; const px = x + Math.cos(a) * 4.3, pz = z + Math.sin(a) * 4.3; g.box(px, y + 0.5, pz, 0.12, 1.0, 0.12, WD); const a2 = a + 6.283 / 24; let da2 = Math.abs(a2 - open) % 6.283; if (da2 > Math.PI) da2 = 6.283 - da2; if (da2 >= 0.45) { const qx = x + Math.cos(a2) * 4.3, qz = z + Math.sin(a2) * 4.3; g.box((px + qx) / 2, y + 0.95, (pz + qz) / 2, 0.08, 0.08, Math.hypot(qx - px, qz - pz) + 0.05, WD, Math.atan2(qx - px, qz - pz)); g.box((px + qx) / 2, y + 0.55, (pz + qz) / 2, 0.05, 0.05, Math.hypot(qx - px, qz - pz), WD, Math.atan2(qx - px, qz - pz)); } colliders.push([px, pz, 0.35]); }
      // 망원경 (골짜기 호수 쪽을 봐요)
      const lx = LAKE.x - x, lz = LAKE.z - z, ll = Math.hypot(lx, lz), tx = x + lx / ll * 2.6, tz = z + lz / ll * 2.6, try_ = Math.atan2(lx, lz);
      for (let i = 0; i < 3; i++) { const a = i / 3 * 6.283; g.box(tx + Math.cos(a) * 0.22, y + 0.55, tz + Math.sin(a) * 0.22, 0.05, 1.1, 0.05, [0.3, 0.3, 0.32], 0); }
      { const cs = Math.cos(try_), sn = Math.sin(try_); for (let k = 0; k < 6; k++) { const al = -0.35 + k * 0.14, r = 0.09 + k * 0.012; g.cone(tx + sn * al, y + 1.15 + al * 0.25 - r, tz + cs * al, r, r * 2, 10, k === 5 ? [0.85, 0.7, 0.35] : [0.25, 0.32, 0.45], 0, r); } }
      colliders.push([tx, tz, 0.45]);
      // 벤치 두 개 (호수 쪽을 보며)
      for (const o of [-1.6, 1.6]) { const bx = x + lx / ll * 0.2 - lz / ll * o, bz = z + lz / ll * 0.2 + lx / ll * o, fr = Math.atan2(lx, lz); g.box(bx, y + 0.42, bz, 1.5, 0.08, 0.45, WD, fr + Math.PI / 2); g.box(bx - lx / ll * 0.2, y + 0.7, bz - lz / ll * 0.2, 1.5, 0.45, 0.07, WD, fr + Math.PI / 2); for (const s of [-0.6, 0.6]) g.box(bx - lz / ll * s, y + 0.2, bz + lx / ll * s, 0.08, 0.4, 0.4, [0.3, 0.3, 0.3], fr + Math.PI / 2); benches.push({ x: bx, z: bz, face: fr + Math.PI, y: y + 0.12 }); }
      // 팻말 · 등불
      { const sx = TRAIL3[TRAIL3.length - 1][0], sz = TRAIL3[TRAIL3.length - 1][1] + 1.8, sy = height(sx, sz); g.box(sx, sy + 0.7, sz, 0.12, 1.4, 0.12, WD); g.box(sx, sy + 1.3, sz, 1.3, 0.45, 0.08, [0.72, 0.55, 0.36], 0.4); }
      g.box(x - lx / ll * 3.4, y + 1.1, z - lz / ll * 3.4, 0.12, 2.2, 0.12, [0.25, 0.25, 0.27]); g.box(x - lx / ll * 3.4, y + 2.3, z - lz / ll * 3.4, 0.36, 0.36, 0.36, [1, 0.85, 0.5], 0, 0, 1);
      lamps.push([x - lx / ll * 3.4, y + 2.3, z - lz / ll * 3.4]);
    }
    // 숲길 입구 팻말
    { const [x, z] = TRAIL3[0], y = height(x - 1.6, z - 2); g.box(x - 1.6, y + 0.75, z - 2, 0.12, 1.5, 0.12, [0.5, 0.36, 0.24]); g.box(x - 1.6, y + 1.35, z - 2, 1.4, 0.42, 0.08, [0.72, 0.55, 0.36], 1.1); g.box(x - 1.6, y + 1.35, z - 2.1, 0.3, 0.2, 0.02, [0.3, 0.55, 0.3], 1.1); }
  }
  // 🌱 풀 포기 (바람에 살랑, 모든 바깥 여행지)
  if (!SPECIAL3()) {
    const gr = mulberry(9001 + PL.length);
    for (let k = 0, KN = gfxHi ? 15000 : 4000; k < KN; k++) {
      const x = (gr() - 0.5) * (PL === 'valley' ? 250 : 176), z = (gr() - 0.5) * (PL === 'valley' ? 250 : 176), h = height(x, z);
      if (h < 0.8 || Math.hypot(x, z) > rimR(x, z) + 6 || pathDist(x, z) < 2.2 || trailD(x, z) < 1.6 || (PL === 'beach' && z < 30) || (PL === 'valley' && C.inYard(x, z))) continue;
      const snowy = PL === 'snow' || SEA === 'winter';
      if (snowy && gr() < 0.75) continue;
      const base = snowy ? [0.6, 0.62, 0.45] : SEA === 'autumn' ? [0.62, 0.56, 0.28] : PL === 'field' ? [0.55, 0.66, 0.3] : PL === 'mount' ? [0.48, 0.55, 0.28] : [0.36, 0.6, 0.28];
      const c = base.map(v => v * (0.95 + gr() * 0.3)), n = 4 + Math.floor(gr() * 3), hh = 0.2 + gr() * 0.25;
      for (let b = 0; b < n; b++) { const a = gr() * 6.283, w = 0.05, tx = x + Math.cos(a) * 0.14, tz = z + Math.sin(a) * 0.12, bx = x + Math.cos(a + 1.57) * w, bz = z + Math.sin(a + 1.57) * w, cx = x - Math.cos(a + 1.57) * w, cz = z - Math.sin(a + 1.57) * w;
        g.tri([bx, h - 0.03, bz], [cx, h - 0.03, cz], [tx, h + hh * (0.7 + gr() * 0.5), tz], c, 0.35); }
      if (!snowy && SEA !== 'autumn' && gr() < 0.06) { const fc = [[1, 1, 1], [1, 0.85, 0.3], [0.85, 0.6, 1], [1, 0.6, 0.7]][Math.floor(gr() * 4)]; g.box(x, h + hh * 0.9, z, 0.012, hh * 0.9, 0.012, [0.3, 0.5, 0.25]); g.sphere(x, h + hh * 1.4, z, 0.06, fc, 0.6, 6); }
    }
  }
  // 집 둘레 벚꽃
  if (PL === 'valley') for (const [x, z] of [[-8, 60], [9, 62], [-19.5, 50]]) tree(x, z, 'cherry');
  if (PL === 'valley') { for (let k = 0; k < 18; k++) { const x = 6 + k * 0.85; g.box(x, height(x, 47.6) + 0.35, 47.6, 0.1, 0.7, 0.1, [0.62, 0.46, 0.32]); } g.box(13.2, height(13, 47.6) + 0.5, 47.6, 15.2, 0.08, 0.06, [0.68, 0.52, 0.36]); }
  // 덤불 · 바위 · 꽃
  for (let k = 0; k < 160; k++) {
    const x = (rnd() - 0.5) * 170, z = (rnd() - 0.5) * 170; if (!free(x, z, 2.2) || (PL === 'beach' && z < 30)) continue;
    const y = height(x, z);
    if (rnd() < 0.3) {
      const s = 0.6 + rnd() * 0.7, ore = rockList.length % 4 === 0, rc = PL === 'snow' ? [0.66, 0.68, 0.74] : PL === 'beach' ? [0.7, 0.66, 0.6] : [0.6, 0.6, 0.62];
      g.blob(x, y + 0.1, z, s, rc, rnd, 0.55); g.blob(x + s * 0.5, y + 0.05, z + s * 0.3, s * 0.5, rc.map(v => v * 0.9), rnd, 0.6);
      if (PL === 'snow') g.blob(x, y + 0.1 + s * 0.5, z, s * 0.75, [0.95, 0.97, 1], rnd, 0.25);
      if (ore) for (let q = 0; q < 5; q++) { const a = q * 1.3 + rnd(); g.box(x + Math.cos(a) * s * 0.72, y + 0.15 + rnd() * s * 0.4, z + Math.sin(a) * s * 0.72, 0.14, 0.14, 0.14, q % 2 ? [0.85, 0.55, 0.35] : [0.95, 0.85, 0.4], a, 0, 0.6); }
      rockList.push({ i: rockList.length, x, z, y, s, ore }); colliders.push([x, z, 0.6 + s * 0.2]);
    }
    else g.blob(x, y + 0.35, z, 0.6 + rnd() * 0.4, PL === 'snow' || SEA === 'winter' ? [0.93, 0.96, 1] : SEA === 'autumn' ? [0.6, 0.45, 0.22] : [0.3, 0.55, 0.28], rnd, 0.7, 0.4);
  }
  if (PL !== 'snow' && !SPECIAL3() && SEA !== 'winter') for (let k = 0; k < 5200; k++) {
    const x = (rnd() - 0.5) * 176, z = (rnd() - 0.5) * 176;
    if (!free(x, z, 1.6) || (PL === 'beach' && z < 30)) continue;
    const y = height(x, z) - 0.02, nb = 3 + Math.floor(rnd() * 3), gc = PL === 'field' || SEA === 'autumn' ? [0.62, 0.6, 0.3] : SEA === 'spring' ? [0.38, 0.64, 0.26] : [0.32, 0.56, 0.24];
    for (let b = 0; b < nb; b++) { const a = rnd() * 6.28, h = 0.25 + rnd() * 0.35, w = 0.05, dx = Math.cos(a) * w, dz = Math.sin(a) * w, lx = Math.cos(a + 1.2) * 0.12, lz = Math.sin(a + 1.2) * 0.12, c = gc.map(v => v * (0.85 + rnd() * 0.3));
      g.tri([x - dx, y, z - dz], [x + dx, y, z + dz], [x + lx, y + h, z + lz], c, 0.35); }
  }
  const FL = [[1, 0.55, 0.7], [1, 0.9, 0.4], [1, 1, 1], [0.75, 0.6, 1], [0.5, 0.75, 1], [1, 0.6, 0.45]];
  for (let k = 0; k < 2600; k++) {
    const x = (rnd() - 0.5) * 170, z = (rnd() - 0.5) * 170;
    if (!free(x, z, 1.8)) continue;
    const meadow = Math.sin(x * 0.07) * Math.cos(z * 0.06) + Math.sin(x * 0.17 + z * 0.05);
    if (meadow < 0.3 && rnd() < 0.85) continue;
    if ((PL === 'beach' && z < 28) || PL === 'snow' || SPECIAL3() || SEA === 'winter' || (SEA === 'autumn' && rnd() < 0.6)) continue;
    const y = height(x, z), c = FL[Math.floor(rnd() * FL.length)], s = 0.07 + rnd() * 0.05, hh = 0.12 + rnd() * 0.16;
    g.tri([x, y, z], [x + 0.02, y + hh, z], [x - 0.02, y + hh, z + 0.02], [0.3, 0.55, 0.25], 0.6);
    g.tri([x - s, y + hh, z], [x, y + hh + s, z], [x + s, y + hh, z], c, 0.6); g.tri([x + s, y + hh, z], [x, y + hh - s * 0.6, z], [x - s, y + hh, z], c, 0.6);
    g.tri([x, y + hh, z - s], [x, y + hh + s, z], [x, y + hh, z + s], c.map(v => v * 0.9), 0.6);
  }
  // 우리집
  if (PL === 'valley') {
  const hy = height(0, 60);
  g.box(0, hy + 1.6, 60, 7, 3.4, 6, [0.98, 0.93, 0.85]);
  for (const s of [-1, 1]) g.quad([-4, hy + 3.3, 60 + s * 3.4], [4, hy + 3.3, 60 + s * 3.4], [4, hy + 5.8, 60], [-4, hy + 5.8, 60], [0.78, 0.4, 0.36]);
  g.tri([-3.5, hy + 3.3, 57], [-3.5, hy + 3.3, 63], [-3.5, hy + 5.8, 60], [0.95, 0.88, 0.8]); g.tri([3.5, hy + 3.3, 63], [3.5, hy + 3.3, 57], [3.5, hy + 5.8, 60], [0.95, 0.88, 0.8]);
  g.box(0, hy + 1.1, 56.95, 1.2, 2.2, 0.1, [0.6, 0.4, 0.3]);
  for (const x of [-2.3, 2.3]) g.box(x, hy + 2, 56.95, 1.2, 1, 0.1, [1, 0.85, 0.5], 0, 0, 1);
  colliders.push([0, 60, 4.5]);
  // 📮 우체통
  { const x = MAIL3.x, z = MAIL3.z, y = height(x, z); g.box(x, y + 0.55, z, 0.12, 1.1, 0.12, [0.45, 0.32, 0.22]); g.box(x, y + 1.25, z, 0.55, 0.45, 0.75, [0.92, 0.3, 0.3]); g.box(x, y + 1.5, z, 0.57, 0.08, 0.77, [0.8, 0.22, 0.22]); g.box(x + 0.3, y + 1.4, z - 0.2, 0.04, 0.3, 0.06, [1, 0.85, 0.3]); colliders.push([x, z, 0.4]); }
  // 🏛️ 작은 전시관 (문은 +z 쪽)
  { const x = MUSE3.x, z = MUSE3.z, y = height(x, z), ST = [0.92, 0.9, 0.86];
    g.box(x, y + 0.2, z, 9.4, 0.4, 7.4, [0.8, 0.78, 0.74]); g.box(x, y + 0.45, z + 3.9, 6, 0.25, 0.8, [0.85, 0.83, 0.79]);
    g.box(x, y + 2.3, z - 0.6, 8.4, 3.8, 5.4, ST);
    for (let i = 0; i < 6; i++) { const cx = x - 3.75 + i * 1.5; g.cone(cx, y + 0.4, z + 2.85, 0.26, 3.75, 10, [0.97, 0.96, 0.93], 0, 0.22); g.box(cx, y + 4.2, z + 2.85, 0.6, 0.2, 0.6, ST); }
    g.box(x, y + 4.4, z + 0.4, 9.2, 0.35, 7.0, [0.85, 0.83, 0.79]);
    g.quad([x - 4.6, y + 4.57, z + 3.9], [x + 4.6, y + 4.57, z + 3.9], [x, y + 6.1, z + 3.9], [x - 4.6, y + 4.57, z + 3.9], [0.95, 0.93, 0.9]);
    g.quad([x - 4.6, y + 4.57, z - 3.1], [x - 4.6, y + 4.57, z + 3.9], [x, y + 6.1, z + 3.9], [x, y + 6.1, z - 3.1], [0.55, 0.6, 0.68]); g.quad([x + 4.6, y + 4.57, z + 3.9], [x + 4.6, y + 4.57, z - 3.1], [x, y + 6.1, z - 3.1], [x, y + 6.1, z + 3.9], [0.55, 0.6, 0.68]);
    g.box(x, y + 1.5, z + 2.15, 1.5, 2.4, 0.1, [0.45, 0.32, 0.25]); g.box(x, y + 5.0, z + 3.95, 0.9, 0.9, 0.06, [1, 0.85, 0.45], 0, 0, 0.8);
    for (const s of [-1, 1]) { g.box(x + s * 2.6, y + 2.2, z + 2.15, 1.4, 1.4, 0.08, [0.8, 0.9, 1], 0, 0, 0.6); g.blob(x + s * 5.2, y + 0.6, z + 3.4, 0.7, [0.35, 0.6, 0.32], rnd, 0.9); }
    lamps.push([x, y + 3, z + 3.3]); colliders.push([x - 2.5, z - 0.6, 3.2], [x + 2.5, z - 0.6, 3.2], [x, z - 1.5, 3]); }
  // 🛒 동네 가구점
  { const x = SHOP3.x, z = SHOP3.z, y = height(x, z), C1 = [1, 0.95, 0.86], AW = [[1, 0.55, 0.6], [1, 1, 1]];
    g.box(x, y + 1.6, z, 7, 3.2, 5, C1); g.box(x, y + 3.35, z, 7.4, 0.3, 5.4, [0.55, 0.4, 0.3]);
    g.quad([x - 3.8, y + 3.5, z - 2.8], [x + 3.8, y + 3.5, z - 2.8], [x + 3.8, y + 5.0, z], [x - 3.8, y + 5.0, z], [0.45, 0.6, 0.75]); g.quad([x + 3.8, y + 3.5, z + 2.8], [x - 3.8, y + 3.5, z + 2.8], [x - 3.8, y + 5.0, z], [x + 3.8, y + 5.0, z], [0.45, 0.6, 0.75]);
    g.tri([x - 3.5, y + 3.5, z - 2.6], [x - 3.5, y + 3.5, z + 2.6], [x - 3.5, y + 5, z], C1); g.tri([x + 3.5, y + 3.5, z + 2.6], [x + 3.5, y + 3.5, z - 2.6], [x + 3.5, y + 5, z], C1);
    for (let i = 0; i < 8; i++) g.box(x - 3.06 + i * 0.875, y + 2.75, z + 2.95, 0.875, 0.12, 1.0, AW[i % 2], 0); for (let i = 0; i < 8; i++) g.box(x - 3.06 + i * 0.875, y + 2.6, z + 3.43, 0.875, 0.3, 0.06, AW[i % 2]);
    g.box(x, y + 1.1, z + 2.52, 1.2, 2.2, 0.1, [0.6, 0.4, 0.3]);
    for (const s of [-1, 1]) { g.box(x + s * 2.2, y + 1.5, z + 2.52, 1.8, 1.3, 0.08, [0.85, 0.95, 1], 0, 0, 0.5); for (let k = 0; k < 3; k++) g.box(x + s * 2.2 - 0.5 + k * 0.5, y + 1.15, z + 2.6, 0.32, 0.4 + k * 0.1, 0.25, [[0.95, 0.5, 0.45], [0.5, 0.7, 0.95], [0.95, 0.85, 0.4]][k]); }
    g.box(x, y + 3.0, z + 2.62, 2.4, 0.55, 0.1, [0.5, 0.35, 0.25]); g.box(x, y + 3.0, z + 2.68, 2.1, 0.38, 0.05, [1, 0.92, 0.75]);
    lamps.push([x, y + 2.3, z + 2.9]); colliders.push([x, z, 3.6]); colliders.push([x - 2.2, z + 1.5, 1.4]); colliders.push([x + 2.2, z + 1.5, 1.4]); }
  }
  // 🔥 모닥불 + 통나무 의자
  if (PL !== 'muse' && PL !== 'dgn') { const [x, z] = camp0, y = height(x, z);
    for (let k = 0; k < 9; k++) { const a = k / 9 * 6.283; g.blob(x + Math.cos(a) * 0.8, y + 0.08, z + Math.sin(a) * 0.8, 0.2, [0.5, 0.48, 0.46], rnd, 0.7); }
    for (let k = 0; k < 3; k++) g.box(x, y + 0.15, z, 1.1, 0.16, 0.16, [0.4, 0.26, 0.16], k * 1.05);
    g.cone(x, y + 0.15, z, 0.32, 0.75, 6, [1, 0.55, 0.15], 0, 0); g.cone(x, y + 0.15, z, 0.18, 0.55, 5, [1, 0.85, 0.35], 0, 0);
    for (const a of [0.6, 2.7, 4.6]) { const bx = x + Math.cos(a) * 2.1, bz = z + Math.sin(a) * 2.1; g.box(bx, height(bx, bz) + 0.22, bz, 1.4, 0.38, 0.4, [0.55, 0.38, 0.24], -a + Math.PI / 2); benches.push({ x: bx, z: bz, face: Math.atan2(x - bx, z - bz), y: height(bx, bz) - 0.25 }); }
    lamps.push([x, y + 0.9, z]); colliders.push([x, z, 0.9]); camp = [x, y, z]; }
  // 길가 등불
  if (PL !== 'muse' && PL !== 'dgn') for (let k = 0; k < 34; k++) {
    const t = k / 34 * Math.PI * 2, p = pathPt(t), q = pathPt(t + 0.01), nx = -(q[1] - p[1]), nz = q[0] - p[0], l = Math.hypot(nx, nz);
    const x = p[0] + nx / l * 2.2 * (k % 2 ? 1 : -1), z = p[1] + nz / l * 2.2 * (k % 2 ? 1 : -1), y = height(x, z);
    g.box(x, y + 1.1, z, 0.12, 2.2, 0.12, [0.25, 0.22, 0.2]);
    g.box(x, y + 2.35, z, 0.42, 0.45, 0.42, [1, 0.82, 0.5], 0, 0, 1);
    g.box(x, y + 2.62, z, 0.55, 0.08, 0.55, [0.25, 0.22, 0.2]);
    lamps.push([x, y + 2.35, z]); colliders.push([x, z, 0.25]);
  }
  // 전망 포인트 팻말 + 벤치
  for (const v of VIEWS) {
    const y = height(v.x, v.z);
    g.box(v.x, y + 0.8, v.z, 0.12, 1.6, 0.12, [0.5, 0.36, 0.25]);
    g.box(v.x, y + 1.5, v.z, 1.1, 0.5, 0.08, [0.85, 0.7, 0.5], Math.atan2(v.x, v.z));
    const tgx = PL === 'beach' ? v.x : LAKE.x, tgz = PL === 'beach' ? -40 : LAKE.z;
    const toL = Math.atan2(tgx - v.x, tgz - v.z);
    const bx = v.x + Math.sin(toL + 1.2) * 2.2, bz = v.z + Math.cos(toL + 1.2) * 2.2, by = height(bx, bz);
    const face = Math.atan2(tgx - bx, tgz - bz);
    g.box(bx, by + 0.48, bz, 1.9, 0.1, 0.55, [0.72, 0.5, 0.32], face + Math.PI / 2);
    const bxv = Math.sin(face) * -0.28, bzv = Math.cos(face) * -0.28;
    g.box(bx + bxv, by + 0.85, bz + bzv, 1.9, 0.5, 0.08, [0.68, 0.46, 0.3], face + Math.PI / 2);
    for (const s of [-0.8, 0.8]) g.box(bx + Math.cos(face) * s, by + 0.22, bz - Math.sin(face) * s, 0.1, 0.45, 0.5, [0.35, 0.28, 0.22], face + Math.PI / 2);
    benches.push({ x: bx, z: bz, face, y: by });
  }
  // 호수 나무 데크
  if (PL === 'valley') { const p = VIEWS[4], dx = LAKE.x - p.x, dz = LAKE.z - p.z, l = Math.hypot(dx, dz), ux = dx / l, uz = dz / l;
    for (let k = 0; k < 12; k++) { const x = p.x + ux * (3 + k * 0.9), z = p.z + uz * (3 + k * 0.9); g.box(x, 0.35, z, 0.8, 0.12, 2.2, [0.66, 0.5, 0.36], Math.atan2(ux, uz) + Math.PI / 2); }
    me3.deck = { x0: p.x + ux * 3, z0: p.z + uz * 3, ux, uz, len: 11 }; }
  if (PL === 'valley' && xmasSeason()) buildXmas(g);
  world = upload(g);
  // 물
  const wv = [];
  if (PL === 'valley') for (let z = -100; z < 20; z++) for (let x = -124; x < -62; x++) { if (streamD(x + 0.5, z + 0.5) < 4.2 && height(x + 0.5, z + 0.5) < 0.35) wv.push(x, z, x, z + 1, x + 1, z + 1, x, z, x + 1, z + 1, x + 1, z); }
  const WB = PL === 'beach' ? { x: -110, z: -110, nx: 110, nz: 58, s: 2 } : { x: LAKE.x - 35, z: LAKE.z - 30, nx: 70, nz: 60, s: 1 };
  for (let j = 0; j < WB.nz; j++) for (let i = 0; i < WB.nx; i++) {
    const x0 = WB.x + i * WB.s, z0 = WB.z + j * WB.s, s1 = WB.s;
    wv.push(x0, z0, x0, z0 + s1, x0 + s1, z0 + s1, x0, z0, x0 + s1, z0 + s1, x0 + s1, z0);
  }
  water = { b: gl.createBuffer(), count: wv.length / 2 }; gl.bindBuffer(gl.ARRAY_BUFFER, water.b); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(wv), gl.STATIC_DRAW);
  if (!skyBuf) {
  skyBuf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, skyBuf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  ptBuf = gl.createBuffer();
  // 사람 (상대) 부품: 흰색으로 만들어 색은 uTint로
  const part = f => { const q = new Geo(); f(q); return upload(q); };
  figs.body = part(q => q.cone(0, 0, 0, 0.36, 0.95, 8, [1, 1, 1], 0, 0.24));
  figs.head = part(q => { q.blob(0, 0, 0, 0.33, [1, 0.86, 0.76], mulberry(3)); q.blob(0, 0.12, 0.03, 0.34, [0.32, 0.22, 0.18], mulberry(4), 0.75); });
  figs.limb = part(q => q.box(0, -0.3, 0, 0.13, 0.6, 0.13, [1, 1, 1]));
  // 🧑 새 캐릭터 부품 (앞쪽 = -z). 흰 부분은 옷 색(uTint)으로 물들어요
  const SK = [1, 0.85, 0.74], HAIR = [0.36, 0.24, 0.18], DK = [0.1, 0.08, 0.1];
  figs.torso = part(q => { q.sphere(0, 0.52, 0, 0.33, [1, 1, 1], 1.3, 12, 1.05); q.cone(0, 0.02, 0, 0.4, 0.55, 12, [1, 1, 1], 0, 0.27); q.box(0, 0.86, -0.02, 0.36, 0.08, 0.3, [0.95, 0.95, 0.95]); for (const y of [0.62, 0.42]) q.box(0, y, -0.33, 0.06, 0.06, 0.03, [0.85, 0.85, 0.85]); });
  figs.head2 = part(q => {
    q.sphere(0, 0, 0, 0.4, SK, 0.94, 16, 1.04);
    for (const s of [-1, 1]) q.sphere(s * 0.405, -0.03, -0.02, 0.07, SK, 1.2, 8);
    q.box(0, -0.17, -0.375, 0.09, 0.025, 0.02, [0.7, 0.35, 0.35]);                // 입
  });
  // 👗 머리 모양 5가지 (흰색 → 머리색으로 물들임)
  const W1 = [1, 1, 1], hairBase = (q, sq = 0.9, bang = 0.42) => { q.sphere(0, 0.09, 0.07, 0.42, W1, sq, 16, 1.06); q.sphere(0, 0.22, -0.2, 0.3, W1, bang, 12, 1.25); };
  figs.hair = [
    part(q => { hairBase(q); for (const s of [-1, 1]) q.sphere(s * 0.38, -0.12, 0.08, 0.13, W1, 1.6, 8); }),                                        // 단발
    part(q => { hairBase(q); q.sphere(0, -0.32, 0.2, 0.36, W1, 1.5, 12, 1.05); for (const s of [-1, 1]) q.sphere(s * 0.37, -0.3, 0.06, 0.13, W1, 2.4, 8); }),   // 긴 머리
    part(q => { hairBase(q); for (const s of [-1, 1]) { q.sphere(s * 0.33, 0.36, 0.1, 0.17, W1, 1, 10); q.sphere(s * 0.38, -0.1, 0.08, 0.12, W1, 1.4, 8); } }), // 양갈래 똥머리
    part(q => { q.sphere(0, 0.13, 0.05, 0.42, W1, 0.76, 16, 1.05); q.sphere(0, 0.25, -0.18, 0.28, W1, 0.3, 12, 1.2); }),                               // 짧은 머리
    part(q => { hairBase(q); q.sphere(0, 0.12, 0.43, 0.1, W1, 1, 8); q.sphere(0, -0.18, 0.5, 0.13, W1, 2.2, 10); }),                                   // 포니테일
    part(q => { q.sphere(0, 0.12, 0.05, 0.41, W1, 0.72, 16, 1.04); for (let i = 0; i < 9; i++) { const a = (i / 9 - 0.5) * 2.6; q.cone(Math.sin(a) * 0.28, 0.3, Math.cos(a) * 0.1 - 0.05, 0.1, 0.24, 5, W1, 0, 0); } q.cone(0, 0.3, -0.25, 0.14, 0.2, 5, W1, 0, 0); }),   // 삐죽 머리
    part(q => { q.sphere(0, 0.12, 0.05, 0.415, W1, 0.75, 16, 1.05); q.sphere(-0.12, 0.3, -0.22, 0.24, W1, 0.45, 12, 1.5); q.sphere(0.2, 0.33, -0.12, 0.16, W1, 0.4, 8, 1.2); }),   // 옆가르마
    part(q => { q.sphere(0, 0.06, 0.04, 0.405, W1, 0.8, 16, 1.03); }),                                                                              // 반삭
  ];
  figs.brows = part(q => { for (const s of [-1, 1]) q.box(s * 0.14, 0.12, -0.39, 0.12, 0.035, 0.02, [0.25, 0.18, 0.14], s * 0.12); });
  figs.blush = part(q => { for (const s of [-1, 1]) q.sphere(s * 0.2, -0.1, -0.335, 0.07, [1, 0.62, 0.66], 0.6, 8); });
  // 🧰 손에 드는 도구 (손 = 원점, 팔 방향 -y)
  const WD = [0.55, 0.4, 0.26], MT = [0.75, 0.78, 0.82];
  figs.tools = {
    axe: part(q => { q.box(0, -0.2, 0, 0.06, 0.75, 0.06, WD); q.box(0.1, -0.55, 0, 0.22, 0.16, 0.05, MT); }),
    pick: part(q => { q.box(0, -0.2, 0, 0.06, 0.75, 0.06, WD); q.box(0, -0.57, 0, 0.5, 0.07, 0.07, MT); }),
    net: part(q => { q.box(0, -0.35, 0, 0.04, 1.0, 0.04, WD); for (let i = 0; i < 10; i++) { const a = i / 10 * 6.283; q.box(Math.cos(a) * 0.2, -0.98 + Math.sin(a) * 0.2, 0, 0.07, 0.07, 0.03, [0.95, 0.95, 0.95]); } q.sphere(0, -0.98, 0.08, 0.18, [0.9, 0.95, 1], 1, 8, 1); }),
    rod: part(q => { q.box(0, -0.75, 0, 0.035, 1.6, 0.035, [0.45, 0.3, 0.2]); q.box(0, -0.12, 0.05, 0.08, 0.1, 0.12, [0.3, 0.3, 0.35]); }),
    shovel: part(q => { q.box(0, -0.3, 0, 0.05, 0.85, 0.05, WD); q.box(0, -0.8, 0, 0.22, 0.28, 0.04, MT); }),
    can: part(q => { q.cone(0, -0.25, 0, 0.14, 0.28, 10, [0.45, 0.7, 0.85], 0, 0.12); q.box(0, -0.25, -0.2, 0.04, 0.04, 0.3, [0.45, 0.7, 0.85], 0, 0.6); q.sphere(0, -0.11, 0, 0.06, [0.4, 0.6, 0.75], 1, 6); }),
    stick: part(q => { q.box(0, -0.45, 0, 0.035, 0.9, 0.035, WD); q.sphere(0, -0.92, 0, 0.09, [0.9, 0.55, 0.3], 1, 8); }),
  };
  // 모자 6가지 (0 = 없음)
  figs.hats = [null,
    part(q => { q.cone(0, 0.3, 0, 0.72, 0.04, 20, [0.93, 0.8, 0.5], 0, 0.7); q.sphere(0, 0.36, 0.02, 0.36, [0.95, 0.83, 0.52], 0.6, 14); q.cone(0, 0.36, 0.02, 0.37, 0.08, 16, [0.85, 0.35, 0.35], 0, 0.37); }),   // 밀짚모자
    part(q => { q.sphere(0, 0.22, 0.03, 0.43, [0.9, 0.35, 0.4], 0.75, 14, 1.05); q.cone(0, 0.08, 0.03, 0.45, 0.12, 16, [0.98, 0.95, 0.9], 0, 0.45); q.sphere(0, 0.58, 0.03, 0.11, [0.98, 0.95, 0.9], 1, 8); }),   // 털모자
    part(q => { q.sphere(0, 0.2, 0.03, 0.43, [0.35, 0.55, 0.9], 0.65, 14, 1.04); q.box(0, 0.16, -0.48, 0.5, 0.04, 0.32, [0.3, 0.48, 0.82]); q.sphere(0, 0.47, 0.03, 0.05, [1, 1, 1], 1, 6); }),   // 모자
    part(q => { for (let i = 0; i < 12; i++) { const a = i / 12 * 6.283; q.sphere(Math.cos(a) * 0.37, 0.27, Math.sin(a) * 0.36, 0.08, [[1, 0.6, 0.75], [1, 0.95, 0.5], [0.75, 0.6, 1], [1, 1, 1]][i % 4], 1, 6); if (i % 3 === 0) q.sphere(Math.cos(a + 0.26) * 0.38, 0.25, Math.sin(a + 0.26) * 0.37, 0.06, [0.45, 0.75, 0.4], 0.6, 6); } }),   // 꽃 화관
    part(q => { for (const s of [-1, 1]) q.sphere(0.24 + s * 0.13, 0.4, -0.05, 0.11, [1, 0.5, 0.65], 0.75, 8, 1.3); q.sphere(0.24, 0.4, -0.05, 0.06, [0.95, 0.35, 0.5], 1, 6); }),   // 리본
    part(q => { q.cone(0, 0.33, 0.02, 0.3, 0.22, 10, [1, 0.82, 0.3], 0, 0.32); for (let i = 0; i < 5; i++) { const a = i / 5 * 6.283; q.cone(Math.cos(a) * 0.28, 0.55, 0.02 + Math.sin(a) * 0.28, 0.06, 0.14, 4, [1, 0.85, 0.35]); q.sphere(Math.cos(a) * 0.3, 0.45, 0.02 + Math.sin(a) * 0.3, 0.035, [0.9, 0.25, 0.35], 1, 5); } }),   // 왕관
  ];
  // 옷 4가지: 원피스 · 셔츠 · 멜빵 · 후드 (옷 색) / 바지 (바지 색) / 신발
  figs.tops = [null,
    part(q => { q.sphere(0, 0.55, 0, 0.32, W1, 1.15, 12, 1.05); q.box(0, 0.86, -0.02, 0.36, 0.08, 0.3, [0.95, 0.95, 0.95]); q.box(0, 0.1, 0, 0.5, 0.25, 0.4, [0.92, 0.92, 0.92]); }),
    part(q => { q.sphere(0, 0.55, 0, 0.32, W1, 1.15, 12, 1.05); q.box(0, 0.86, -0.02, 0.36, 0.08, 0.3, [0.95, 0.95, 0.95]); }),
    part(q => { q.sphere(0, 0.55, 0, 0.33, W1, 1.15, 12, 1.07); q.sphere(0, 0.92, 0.18, 0.24, W1, 0.8, 10, 1.2); q.box(0, 0.38, -0.31, 0.3, 0.14, 0.06, [0.9, 0.9, 0.9]); for (const s of [-0.06, 0.06]) q.box(s, 0.75, -0.33, 0.02, 0.2, 0.02, [0.95, 0.95, 0.95]); }),
    part(q => { q.sphere(0, 0.55, 0, 0.335, W1, 1.15, 12, 1.06); for (let y = 0.2; y < 0.9; y += 0.12) q.box(0, y, -0.3, 0.5, 0.025, 0.08, [0.88, 0.88, 0.88]); q.cone(0, 0.84, 0, 0.2, 0.12, 12, [0.9, 0.9, 0.9], 0, 0.18); }),   // 니트
    part(q => { q.sphere(0, 0.55, 0, 0.34, W1, 1.15, 12, 1.07); q.box(0, 0.55, -0.31, 0.16, 0.6, 0.04, [1, 1, 1].map(v => v * 0.97), 0, 0); q.box(0, 0.55, -0.335, 0.12, 0.55, 0.02, [0.97, 0.97, 0.97]); q.box(0, 0.62, -0.345, 0.05, 0.4, 0.015, [0.75, 0.25, 0.3]); for (const s of [-1, 1]) q.box(s * 0.12, 0.78, -0.3, 0.1, 0.18, 0.03, [0.8, 0.8, 0.8], s * 0.4); }),   // 재킷
  ];
  figs.bib = part(q => { q.box(0, 0.45, -0.3, 0.36, 0.34, 0.06, W1); for (const s of [-1, 1]) q.box(s * 0.15, 0.75, -0.24, 0.07, 0.35, 0.06, W1, 0); q.box(0, 0.12, 0, 0.62, 0.3, 0.5, W1); q.sphere(-0.12, 0.6, -0.33, 0.03, [1, 0.85, 0.3], 1, 5); q.sphere(0.12, 0.6, -0.33, 0.03, [1, 0.85, 0.3], 1, 5); });
  figs.pants = part(q => { q.cone(0, -0.42, 0, 0.085, 0.44, 8, W1, 0, 0.1); });
  figs.shoe = part(q => { q.box(0, -0.45, -0.05, 0.19, 0.12, 0.28, [0.45, 0.3, 0.22]); q.box(0, -0.505, -0.05, 0.2, 0.03, 0.29, [0.25, 0.18, 0.14]); });
  figs.eyes = part(q => { for (const s of [-1, 1]) { q.box(s * 0.14, 0, -0.385, 0.075, 0.12, 0.03, DK); q.box(s * 0.13 + 0.015, 0.03, -0.402, 0.028, 0.035, 0.01, [1, 1, 1]); } });
  figs.arm = part(q => { q.cone(0, -0.42, 0, 0.075, 0.42, 8, [1, 1, 1], 0, 0.095); q.sphere(0, -0.02, 0, 0.11, [1, 1, 1], 1, 8); });
  figs.hand = part(q => q.sphere(0, -0.47, 0, 0.09, SK, 1, 8));
  figs.leg = part(q => { q.cone(0, -0.42, 0, 0.085, 0.44, 8, [0.3, 0.32, 0.45], 0, 0.1); q.box(0, -0.45, -0.05, 0.19, 0.12, 0.28, [0.45, 0.3, 0.22]); q.box(0, -0.505, -0.05, 0.2, 0.03, 0.29, [0.25, 0.18, 0.14]); });
  figs.tool = part(q => { q.box(0, -0.2, 0, 0.06, 0.75, 0.06, [0.55, 0.4, 0.26]); q.box(0.1, -0.55, 0, 0.22, 0.14, 0.05, [0.75, 0.78, 0.82]); });
  }
  // 반딧불 · 꽃잎 · 클로버
  const r2 = mulberry(77);
  for (let k = 0; k < 140; k++) { const a = r2() * 6.28, d = 8 + r2() * 70; let x = Math.cos(a) * d, z = Math.sin(a) * d; if (PL === 'beach') { x = (r2() - 0.5) * 150; z = 8 + r2() * 40; } flies.push({ x, z, y: Math.max(0.3, height(x, z)) + 0.6 + r2() * 2, ph: r2() * 9, sp: 0.4 + r2() * 0.6, hx: x, hz: z }); }
  if (!petals.length) for (let k = 0; k < 260; k++) petals.push({ x: 0, y: -99, z: 0, ph: r2() * 9 });
  const n = SPECIAL3() ? 0 : (C.WALK && C.WALK.clovers) || 14;
  for (let k = 0; k < n; k++) {
    let x, z, tries = 0;
    do { x = (r2() - 0.5) * 150; z = PL === 'beach' ? -2 + r2() * 24 : (r2() - 0.5) * 150; tries++; } while (!(PL === 'beach' ? height(x, z) > 0.3 && pathDist(x, z) > 2 : free(x, z, 2)) && tries < 80);
    clovers.push({ id: PLACE_KEYS.indexOf(PL) * n + k, x, z, y: height(x, z) + 0.5 });
  }
  worlds[PL] = { mineDoor, camp, world, water, colliders, benches, lamps, clovers, cherryPts, flies, deck: me3.deck, trees: treeList, rocks: rockList };
  built = true;
}
function setPlace(pl) {
  indoor = false;
  PL = pl; SEA = seasonOf(pl); LAKE = LAKES[pl] || LAKES.valley; PATH = makePath(); boat = null; VIEWS = makeViews(); auto = false; me3.sit = null;
  const w = worlds[pl];
  if (w && w.world) ({ world, water, colliders, benches, lamps, clovers, cherryPts, flies } = w), me3.deck = w.deck, camp = w.camp, mineDoor = w.mineDoor || mineDoor, treeList = w.trees, rockList = w.rocks || [];
  else buildWorld();
  if (pl === 'beach') { me3.x = 0; me3.z = 26; me3.yaw = 0; } else if (pl === 'valley') { me3.x = 0; me3.z = 47; me3.yaw = 0; } else { const p = pathPt(Math.PI / 2); me3.x = p[0]; me3.z = p[1] - 1; me3.yaw = 0; }
  me3.y = 0; me3.pitch = -0.05;
  lifeSetup(); bike = bike && !SPECIAL3();
  if (pl === 'valley') vmailCheck();
  if (C.treasurePl && pl === C.treasurePl(OH().today()) && !trFound()) setTimeout(() => say('🗺️ 오늘의 보물 지도가 가리키는 곳이에요! 지도의 빨간 동그라미 안을 찾아봐요'), 2500);
  say(`${PLACES[pl].name}에 왔어요`);
}
// 바닷가: 야자수 · 파라솔 · 등대 · 잔교 · 마을 · 배
function buildBeach(g, rnd, free, tree) {
  const palm = (x, z) => {
    const y = height(x, z), lean = rnd() * 6.28, s = 0.9 + rnd() * 0.4;
    let px = x, py = y, pz = z;
    for (let k = 0; k < 7; k++) {
      const nx = px + Math.cos(lean) * 0.06 * k, nz = pz + Math.sin(lean) * 0.06 * k;
      const r0 = (0.2 - k * 0.012) * s; frustum(g, [px, py - (k ? 0.05 : 0.3), pz], [nx, py + 0.85 * s, nz], r0, r0 * 0.86, k % 2 ? [0.58, 0.45, 0.3] : [0.52, 0.4, 0.27], 8); g.cone(nx, py + 0.78 * s, nz, r0 * 1.08, 0.12 * s, 8, [0.45, 0.34, 0.22], 0, r0 * 0.9);
      px = nx; pz = nz; py += 0.85 * s;
    }
    for (let k = 0; k < 7; k++) {
      const a = k / 7 * 6.28 + rnd() * 0.3, L = 2.6 * s;
      const tip = [px + Math.cos(a) * L, py - 1.1 * s, pz + Math.sin(a) * L], mid = [px + Math.cos(a) * L * 0.5, py + 0.25 * s, pz + Math.sin(a) * L * 0.5];
      const w = 0.45 * s, ox = -Math.sin(a) * w, oz = Math.cos(a) * w, col = [0.25 + rnd() * 0.08, 0.6 + rnd() * 0.1, 0.3];
      g.tri([px, py, pz], [mid[0] + ox, mid[1], mid[2] + oz], mid, col, 1); g.tri([px, py, pz], mid, [mid[0] - ox, mid[1], mid[2] - oz], col, 1);
      g.tri(mid, [mid[0] + ox, mid[1], mid[2] + oz], tip, col.map(v => v * 0.9), 1); g.tri(mid, tip, [mid[0] - ox, mid[1], mid[2] - oz], col.map(v => v * 0.9), 1);
    }
    g.blob(px, py - 0.2, pz, 0.25, [0.45, 0.32, 0.2], rnd);
    treeList.push({ x, z, kind: 'palm', y, s, top: [px, py, pz] });
    colliders.push([x, z, 0.45]);
  };
  for (let k = 0; k < 220; k++) {
    const x = (rnd() - 0.5) * 170, z = 4 + rnd() * 44;
    if (pathDist(x, z) < 3.5 || height(x, z) < 0.5 || Math.abs(x) > 84) continue;
    if (z > 32 && rnd() < 0.5) { tree(x, z, rnd() < 0.5 ? 'leaf' : 'pine'); continue; }
    if (z < 32 && rnd() < 0.55) palm(x, z);
  }
  // 파라솔 + 수건
  const UMB = [[1, 0.5, 0.5], [0.45, 0.7, 1], [1, 0.85, 0.35], [0.6, 0.9, 0.6], [1, 0.6, 0.85]];
  for (let k = 0; k < 9; k++) {
    const x = -60 + k * 15 + rnd() * 5, z = 1 + rnd() * 3, y = height(x, z);
    g.box(x, y + 1.1, z, 0.08, 2.2, 0.08, [0.9, 0.9, 0.9]);
    g.cone(x, y + 2.0, z, 1.7, 0.7, 10, UMB[k % UMB.length]);
    g.box(x + 1.3, y + 0.03, z + 0.4, 1, 0.05, 1.9, UMB[(k + 2) % UMB.length], rnd());
    colliders.push([x, z, 0.3]);
  }
  // 등대
  { const x = 76, z = -3, y = height(x, z);
    g.blob(x, y - 0.3, z, 4.5, [0.55, 0.55, 0.58], rnd, 0.45);
    for (let k = 0; k < 6; k++) g.cone(x, y + 1 + k * 1.6, z, 1.5 - k * 0.12, 1.6, 12, k % 2 ? [0.85, 0.25, 0.25] : [0.98, 0.98, 0.98], 0, 1.5 - (k + 1) * 0.12);
    g.box(x, y + 11.3, z, 1.3, 1.0, 1.3, [1, 0.92, 0.6], 0, 0, 1.4);
    g.cone(x, y + 11.8, z, 1.1, 1.1, 10, [0.3, 0.3, 0.35]);
    lamps.push([x, y + 11.3, z]); colliders.push([x, z, 2.4]);
    me3.light = [x, y + 11.3, z]; }
  // 바위
  for (let k = 0; k < 30; k++) { const x = 55 + rnd() * 30, z = -6 + rnd() * 14; g.blob(x, height(x, z), z, 0.7 + rnd() * 1.4, [0.5, 0.5, 0.52], rnd, 0.6); }
  // 잔교 (바다 위 나무 다리)
  for (let k = 0; k < 26; k++) { const z = 3 - k * 0.9; g.box(-30, 0.45, z, 2.4, 0.12, 0.8, k % 2 ? [0.62, 0.48, 0.34] : [0.68, 0.52, 0.38]); if (k % 4 === 0) for (const s of [-1.1, 1.1]) g.box(-30 + s, -0.6, z, 0.16, 2.4, 0.16, [0.4, 0.32, 0.25]); }
  g.box(-30, 1.1, 3 - 25 * 0.9, 2.4, 0.1, 0.1, [0.55, 0.42, 0.3]);
  me3.deck = { x0: -30, z0: 3, ux: 0, uz: -1, len: 23 };
  // 마을 집
  const WALL = [[1, 0.95, 0.88], [0.85, 0.93, 1], [1, 0.9, 0.82], [0.92, 1, 0.92], [1, 0.88, 0.92]], ROOF = [[0.3, 0.5, 0.8], [0.85, 0.45, 0.3], [0.35, 0.6, 0.65], [0.75, 0.35, 0.4]];
  for (let k = 0; k < 8; k++) {
    const x = -56 + k * 16, z = 40 + (k % 2) * 4, y = height(x, z), wc = WALL[k % WALL.length], rc = ROOF[k % ROOF.length];
    g.box(x, y + 1.4, z, 5, 3, 4.4, wc);
    g.quad([x - 2.8, y + 2.9, z - 2.5], [x + 2.8, y + 2.9, z - 2.5], [x + 2.8, y + 4.6, z], [x - 2.8, y + 4.6, z], rc);
    g.quad([x + 2.8, y + 2.9, z + 2.5], [x - 2.8, y + 2.9, z + 2.5], [x - 2.8, y + 4.6, z], [x + 2.8, y + 4.6, z], rc);
    g.tri([x - 2.5, y + 2.9, z - 2.2], [x - 2.5, y + 2.9, z + 2.2], [x - 2.5, y + 4.6, z], wc); g.tri([x + 2.5, y + 2.9, z + 2.2], [x + 2.5, y + 2.9, z - 2.2], [x + 2.5, y + 4.6, z], wc);
    g.box(x, y + 0.9, z - 2.25, 0.9, 1.8, 0.1, [0.55, 0.38, 0.28]);
    for (const s of [-1.5, 1.5]) g.box(x + s, y + 1.8, z - 2.25, 0.9, 0.8, 0.1, [1, 0.85, 0.5], 0, 0, 1);
    colliders.push([x, z, 3.2]);
  }
  // 배 두 척
  for (const [x, z] of [[-8, -30], [28, -48]]) { g.box(x, 0.15, z, 1.6, 0.6, 4, [0.6, 0.4, 0.3]); g.box(x, 2, z, 0.1, 3.6, 0.1, [0.9, 0.9, 0.85]); g.tri([x, 3.6, z], [x, 0.7, z], [x, 0.9, z + 1.8], [1, 1, 0.95]); }
}

// 🌻 해바라기 들판: 풍차 · 빨간 헛간 · 해바라기 밭 · 밀 · 건초
function buildField(g, rnd, free, tree) {
  for (let k = 0; k < 260; k++) {
    const x = (rnd() - 0.5) * 176, z = (rnd() - 0.5) * 176;
    if (!free(x, z, 4) || rnd() > 0.45) continue;
    tree(x, z, rnd() < 0.7 ? 'leaf' : 'cherry');
  }
  // 해바라기 밭
  for (const [px, pz] of [[22, -36], [42, 8], [-6, 22], [-48, -40], [30, 36]]) {
    for (let k = 0; k < 70; k++) {
      const x = px + (rnd() - 0.5) * 14, z = pz + (rnd() - 0.5) * 10;
      if (!free(x, z, 1.8)) continue;
      const y = height(x, z), h = 1.4 + rnd() * 0.7, face = rnd() * 0.6 - 0.3;
      g.box(x, y + h / 2, z, 0.08, h, 0.08, [0.3, 0.55, 0.25], 0, 0.3);
      g.box(x, y + h, z, 0.62, 0.62, 0.06, [1, 0.82, 0.15], face, 0.4);
      g.box(x, y + h, z - 0.04, 0.28, 0.28, 0.06, [0.4, 0.25, 0.12], face, 0.4);
      g.box(x + 0.15, y + h * 0.55, z, 0.3, 0.06, 0.14, [0.35, 0.6, 0.28], 0, 0.3);
    }
  }
  // 밀 이삭
  for (let k = 0; k < 900; k++) {
    const x = (rnd() - 0.5) * 160, z = (rnd() - 0.5) * 160;
    if (!free(x, z, 2) || Math.sin(x * 0.06 + 1) * Math.cos(z * 0.05 - 0.5) < 0.25) continue;
    g.cone(x, height(x, z), z, 0.12, 0.7 + rnd() * 0.4, 4, [0.9, 0.76, 0.38], 0.8);
  }
  // 풍차
  { const x = -30, z = 14, y = height(x, z);
    g.cone(x, y, z, 2.6, 9, 10, [0.96, 0.93, 0.86], 0, 1.5);
    g.cone(x, y + 9, z, 2.0, 2.4, 10, [0.75, 0.35, 0.3]);
    g.box(x, y + 1.1, z - 2.45, 1.1, 2.2, 0.2, [0.55, 0.38, 0.26]);
    for (const hh of [4, 6.5]) g.box(x, y + hh, z - 2.0, 0.8, 0.8, 0.2, [1, 0.85, 0.5], 0, 0, 1);
    colliders.push([x, z, 2.9]); me3.mill = [x, y + 8.4, z - 2.3];
    if (!figs.blades) { const q = new Geo(); q.box(0, 0, 0, 0.5, 0.5, 0.5, [0.45, 0.32, 0.22]); for (let i = 0; i < 4; i++) { const a = i * Math.PI / 2; q.box(Math.cos(a) * 3.1, Math.sin(a) * 3.1, -0.1, i % 2 ? 0.7 : 5.6, i % 2 ? 5.6 : 0.7, 0.08, [0.95, 0.92, 0.85]); } figs.blades = upload(q); } }
  // 빨간 헛간 + 건초
  { const x = 36, z = 22, y = height(x, z);
    g.box(x, y + 2.2, z, 8, 4.4, 6, [0.72, 0.2, 0.18]);
    g.quad([x - 4.3, y + 4.4, z - 3.3], [x + 4.3, y + 4.4, z - 3.3], [x + 4.3, y + 6.6, z], [x - 4.3, y + 6.6, z], [0.4, 0.36, 0.34]);
    g.quad([x + 4.3, y + 4.4, z + 3.3], [x - 4.3, y + 4.4, z + 3.3], [x - 4.3, y + 6.6, z], [x + 4.3, y + 6.6, z], [0.4, 0.36, 0.34]);
    g.tri([x - 4, y + 4.4, z - 3], [x - 4, y + 4.4, z + 3], [x - 4, y + 6.6, z], [0.72, 0.2, 0.18]); g.tri([x + 4, y + 4.4, z + 3], [x + 4, y + 4.4, z - 3], [x + 4, y + 6.6, z], [0.72, 0.2, 0.18]);
    g.box(x, y + 1.5, z - 3.02, 2.6, 3, 0.1, [0.95, 0.93, 0.88]); g.box(x, y + 1.5, z - 3.06, 2.2, 2.6, 0.1, [0.6, 0.18, 0.15]);
    colliders.push([x, z, 4.8]);
    for (let k = 0; k < 7; k++) { const hx = x - 8 + rnd() * 16, hz = z - 9 - rnd() * 5; if (!free(hx, hz, 2)) continue; g.cone(hx, height(hx, hz), hz, 0.75, 1.1, 8, [0.92, 0.78, 0.4], 0, 0.75); g.cone(hx, height(hx, hz) + 1.1, hz, 0.75, 0.01, 8, [0.85, 0.7, 0.35]); colliders.push([hx, hz, 0.8]); } }
  // 나무 울타리 (길 바깥쪽)
  for (let k = 0; k < 90; k++) { const t = k / 90 * Math.PI * 2, p = pathPt(t), q = pathPt(t + 0.01), nx = -(q[1] - p[1]), nz = q[0] - p[0], l = Math.hypot(nx, nz); if (k % 9 > 5) continue; const x = p[0] - nx / l * 3.2, z = p[1] - nz / l * 3.2, y = height(x, z); g.box(x, y + 0.45, z, 0.12, 0.9, 0.12, [0.62, 0.46, 0.32]); g.box(x, y + 0.7, z, 0.06, 0.1, 2.2, [0.68, 0.52, 0.36], Math.atan2(q[0] - p[0], q[1] - p[1])); }
}
// ❄️ 눈꽃 마을: 눈 덮인 소나무 · 통나무 오두막(굴뚝 연기) · 눈사람
// ⛰️ 단풍 산골: 단풍·소나무 숲, 광석 바위, 옛 광산, 온천, 산장
function buildMount(g, rnd, free, tree) {
  for (let k = 0; k < 560; k++) {
    const x = (rnd() - 0.5) * 176, z = (rnd() - 0.5) * 176;
    if (!free(x, z, 4) || rnd() > 0.55) continue;
    tree(x, z, rnd() < 0.55 ? 'maple' : rnd() < 0.6 ? 'pine' : 'leaf');
  }
  // 광석 바위 (반짝이 박힘)
  for (let k = 0; k < 40; k++) {
    const x = (rnd() - 0.5) * 150, z = (rnd() - 0.5) * 150; if (!free(x, z, 2.5) || colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 1.5)) continue;
    const y = height(x, z), s = 0.9 + rnd() * 0.7, rc = [0.55, 0.52, 0.5];
    g.blob(x, y + 0.15, z, s, rc, rnd, 0.7); g.blob(x - s * 0.5, y + 0.05, z + s * 0.4, s * 0.55, rc.map(v => v * 0.9), rnd, 0.6);
    for (let q = 0; q < 7; q++) { const a = q * 0.9 + rnd(); g.box(x + Math.cos(a) * s * 0.75, y + 0.2 + rnd() * s * 0.6, z + Math.sin(a) * s * 0.75, 0.16, 0.16, 0.16, q % 3 ? [0.9, 0.6, 0.35] : [1, 0.88, 0.4], a, 0, 0.7); }
    rockList.push({ i: rockList.length, x, z, y, s, ore: true }); colliders.push([x, z, 0.7 + s * 0.2]);
  }
  // 옛 광산 입구 (산비탈) + 수레 길
  const mv = VIEWS.find(v => v.id === 17) || { x: -45, z: -25 }, mx = mv.x * 1.32, mz = mv.z * 1.32, my = height(mx, mz), ma = Math.atan2(-mx, -mz);
  const P = (a, b, c) => [mx + a * Math.cos(ma) + c * Math.sin(ma), my + b, mz - a * Math.sin(ma) + c * Math.cos(ma)];
  g.blob(mx, my + 1.2, mz, 5.5, [0.5, 0.47, 0.44], rnd, 0.8);
  { const d = P(0, 1.3, 3.6); g.box(d[0], d[1], d[2], 2.6, 2.6, 2.4, [0.06, 0.05, 0.06], ma); }
  for (const s of [-1.45, 1.45]) { const q = P(s, 1.4, 4.9); g.box(q[0], q[1], q[2], 0.3, 2.8, 0.3, [0.5, 0.34, 0.22], ma); }
  { const q = P(0, 2.9, 4.9); g.box(q[0], q[1], q[2], 3.4, 0.3, 0.34, [0.5, 0.34, 0.22], ma); const l = P(0, 2.5, 5.1); g.box(l[0], l[1], l[2], 0.3, 0.3, 0.3, [1, 0.8, 0.45], ma, 0, 1); lamps.push(l); }
  for (let i = 0; i < 10; i++) { const q = P(0, 0.05, 5.4 + i * 1.1); q[1] = height(q[0], q[2]) + 0.05; for (const s of [-0.5, 0.5]) { const r = P(s, 0, 5.4 + i * 1.1); g.box(r[0], q[1] + 0.06, r[2], 0.08, 0.08, 1.1, [0.45, 0.45, 0.5], ma); } g.box(q[0], q[1], q[2], 1.4, 0.08, 0.22, [0.45, 0.32, 0.22], ma); }
  { const q = P(1.8, 0, 8); q[1] = height(q[0], q[2]); g.box(q[0], q[1] + 0.55, q[2], 1.1, 0.7, 1.6, [0.45, 0.32, 0.22], ma); g.blob(q[0], q[1] + 1.0, q[2], 0.55, [0.6, 0.55, 0.5], rnd, 0.6); for (let k = 0; k < 4; k++) g.box(q[0] + (k % 2 - 0.5) * 0.4, q[1] + 1.15, q[2] + (k - 1.5) * 0.3, 0.15, 0.15, 0.15, [1, 0.85, 0.4], k, 0, 0.6); colliders.push([q[0], q[2], 1.1]); }
  colliders.push([mx, mz, 5.2]); mineDoor = P(0, 0, 6.6);
  // 온천: 돌 테두리 + 따뜻한 물 + 김
  const sv = VIEWS.find(v => v.id === 16) || { x: 30, z: -30 }, sx = sv.x * 0.78, sz = sv.z * 0.78, sy = height(sx, sz);
  me3.springs = [[sx, sy + 0.25, sz]];
  g.cone(sx, sy + 0.18, sz, 3.1, 0.02, 18, [0.35, 0.78, 0.78], 0, 0); g.cone(sx, sy + 0.2, sz, 2.6, 0.01, 18, [0.55, 0.9, 0.88], 0, 0);
  for (let k = 0; k < 16; k++) { const a = k / 16 * 6.283, r = 3.2 + rnd() * 0.3; g.blob(sx + Math.cos(a) * r, sy + 0.2, sz + Math.sin(a) * r, 0.45 + rnd() * 0.25, [0.55, 0.53, 0.52], rnd, 0.6); }
  { const y = sy; g.box(sx + 4.6, y + 1.0, sz, 0.12, 2, 0.12, [0.5, 0.36, 0.25]); g.box(sx + 4.6, y + 1.9, sz, 1.4, 0.6, 0.08, [0.85, 0.7, 0.5], Math.PI / 2); }
  colliders.push([sx, sz, 3.0]);
  // 계곡 다리 (호수 위)
  { const bx = LAKE.x, bz = LAKE.z + 10.5; for (let i = -5; i <= 5; i++) { const x = bx + i * 0.9, y = 0.55 + Math.cos(i / 5 * 1.2) * 0.5; g.box(x, y, bz, 0.85, 0.12, 2.0, [0.72, 0.3, 0.22]); if (i % 2 === 0) for (const s of [-1, 1]) g.box(x, y + 0.5, bz + s * 0.95, 0.1, 1.0, 0.1, [0.72, 0.3, 0.22]); } g.box(bx, 1.55, bz - 0.95, 9.5, 0.08, 0.08, [0.72, 0.3, 0.22]); g.box(bx, 1.55, bz + 0.95, 9.5, 0.08, 0.08, [0.72, 0.3, 0.22]); }
  // 산장 두 채
  for (const [x, z, ry] of [[26, 34, -0.5], [-6, -44, 2.6]]) {
    if (colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 3)) continue;
    const y = height(x, z), cs = Math.cos(ry), sn = Math.sin(ry), Q = (a, b, c) => [x + a * cs + c * sn, y + b, z - a * sn + c * cs];
    g.box(x, y + 1.3, z, 5.0, 2.6, 4.2, [0.6, 0.42, 0.28], ry);
    for (let i = 0; i < 4; i++) g.box(x, y + 0.3 + i * 0.65, z, 5.2, 0.14, 4.4, [0.48, 0.32, 0.2], ry);
    g.quad(Q(-2.9, 2.6, -2.5), Q(2.9, 2.6, -2.5), Q(2.9, 4.5, 0), Q(-2.9, 4.5, 0), [0.62, 0.22, 0.18]);
    g.quad(Q(2.9, 2.6, 2.5), Q(-2.9, 2.6, 2.5), Q(-2.9, 4.5, 0), Q(2.9, 4.5, 0), [0.62, 0.22, 0.18]);
    g.tri(Q(-2.5, 2.6, -2.1), Q(-2.5, 2.6, 2.1), Q(-2.5, 4.5, 0), [0.6, 0.42, 0.28]); g.tri(Q(2.5, 2.6, 2.1), Q(2.5, 2.6, -2.1), Q(2.5, 4.5, 0), [0.6, 0.42, 0.28]);
    const d = Q(0, 0.9, -2.15); g.box(d[0], d[1], d[2], 1, 1.8, 0.1, [0.38, 0.24, 0.16], ry);
    for (const s of [-1.5, 1.5]) { const w = Q(s, 1.6, -2.15); g.box(w[0], w[1], w[2], 0.9, 0.8, 0.1, [1, 0.8, 0.45], ry, 0, 1); }
    const wp = Q(3.2, 0.5, 0); g.box(wp[0], wp[1], wp[2], 0.9, 1.0, 1.8, [0.55, 0.38, 0.24], ry);   // 장작 더미
    for (let i = 0; i < 3; i++) { const l = Q(3.2, 0.25 + i * 0.3, -0.92); g.cone(l[0], l[1], l[2], 0.14, 0.02, 6, [0.85, 0.7, 0.45]); }
    lamps.push([d[0], d[1] + 0.8, d[2]]); colliders.push([x, z, 3.2]);
  }
  // 돌탑
  for (let k = 0; k < 8; k++) { const x = (rnd() - 0.5) * 130, z = (rnd() - 0.5) * 130; if (!free(x, z, 2.5)) continue; const y = height(x, z); let yy = y; for (let i = 0; i < 4; i++) { const s = 0.5 - i * 0.09; g.blob(x, yy + s * 0.5, z, s, [0.62, 0.6, 0.58], rnd, 0.55); yy += s * 0.85; } colliders.push([x, z, 0.6]); }
}
// ⛏️ 옛 광산 동굴: 광석 바위 가득 · 수정 · 종유석 · 횃불 (산골 광산 입구에서 E)
function buildCave(g, rnd) {
  for (let k = 0; k < 70; k++) {
    const a = rnd() * 6.283, d = 4 + rnd() * 18, x = Math.cos(a) * d * 1.1, z = Math.sin(a) * d; if (pathDist(x, z) < 2 || Math.hypot(x, z - 20) < 4 || Math.hypot(x, z + 16.5) < 4.5) continue;
    if (rockList.some(r => Math.hypot(r.x - x, r.z - z) < 2.4)) continue;
    const y = height(x, z), s = 0.8 + rnd() * 0.8, rc = [0.45, 0.42, 0.42], gem = k % 5 === 0;
    g.blob(x, y + 0.15, z, s, rc, rnd, 0.75);
    for (let q = 0; q < 7; q++) { const b = q * 0.9 + rnd(); g.box(x + Math.cos(b) * s * 0.75, y + 0.2 + rnd() * s * 0.6, z + Math.sin(b) * s * 0.75, 0.17, 0.17, 0.17, gem ? [0.6, 0.85, 1] : q % 3 ? [0.9, 0.6, 0.35] : [1, 0.88, 0.4], b, 0, 0.9); }
    rockList.push({ i: rockList.length, x, z, y, s, ore: true }); colliders.push([x, z, 0.7 + s * 0.2]);
  }
  // 수정 무리 (빛남)
  for (let k = 0; k < 18; k++) { const a = rnd() * 6.283, d = 20 + rnd() * 5, x = Math.cos(a) * d * 1.1, z = Math.sin(a) * d, y = height(x, z) - 0.3, col = [[0.55, 0.8, 1], [0.85, 0.6, 1], [0.6, 1, 0.85]][k % 3];
    for (let q = 0; q < 4; q++) g.cone(x + (rnd() - 0.5), y, z + (rnd() - 0.5), 0.18 + rnd() * 0.15, 1 + rnd() * 1.4, 5, col, 0, 0); lamps.push([x, y + 1.2, z]); }
  // 종유석 · 석순
  for (let k = 0; k < 120; k++) { const a = rnd() * 6.283, d = rnd() * 26, x = Math.cos(a) * d * 1.1, z = Math.sin(a) * d; if (pathDist(x, z) < 1.8) continue;
    const top = 9 + Math.sin(x * 0.3) * 1.5; g.cone(x, top, z, 0.2 + rnd() * 0.4, -(1 + rnd() * 3), 6, [0.42, 0.38, 0.36]);
    if (k % 4 === 0 && Math.hypot(x, z + 16.5) > 4 && !rockList.some(r => Math.hypot(r.x - x, r.z - z) < 2)) { g.cone(x, height(x, z) - 0.1, z, 0.25 + rnd() * 0.3, 0.8 + rnd() * 1.6, 6, [0.5, 0.46, 0.42]); colliders.push([x, z, 0.4]); } }
  // 천장
  for (let j = -6; j <= 6; j++) for (let i = -7; i <= 7; i++) { const x = i * 4.4, z = j * 4.4; g.box(x, 9.4 + Math.sin(x * 0.3 + z * 0.2) * 1.2, z, 4.6, 0.6, 4.6, [0.3, 0.27, 0.26]); }
  // 🗝️ 고대 유적 입구 (돌문)
  { const y = height(0, -17.5); for (const s of [-1, 1]) { g.box(s * 1.7, y + 1.8, -17.5, 0.8, 3.6, 0.8, [0.5, 0.47, 0.5]); for (let k = 0; k < 3; k++) g.box(s * 2.11, y + 0.8 + k * 1.1, -17.5, 0.04, 0.35, 0.35, [0.5, 0.9, 1], 0, 0, 1); } g.box(0, y + 3.8, -17.5, 4.4, 0.7, 1.0, [0.5, 0.47, 0.5]); g.box(0, y + 1.6, -17.75, 2.6, 3.2, 0.1, [0.05, 0.08, 0.12]); g.box(0, y + 3.8, -16.95, 0.6, 0.4, 0.05, [0.5, 0.9, 1], 0, 0, 1); lamps.push([0, y + 2.5, -16.5]); colliders.push([-1.7, -17.5, 0.6], [1.7, -17.5, 0.6], [0, -18.2, 1]); }
  // 버팀목 · 수레 · 나가는 곳
  for (let k = 0; k < 10; k++) { const t = k / 10 * 6.283, p = pathPt(t), y = height(p[0], p[1]); for (const s of [-1.6, 1.6]) { const q = pathPt(t + 0.0001), nx = -(q[1] - p[1]), nz = q[0] - p[0], l = Math.hypot(nx, nz) || 1; g.box(p[0] + nx / l * s, y + 1.6, p[1] + nz / l * s, 0.25, 3.2, 0.25, [0.45, 0.32, 0.22]); } }
  g.box(0, 1.6, 23.5, 3.2, 3.2, 0.3, [0.85, 0.75, 0.55], 0, 0, 0.9); g.box(0, 3.4, 23.3, 3.8, 0.3, 0.4, [0.45, 0.32, 0.22]);
  g.box(3, height(3, 16) + 0.5, 16, 1.2, 0.8, 1.8, [0.45, 0.32, 0.22]); g.blob(3, height(3, 16) + 1.0, 16, 0.6, [0.5, 0.45, 0.4], rnd, 0.6); colliders.push([3, 16, 1.1]);
}
function buildSnow(g, rnd, free, tree) {
  for (let k = 0; k < 520; k++) {
    const x = (rnd() - 0.5) * 176, z = (rnd() - 0.5) * 176;
    if (!free(x, z, 4) || rnd() > 0.6) continue;
    tree(x, z, rnd() < 0.85 ? 'snowpine' : 'pine');
  }
  me3.chims = [];
  for (const [x, z, ry] of [[22, 30, 0.3], [36, 24, -0.4], [28, 40, 0.1], [-38, 30, 0.6], [-30, -40, 2.8]]) {
    if (colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 3)) continue;
    const y = height(x, z), cs = Math.cos(ry), sn = Math.sin(ry), P = (a, b, c) => [x + a * cs + c * sn, y + b, z - a * sn + c * cs];
    g.box(x, y + 1.4, z, 5.4, 2.8, 4.4, [0.55, 0.36, 0.24], ry);
    for (let i = 0; i < 4; i++) g.box(x, y + 0.35 + i * 0.7, z, 5.6, 0.12, 4.6, [0.45, 0.3, 0.2], ry);
    g.quad(P(-3, 2.8, -2.6), P(3, 2.8, -2.6), P(3, 4.8, 0), P(-3, 4.8, 0), [0.96, 0.97, 1]);
    g.quad(P(3, 2.8, 2.6), P(-3, 2.8, 2.6), P(-3, 4.8, 0), P(3, 4.8, 0), [0.96, 0.97, 1]);
    g.tri(P(-2.7, 2.8, -2.2), P(-2.7, 2.8, 2.2), P(-2.7, 4.8, 0), [0.55, 0.36, 0.24]); g.tri(P(2.7, 2.8, 2.2), P(2.7, 2.8, -2.2), P(2.7, 4.8, 0), [0.55, 0.36, 0.24]);
    const d = P(0, 0.9, -2.25); g.box(d[0], d[1], d[2], 1, 1.8, 0.1, [0.4, 0.26, 0.18], ry);
    for (const s of [-1.6, 1.6]) { const w = P(s, 1.7, -2.25); g.box(w[0], w[1], w[2], 0.9, 0.8, 0.1, [1, 0.8, 0.45], ry, 0, 1); }
    const ch = P(1.6, 4.6, 0.9); g.box(ch[0], ch[1], ch[2], 0.6, 1.6, 0.6, [0.5, 0.45, 0.45], ry);
    me3.chims.push([ch[0], ch[1] + 0.9, ch[2]]); lamps.push([d[0], d[1] + 0.8, d[2]]);
    colliders.push([x, z, 3.4]);
  }
  for (let k = 0; k < 9; k++) {
    const x = (rnd() - 0.5) * 140, z = (rnd() - 0.5) * 140; if (!free(x, z, 3)) continue;
    const y = height(x, z);
    g.blob(x, y + 0.6, z, 0.75, [0.97, 0.98, 1], rnd); g.blob(x, y + 1.55, z, 0.52, [0.97, 0.98, 1], rnd); g.blob(x, y + 2.25, z, 0.38, [0.97, 0.98, 1], rnd);
    g.cone(x, y + 2.25, z - 0.35, 0.07, -0.35, 5, [1, 0.5, 0.15]); g.box(x, y + 1.9, z, 0.85, 0.12, 0.85, [0.85, 0.25, 0.3]);
    for (const s of [-0.13, 0.13]) g.box(x + s, y + 2.35, z - 0.34, 0.07, 0.07, 0.05, [0.1, 0.1, 0.1]);
    colliders.push([x, z, 0.9]);
  }
}
// ---------- 열기 / 닫기 ----------
function ensure() {
  if (cv) return true;
  cv = document.getElementById('walkCv'); hud = document.getElementById('walkHud'); hc = hud.getContext('2d');
  gl = cv.getContext('webgl', { antialias: true, alpha: false, preserveDrawingBuffer: true });
  if (!gl) { OH().toast('이 컴퓨터에서는 3D 화면을 켤 수 없어요', true); cv = null; return false; }
  try { P_LIT = compile(VS_LIT, FS_LIT); P_SKY = compile(VS_SKY, FS_SKY); P_WATER = compile(VS_WATER, FS_WATER); P_PT = compile(VS_PT, FS_PT); }
  catch (e) { console.error(e); OH().toast('3D 화면을 준비하지 못했어요', true); cv = null; return false; }
  cv.addEventListener('click', () => { if (open && document.pointerLockElement !== cv) cv.requestPointerLock && cv.requestPointerLock(); });
  cv.addEventListener('mousedown', e => { dragging = true; lastMX = e.clientX; lastMY = e.clientY; });
  addEventListener('mouseup', () => { dragging = false; });
  addEventListener('mousemove', e => {
    if (!open) return;
    let dx = 0, dy = 0;
    if (document.pointerLockElement === cv) { dx = e.movementX; dy = e.movementY; }
    else if (dragging) { dx = e.clientX - lastMX; dy = e.clientY - lastMY; lastMX = e.clientX; lastMY = e.clientY; }
    if (dx || dy) me3.lookAt = performance.now();
    me3.yaw -= dx * 0.0026; me3.pitch = Math.max(-1.35, Math.min(1.35, me3.pitch - dy * 0.0026));
  });
  addEventListener('keydown', e => {
    if (!open) return;
    const k = e.key.toLowerCase();
    if (e.key === 'Escape' && (panel || dlg)) { closePanel(); dlg = null; return; }
    if (k === 'i' && !e.repeat && !(e.target && /INPUT|TEXTAREA|SELECT/.test(e.target.tagName))) { panel ? closePanel() : openPanel('bag'); return; }
    if (e.key === 'Escape') { if (document.pointerLockElement !== cv) closeWalk(); return; }
    if (e.target && /INPUT|TEXTAREA|SELECT/.test(e.target.tagName)) return;
    if (['w', 'a', 's', 'd', 'arrowup', 'arrowdown', 'arrowleft', 'arrowright', 'shift', 'q', 'e'].includes(k)) { keys.add(k); e.preventDefault(); }
    if (e.repeat) return;
    if (k === 'e') { e.preventDefault(); interact(); }
    if (k === ' ') { e.preventDefault(); if (!me3.jy && !me3.jv && !boat && surv.e > 2) { me3.sit = null; me3.jv = 5.6; surv.e = Math.max(0, surv.e - 1.5); } }
    if (k === '0') { gfxHi = !gfxHi; slowT = 0; localStorage.setItem('ourhome.gfx', gfxHi ? 'hi' : 'lo'); say(gfxHi ? '✨ 그래픽 좋게 (진짜 그림자)' : '⚡ 그래픽 가볍게'); }
    if (k === 'v') { cam3 = !cam3; localStorage.setItem('ourhome.cam3', cam3 ? '1' : '0'); say(cam3 ? '🎥 내 캐릭터가 보이는 시점' : '👀 내 눈으로 보는 시점'); }
    if (k === 'q') { const ks = Object.keys(C.SEEDS), cur = OH().seed ? OH().seed() : ks[0], nx = ks[(ks.indexOf(cur) + 1) % ks.length]; OH().setSeed && OH().setSeed(nx); say(`🌱 심을 씨앗: ${C.SEEDS[nx].icon} ${C.SEEDS[nx].name} (${C.SEEDS[nx].cost}코인)`); }
    if (k === 'r' && panel && panel.tab === 'yard') { yardRot = (yardRot + 1) % 4; renderPanel(); return; }
    if (k === 'r') { auto = !auto; me3.sit = null; if (auto) { let b = 0, bd = 1e9; PATH.forEach((p, i) => { const d = Math.hypot(p[0] - me3.x, p[1] - me3.z); if (d < bd) { bd = d; b = i; } }); const f = fwd(), nx = PATH[(b + 3) % PATH.length]; autoI = (f[0] * (nx[0] - PATH[b][0]) + f[2] * (nx[1] - PATH[b][1])) >= 0 ? 1 : -1; me3.autoAt = b; } say(auto ? '🚶 자동 산책을 시작해요 · 마우스로 둘러보세요 (R 또는 걷기 키로 멈춤)' : '🚶 자동 산책을 멈췄어요'); }
    if (k === 'f') { eatSomething(); return; }
    if (k === 'g') { gatherHit(); return; }
    if (k === 'k') { bikeToggle(); return; }
    if (k === 'p') { couplePhoto(); return; }
    if (k === 'y') { if (PL !== 'valley' || indoor) { say('🏡 마당은 🌳 골짜기 우리집 왼쪽에 있어요'); return; } if (panel && panel.tab === 'yard') closePanel(); else openPanel('yard'); return; }
    if (k === 'u') { if (panel && panel.tab === 'look') closePanel(); else openPanel('look'); return; }
    if (k === 'c') { if (panel && panel.tab === 'craft') closePanel(); else openPanel('craft'); return; }
    if (k === 'b') { if (!indoor) { say(PL === 'valley' ? '🏠 우리집 문 앞에서 E로 들어가서 꾸며요' : '🏠 꾸미기는 🌳 골짜기의 우리집 안에서 해요'); return; } if (panel && panel.tab === 'deco') closePanel(); else openPanel('deco'); return; }
    if (k === 'm') { if (panel && panel.tab === 'travel') closePanel(); else openPanel('travel'); return; }
    if (k === 't') { if (moodManual && mood === 'night') { moodManual = false; mood = moodNow(); say('🕰️ 실제 시간을 따라가요'); } else { if (!moodManual) { moodManual = true; mood = 'day'; } else mood = MOOD_KEYS[(MOOD_KEYS.indexOf(mood) + 1) % 3]; say(MOODS[mood].name + ' 로 바꿨어요 (T: 다음 · 밤 다음엔 실제 시간)'); } }
    if (k === 'f') { const d = fwd(); addRipple(me3.x + d[0] * 6, me3.z + d[2] * 6, true); }
    if (/^[1-5]$/.test(k)) { myEm = { e: EMS[+k - 1], at: performance.now() }; liveAt = 0; chime(+k); emoteAct(+k); }
  });
  addEventListener('keyup', e => keys.delete(e.key.toLowerCase()));
  addEventListener('resize', () => open && size());
  document.getElementById('walkExit').onclick = closeWalk;
  const lb = document.getElementById('walkLook'); if (lb) lb.onclick = () => { if (panel && panel.tab === 'look') closePanel(); else { cam3 = true; openPanel('look'); } };
  return true;
}
function size() {
  const r = cv.getBoundingClientRect(), dpr = Math.min(2, window.devicePixelRatio || 1);
  cv.width = Math.max(320, Math.round(r.width * dpr)); cv.height = Math.max(200, Math.round(r.height * dpr));
  hud.width = cv.width; hud.height = cv.height;
}
function openWalk() {
  const o = OH(); if (!o || !o.me()) return;
  if (!ensure()) return;
  o.setWalk(true);
  document.getElementById('walk').classList.remove('hide');
  size();
  if (!built) { try { PATH = makePath(); VIEWS = makeViews(); buildWorld(); } catch (e) { console.error(e); o.toast('3D 화면을 만들지 못했어요', true); closeWalk(); return; } }
  open = true; mood = moodNow(); moodManual = false; keys.clear(); localStorage.setItem('ourhome.main3d', '1');
  lifeSetup();
  if (!me3.placed) { me3.placed = true; me3.x = 0; me3.z = 47; me3.yaw = 0; }
  say('🌳 마우스로 둘러보고 WASD로 걸어요 · 클릭하면 마우스가 화면에 고정돼요');
  vmailCheck();
  setTimeout(() => { const nw = walkNews(); if (nw.length) say(nw.join(' · ')); }, 4500);
  if (!localStorage.getItem('ourhome.look')) setTimeout(() => { if (open && !panel) { openPanel('look'); say('👗 처음이네요! 남자·여자, 머리·옷·모자를 골라요 (나중에 U 키나 👗)'); } }, 1200);
  ambience(true);
  lastT = performance.now();
  cancelAnimationFrame(raf); raf = requestAnimationFrame(frame); xrSetup();
}
function closeWalk() {
  if (!open) return;
  localStorage.setItem('ourhome.main3d', '0'); setTimeout(() => { if (!open) OH().toast('🌳 3D 세상 버튼으로 언제든 돌아가요'); }, 100);
  open = false; if (SND.on) SND.out.gain.setTargetAtTime(0, SND.a.currentTime, 0.2); keys.clear(); me3.sit = null; closePanel(); if (boat) { boats[PL] = { x: boat.x, z: boat.z, yaw: boat.yaw }; boat = null; const s = shoreNear(); if (s) { me3.x = s[0]; me3.z = s[1]; } else { const p = pathPt(Math.PI / 2); me3.x = p[0]; me3.z = p[1]; } } fishing = null; dlg = null;
  if (document.pointerLockElement === cv) document.exitPointerLock();
  document.getElementById('walk').classList.add('hide');
  ambience(false);
  OH().act('walkLive', { off: 1 });
  OH().setWalk(false);
}
window.openWalk = openWalk;
window.__walkMe = me3;   // 테스트용 (위치 확인)
window.__walkViews = VIEWS;

// =====================================================================
// 🏡 마당 꾸미기 · 💌 주민 편지 · 🏛️ 전시관 안 · 🗝️ 고대 유적 · 🌑 그림자
// =====================================================================
const mk3 = f => { const q = new Geo(); f(q); return upload(q); };
function specialMeshes() {
  if (figs.chest) return;
  figs.shadow = mk3(q => q.sphere(0, 0, 0, 1, [1, 1, 1], 0.02, 16));
  figs.chest = mk3(q => { q.box(0, 0.3, 0, 1.0, 0.6, 0.7, [0.6, 0.38, 0.2]); q.sphere(0, 0.6, 0, 0.5, [0.62, 0.4, 0.22], 0.55, 12, 1.0); for (const s of [-0.38, 0.38]) q.box(s, 0.45, 0, 0.1, 0.92, 0.74, [0.85, 0.7, 0.3]); q.box(0, 0.55, -0.37, 0.18, 0.22, 0.06, [1, 0.85, 0.35], 0, 0, 0.5); });
  figs.chestO = mk3(q => { q.box(0, 0.3, 0, 1.0, 0.6, 0.7, [0.5, 0.32, 0.18]); q.box(0, 0.58, 0, 0.86, 0.04, 0.56, [0.15, 0.1, 0.06]); q.box(0, 0.95, 0.42, 1.0, 0.7, 0.12, [0.6, 0.38, 0.2]); for (const s of [-0.38, 0.38]) q.box(s, 0.3, 0, 0.1, 0.62, 0.74, [0.85, 0.7, 0.3]); });
  figs.pot = mk3(q => { q.sphere(0, 0.38, 0, 0.36, [0.72, 0.45, 0.3], 1.05, 10); q.cone(0, 0.68, 0, 0.16, 0.18, 8, [0.68, 0.42, 0.28], 0, 0.2); q.box(0, 0.38, -0.34, 0.5, 0.06, 0.04, [0.55, 0.32, 0.2]); });
  figs.slime = mk3(q => { q.sphere(0, 0.36, 0, 0.5, [1, 1, 1], 0.75, 14, 1); for (const s of [-1, 1]) { q.sphere(s * 0.16, 0.5, -0.42, 0.08, [0.08, 0.08, 0.1], 1.2, 8); q.sphere(s * 0.14, 0.54, -0.48, 0.025, [1, 1, 1], 1, 5); } });
  figs.bars = mk3(q => { for (let i = -3; i <= 3; i++) q.box(i * 0.3, 1.5, 0, 0.08, 3, 0.08, [0.4, 0.4, 0.45]); for (const y of [0.4, 1.5, 2.6]) q.box(0, y, 0, 2.2, 0.1, 0.1, [0.35, 0.35, 0.4]); q.box(0, 1.5, -0.05, 0.3, 0.4, 0.1, [0.95, 0.8, 0.3], 0, 0, 0.6); });
  figs.tools.sword = mk3(q => { q.box(0, -0.12, 0, 0.06, 0.2, 0.06, [0.4, 0.28, 0.2]); q.box(0, -0.24, 0, 0.3, 0.05, 0.08, [0.85, 0.7, 0.3]); q.box(0, -0.65, 0, 0.09, 0.8, 0.03, [0.85, 0.88, 0.95], 0, 0, 0.15); });
}
function drawShadow(drawMesh, x, z, r, y) {
  const L = P_LIT.u; if (!L.uAlpha) return;
  const gy = y != null ? y : groundY(x, z);
  gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
  const sk = 1 - shK * 0.55; gl.uniform1f(L.uAlpha, 0.16 * sk); drawMesh(figs.shadow, M.mul(M.tr(x, gy + 0.05, z), M.sc(r, 1, r)), [0, 0, 0]);
  gl.uniform1f(L.uAlpha, 0.2 * sk); drawMesh(figs.shadow, M.mul(M.tr(x, gy + 0.06, z), M.sc(r * 0.6, 1, r * 0.6)), [0, 0, 0]);
  gl.uniform1f(L.uAlpha, 1); gl.depthMask(true); gl.disable(gl.BLEND);
}
// 그림 판(이모지) 여러 개 그리기: { e, x, y, z, s, g(회색) }
function drawBB(PV, list) {
  if (!list.length) return;
  if (!P_BB) { try { P_BB = compile(VS_BB, FS_BB); bbBuf = gl.createBuffer(); } catch (e) { return; } }
  const cy = Math.cos(me3.yaw), sy = Math.sin(me3.yaw);
  for (const grey of [false, true]) {
    const v = [];
    for (const b of list) {
      if (!!b.g !== grey) continue;
      const i = bbCell(b.e), u0 = (i % 16) / 16, v0 = Math.floor(i / 16) / 16, u1 = u0 + 1 / 16, v1 = v0 + 1 / 16, h = b.s / 2, rx = cy, rz = -sy;
      const A = [b.x - rx * h, b.y - h, b.z - rz * h], B = [b.x + rx * h, b.y - h, b.z + rz * h], Cc = [b.x + rx * h, b.y + h, b.z + rz * h], D = [b.x - rx * h, b.y + h, b.z - rz * h];
      v.push(...A, u0, v1, ...B, u1, v1, ...Cc, u1, v0, ...A, u0, v1, ...Cc, u1, v0, ...D, u0, v0);
    }
    if (!v.length) continue;
    if (!bbTex) { bbTex = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, bbTex); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, bbCanvas); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE); }
    gl.useProgram(P_BB.p); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, bbTex);
    gl.uniformMatrix4fv(P_BB.u.uPV, false, PV); gl.uniform1i(P_BB.u.uTex, 0); gl.uniform3fv(P_BB.u.uTint, grey ? [0.45, 0.45, 0.5] : [1, 1, 1]);
    gl.bindBuffer(gl.ARRAY_BUFFER, bbBuf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(v), gl.DYNAMIC_DRAW);
    gl.enableVertexAttribArray(P_BB.a.aP); gl.vertexAttribPointer(P_BB.a.aP, 3, gl.FLOAT, false, 20, 0);
    gl.enableVertexAttribArray(P_BB.a.aT); gl.vertexAttribPointer(P_BB.a.aT, 2, gl.FLOAT, false, 20, 12);
    gl.drawArrays(gl.TRIANGLES, 0, v.length / 5);
    gl.disableVertexAttribArray(P_BB.a.aP); gl.disableVertexAttribArray(P_BB.a.aT);
  }
  gl.useProgram(P_LIT.p);
}

// ---------- 🏡 마당 ----------
let yardMesh = null, yardKey = '', yardCol = [], yardLamps = [], yardSeats = [], yardRot = 0;
const yardItems = () => { const S = OH().S(); return (S && S.yard3 && S.yard3.items) || []; };
const yardCursor = () => { const a = cam3 ? me3.face : me3.yaw; return [Math.round((me3.x - Math.sin(a) * 1.7) * 2) / 2, Math.round((me3.z - Math.cos(a) * 1.7) * 2) / 2]; };
function buildYard() {
  const its = yardItems(), key = JSON.stringify(its) + SEA;
  if (key === yardKey && yardMesh) return; yardKey = key;
  const g = new Geo(), rnd = mulberry(99), WD = [0.6, 0.43, 0.28], DK = [0.25, 0.22, 0.2];
  yardCol = []; yardLamps = []; yardSeats = [];
  for (const o of its) {
    const x = o.x, z = o.z, y = height(x, z), ry = (o.r || 0) * Math.PI / 2, cs = Math.cos(ry), sn = Math.sin(ry);
    const P = (a, b) => [x + a * cs + b * sn, z - a * sn + b * cs];
    const k = o.kind;
    if (k === 'y_fence') { for (const a of [-0.95, 0, 0.95]) { const [px, pz] = P(a, 0); g.box(px, y + 0.45, pz, 0.14, 0.9, 0.14, WD); g.cone(px, y + 0.9, pz, 0.1, 0.1, 4, WD.map(v => v * 0.9)); yardCol.push([px, pz, 0.25]); } for (const h of [0.35, 0.7]) g.box(x, y + h, z, 2.0, 0.09, 0.06, WD, ry); }
    else if (k === 'y_flower') { g.box(x, y + 0.07, z, 1.6, 0.14, 1.0, [0.42, 0.3, 0.2], ry); for (let i = 0; i < 14; i++) { const [px, pz] = P((rnd() - 0.5) * 1.4, (rnd() - 0.5) * 0.8); g.box(px, y + 0.25, pz, 0.03, 0.3, 0.03, [0.3, 0.55, 0.25]); g.sphere(px, y + 0.42, pz, 0.08, [[1, 0.5, 0.6], [1, 0.9, 0.4], [0.8, 0.6, 1], [1, 1, 1], [1, 0.45, 0.35]][i % 5], 0.7, 6); } yardCol.push([x, z, 0.6]); }
    else if (k === 'y_hedge') { g.blob(x, y + 0.55, z, 0.75, SEA === 'winter' ? [0.92, 0.95, 1] : SEA === 'autumn' ? [0.62, 0.48, 0.22] : [0.3, 0.58, 0.3], rnd, 0.8, 1); yardCol.push([x, z, 0.75]); }
    else if (k === 'y_stone') g.sphere(x, y + 0.02, z, 0.42, [0.72, 0.7, 0.66], 0.18, 10, 1.1);
    else if (k === 'y_lamp') { g.box(x, y + 0.95, z, 0.08, 1.9, 0.08, DK); g.box(x, y + 1.95, z, 0.34, 0.38, 0.34, [1, 0.85, 0.55], 0, 0, 1); g.cone(x, y + 2.14, z, 0.3, 0.22, 4, DK); yardLamps.push([x, y + 1.95, z]); yardCol.push([x, z, 0.2]); }
    else if (k === 'y_bench') { g.box(x, y + 0.42, z, 1.6, 0.1, 0.5, WD, ry); const [bx, bz] = P(0, 0.24); g.box(bx, y + 0.75, bz, 1.6, 0.45, 0.08, WD, ry); for (const a of [-0.7, 0.7]) { const [px, pz] = P(a, 0); g.box(px, y + 0.2, pz, 0.1, 0.4, 0.45, DK, ry); } yardSeats.push({ x, z, face: ry }); yardCol.push([x, z, 0.55]); }
    else if (k === 'y_swing') { for (const a of [-1.1, 1.1]) for (const b of [-0.5, 0.5]) { const [px, pz] = P(a, b); g.box(px, y + 1.25, pz, 0.12, 2.6, 0.12, WD, ry); } for (const a of [-1.1, 1.1]) { const [px, pz] = P(a, 0); yardCol.push([px, pz, 0.35]); } g.box(x, y + 2.5, z, 2.4, 0.14, 0.14, WD, ry); for (const a of [-0.35, 0.35]) { const [px, pz] = P(a, 0); g.box(px, y + 1.55, pz, 0.03, 1.9, 0.03, [0.85, 0.8, 0.7]); } g.box(x, y + 0.6, z, 0.9, 0.08, 0.4, [0.85, 0.4, 0.4], ry); yardSeats.push({ x, z, face: ry, swing: 1 }); }
    else if (k === 'y_pond') { for (let i = 0; i < 12; i++) { const a = i / 12 * 6.283; g.blob(x + Math.cos(a) * 1.25, y + 0.08, z + Math.sin(a) * 1.0, 0.25, [0.62, 0.6, 0.58], rnd, 0.6); } g.sphere(x, y + 0.04, z, 1.15, [0.3, 0.55, 0.8], 0.04, 16, 1.0); for (let i = 0; i < 3; i++) { const a = rnd() * 6.28; g.sphere(x + Math.cos(a) * 0.6, y + 0.08, z + Math.sin(a) * 0.5, 0.18, [0.35, 0.65, 0.3], 0.1, 8); } yardCol.push([x, z, 1.25]); }
    else if (k === 'y_parasol') { g.cone(x, y, z, 0.5, 0.7, 12, [0.95, 0.95, 0.92], 0, 0.5); g.box(x, y + 1.3, z, 0.06, 2.0, 0.06, [0.9, 0.9, 0.9]); g.cone(x, y + 2.0, z, 1.4, 0.5, 16, [0.97, 0.55, 0.5], 0, 0); g.cone(x, y + 2.01, z, 0.9, 0.33, 16, [1, 1, 1], 0, 0); for (const a of [-1, 1]) { const [px, pz] = P(a, 0); g.box(px, y + 0.25, pz, 0.45, 0.5, 0.45, WD); } yardCol.push([x, z, 0.9]); }
    else if (k === 'y_birdhouse') { g.box(x, y + 0.8, z, 0.08, 1.6, 0.08, WD); g.box(x, y + 1.75, z, 0.4, 0.4, 0.4, [0.75, 0.45, 0.35], ry); g.cone(x, y + 1.95, z, 0.36, 0.3, 4, [0.4, 0.55, 0.75], 0, 0); const [hx, hz] = P(0, -0.21); g.sphere(hx, y + 1.78, hz, 0.07, [0.1, 0.08, 0.06], 1, 6); yardCol.push([x, z, 0.2]); }
    else if (k === 'y_well') { g.cone(x, y, z, 0.8, 0.85, 14, [0.62, 0.6, 0.58], 0, 0.8); g.sphere(x, y + 0.86, z, 0.66, [0.2, 0.35, 0.5], 0.03, 14); for (const a of [-0.75, 0.75]) { const [px, pz] = P(a, 0); g.box(px, y + 1.4, pz, 0.12, 1.4, 0.12, WD); } g.cone(x, y + 2.05, z, 1.0, 0.55, 4, [0.7, 0.35, 0.3], 0, 0); g.cone(x, y + 1.3, z, 0.14, 0.2, 8, [0.55, 0.42, 0.3], 0, 0.16); yardCol.push([x, z, 0.9]); }
    else if (k === 'y_snowman') { g.sphere(x, y + 0.42, z, 0.45, [0.96, 0.97, 1], 1, 12); g.sphere(x, y + 1.0, z, 0.32, [0.96, 0.97, 1], 1, 12); g.sphere(x, y + 1.45, z, 0.22, [0.96, 0.97, 1], 1, 10); const [nx, nz] = P(0, -0.22); g.cone(nx, y + 1.45, nz, 0.04, 0.16, 6, [1, 0.5, 0.15], 0, 0); g.cone(x, y + 1.62, z, 0.16, 0.22, 10, [0.15, 0.15, 0.18], 0, 0.16); yardCol.push([x, z, 0.5]); }
    else yardCol.push([x, z, 0.45]);
  }
  // 마당 경계 조약돌
  const Y = C.YARD, w = Y.x1 - Y.x0, h = Y.z1 - Y.z0, per = 2 * (w + h);
  for (let d = 0; d < per; d += 0.9) { let x, z;
    if (d < w) { x = Y.x0 + d; z = Y.z0; } else if (d < w + h) { x = Y.x1; z = Y.z0 + d - w; } else if (d < 2 * w + h) { x = Y.x1 - (d - w - h); z = Y.z1; } else { x = Y.x0; z = Y.z1 - (d - 2 * w - h); }
    g.sphere(x, height(x, z) + 0.03, z, 0.16, [0.85, 0.83, 0.78], 0.4, 6); }
  yardMesh = upload(g);
}
function yardBody() {
  const S = OH().S() || {}, inv = S.inventory || {}, [cx, cz] = yardCursor(), ok = C.inYard(cx, cz);
  const here = yardItems().filter(o => Math.hypot(o.x - cx, o.z - cz) < 1.2);
  const own = Object.keys(inv).filter(k => inv[k] > 0 && C.ITEMS[k] && C.ITEMS[k].layer !== 'wall' && C.ITEMS[k].layer !== 'rug').sort((a, b) => (C.ITEMS[b].yard ? 1 : 0) - (C.ITEMS[a].yard ? 1 : 0));
  const ic = k => C.ITEMS[k].icon || '📦';
  return `<p class="wp-tip">🏡 우리집 왼쪽 마당(조약돌 안)을 꾸며요 · 앞의 노란 자리 ${ok ? '✅ 놓을 수 있어요' : '❌ 마당 밖이에요'} · R 방향 ${['↑', '→', '↓', '←'][yardRot]}<br>마당 물건은 🛒 동네 가구점 '마당' 칸이나 🔨 만들기에서 · 집 안 가구도 놓을 수 있어요</p>`
    + (here.length ? `<h4>앞에 있는 것</h4><div class="wp-grid">${here.map(o => `<div class="wp-it"><span class="ic">${ic(o.kind)}</span><b>${C.ITEMS[o.kind].name}</b><button data-yturn="${o.id}">돌리기</button><button data-ypick="${o.id}">치우기</button></div>`).join('')}</div>` : '')
    + `<h4>가방 속 물건 <span>${own.length}가지</span></h4>` + (own.length ? `<div class="wp-grid">${own.map(k => `<div class="wp-it${C.ITEMS[k].yard ? ' craft ok' : ''}"><span class="ic">${ic(k)}</span><b>${C.ITEMS[k].name}</b><span>${inv[k]}개</span><button data-yplace="${k}">놓기</button></div>`).join('')}</div>` : '<p class="wp-tip">가방이 비었어요 · 🛒 가구점에서 사 와요</p>');
}

// ---------- 💌 주민 편지 ----------
let vmailAt = 0;
function vmailCheck() {
  if (Date.now() - vmailAt < 60000) return; vmailAt = Date.now();
  OH().act('walk', { kind: 'vmail' }).then(r => { if (r && r.data && r.data.n) { say(`📮 주민 편지가 ${r.data.n}통 왔어요! 🌳 골짜기 우체통에서 읽어요`); chime(5); } });
}
const vmailNew = () => (wst().vmail || []).filter(m => !m.got).length;
function vmailHtml() {
  const vm = (wst().vmail || []).slice(-10).reverse();
  if (!vm.length) return '';
  return `<h4>🐾 주민 편지 <span>선물 ${vmailNew()}개 남음</span></h4>` + vm.map(m => {
    const v = C.VILLAGERS.find(x => x.id === m.vid) || {}, g = m.gift || {};
    const gi = g.t === 'mat' ? `${(C.MATS[g.k] || {}).icon || ''}×${g.n}` : g.t === 'coins' ? `🪙${g.n}` : `${(C.ITEMS[g.k] || {}).icon || '🎁'} ${(C.ITEMS[g.k] || {}).name || ''}`;
    return `<div class="wp-fr vm"><b>✉️ ${esc(v.name || '주민')}</b> <span class="muted">${esc(v.hi || '')} · ${new Date(m.at).toLocaleDateString('ko-KR')}</span><div>${esc(m.text).replace(/\n/g, '<br>')}</div><div class="vm-btn">${m.got ? `<span class="muted">🎁 받음 ${gi}</span>` : `<button data-vget="${m.id}">🎁 선물 받기 ${gi}</button>`} ${m.rep ? '<span class="muted">✉️ 답장함</span>' : `<button data-vrep="${m.id}">✉️ 답장하기 (친해져요)</button>`}</div></div>`;
  }).join('');
}

// ---------- 🏛️ 전시관 안 ----------
const MUSE_MOOD = { name: '🏛️ 전시관', sun: [0.3, 1, 0.45], sunC: [0.92, 0.88, 0.8], sky: [0.78, 0.75, 0.7], gnd: [0.5, 0.45, 0.4], fog: [0.86, 0.82, 0.76], top: [0.9, 0.87, 0.8], hor: [0.9, 0.86, 0.8], disc: [0, 0, 0], stars: 0, emit: 0.55, fogD: 0.01 };
const DGN_MOOD = { name: '🗝️ 유적', sun: [0.2, 0.9, 0.3], sunC: [0.08, 0.08, 0.12], sky: [0.13, 0.13, 0.19], gnd: [0.07, 0.06, 0.07], fog: [0.025, 0.028, 0.04], top: [0.02, 0.02, 0.03], hor: [0.03, 0.03, 0.04], disc: [0, 0, 0], stars: 0, emit: 1, fogD: 0.034 };
let museSlots = null;
function museLayout() {
  if (museSlots) return museSlots;
  const L = LIFE(), by = c => Object.keys(L).filter(k => L[k].cat === c), out = [];
  const fish = by('fish'), bug = by('bug'), dig = by('dig'), fruit = by('fruit');
  fish.forEach((k, i) => out.push({ k, cat: 'fish', x: -16.9, z: -21 + i * (28 / Math.max(1, fish.length - 1)), i }));
  bug.forEach((k, i) => out.push({ k, cat: 'bug', x: 16.9, z: -21 + i * (28 / Math.max(1, bug.length - 1)), i }));
  dig.forEach((k, i) => out.push({ k, cat: 'dig', x: -10.5 + (i % 4) * 7, z: -23 + Math.floor(i / 4) * 4.6, i }));
  fruit.forEach((k, i) => { const a = i / Math.max(1, fruit.length) * 6.283 + 0.3; out.push({ k, cat: 'fruit', x: Math.cos(a) * 2.6, z: -3 + Math.sin(a) * 2.6, i }); });
  return (museSlots = out);
}
function buildMuse(g, rnd) {
  const Y = 1.0, F = [0.93, 0.9, 0.85], F2 = [0.82, 0.79, 0.75], WL = [0.96, 0.92, 0.84], WD = [0.52, 0.38, 0.27];
  for (let x = -18; x < 18; x += 2) for (let z = -26; z < 12; z += 2) g.box(x + 1, Y, z + 1, 2, 0.06, 2, ((((x + z) / 2) % 2) + 2) % 2 ? F : F2);
  g.box(0, Y + 0.035, -7, 4, 0.01, 34, [0.7, 0.25, 0.28]);   // 빨간 카펫
  g.box(0, Y + 3, -26.2, 36.4, 6, 0.4, WL); g.box(-18.2, Y + 3, -7, 0.4, 6, 38.4, WL); g.box(18.2, Y + 3, -7, 0.4, 6, 38.4, WL);
  g.box(-9.85, Y + 3, 12.2, 16.7, 6, 0.4, WL); g.box(9.85, Y + 3, 12.2, 16.7, 6, 0.4, WL); g.box(0, Y + 4.6, 12.2, 3, 2.8, 0.4, WL);
  g.box(0, Y + 1.6, 12.35, 3, 3.2, 0.1, [1, 0.97, 0.85], 0, 0, 1);   // 밖 햇빛
  for (const [x, z, sx, sz] of [[0, -25.95, 36, 0.1], [-17.95, -7, 0.1, 38], [17.95, -7, 0.1, 38]]) { g.box(x, Y + 0.6, z, sx, 1.2, sz, WD); g.box(x, Y + 5.8, z, sx, 0.25, sz, WD); }
  g.box(0, Y + 6.15, -7, 36.4, 0.3, 38.4, [0.97, 0.95, 0.9]);
  for (let x = -12; x <= 12; x += 8) for (let z = -22; z <= 8; z += 10) g.box(x, Y + 5.98, z, 4, 0.06, 4, [1, 0.98, 0.9], 0, 0, 1);
  for (const x of [-10, 10]) for (const z of [-13, -3, 7]) { g.cone(x, Y, z, 0.55, 6, 12, [0.95, 0.93, 0.88], 0, 0.45); g.box(x, Y + 0.15, z, 1.3, 0.3, 1.3, [0.88, 0.86, 0.82]); g.box(x, Y + 5.85, z, 1.2, 0.3, 1.2, [0.88, 0.86, 0.82]); colliders.push([x, z, 0.7]); }
  // 🐟 수조 (왼쪽)
  g.box(-16.9, Y + 0.45, -7, 2.2, 0.9, 31, [0.32, 0.24, 0.2]); g.box(-17.85, Y + 2.45, -7, 0.1, 3.1, 30.6, [0.22, 0.5, 0.82], 0, 0, 0.75); g.box(-16.95, Y + 0.95, -7, 2, 0.12, 30.6, [0.9, 0.82, 0.6]);
  g.box(-16.9, Y + 4.05, -7, 2.3, 0.18, 31, [0.55, 0.7, 0.82]); for (let z = -22.3; z <= 8.4; z += 3.06) g.box(-15.82, Y + 2.5, z, 0.08, 3.1, 0.08, [0.6, 0.75, 0.85]);
  for (let k = 0; k < 40; k++) { const z = -22 + rnd() * 30, x = -17.6 + rnd() * 1.4; g.cone(x, Y + 1, z, 0.06 + rnd() * 0.05, 0.6 + rnd() * 1.4, 4, [0.25, 0.6 + rnd() * 0.2, 0.35], 1); if (k % 4 === 0) g.blob(x, Y + 1.05, z, 0.2, [0.7, 0.62, 0.55], rnd, 0.6); }
  for (let z = -22; z <= 8; z += 1.1) colliders.push([-16.9, z, 1.15]);
  // 🦋 곤충 정원 (오른쪽)
  g.box(16.9, Y + 0.45, -7, 2.2, 0.9, 31, [0.32, 0.24, 0.2]); g.box(17.85, Y + 2.45, -7, 0.1, 3.1, 30.6, [0.45, 0.72, 0.5], 0, 0, 0.5); g.box(16.95, Y + 0.95, -7, 2, 0.12, 30.6, [0.42, 0.3, 0.2]);
  g.box(16.9, Y + 4.05, -7, 2.3, 0.18, 31, [0.6, 0.8, 0.65]); for (let z = -22.3; z <= 8.4; z += 3.06) g.box(15.82, Y + 2.5, z, 0.08, 3.1, 0.08, [0.6, 0.8, 0.65]);
  for (let k = 0; k < 30; k++) { const z = -22 + rnd() * 30, x = 16.4 + rnd() * 1.2; if (k % 2) g.blob(x, Y + 1.3, z, 0.35 + rnd() * 0.2, [0.3, 0.6 + rnd() * 0.15, 0.3], rnd, 0.8, 1); else { g.box(x, Y + 1.4, z, 0.06, 0.9, 0.06, [0.3, 0.5, 0.25]); g.sphere(x, Y + 1.9, z, 0.1, [[1, 0.6, 0.7], [1, 0.9, 0.4], [0.75, 0.6, 1]][k % 3], 0.7, 6); } }
  for (let z = -22; z <= 8; z += 1.1) colliders.push([16.9, z, 1.15]);
  // 🦴 화석 받침대 (뒤쪽)
  for (const s of museLayout().filter(s => s.cat === 'dig')) { g.box(s.x, Y + 0.5, s.z, 1.5, 1.0, 1.5, [0.86, 0.84, 0.8]); g.box(s.x, Y + 1.03, s.z, 1.7, 0.08, 1.7, [0.72, 0.6, 0.45]); g.box(s.x, Y + 0.65, s.z + 0.77, 0.6, 0.25, 0.03, [0.85, 0.75, 0.5]); colliders.push([s.x, s.z, 1.0]); }
  for (let i = 0; i < 4; i++) g.box(-12 + i * 8, Y + 3.4, -25.9, 3.2, 2.2, 0.1, [[0.4, 0.55, 0.8], [0.85, 0.6, 0.4], [0.45, 0.7, 0.5], [0.8, 0.5, 0.6]][i], 0, 0, 0.25);
  // 🍎 열매 진열대 (가운데)
  g.cone(0, Y, -3, 3.4, 0.9, 24, [0.62, 0.45, 0.32], 0, 3.4); g.cone(0, Y + 0.9, -3, 3.5, 0.08, 24, [0.85, 0.8, 0.72], 0, 3.5); colliders.push([0, -3, 3.6]);
  // 안내 데스크 · 벤치 · 화분
  g.box(7, Y + 0.55, 8, 3, 1.1, 1, WD); g.box(7, Y + 1.12, 8, 3.2, 0.06, 1.2, [0.9, 0.86, 0.8]); colliders.push([6, 8, 0.8], [8, 8, 0.8]);
  for (const [x, z] of [[-6, 4], [6, 2]]) { g.box(x, Y + 0.25, z, 2.2, 0.12, 0.7, WD); for (const s of [-0.9, 0.9]) g.box(x + s, Y + 0.12, z, 0.12, 0.25, 0.6, [0.3, 0.25, 0.22]); benches.push({ x, z, face: 0, y: Y - 0.25 }); }
  for (const [x, z] of [[-14, 10], [14, 10], [-14, -24.5], [14, -24.5]]) { g.cone(x, Y, z, 0.45, 0.7, 10, [0.8, 0.5, 0.35], 0, 0.55); g.blob(x, Y + 1.2, z, 0.6, [0.3, 0.58, 0.3], rnd, 0.8, 1); colliders.push([x, z, 0.6]); }
  for (const z of [-18, -6, 6]) { lamps.push([-16, Y + 3.2, z], [16, Y + 3.2, z]); }
  lamps.push([0, Y + 4, -3], [0, Y + 4, -20]);
}
function museSlotNear() { if (PL !== 'muse') return null; let best = null, bd = 2.7; for (const s of museLayout()) { const d = Math.hypot(s.x - me3.x, s.z - me3.z); if (d < bd) { bd = d; best = s; } } return best; }
function enterMuse() { setPlace('muse'); me3.x = 0; me3.z = 9.5; me3.yaw = 0; me3.face = 0; me3.pitch = -0.08; flash(); chime(2); say('🏛️ 작은 전시관 · 빈 자리 앞에서 [E]로 기증해요 · 데스크에서 전시 목록'); }
function exitMuse() { setPlace('valley'); me3.x = MUSE3.x; me3.z = MUSE3.z + 5.2; me3.yaw = Math.PI; me3.face = Math.PI; flash(); say('🌳 전시관에서 나왔어요'); }
const MUSE_LABELS = [[-15.5, 3.6, -7, '🐟 물고기 수조'], [15.5, 3.6, -7, '🦋 곤충 정원'], [0, 3.8, -20.5, '🦴 화석·보물'], [0, 1.4, -3, '🍎 열매'], [7, 1.0, 8, '🏛️ 안내 데스크']];

// ---------- 🗝️ 고대 유적 ----------
const DG = 2, DGN = 41;
let dgnFl = 1, dgnInfo = null, slimes = [];
function dgnTile(x, z) { if (!dgnInfo) return 0; const i = Math.floor(x / DG + DGN / 2), j = Math.floor(z / DG + DGN / 2); return i < 0 || j < 0 || i >= DGN || j >= DGN ? 0 : dgnInfo.map[j * DGN + i]; }
const dgnFree = (x, z, r) => dgnTile(x + r, z + r) && dgnTile(x - r, z + r) && dgnTile(x + r, z - r) && dgnTile(x - r, z - r);
const tileC = (i, j) => [(i - DGN / 2 + 0.5) * DG, (j - DGN / 2 + 0.5) * DG];
function genDungeon(seed, fl) {
  const r = mulberry(seed), map = new Uint8Array(DGN * DGN), rooms = [], CS = 10;
  for (let cj = 0; cj < 4; cj++) for (let ci = 0; ci < 4; ci++) {
    const w = 4 + Math.floor(r() * 4), h = 4 + Math.floor(r() * 4);
    const i0 = 1 + ci * CS + Math.floor(r() * (CS - 1 - w)), j0 = 1 + cj * CS + Math.floor(r() * (CS - 1 - h));
    rooms.push({ i0, j0, w, h, cx: i0 + (w >> 1), cy: j0 + (h >> 1) });
    for (let j = j0; j < j0 + h; j++) for (let i = i0; i < i0 + w; i++) map[j * DGN + i] = 1;
  }
  const seen = new Set([0]), stack = [0], links = [];
  while (stack.length) {
    const c = stack[stack.length - 1], ci = c % 4, cj = c >> 2;
    const nb = [[1, 0], [-1, 0], [0, 1], [0, -1]].map(([a, b]) => [ci + a, cj + b]).filter(([a, b]) => a >= 0 && b >= 0 && a < 4 && b < 4 && !seen.has(b * 4 + a));
    if (!nb.length) { stack.pop(); continue; }
    const [a, b] = nb[Math.floor(r() * nb.length)], n = b * 4 + a; seen.add(n); links.push([c, n]); stack.push(n);
  }
  for (let k = 0; k < 3; k++) { const a = Math.floor(r() * 16); if (a % 4 < 3) links.push([a, a + 1]); }
  for (const [a, b] of links) { const A = rooms[a], B = rooms[b]; let i = A.cx, j = A.cy; while (i !== B.cx) { map[j * DGN + i] = 1; i += Math.sign(B.cx - i); } while (j !== B.cy) { map[j * DGN + i] = 1; j += Math.sign(B.cy - j); } map[j * DGN + i] = 1; }
  // 가장 먼 방 = 내려가는 계단
  const dist = new Int16Array(DGN * DGN).fill(-1), q = [rooms[0].cy * DGN + rooms[0].cx]; dist[q[0]] = 0;
  while (q.length) { const c = q.shift(); for (const d of [1, -1, DGN, -DGN]) { const n = c + d; if (map[n] && dist[n] < 0) { dist[n] = dist[c] + 1; q.push(n); } } }
  let end = 15, bd = -1; rooms.forEach((rm, i) => { const d = dist[rm.cy * DGN + rm.cx]; if (d > bd) { bd = d; end = i; } });
  const order = rooms.map((_, i) => i).filter(i => i !== 0 && i !== end); for (let i = order.length - 1; i > 0; i--) { const j = Math.floor(r() * (i + 1)); [order[i], order[j]] = [order[j], order[i]]; }
  const chests = [], pots = [], spawns = [], torches = [], deco = [];
  order.slice(0, 5).forEach((ri, n) => { const rm = rooms[ri], [x, z] = tileC(rm.i0 + (n % 2 ? rm.w - 1 : 0), rm.j0); chests.push({ n, x: x + (n % 2 ? -0.3 : 0.3), z: z + 0.2, ry: 0 }); });
  rooms.forEach((rm, ri) => {
    const cc = tileC(rm.cx, rm.cy);
    torches.push([tileC(rm.i0, rm.cy)[0] - DG / 2 + 0.2, cc[1]], [tileC(rm.i0 + rm.w - 1, rm.cy)[0] + DG / 2 - 0.2, cc[1]]);
    if (ri !== 0 && ri !== end) { const n = Math.floor(r() * (1.5 + fl * 0.6)); for (let k = 0; k < n; k++) { const [x, z] = tileC(rm.i0 + Math.floor(r() * rm.w), rm.j0 + Math.floor(r() * rm.h)); spawns.push([x + (r() - 0.5), z + (r() - 0.5)]); } }
    for (let k = 0; k < 2; k++) if (r() < 0.6) { const [x, z] = tileC(rm.i0 + rm.w - 1, rm.j0 + rm.h - 1 - k); pots.push({ x: x + 0.4, z, broken: false }); }
    if (rm.w >= 6 && rm.h >= 6 && ri !== 0 && ri !== end) deco.push(['pillars', rm]);
    deco.push(['bones', tileC(rm.i0 + Math.floor(r() * rm.w), rm.j0 + rm.h - 1)]);
  });
  return { map, rooms, start: tileC(rooms[0].cx, rooms[0].cy), down: tileC(rooms[end].cx, rooms[end].cy), chests, pots, spawns, torches, deco, fl };
}
function buildDgn(g, rnd) {
  const D = dgnInfo, Y = 1.0, tint = [[0.55, 0.52, 0.48], [0.48, 0.52, 0.58], [0.55, 0.48, 0.55], [0.58, 0.45, 0.4], [0.6, 0.55, 0.38]][D.fl - 1];
  for (let j = 0; j < DGN; j++) for (let i = 0; i < DGN; i++) {
    const [x, z] = tileC(i, j), v = 0.85 + rnd() * 0.25;
    if (D.map[j * DGN + i]) { g.box(x, Y, z, DG, 0.06, DG, tint.map(c => c * v * 0.75)); if (rnd() < 0.12) g.box(x + (rnd() - 0.5), Y + 0.04, z + (rnd() - 0.5), 0.8, 0.02, 0.6, [0.25, 0.45, 0.25]); continue; }
    let near = false; for (let b = -1; b <= 1; b++) for (let a = -1; a <= 1; a++) { const ii = i + a, jj = j + b; if (ii >= 0 && jj >= 0 && ii < DGN && jj < DGN && D.map[jj * DGN + ii]) near = true; }
    if (!near) continue;
    g.box(x, Y + 2.1, z, DG, 4.2, DG, tint.map(c => c * v));
    for (let k = 0; k < 3; k++) g.box(x, Y + 0.7 + k * 1.3, z, DG + 0.04, 0.06, DG + 0.04, tint.map(c => c * 0.6));
    if (rnd() < 0.15) g.box(x, Y + 4.3, z, DG * 0.8, 0.3, DG * 0.8, [0.3, 0.5, 0.3]);
  }
  for (const [x, z] of D.torches) { const y = Y + 2.3; g.box(x, y - 0.3, z, 0.1, 0.6, 0.1, [0.35, 0.25, 0.18]); g.cone(x, y, z, 0.13, 0.35, 6, [1, 0.6, 0.2], 0, 0); lamps.push([x, y + 0.2, z]); }
  for (const [kind, a] of D.deco) {
    if (kind === 'pillars') { for (const [ii, jj] of [[a.i0 + 1, a.j0 + 1], [a.i0 + a.w - 2, a.j0 + 1], [a.i0 + 1, a.j0 + a.h - 2], [a.i0 + a.w - 2, a.j0 + a.h - 2]]) { const [x, z] = tileC(ii, jj); g.cone(x, Y, z, 0.45, 4.2, 8, tint.map(c => c * 0.95), 0, 0.4); g.box(x, Y + 0.15, z, 1.1, 0.3, 1.1, tint.map(c => c * 0.8)); colliders.push([x, z, 0.55]); } }
    else { const [x, z] = a; for (let k = 0; k < 3; k++) g.box(x + (rnd() - 0.5) * 1.2, Y + 0.06, z + (rnd() - 0.5) * 1.2, 0.45, 0.07, 0.08, [0.92, 0.9, 0.82], rnd() * 3); g.sphere(x, Y + 0.12, z, 0.14, [0.92, 0.9, 0.82], 1, 6); }
  }
  // ⬆️ 나가는 계단 · ⬇️ 내려가는 계단
  { const [x, z] = D.start; for (let k = 0; k < 4; k++) g.box(x, Y + 0.12 + k * 0.25, z - 0.3 - k * 0.4, 1.6, 0.25, 0.4, [0.7, 0.66, 0.6]); g.box(x, Y + 2.2, z - 1.9, 1.8, 0.4, 0.3, [0.9, 0.8, 0.5], 0, 0, 0.9); lamps.push([x, Y + 2, z - 1.5]); }
  { const [x, z] = D.down; g.box(x, Y + 0.01, z, 2.2, 0.06, 2.2, [0.05, 0.04, 0.05]); for (let k = 0; k < 4; k++) g.box(x, Y - 0.1 - k * 0.22, z + 0.6 - k * 0.4, 1.6, 0.12, 0.4, [0.45, 0.42, 0.4]); for (const s of [-1, 1]) g.box(x + s * 1.2, Y + 1.5, z - 1.1, 0.35, 3, 0.35, tint); g.box(x, Y + 3.1, z - 1.1, 2.8, 0.35, 0.45, tint); lamps.push([x, Y + 1.2, z]);
    if (D.fl === 5) { g.box(x, Y + 0.2, z, 3, 0.4, 3, [0.85, 0.72, 0.4]); lamps.push([x + 2, Y + 1.5, z]); } }
  for (const c of D.chests) colliders.push([c.x, c.z, 0.55]);
}
function enterDgn(fl) {
  dgnFl = fl; PLACES.dgn.name = `🗝️ 고대 유적 ${fl}층`;
  delete worlds.dgn; dgnInfo = genDungeon(C.hash('dgn' + OH().today() + ':' + fl), fl);
  setPlace('dgn');
  me3.x = dgnInfo.start[0]; me3.z = dgnInfo.start[1] + 1.2; me3.yaw = Math.PI; me3.face = Math.PI; me3.pitch = -0.1;
  const cols = [[0.45, 0.9, 0.45], [0.45, 0.7, 1], [0.8, 0.5, 1], [1, 0.5, 0.4], [1, 0.85, 0.3]];
  slimes = dgnInfo.spawns.map((p, i) => ({ x: p[0], z: p[1], hp: 2 + Math.floor(fl / 2), ph: i, cd: 0, dead: 0, col: cols[fl - 1] }));
  if (fl === 5 && !dgnState().boss) { const [x, z] = dgnInfo.down; slimes.push({ x, z: z + 2.6, hp: 14, max: 14, ph: 0, cd: 0, dead: 0, col: [1, 0.78, 0.25], boss: 1, sz: 2.3, jt: 2.5 }); }
  OH().act('walk', { kind: 'dgn', op: 'enter', fl }); flash(); chime(1);
  say(fl === 1 ? '🗝️ 고대 유적 1층 · 상자 속 🗝️ 열쇠를 찾아 아래층으로! 젤리는 G로 (기운 조심)' : fl === 5 ? (dgnState().boss ? '🏆 가장 깊은 5층! 끝 방에 보물이 잠들어 있어요' : '👑 가장 깊은 5층! 보물을 지키는 킹 젤리가 있어요 · 뛰어오르면 Space로 피해요') : `🗝️ ${fl}층으로 내려왔어요 · 더 어둡고 젤리가 세요`);
}
function exitDgn(t) { setPlace('cave'); me3.x = 0; me3.z = -13.5; me3.yaw = Math.PI; me3.face = Math.PI; flash(); slimes = []; say(t || '⛏️ 동굴로 올라왔어요'); }
const dgnState = () => { const D = wst().dgn; return D && D.date === OH().today() ? D : { opened: [], keys: [] }; };
const nearDgnGate = () => PL === 'cave' && Math.hypot(me3.x, me3.z + 16) < 2.8;
const dgnNear = (p, r) => p && Math.hypot(me3.x - p[0], me3.z - p[1]) < r;
const nearChest = () => PL === 'dgn' && dgnInfo && dgnInfo.chests.find(c => Math.hypot(c.x - me3.x, c.z - me3.z) < 1.9);
function dgnInteract() {
  if (PL !== 'dgn' || !dgnInfo) return false;
  const D = dgnState();
  if (dgnNear(dgnInfo.start, 2)) { exitDgn('☀️ 유적에서 동굴로 올라왔어요'); return true; }
  if (dgnNear(dgnInfo.down, 2.3)) {
    if (dgnFl === 5 && slimes.some(s => s.boss && !s.dead)) { say('👑 킹 젤리가 보물을 지키고 있어요 · 먼저 물리쳐요!'); return true; }
    if (dgnFl === 5) { doAct('plant', 0.8, null, dgnInfo.down); OH().act('walk', { kind: 'dgn', op: 'grand', fl: 5 }).then(r => { if (r) { fanfare(); doAct('hold', 2.2, '🏆'); banner = { icon: '🏆', title: '유적의 보물을 찾았어요!', sub: '꾸미기 가방을 열어 봐요 · 내일 유적이 새로 바뀌어요', at: performance.now() }; } }); }
    else if (D.keys.includes(dgnFl)) enterDgn(dgnFl + 1);
    else say('🔒 쇠창살이 잠겨 있어요 · 이 층 상자 속 🗝️ 열쇠를 찾아요');
    return true;
  }
  const ch = nearChest();
  if (ch) {
    if (D.opened.includes(dgnFl + ':' + ch.n)) say('📭 빈 상자예요 · 내일 다시 채워져요');
    else { doAct('plant', 0.6, null, [ch.x, ch.z]); OH().act('walk', { kind: 'dgn', op: 'chest', fl: dgnFl, n: ch.n }).then(r => { if (r) { fanfare(); doAct('hold', 1.8, ch.n === 0 ? '🗝️' : '🎁'); for (let i = 0; i < 5; i++) pops.push({ x: ch.x, y: 1.6 + i * 0.25, z: ch.z, txt: '✨', t: -i * 0.15 }); } }); }
    return true;
  }
  return false;
}
function dgnHint() {
  const D = dgnState();
  if (dgnNear(dgnInfo.start, 2)) return '☀️ [E] 유적 밖(동굴)으로 나가기';
  const bs = slimes.find(s => s.boss && !s.dead); if (bs && Math.hypot(bs.x - me3.x, bs.z - me3.z) < 12) return `👑 킹 젤리 ${'❤️'.repeat(Math.ceil(bs.hp / 2))}${'🤍'.repeat(7 - Math.ceil(bs.hp / 2))} · [G] 공격 · 뛰어오르면 Space로 피해요!`;
  if (dgnNear(dgnInfo.down, 2.3)) return dgnFl === 5 ? (D.opened.includes('5:g') ? '🏆 오늘의 보물은 찾았어요 · 내일 유적이 바뀌어요' : '🏆 [E] 고대의 보물 상자 열기!') : D.keys.includes(dgnFl) ? `⬇️ [E] ${dgnFl + 1}층으로 내려가기` : '🔒 잠긴 쇠창살 · 상자 속 🗝️ 열쇠가 필요해요';
  const ch = nearChest(); if (ch) return D.opened.includes(dgnFl + ':' + ch.n) ? '📭 빈 상자' : '🎁 [E] 상자 열기';
  if (slimes.some(s => !s.dead && Math.hypot(s.x - me3.x, s.z - me3.z) < 3)) return '🗡️ [G] 젤리 물리치기 · 부딪히면 기운이 줄어요';
  if (dgnInfo.pots.some(p => !p.broken && Math.hypot(p.x - me3.x, p.z - me3.z) < 1.8)) return '🏺 [G] 항아리 깨기';
  return `🗝️ ${dgnFl}층 · 열쇠 ${D.keys.includes(dgnFl) ? '✅ 찾음 · 가장 먼 방 계단으로!' : '❔ 상자를 찾아요'} · 기운 ${Math.round(surv.e)}`;
}
async function dgnHit() {
  if (chop) return;
  if (surv.e < 2) { say('😮‍💨 기운이 없어요 · 나가서 쉬어요'); return; }
  chop = { t: 0, res: 'sword' }; surv.e = Math.max(0, surv.e - 0.6);
  const s = slimes.filter(s => !s.dead).map(s => [s, Math.hypot(s.x - me3.x, s.z - me3.z)]).filter(a => a[1] < 2.4 + ((a[0].sz || 1) - 1) * 0.7).sort((a, b) => a[1] - b[1])[0];
  if (s) {
    const sl = s[0], d = s[1] || 1; me3.face = Math.atan2(-(sl.x - me3.x), -(sl.z - me3.z));
    sl.hp--; sl.hit = 0.35; sl.kx = (sl.x - me3.x) / d * 7 / (sl.sz || 1) ** 2; sl.kz = (sl.z - me3.z) / d * 7 / (sl.sz || 1) ** 2; shake = 0.15;
    pops.push({ x: sl.x, y: 1.9, z: sl.z, txt: '💥', t: 0 }); try { const o = OH(), a = o.audio(); o.tone(180, a.currentTime, 0.08, 0.06, 'square'); } catch (e) { }
    if (sl.hp <= 0) { sl.dead = 0.01; pops.push({ x: sl.x, y: 2.2, z: sl.z, txt: '🟢', t: -0.2 }); if (sl.boss) { const r = await OH().act('walk', { kind: 'dgn', op: 'boss', fl: 5 }); if (r) { fanfare(); doAct('hold', 2, '👑'); banner = { icon: '👑', title: '킹 젤리를 물리쳤어요!', sub: '이제 끝 방의 보물 상자를 열 수 있어요', at: performance.now() }; } } else await OH().act('walk', { kind: 'dgn', op: 'slime', fl: dgnFl }); }
    return;
  }
  const pot = dgnInfo.pots.find(p => !p.broken && Math.hypot(p.x - me3.x, p.z - me3.z) < 1.8);
  if (pot) { pot.broken = true; me3.face = Math.atan2(-(pot.x - me3.x), -(pot.z - me3.z)); shake = 0.2; pops.push({ x: pot.x, y: 1.8, z: pot.z, txt: '🏺', t: 0 }); await OH().act('walk', { kind: 'dgn', op: 'pot', fl: dgnFl }); }
}
function dgnTick(dt) {
  if (PL !== 'dgn' || !dgnInfo) return;
  const spd = 1.3 + dgnFl * 0.25;
  for (const s of slimes) {
    if (s.dead) { s.dead += dt; continue; }
    s.ph += dt * (s.chase ? 9 : 4); s.cd = Math.max(0, s.cd - dt); s.hit = Math.max(0, (s.hit || 0) - dt);
    const dx = me3.x - s.x, dz = me3.z - s.z, d = Math.hypot(dx, dz) || 0.01;
    s.chase = d < (s.boss ? 11 : 7);
    if (s.boss) {
      if (s.leap) {
        const J = s.leap; J.t += dt; const k = Math.min(1, J.t / 0.85); s.x = lerp(J.fx, J.tx, k); s.z = lerp(J.fz, J.tz, k); s.ly = Math.sin(k * Math.PI) * 3;
        if (k >= 1) {
          s.leap = null; s.ly = 0; shake = 0.5; pops.push({ x: s.x, y: 1.6, z: s.z, txt: '💥', t: 0 });
          try { const o = OH(), a = o.audio(); if (o.sound()) o.tone(60, a.currentTime, 0.4, 0.12, 'sine'); } catch (e) { }
          const dd = Math.hypot(me3.x - s.x, me3.z - s.z);
          if (dd < 2.9 && me3.jy < 0.35) { surv.e = Math.max(0, surv.e - 10); me3.vx = (me3.x - s.x) / (dd || 1) * 12; me3.vz = (me3.z - s.z) / (dd || 1) * 12; pops.push({ x: me3.x, y: groundY(me3.x, me3.z) + 2.2, z: me3.z, txt: '-10⚡', t: 0 }); if (surv.e <= 0) { surv.e = 15; exitDgn('😵 킹 젤리에게 깔려서 쓰러졌어요… 쉬었다 다시 도전해요'); return; } }
          else if (dd < 4) pops.push({ x: me3.x, y: groundY(me3.x, me3.z) + 2.2, z: me3.z, txt: '휙! 피했어요', t: 0 });
          if (!s.spawned && s.hp <= s.max / 2) { s.spawned = 1; for (let i = 0; i < 3; i++) { const a = i * 2.1; if (dgnFree(s.x + Math.cos(a) * 1.8, s.z + Math.sin(a) * 1.8, 0.4)) slimes.push({ x: s.x + Math.cos(a) * 1.8, z: s.z + Math.sin(a) * 1.8, hp: 2, ph: i, cd: 1, dead: 0, col: [1, 0.85, 0.4] }); } say('👑 킹 젤리가 꼬마 젤리를 불렀어요!'); }
        }
        continue;
      }
      s.jt -= dt;
      if (s.chase && s.jt <= 0 && !s.hit) { s.jt = s.hp <= s.max / 2 ? 2.1 : 3.1; const ok = dgnFree(me3.x, me3.z, 0.4); s.leap = { t: 0, fx: s.x, fz: s.z, tx: ok ? me3.x : s.x, tz: ok ? me3.z : s.z }; pops.push({ x: s.x, y: 4, z: s.z, txt: '❗', t: 0 }); }
    }
    let vx = s.kx || 0, vz = s.kz || 0; s.kx = vx * Math.max(0, 1 - dt * 6); s.kz = vz * Math.max(0, 1 - dt * 6);
    if (s.chase && !s.hit) { vx += dx / d * spd; vz += dz / d * spd; }
    else { s.wd = (s.wd || s.ph) + (Math.random() - 0.5) * dt * 3; vx += Math.sin(s.wd) * 0.6; vz += Math.cos(s.wd) * 0.6; }
    const nx = s.x + vx * dt, nz = s.z + vz * dt;
    if (dgnFree(nx, s.z, 0.4)) s.x = nx; if (dgnFree(s.x, nz, 0.4)) s.z = nz;
    if (d < 0.9 * (s.sz || 1) && !s.cd && !s.hit) {
      s.cd = 1.3; surv.e = Math.max(0, surv.e - (4 + dgnFl)); me3.vx = dx / d * 9; me3.vz = dz / d * 9; shake = 0.3;
      pops.push({ x: me3.x, y: groundY(me3.x, me3.z) + 2.2, z: me3.z, txt: `-${4 + dgnFl}⚡`, t: 0 });
      if (surv.e <= 0) { surv.e = 15; exitDgn('😵 너무 지쳐서 쓰러졌어요… 정신 차려 보니 동굴이에요 · 쉬었다 다시 가요'); return; }
    }
  }
}
const SPECIAL3 = () => PL === 'cave' || PL === 'muse' || PL === 'dgn';
// 특별한 곳 그리기 (마당 · 전시품 · 상자 · 젤리 · 그림자)
function specialDraw(drawMesh, PV, T) {
  specialMeshes();
  const bb = [];
  if (PL === 'valley') {
    buildYard(); drawMesh(yardMesh, M.tr(0, 0, 0));
    for (const o of yardItems()) { const it = C.ITEMS[o.kind]; if (it && !it.yard) { if (it.layer === 'wall') drawFurn(drawMesh, o.kind, o.x, height(o.x, o.z) + 0.9, o.z, (o.r || 0) * Math.PI / 2); else drawFurn(drawMesh, o.kind, o.x, height(o.x, o.z), o.z, (o.r || 0) * Math.PI / 2); } }
    if (panel && panel.tab === 'yard') { const [cx, cz] = yardCursor(), ck = cx + ',' + cz; if (ck !== specialDraw.ck) { specialDraw.ck = ck; renderPanel(); } drawMesh(figs.soil, M.mul(M.tr(cx, height(cx, cz) + 0.02, cz), M.sc(0.5, 0.2, 0.5)), C.inYard(cx, cz) ? [2.2, 1.9, 0.8] : [2.2, 0.6, 0.5]); }
  }
  if (PL === 'muse') {
    const mu = wst().museum || {};
    for (const s of museLayout()) {
      const it = LIFE()[s.k], m = mu[s.k];
      if (!m) { if (s.cat === 'dig' || s.cat === 'fruit') drawMesh(museEmpty(), M.tr(s.x, s.cat === 'dig' ? 1.07 : 1.95, s.z)); else drawMesh(museEmpty(), M.mul(M.tr(s.x + (s.cat === 'fish' ? 0.6 : -0.6), 1.2, s.z), M.sc(0.6, 0.6, 0.6))); continue; }
      if (s.cat === 'fish') { const ph = T * 0.5 + s.i * 2.1, fz = s.z + Math.sin(ph) * 0.7; drawMesh(lifeMesh(s.k, 'fish'), M.mul(M.mul(M.tr(-16.9 + Math.sin(T * 0.7 + s.i) * 0.3, 2.4 + Math.sin(T * 0.9 + s.i * 1.7) * 0.5 + (s.i % 3) * 0.3, fz), M.rotY(Math.cos(ph) > 0 ? -Math.PI / 2 : Math.PI / 2)), M.rotZ(Math.sin(T * 6 + s.i) * 0.08))); }
      else if (s.cat === 'bug') drawMesh(lifeMesh(s.k, 'bug'), M.mul(M.mul(M.tr(16.9 + Math.sin(T * 1.3 + s.i) * 0.25, 2.6 + Math.abs(Math.sin(T * 2.2 + s.i)) * 0.5, s.z + Math.sin(T * 0.8 + s.i) * 0.4), M.rotY(T * 0.6 + s.i)), M.sc(1.4, 1 + Math.sin(T * 14 + s.i) * 0.3, 1.4)));
      else if (s.cat === 'dig') drawMesh(lifeMesh(s.k, 'dig'), M.mul(M.mul(M.tr(s.x, 1.1, s.z), M.rotY(T * 0.3 + s.i)), M.sc(1.6, 1.6, 1.6)));
      else drawMesh(lifeMesh(s.k, 'fruit'), M.mul(M.mul(M.tr(s.x, 2.15, s.z), M.rotY(T * 0.5 + s.i)), M.sc(1.4, 1.4, 1.4)));
    }
  }
  if (PL === 'dgn' && dgnInfo) {
    const D = dgnState();
    for (const c of dgnInfo.chests) drawMesh(D.opened.includes(dgnFl + ':' + c.n) ? figs.chestO : figs.chest, M.mul(M.tr(c.x, 1.0, c.z), M.rotY(c.ry)));
    for (const p of dgnInfo.pots) if (!p.broken) drawMesh(figs.pot, M.tr(p.x, 1.0, p.z));
    const [dx, dz] = dgnInfo.down;
    if (dgnFl < 5 && !D.keys.includes(dgnFl)) drawMesh(figs.bars, M.tr(dx, 1.0, dz - 1.1));
    if (dgnFl === 5) drawMesh(D.opened.includes('5:g') ? figs.chestO : figs.chest, M.mul(M.tr(dx, 1.4, dz), M.sc(1.6, 1.6, 1.6)), [1.4, 1.2, 0.6]);
    for (const s of slimes) {
      if (s.dead > 0.6) continue;
      const sq = Math.sin(s.ph) * 0.15, k = s.dead ? Math.max(0.01, 1 - s.dead * 1.6) : 1;
      const R = s.sz || 1, ly = (s.ly || 0) + (s.boss ? 0 : Math.max(0, Math.sin(s.ph)) * 0.25 * (s.chase ? 1 : 0.4));
      drawMesh(figs.slime, M.mul(M.mul(M.tr(s.x, 1.0 + ly, s.z), M.rotY(Math.atan2(-(me3.x - s.x), -(me3.z - s.z)))), M.sc((1 + sq) * k * R, (1 - sq) * k * R, (1 + sq) * k * R)), s.hit ? [2, 2, 2] : s.col);
      drawShadow(drawMesh, s.x, s.z, 0.55 * R * (1 - Math.min(0.5, (s.ly || 0) / 6)), 1.0);
      if (s.boss && !s.dead) drawMesh(furnMesh('crown'), M.mul(M.mul(M.tr(s.x, 1.0 + ly + 0.8 * R * (1 - sq), s.z), M.rotY(T)), M.sc(1.3, 1.3, 1.3)));
    }
  }
  // 그림자: 나 · 상대 · 주민 · 펫
  if (cam3) drawShadow(drawMesh, me3.x, me3.z, 0.55, boat ? 0.2 : undefined);
  for (const s of mates3()) drawShadow(drawMesh, s.x, s.z, 0.55);
  if (life) for (const n of life.npcs || []) drawShadow(drawMesh, n.x, n.z, 0.7);
  for (const q of pets3) drawShadow(drawMesh, q.x, q.z, 0.4);
  drawBB(PV, bb);
}
// 특별한 곳 입자: 횃불 불꽃 · 수조 거품 · 햇살 먼지
function specialPts(pts, T) {
  if (PL === 'dgn' && dgnInfo) for (const [x, z] of dgnInfo.torches) { if (Math.abs(x - me3.x) > 18 || Math.abs(z - me3.z) > 18) continue; for (let i = 0; i < 4; i++) { const k = (T * 1.6 + i / 4 + x) % 1; pts.push(x + Math.sin(T * 7 + i) * 0.05, 3.55 + k * 0.5, z, 1, 0.6 + 0.3 * (1 - k), 0.2, 0.9 * (1 - k), 1.8 * (1 - k) + 0.4); } }
  if (PL === 'dgn' && dgnInfo && dgnFl === 5) { const [x, z] = dgnInfo.down; for (let i = 0; i < 12; i++) { const a = T * 0.8 + i * 0.52; pts.push(x + Math.cos(a) * 1.6, 1.6 + Math.sin(T * 2 + i) * 0.5, z + Math.sin(a) * 1.6, 1, 0.85, 0.35, 0.8, 0.5); } }
  if (PL === 'muse') for (let i = 0; i < 30; i++) { const k = (T * 0.25 + i / 30) % 1, z = -22 + (i * 7.3) % 30; pts.push(-17.2 + (i % 5) * 0.25, 2.0 + k * 2.6, z, 0.85, 0.95, 1, 0.5 * (1 - k), 0.25); }
  if (!SPECIAL3() && !indoor && cur.stars < 0.4) for (let i = 0; i < 26; i++) { const a = i * 2.4, r = 2 + (i * 1.7) % 7, k = (T * 0.05 + i / 26) % 1; pts.push(me3.x + Math.cos(a + T * 0.03) * r, groundY(me3.x, me3.z) + 0.6 + k * 3, me3.z + Math.sin(a + T * 0.03) * r, 1, 0.97, 0.85, 0.35 * Math.sin(k * Math.PI) * (1 - cur.stars * 2), 0.22); }
}

// 💃 표정 키(1~5) → 몸 동작 · 근처 주민도 같이 신나요
const EM_ACT = [['heart', 2.2], ['clap', 1.8], null, ['laugh', 2.2], ['dance', 4.5]];
function emoteAct(i) {
  const a = EM_ACT[i - 1]; if (!a || boat || fishing || me3.sit || chop) return;
  doAct(a[0], a[1], null);
  let joy = 0; if (life && !indoor) for (const n of life.npcs) if (Math.hypot(n.x - me3.x, n.z - me3.z) < 7) { n.joy = a[1]; joy++; }
  if (a[0] === 'dance') { OH().act('walk', { kind: 'dance' }); if (joy) say(`💃 근처 주민 ${joy}명이 같이 신나 해요!`); }
}
// 🏡 주민이 마당 구경 와요
const YARD_TALK = ['🌸 마당 예쁘다~', '😊 여기 너무 아늑해요', '🎶 쉬어 가도 돼요?', '✨ 꾸민 솜씨 최고!', '🍵 차 한잔하고 싶은 마당', '🐦 새들도 좋아하겠어요'];
function yardVisitSay(n) {
  pops.push({ x: n.x, y: groundY(n.x, n.z) + 2.4, z: n.z, txt: YARD_TALK[Math.floor(Math.random() * YARD_TALK.length)], t: -2.5 });
  if (Math.hypot(n.x - me3.x, n.z - me3.z) < 18) say(`🏡 ${n.v.name || '주민'}${josa3(n.v.name || '주민', '이', '가')} 마당 구경을 왔어요`);
  n.joy = 2;
}
const josa3 = (w, a, b) => { const c = (w || '').charCodeAt(w.length - 1) - 0xac00; return c >= 0 && c <= 11171 && c % 28 ? a : b; };
// 🌧️ 비 온 날: 매시 40분부터 비가 그치고 🌈 무지개 · 길가 물웅덩이
let bowK = 0, bowSaid = '', puddles = {};
const rainDay = () => !indoor && !SPECIAL3() && PL !== 'snow' && C.weather && C.weather(OH().today()) === 'rain';
const rainGap = () => window.__rainGap != null ? window.__rainGap : rainDay() && new Date().getMinutes() >= 40;
function puddleList() {
  if (puddles[PL]) return puddles[PL];
  const r = mulberry(C.hash('pud' + PL)), out = [];
  for (let k = 0; k < 16; k++) { const t = r(), p = pathPt(t), q = pathPt(t + 0.01), nx = -(q[1] - p[1]), nz = q[0] - p[0], l = Math.hypot(nx, nz) || 1, o = (r() - 0.5) * 3; const x = p[0] + nx / l * o, z = p[1] + nz / l * o; if (Math.hypot(x - LAKES[PL].x, z - LAKES[PL].z) > 14 && !(PL === 'valley' && C.inYard(x, z))) out.push({ x, z, r: 0.7 + r() * 0.8, a: r() * 3 }); }
  return (puddles[PL] = out);
}
// 🎆 주말(금·토) 밤 불꽃놀이
let fw = [], fwNext = 0, fwLast = 0, fwSaid = '';
const FW_COL = [[1, 0.4, 0.5], [0.5, 0.8, 1], [1, 0.85, 0.35], [0.6, 1, 0.55], [0.85, 0.55, 1], [1, 0.6, 0.25]];
const fwOn = () => window.__fw || (!indoor && !SPECIAL3() && cur.stars > 0.55 && [5, 6].includes(new Date().getDay()));
function fwBurst(f) {
  const n = 110, s = 8 + Math.random() * 5, ring = Math.random() < 0.3, c2 = FW_COL[Math.floor(Math.random() * FW_COL.length)];
  for (let i = 0; i < n; i++) {
    const u = Math.random() * 2 - 1, a = Math.random() * 6.28, r = Math.sqrt(1 - u * u);
    let dx = r * Math.cos(a), dy = u, dz = r * Math.sin(a); if (ring) { dx = Math.cos(i / n * 6.28); dy = Math.sin(i / n * 6.28) * 0.3; dz = Math.sin(i / n * 6.28); }
    fw.push({ x: f.x, y: f.y, z: f.z, vx: dx * s, vy: dy * s, vz: dz * s, t: 0, life: 1.5 + Math.random() * 0.9, col: Math.random() < 0.2 ? [1, 1, 0.9] : i % 3 ? f.col : c2 });
  }
  const d = Math.hypot(f.x - me3.x, f.z - me3.z);
  try { const o = OH(); if (o.sound()) { const a = o.audio(); o.tone(70 + Math.random() * 40, a.currentTime + d / 150, 0.6, 0.09 * Math.max(0.25, 1 - d / 100), 'sine'); o.tone(900 + Math.random() * 400, a.currentTime + d / 150 + 0.05, 0.4, 0.012, 'triangle'); } } catch (e) { }
}
function fwTick(T, pts) {
  const dt = Math.min(0.05, Math.max(0, T - fwLast)); fwLast = T;
  if (fwOn() && T > fwNext) {
    fwNext = T + 0.5 + Math.random() * 1.5;
    const c = LAKES[PL] && LAKES[PL].x < 200 ? LAKES[PL] : { x: me3.x, z: me3.z - 30 }, cx = c.x + (Math.random() - 0.5) * 26, cz = c.z + (Math.random() - 0.5) * 26;
    fw.push({ x: cx, y: height(cx, cz) + 1, z: cz, vx: (Math.random() - 0.5) * 2, vy: 21 + Math.random() * 7, vz: (Math.random() - 0.5) * 2, t: 0, fuse: 1.1 + Math.random() * 0.5, rocket: 1, col: FW_COL[Math.floor(Math.random() * FW_COL.length)] });
    const sk = OH().today() + PL; if (fwSaid !== sk) { fwSaid = sk; say('🎆 주말 밤 불꽃놀이가 시작됐어요! 하늘을 올려다봐요'); }
  }
  const born = fw.length;
  for (let i = 0; i < born; i++) {
    const f = fw[i]; f.t += dt; f.x += f.vx * dt; f.y += f.vy * dt; f.z += f.vz * dt;
    if (f.rocket) { f.vy -= 7 * dt; pts.push(f.x, f.y, f.z, 1, 0.85, 0.6, 1, 1.4); pts.push(f.x, f.y - 0.5, f.z, 1, 0.6, 0.3, 0.6, 1); pts.push(f.x, f.y - 1, f.z, 1, 0.5, 0.2, 0.3, 0.8); if (f.t > f.fuse) { f.dead = 1; fwBurst(f); } }
    else { f.vy -= 3.2 * dt; const dr = Math.max(0, 1 - dt * 1.4); f.vx *= dr; f.vy *= dr; f.vz *= dr; const a = 1 - f.t / f.life; if (a <= 0) f.dead = 1; else pts.push(f.x, f.y, f.z, ...f.col, a * (0.75 + 0.25 * Math.sin(f.t * 30 + i)), 0.9 + a * 1.3); }
  }
  if (fw.length > 900) fw.splice(0, fw.length - 900);
  fw = fw.filter(f => !f.dead);
}
function extraPts(pts, T) {
  fwTick(T, pts);
  { const t = trInfo(); if (t && !trFound() && Math.hypot(me3.x - t.x, me3.z - t.z) < 14) for (let i = 0; i < 5; i++) { const k = (T * 0.9 + i / 5) % 1; pts.push(t.x + Math.cos(i * 1.3 + T) * 0.35, groundY(t.x, t.z) + 0.1 + k * 0.7, t.z + Math.sin(i * 1.3 + T) * 0.35, 1, 0.9, 0.4, (1 - k) * 0.9, 0.5 + (i === 0 ? 0.6 : 0)); } }
  // 표정 동작 반짝이 (하트는 분홍 · 춤·박수는 금빛)
  const sp = (x, z, k) => { for (let i = 0; i < 6; i++) { const q = (T * 0.7 + i / 6) % 1; pts.push(x + Math.sin(i * 2.3 + T) * 0.55, groundY(x, z) + 2.1 + q * 1.5, z + Math.cos(i * 1.7 + T * 0.5) * 0.45, ...(k === 'heart' ? [1, 0.45, 0.6] : [1, 0.88, 0.4]), 1 - q, 1.5); } };
  if (act3 && /^(heart|dance|clap)$/.test(act3.k)) sp(me3.x, me3.z, act3.k);
  if (nowT - duoT.fx < 3.5) { const m = mateNear(); for (const [x, z] of [[me3.x, me3.z]].concat(m ? [[m.x, m.z], [(m.x + me3.x) / 2, (m.z + me3.z) / 2]] : [])) for (let i = 0; i < 8; i++) { const q = ((T - duoT.fx) * 0.6 + i / 8) % 1; pts.push(x + Math.sin(i * 2.3 + T * 2) * 0.8 * q, groundY(x, z) + 1.6 + q * 2.4, z + Math.cos(i * 1.7 + T * 2) * 0.8 * q, 1, 0.42, 0.62, 1 - q, 0.55); } }
  for (const s of mates3()) if (/^(heart|dance|clap)$/.test(s.ac || '')) sp(s.x, s.z, s.ac);
  // 물웅덩이: 비 올 땐 빗방울 동그라미 · 밟으면 첨벙
  if (rainDay()) for (const p of puddleList()) {
    if (Math.abs(p.x - me3.x) > 40 || Math.abs(p.z - me3.z) > 40) continue;
    const y = groundY(p.x, p.z) + 0.07;
    if (!rainGap()) for (let i = 0; i < 2; i++) { const k = (T * 1.3 + i * 0.5 + p.a) % 1, a = p.a * 7 + i * 2.1 + Math.floor(T * 1.3 + i * 0.5 + p.a) * 1.7; pts.push(p.x + Math.cos(a) * p.r * 0.5, y, p.z + Math.sin(a) * p.r * 0.4, 0.85, 0.92, 1, 0.6 * (1 - k), 0.3 + k * 1.2); }
    if (Math.hypot(me3.x - p.x, me3.z - p.z) < p.r && Math.hypot(me3.vx, me3.vz) > 1) for (let i = 0; i < 5; i++) { const a = T * 9 + i * 1.3; pts.push(me3.x + Math.cos(a) * 0.4, y + 0.1 + Math.abs(Math.sin(T * 12 + i)) * 0.35, me3.z + Math.sin(a) * 0.4, 0.8, 0.9, 1, 0.8, 0.5); }
  }
  if (bowK > 0.6) { const sk = OH().today() + new Date().getHours(); if (bowSaid !== sk) { bowSaid = sk; say('🌈 비가 그치고 무지개가 떴어요!'); } }
}
function extraDraw(drawMesh) {
  if (!rainDay() || !P_LIT.u.uAlpha) return;
  const L = P_LIT.u; gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
  for (const p of puddleList()) { if (Math.abs(p.x - me3.x) > 60 || Math.abs(p.z - me3.z) > 60) continue; const y = groundY(p.x, p.z) + 0.045; gl.uniform1f(L.uAlpha, 0.55); drawMesh(figs.shadow, M.mul(M.mul(M.tr(p.x, y, p.z), M.rotY(p.a)), M.sc(p.r, 1, p.r * 0.7)), [0.45, 0.55, 0.75]); gl.uniform1f(L.uAlpha, 0.35); drawMesh(figs.shadow, M.mul(M.mul(M.tr(p.x + 0.1, y + 0.005, p.z), M.rotY(p.a)), M.sc(p.r * 0.55, 1, p.r * 0.35)), [1.6, 1.7, 1.9]); }
  gl.uniform1f(L.uAlpha, 1); gl.depthMask(true); gl.disable(gl.BLEND);
}

// 🗺️ 오늘의 보물 지도 · 📦 배달 부탁 · 🚲 자전거
let trSpot = null, bike = false;
const trFound = () => wst().treasure === OH().today();
function trInfo() {
  if (SPECIAL3() || indoor || PL !== C.treasurePl(OH().today())) return null;
  const key = PL + OH().today();
  if (trSpot && trSpot.key === key) return trSpot;
  const r = mulberry(C.hash('trsp' + key));
  let x = 0, z = 0;
  for (let t = 0; t < 400; t++) { x = (r() - 0.5) * 140; z = (r() - 0.5) * 140; if (land(x, z) && pathDist(x, z) > 2.5 && pathDist(x, z) < 12 && Math.abs(height(x + 1.5, z) - height(x - 1.5, z)) + Math.abs(height(x, z + 1.5) - height(x, z - 1.5)) < 0.8 && !colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 3) && !(PL === 'valley' && C.inYard(x, z))) break; }
  const a = r() * 6.28, o = 2 + r() * 5;
  return (trSpot = { key, x, z, cx: x + Math.cos(a) * o, cz: z + Math.sin(a) * o, R: 9 });
}
const trNear = () => { const t = trInfo(); return t && !trFound() && Math.hypot(me3.x - t.x, me3.z - t.z) < 1.7 ? t : null; };
function trDig(t) {
  digAnim = 0.9; shake = 0.25; doAct('dig', 1.4, null, [t.x, t.z]);
  try { const o = OH(), a = o.audio(); for (let i = 0; i < 4; i++) o.tone(110 + Math.random() * 60, a.currentTime + i * 0.13, 0.1, 0.05, 'triangle'); } catch (e) { }
  setTimeout(() => OH().act('walk', { kind: 'treasure', pl: PL }).then(r => { if (r) { fanfare(); doAct('hold', 2, '💰'); banner = { icon: '🗺️', title: '보물을 찾았어요!', sub: '내일은 새 보물 지도가 와요', at: performance.now() }; for (let i = 0; i < 8; i++) pops.push({ x: t.x + (Math.random() - 0.5), y: groundY(t.x, t.z) + 1 + i * 0.2, z: t.z + (Math.random() - 0.5), txt: i % 2 ? '🪙' : '✨', t: -i * 0.1 }); } }), 1300);
}
function trHint() {
  const t = trInfo(); if (!t || trFound()) return '';
  if (Math.hypot(me3.x - t.x, me3.z - t.z) < 1.7) return '✨ [E] 반짝이는 땅 파기 · 보물 지도의 X 자리!';
  if (Math.hypot(me3.x - t.cx, me3.z - t.cz) < t.R) return '🗺️ 보물 지도 동그라미 안이에요 · 땅에서 반짝이는 곳을 찾아요';
  return '';
}
const delivNow = () => { const dv = C.delivOf && C.delivOf(OH().today()), D = wst().deliv; return dv && { ...dv, st: D && D.date === OH().today() ? D.st : 0 }; };
function delivTalk(n, lines) {
  const dv = delivNow(); if (!dv) return;
  if (n.v.id === dv.from && !dv.st) { lines.push(`📦 부탁이 있어! 이 소포를 ${dv.toName}에게 전해 줄래? ${PLACES[dv.toPl] ? PLACES[dv.toPl].name : ''}에 살아`); OH().act('walk', { kind: 'deliv', op: 'take', vid: n.v.id }).then(r => { if (r) doAct('hold', 1.4, '📦'); }); }
  else if (n.v.id === dv.to && dv.st === 1) { lines.push(`📦 어머, ${dv.fromName}가 보낸 소포구나! 먼 길 와 줘서 고마워 💕`); OH().act('walk', { kind: 'deliv', op: 'give', vid: n.v.id }).then(r => { if (r) { fanfare(); doAct('hold', 1.6, '📦'); } }); }
  else if (n.v.id === dv.from && dv.st === 1) lines.push(`${dv.toName}한테 소포 잘 부탁해~ 📦`);
}
function walkNews() {
  const t = C.treasurePl && C.treasurePl(OH().today()), dv = delivNow(), out = [];
  if (t && !trFound()) out.push(`🗺️ 오늘의 보물 지도: ${PLACES[t].name} 어딘가 (지도에 동그라미)`);
  if (dv && dv.st < 2) out.push(dv.st ? `📦 ${dv.toName}에게 소포 전하기 (${PLACES[dv.toPl].name})` : `📦 ${dv.fromName}가 배달 부탁이 있대요 (${PLACES[dv.fromPl].name})`);
  return out;
}
function extraMap(c, cx, cy, sc, k) {
  if (PL === 'valley' && xmasSeason()) { c.fillStyle = '#2f8a4a'; c.beginPath(); c.moveTo(cx + XMAS3.x * sc, cy + XMAS3.z * sc - 5 * k); c.lineTo(cx + XMAS3.x * sc + 4 * k, cy + XMAS3.z * sc + 3 * k); c.lineTo(cx + XMAS3.x * sc - 4 * k, cy + XMAS3.z * sc + 3 * k); c.fill(); c.fillStyle = '#ffd24d'; c.fillRect(cx + XMAS3.x * sc - 1.2 * k, cy + XMAS3.z * sc - 6.5 * k, 2.4 * k, 2.4 * k); }
  const t = trInfo();
  if (t && !trFound()) { c.save(); c.setLineDash([4 * k, 3 * k]); c.strokeStyle = '#e0503a'; c.lineWidth = 2 * k; c.beginPath(); c.arc(cx + t.cx * sc, cy + t.cz * sc, t.R * sc, 0, 7); c.stroke(); c.restore(); c.fillStyle = '#e0503a'; c.font = `bold ${11 * k}px sans-serif`; c.textAlign = 'center'; c.fillText('✕', cx + t.cx * sc, cy + t.cz * sc + 4 * k); }
  const dv = delivNow();
  if (dv && dv.st < 2 && life) for (const n of life.npcs) if (n.v.id === (dv.st ? dv.to : dv.from)) { c.strokeStyle = '#ffcf3a'; c.lineWidth = 2.5 * k; c.beginPath(); c.arc(cx + n.x * sc, cy + n.z * sc, 6 * k, 0, 7); c.stroke(); }
}
function bikeToggle() {
  if (!myTools().bike) { say('🚲 자전거가 없어요 · C 만들기에서 🚲 나무 자전거를 만들어요 (나무 10 · 철 4 · 돌 2)'); return; }
  if (indoor || SPECIAL3() || boat) { say('🚲 자전거는 바깥에서만 탈 수 있어요'); return; }
  bike = !bike; me3.sit = null; chime(bike ? 4 : 2); say(bike ? '🚲 따르릉! 자전거를 탔어요 · K로 내려요' : '🚲 자전거에서 내렸어요'); liveAt = 0;
  try { const o = OH(), a = o.audio(); if (bike && o.sound()) { o.tone(1760, a.currentTime, 0.12, 0.04, 'sine'); o.tone(1760, a.currentTime + 0.16, 0.12, 0.04, 'sine'); } } catch (e) { }
}
function bikeMesh() {
  if (figs.bike) return figs.bike;
  figs.bike = mk3(q => {
    for (const z of [-0.55, 0.55]) { for (let i = 0; i < 16; i++) { const a = i / 16 * 6.283; q.box(0, 0.36 + Math.sin(a) * 0.32, z + Math.cos(a) * 0.32, 0.06, 0.13, 0.13, [0.15, 0.14, 0.16]); } q.box(0, 0.36, z, 0.05, 0.62, 0.03, [0.75, 0.75, 0.78]); q.box(0, 0.36, z, 0.05, 0.03, 0.62, [0.75, 0.75, 0.78]); }
    const fc = [0.95, 0.42, 0.4];
    q.box(0, 0.62, 0, 0.07, 0.07, 1.0, fc); q.box(0, 0.5, -0.2, 0.07, 0.4, 0.07, fc); q.box(0, 0.55, 0.48, 0.07, 0.45, 0.07, fc);
    q.box(0, 0.78, -0.22, 0.2, 0.06, 0.32, [0.35, 0.22, 0.15]);   // 안장
    q.box(0, 0.86, 0.48, 0.6, 0.05, 0.05, [0.3, 0.3, 0.32]); for (const s of [-1, 1]) q.box(s * 0.3, 0.86, 0.48, 0.08, 0.08, 0.12, [0.2, 0.2, 0.2]);   // 핸들
    q.box(0, 0.62, 0.62, 0.22, 0.18, 0.2, [0.75, 0.55, 0.3]);   // 바구니
    q.box(0, 0.72, 0.58, 0.1, 0.1, 0.05, [1, 0.95, 0.6], 0, 0, 1);   // 등
  });
  return figs.bike;
}

// 🛋️ 가구 3D 모양 (그림 판 대신 진짜 입체) · 앞쪽은 +z · 바닥은 y=0 · 벽장식은 벽(z=0)에서 앞으로 튀어나와요
const FW = [0.66, 0.46, 0.3], FD = [0.4, 0.27, 0.18], FWH = [0.95, 0.94, 0.9], FME = [0.72, 0.74, 0.78], FGO = [0.98, 0.78, 0.3], FGR = [0.35, 0.68, 0.35];
const hexC = h => { const n = parseInt(String(h || '#cccccc').slice(1), 16); return [(n >> 16 & 255) / 255, (n >> 8 & 255) / 255, (n & 255) / 255]; };
const cyl = (q, x, y, z, r, h, col, seg = 12) => q.cone(x, y, z, r, h, seg, col, 0, r);
const cylCap = (q, x, y, z, r, h, col, seg = 12) => { cyl(q, x, y, z, r, h, col, seg); q.cone(x, y + h, z, r, 0.001, seg, col); };
const legs4 = (q, w, d, h, col, t = 0.07) => { for (const a of [-1, 1]) for (const b of [-1, 1]) q.box(a * (w / 2 - t), h / 2, b * (d / 2 - t), t, h, t, col); };
const bead = (q, x0, y0, z0, x1, y1, z1, r, col, n = 8) => { for (let i = 0; i <= n; i++) { const k = i / n; q.sphere(x0 + (x1 - x0) * k, y0 + (y1 - y0) * k, z0 + (z1 - z0) * k, r, col, 1, 7); } };
const starPts = (q, x, y, z, R, col, em) => { q.sphere(x, y, z, R * 0.42, col, 1, 8); for (let i = 0; i < 5; i++) { const a = Math.PI / 2 + i * 1.2566; for (let k = 1; k <= 3; k++) q.box(x + Math.cos(a) * R * k * 0.3, y + Math.sin(a) * R * k * 0.3, z, R * (0.36 - k * 0.08), R * (0.36 - k * 0.08), R * 0.25, col, 0, 0, em); } };
const heartPts = (q, x, y, z, r, col, em, flat = 1) => { q.sphere(x - r * 0.55, y + r * 0.2, z, r * 0.62, col, 1, 10, 1); q.sphere(x + r * 0.55, y + r * 0.2, z, r * 0.62, col, 1, 10, 1); for (let k = 0; k < 4; k++) q.sphere(x, y - r * 0.25 - k * r * 0.22, z, r * (0.75 - k * 0.17), col, 1, 8); };
const FURN3D = {
  bed: q => { q.box(0, 0.2, 0, 1.25, 0.4, 1.95, FW); q.box(0, 0.47, 0.03, 1.12, 0.18, 1.8, FWH); q.box(0, 0.6, 0.38, 1.18, 0.1, 1.15, [0.95, 0.6, 0.7]); q.box(0, 0.63, -0.62, 0.78, 0.15, 0.36, FWH); q.box(0, 0.75, -0.95, 1.25, 1.1, 0.1, FD); q.box(0, 1.32, -0.95, 1.3, 0.08, 0.14, FW); },
  sofa: (q, it) => { const c = [0.62, 0.72, 0.9]; q.box(0, 0.22, 0, 1.6, 0.34, 0.85, c); for (const s of [-1, 1]) q.box(s * 0.36, 0.46, 0.06, 0.7, 0.16, 0.7, c.map(v => v * 1.06)); q.box(0, 0.7, -0.33, 1.6, 0.66, 0.2, c.map(v => v * 0.92)); for (const s of [-1, 1]) q.box(s * 0.75, 0.52, 0, 0.16, 0.45, 0.85, c.map(v => v * 0.9)); q.box(0.4, 0.62, -0.18, 0.35, 0.3, 0.12, [1, 0.8, 0.55]); },
  chair: q => { q.box(0, 0.47, 0, 0.55, 0.07, 0.55, FW); legs4(q, 0.55, 0.55, 0.45, FD); q.box(0, 0.85, -0.24, 0.55, 0.65, 0.07, FW); q.box(0, 0.52, 0.02, 0.48, 0.06, 0.46, [0.9, 0.55, 0.5]); },
  dining: q => { q.box(0, 0.76, 0, 1.45, 0.08, 0.95, FW); legs4(q, 1.4, 0.9, 0.73, FD, 0.09); q.box(0, 0.81, 0, 1.2, 0.01, 0.4, [0.95, 0.85, 0.85]); for (const s of [-1, 1]) cyl(q, s * 0.4, 0.8, 0, 0.17, 0.03, FWH, 14); cylCap(q, 0, 0.8, 0, 0.07, 0.22, [0.6, 0.8, 0.95], 8); q.sphere(0, 1.08, 0, 0.1, [1, 0.5, 0.6], 1, 8); },
  stove: q => { q.box(0, 0.45, 0, 1.2, 0.9, 0.65, FWH); q.box(0, 0.91, 0, 1.22, 0.04, 0.67, [0.25, 0.25, 0.28]); for (const s of [-1, 1]) cyl(q, s * 0.3, 0.93, 0, 0.16, 0.02, [0.12, 0.12, 0.12]); q.box(0, 0.42, 0.33, 0.8, 0.42, 0.02, [0.2, 0.22, 0.26], 0, 0, 0.15); for (let i = 0; i < 4; i++) q.sphere(-0.4 + i * 0.27, 0.78, 0.34, 0.035, [0.3, 0.3, 0.3], 1, 6); cyl(q, 0.3, 0.95, 0, 0.14, 0.12, [0.9, 0.35, 0.3]); q.box(0.3, 1.08, 0.12, 0.04, 0.03, 0.2, FD); },
  bath: q => { q.box(0, 0.33, 0, 1.6, 0.58, 0.85, FWH); q.box(0, 0.6, 0, 1.4, 0.04, 0.65, [0.55, 0.78, 1], 0, 0, 0.3); for (let i = 0; i < 6; i++) q.sphere(-0.5 + i * 0.2, 0.66, (i % 2 - 0.5) * 0.3, 0.09, [1, 1, 1], 0.7, 7); for (const a of [-1, 1]) for (const b of [-1, 1]) q.sphere(a * 0.68, 0.04, b * 0.33, 0.06, FGO, 1, 6); q.box(-0.72, 0.85, 0, 0.06, 0.3, 0.06, FME); q.box(-0.65, 0.98, 0, 0.18, 0.05, 0.05, FME); },
  toilet: q => { q.box(0, 0.2, 0.08, 0.38, 0.4, 0.45, FWH); q.sphere(0, 0.42, 0.12, 0.27, FWH, 0.42, 12, 0.85); q.box(0, 0.47, 0.12, 0.42, 0.04, 0.5, [0.92, 0.92, 0.95]); q.box(0, 0.7, -0.2, 0.48, 0.55, 0.2, FWH); q.box(0.16, 0.92, -0.09, 0.08, 0.03, 0.04, FME); },
  tv: q => { q.box(0, 0.22, 0, 1.2, 0.44, 0.45, FW); q.box(0, 0.3, 0.23, 1.0, 0.12, 0.01, FD); q.box(0, 0.48, 0, 0.12, 0.08, 0.1, [0.15, 0.15, 0.17]); q.box(0, 0.88, 0, 1.15, 0.68, 0.06, [0.12, 0.12, 0.14]); q.box(0, 0.88, 0.035, 1.05, 0.58, 0.01, [0.35, 0.62, 0.92], 0, 0, 0.7); q.box(-0.2, 0.8, 0.042, 0.3, 0.15, 0.005, [0.5, 0.85, 0.5], 0, 0, 0.8); },
  computer: q => { q.box(0, 0.74, 0, 1.1, 0.06, 0.6, FW); legs4(q, 1.05, 0.55, 0.72, FD); q.box(0, 0.785, 0.08, 0.55, 0.03, 0.36, FME); q.box(0, 0.98, -0.1, 0.55, 0.36, 0.03, FME); q.box(0, 0.98, -0.083, 0.5, 0.31, 0.005, [0.45, 0.7, 1], 0, 0, 0.8); cylCap(q, 0.42, 0.77, 0.1, 0.06, 0.12, [1, 0.8, 0.7], 8); },
  piano: q => { const k = [0.1, 0.08, 0.09]; q.box(0, 0.62, -0.12, 1.45, 1.1, 0.5, k); q.box(0, 0.75, 0.2, 1.45, 0.1, 0.25, k); q.box(0, 0.81, 0.21, 1.32, 0.03, 0.2, FWH); for (let i = 0; i < 9; i++) if (i % 7 !== 2) q.box(-0.6 + i * 0.15, 0.84, 0.17, 0.06, 0.03, 0.11, k); for (const s of [-1, 1]) q.box(s * 0.65, 0.35, 0.2, 0.08, 0.7, 0.08, k); q.box(0, 0.25, 0.6, 0.8, 0.06, 0.35, k); legs4(q, 0.75, 0.3, 0.24, k, 0.05); q.box(0, 1.2, 0.14, 0.3, 0.2, 0.02, FWH); },
  lamp: q => { cyl(q, 0, 0, 0, 0.22, 0.05, FD); q.box(0, 0.75, 0, 0.05, 1.45, 0.05, FGO); q.cone(0, 1.35, 0, 0.36, 0.38, 14, [1, 0.92, 0.7], 0, 0.18); q.sphere(0, 1.42, 0, 0.12, [1, 0.95, 0.75], 1, 8); },
  candle: q => { cyl(q, 0, 0, 0, 0.2, 0.04, FGO, 10); for (const [x, h] of [[-0.08, 0.35], [0.1, 0.25]]) { cyl(q, x, 0.04, 0, 0.06, h, FWH, 8); q.cone(x, 0.04 + h, 0, 0.035, 0.1, 6, [1, 0.7, 0.25], 0, 0); } },
  plant: q => { q.cone(0, 0, 0, 0.2, 0.36, 10, [0.8, 0.45, 0.3], 0, 0.27); cyl(q, 0, 0.33, 0, 0.27, 0.05, [0.72, 0.4, 0.26], 10); for (let i = 0; i < 7; i++) { const a = i * 0.9; q.sphere(Math.cos(a) * 0.18, 0.55 + (i % 3) * 0.12, Math.sin(a) * 0.18, 0.2, FGR.map(v => v * (0.85 + (i % 3) * 0.1)), 0.7, 8); } q.sphere(0, 0.85, 0, 0.18, FGR, 1, 8); },
  vase: q => { q.sphere(0, 0.25, 0, 0.2, [0.5, 0.7, 0.95], 1.25, 12); cyl(q, 0, 0.45, 0, 0.09, 0.12, [0.5, 0.7, 0.95], 10); const fc = [[1, 0.5, 0.6], [1, 0.85, 0.3], [0.95, 0.95, 1], [0.8, 0.55, 1], [1, 0.6, 0.4]]; for (let i = 0; i < 5; i++) { const a = i * 1.26, x = Math.cos(a) * 0.14, z = Math.sin(a) * 0.14; bead(q, 0, 0.5, 0, x, 0.85, z, 0.015, FGR, 5); q.sphere(x, 0.88, z, 0.09, fc[i], 0.8, 8); q.sphere(x, 0.9, z, 0.035, [1, 0.9, 0.4], 1, 5); } },
  teddy: q => { const b = [0.72, 0.5, 0.32]; q.sphere(0, 0.3, 0, 0.27, b, 1.05, 12); q.sphere(0, 0.68, 0.02, 0.2, b, 1, 12); for (const s of [-1, 1]) { q.sphere(s * 0.15, 0.85, 0, 0.07, b, 1, 8); q.sphere(s * 0.26, 0.38, 0.05, 0.09, b, 1.3, 8); q.sphere(s * 0.14, 0.08, 0.12, 0.1, b, 0.8, 8); q.sphere(s * 0.07, 0.72, 0.17, 0.025, [0.1, 0.07, 0.05], 1, 5); } q.sphere(0, 0.63, 0.17, 0.08, [0.92, 0.8, 0.65], 0.8, 8); q.sphere(0, 0.66, 0.24, 0.025, [0.1, 0.07, 0.05], 1, 5); q.box(0, 0.5, 0.15, 0.24, 0.06, 0.06, [0.95, 0.4, 0.5]); },
  books: q => { q.box(0, 0.8, 0, 1.0, 1.6, 0.42, FW); q.box(0, 0.8, 0.1, 0.9, 1.5, 0.3, FD); const bc = [[0.85, 0.35, 0.35], [0.35, 0.55, 0.85], [0.95, 0.8, 0.35], [0.45, 0.75, 0.45], [0.75, 0.5, 0.85], [0.95, 0.6, 0.4]]; for (let s = 0; s < 3; s++) { q.box(0, 0.08 + s * 0.52, 0.06, 0.92, 0.05, 0.36, FW); let x = -0.4; for (let i = 0; x < 0.38; i++) { const w = 0.07 + ((i * 7 + s * 3) % 4) * 0.02, h = 0.3 + ((i * 5 + s) % 3) * 0.05; q.box(x + w / 2, 0.11 + s * 0.52 + h / 2, 0.08, w - 0.01, h, 0.26, bc[(i + s * 2) % 6]); x += w; } } },
  guitar: q => { const b = [0.85, 0.5, 0.25]; q.box(0, 0.05, 0, 0.4, 0.1, 0.3, FD); q.sphere(0, 0.38, 0, 0.26, b, 0.9, 12, 1); q.sphere(0, 0.68, 0, 0.19, b, 0.9, 12, 1); for (const o of [-1, 1]) q.box(0, 0.5, o * 0.0, 0.01, 0.01, 0.01, b); q.sphere(0, 0.5, 0.2, 0.08, [0.15, 0.1, 0.08], 1, 8); q.box(0, 1.08, 0.05, 0.08, 0.7, 0.05, FD); q.box(0, 1.48, 0.05, 0.13, 0.16, 0.05, [0.2, 0.14, 0.1]); q.box(0, 0.36, 0.22, 0.14, 0.04, 0.03, FD); },
  radio: q => { q.box(0, 0.32, 0, 0.8, 0.5, 0.3, [0.85, 0.45, 0.38]); q.box(0, 0.32, 0.155, 0.7, 0.4, 0.01, [0.95, 0.88, 0.75]); for (const s of [-1, 1]) q.sphere(s * 0.18, 0.3, 0.16, 0.14, [0.3, 0.25, 0.22], 0.9, 10, 1); q.box(0, 0.48, 0.16, 0.2, 0.06, 0.01, [0.4, 0.9, 0.6], 0, 0, 0.7); bead(q, 0.3, 0.57, 0, 0.45, 1.0, -0.05, 0.018, FME, 8); legs4(q, 0.7, 0.25, 0.08, FD, 0.05); },
  coffee: q => { cyl(q, 0, 0, 0, 0.06, 0.7, FD, 8); cyl(q, 0, 0, 0, 0.25, 0.04, FD, 10); cylCap(q, 0, 0.7, 0, 0.38, 0.05, FW, 16); q.cone(0, 0.75, 0, 0.09, 0.14, 10, FWH, 0, 0.11); cyl(q, 0, 0.87, 0, 0.1, 0.01, [0.4, 0.25, 0.15], 10); q.box(0.13, 0.82, 0, 0.04, 0.08, 0.02, FWH); cyl(q, 0, 0.75, 0, 0.16, 0.01, FWH, 12); q.box(-0.2, 0.78, 0.1, 0.12, 0.05, 0.12, [0.95, 0.75, 0.5]); },
  cake: q => { cylCap(q, 0, 0, 0, 0.36, 0.25, FWH, 16); cylCap(q, 0, 0.25, 0, 0.26, 0.2, [1, 0.75, 0.82], 16); for (let i = 0; i < 8; i++) { const a = i * 0.785; q.sphere(Math.cos(a) * 0.31, 0.26, Math.sin(a) * 0.31, 0.05, [1, 0.85, 0.9], 1, 6); } for (let i = 0; i < 5; i++) { const a = i * 1.26; q.sphere(Math.cos(a) * 0.17, 0.5, Math.sin(a) * 0.17, 0.05, [0.95, 0.2, 0.3], 1, 7); } for (const x of [-0.06, 0.06]) { cyl(q, x, 0.45, 0, 0.018, 0.14, [0.6, 0.8, 1], 6); q.cone(x, 0.6, 0, 0.018, 0.05, 5, [1, 0.75, 0.3], 0, 0); } },
  gift: q => { const r = [0.92, 0.35, 0.4], y = [1, 0.85, 0.35]; q.box(0, 0.28, 0, 0.6, 0.56, 0.6, r); q.box(0, 0.6, 0, 0.66, 0.1, 0.66, r.map(v => v * 0.92)); q.box(0, 0.33, 0, 0.12, 0.66, 0.62, y); q.box(0, 0.33, 0, 0.62, 0.66, 0.12, y); for (const s of [-1, 1]) q.sphere(s * 0.1, 0.72, 0, 0.1, y, 0.7, 8, 1.3); q.sphere(0, 0.7, 0, 0.05, y, 1, 6); },
  balloon: q => { cyl(q, 0, 0, 0, 0.1, 0.06, FGO, 8); bead(q, 0, 0.06, 0, 0.03, 1.0, 0, 0.008, FWH, 14); heartPts(q, 0, 1.3, 0, 0.3, [1, 0.35, 0.5], 0.05); },
  telescope: q => { for (let i = 0; i < 3; i++) { const a = i * 2.09; bead(q, Math.cos(a) * 0.35, 0, Math.sin(a) * 0.35, 0, 0.75, 0, 0.025, FD, 10); } for (let i = 0; i <= 10; i++) { const k = i / 10; q.sphere(-0.3 + k * 0.65, 0.65 + k * 0.42, 0.1 - k * 0.2, 0.06 + k * 0.035, i === 10 ? [0.5, 0.75, 1] : [0.3, 0.38, 0.6], 1, 8); } q.sphere(0, 0.8, 0, 0.06, FGO, 1, 6); },
  xmas: q => { cyl(q, 0, 0, 0, 0.1, 0.25, FD, 8); for (let i = 0; i < 3; i++) q.cone(0, 0.2 + i * 0.38, 0, 0.55 - i * 0.14, 0.6, 12, [0.2, 0.55, 0.3].map(v => v * (1 + i * 0.08))); const oc = [[1, 0.3, 0.35], [1, 0.85, 0.3], [0.4, 0.6, 1], [1, 0.5, 0.8]]; for (let i = 0; i < 10; i++) { const a = i * 2.4, y = 0.3 + (i % 5) * 0.25, r = 0.5 - (i % 5) * 0.09; q.sphere(Math.cos(a) * r, y, Math.sin(a) * r, 0.05, oc[i % 4], 1, 6); } starPts(q, 0, 1.45, 0, 0.18, [1, 0.88, 0.3], 0.8); },
  snowman: q => { q.sphere(0, 0.35, 0, 0.35, FWH, 0.95, 12); q.sphere(0, 0.83, 0, 0.25, FWH, 1, 12); q.box(0, 1.06, 0, 0.36, 0.04, 0.36, [0.15, 0.15, 0.18]); q.box(0, 1.2, 0, 0.24, 0.26, 0.24, [0.15, 0.15, 0.18]); q.box(0, 0.65, 0, 0.42, 0.08, 0.42, [0.9, 0.3, 0.35]); q.sphere(0, 0.82, 0.25, 0.04, [1, 0.55, 0.2], 1, 6); q.sphere(0, 0.82, 0.29, 0.03, [1, 0.55, 0.2], 1, 5); for (const s of [-1, 1]) q.sphere(s * 0.08, 0.9, 0.22, 0.025, [0.1, 0.1, 0.1], 1, 5); for (let i = 0; i < 3; i++) q.sphere(0, 0.3 + i * 0.12, 0.33, 0.03, [0.1, 0.1, 0.1], 1, 5); },
  lantern: q => { q.box(0, 0.6, 0, 0.05, 1.2, 0.05, FD); q.box(0, 1.2, 0.15, 0.04, 0.04, 0.35, FD); q.sphere(0, 0.85, 0.3, 0.2, [1, 0.35, 0.3], 1.3, 12); cyl(q, 0, 1.08, 0.3, 0.1, 0.05, FGO, 8); cyl(q, 0, 0.58, 0.3, 0.1, 0.05, FGO, 8); bead(q, 0, 0.58, 0.3, 0, 0.42, 0.3, 0.02, FGO, 4); },
  campfire: q => { for (let i = 0; i < 8; i++) { const a = i * 0.785; q.blob(Math.cos(a) * 0.45, 0.08, Math.sin(a) * 0.45, 0.13, [0.55, 0.52, 0.5], () => 0.5); } for (let i = 0; i < 3; i++) q.box(0, 0.1 + i * 0.05, 0, 0.75, 0.1, 0.12, FD, i * 1.05); q.cone(0, 0.15, 0, 0.22, 0.5, 8, [1, 0.5, 0.15], 0, 0); q.cone(0.05, 0.15, 0, 0.12, 0.35, 6, [1, 0.85, 0.3], 0, 0); },
  mushroom: q => { q.cone(0, 0, 0, 0.13, 0.35, 10, [0.95, 0.92, 0.85], 0, 0.1); q.sphere(0, 0.38, 0, 0.32, [0.88, 0.25, 0.25], 0.55, 14); for (let i = 0; i < 6; i++) { const a = i * 1.05; q.sphere(Math.cos(a) * 0.2, 0.47, Math.sin(a) * 0.2, 0.05, FWH, 0.6, 6); } q.sphere(0, 0.56, 0, 0.05, FWH, 0.6, 6); },
  rock: q => { q.blob(0, 0.25, 0, 0.42, [0.6, 0.58, 0.56], () => 0.5, 0.75); q.blob(0.25, 0.12, 0.2, 0.2, [0.55, 0.53, 0.52], () => 0.4); q.sphere(-0.1, 0.42, 0.25, 0.08, [0.45, 0.7, 0.4], 0.5, 6); },
  tulip: q => { q.box(0, 0.12, 0, 0.6, 0.24, 0.35, [0.8, 0.5, 0.35]); q.box(0, 0.25, 0, 0.56, 0.02, 0.31, [0.4, 0.28, 0.18]); const tc = [[1, 0.35, 0.45], [1, 0.8, 0.3], [0.95, 0.5, 0.85]]; for (let i = 0; i < 3; i++) { const x = -0.2 + i * 0.2; bead(q, x, 0.25, 0, x, 0.6, 0, 0.018, FGR, 5); q.box(x + 0.05, 0.36, 0, 0.08, 0.15, 0.02, FGR); q.cone(x, 0.58, 0, 0.04, 0.14, 8, tc[i], 0, 0.085); } },
  cactus: q => { q.cone(0, 0, 0, 0.2, 0.28, 10, [0.85, 0.5, 0.35], 0, 0.24); const g = [0.35, 0.6, 0.35]; q.sphere(0, 0.62, 0, 0.16, g, 2.4, 10); for (const s of [-1, 1]) { q.sphere(s * 0.2, 0.62 + s * 0.06, 0, 0.07, g, 1, 8); q.sphere(s * 0.27, 0.75 + s * 0.06, 0, 0.07, g, 1.8, 8); } q.sphere(0, 1.0, 0, 0.06, [1, 0.5, 0.7], 0.7, 6); },
  parasol: q => { cyl(q, 0, 0, 0, 0.25, 0.08, [0.85, 0.85, 0.85], 10); q.box(0, 1.0, 0, 0.05, 1.95, 0.05, FWH); for (let i = 0; i < 8; i++) { const a0 = i / 8 * 6.283, a1 = (i + 1) / 8 * 6.283, c = i % 2 ? FWH : [0.95, 0.4, 0.45]; q.tri([Math.cos(a1) * 0.95, 1.65, Math.sin(a1) * 0.95], [Math.cos(a0) * 0.95, 1.65, Math.sin(a0) * 0.95], [0, 2.0, 0], c); } },
  tent: q => { q.cone(0, 0, 0, 1.0, 1.25, 4, [0.95, 0.6, 0.3]); q.cone(0, 0.01, 0.12, 0.42, 0.75, 4, [0.3, 0.2, 0.15]); q.box(0, 1.3, 0, 0.04, 0.2, 0.04, FD); q.box(0.08, 1.38, 0, 0.12, 0.08, 0.01, [0.95, 0.35, 0.4]); },
  fountain: q => { const s = [0.78, 0.78, 0.82]; cylCap(q, 0, 0, 0, 0.75, 0.3, s, 18); cyl(q, 0, 0.28, 0, 0.68, 0.01, [0.45, 0.7, 1], 18); q.cone(0, 0.29, 0, 0.66, 0.001, 18, [0.45, 0.72, 1]); cyl(q, 0, 0.3, 0, 0.1, 0.5, s, 10); q.cone(0, 0.75, 0, 0.12, 0.15, 12, s, 0, 0.32); q.cone(0, 0.9, 0, 0.3, 0.001, 12, [0.5, 0.78, 1]); q.sphere(0, 1.05, 0, 0.08, [0.75, 0.9, 1], 1.6, 8); for (let i = 0; i < 6; i++) { const a = i * 1.05; bead(q, Math.cos(a) * 0.25, 0.9, Math.sin(a) * 0.25, Math.cos(a) * 0.5, 0.32, Math.sin(a) * 0.5, 0.025, [0.75, 0.9, 1], 5); } },
  carousel: q => { cylCap(q, 0, 0, 0, 0.95, 0.15, [0.95, 0.85, 0.7], 18); cyl(q, 0, 0.15, 0, 0.1, 1.3, FGO, 8); for (let i = 0; i < 10; i++) { const a0 = i / 10 * 6.283, a1 = (i + 1) / 10 * 6.283, c = i % 2 ? FWH : [0.95, 0.45, 0.55]; q.tri([Math.cos(a1), 1.45, Math.sin(a1)], [Math.cos(a0), 1.45, Math.sin(a0)], [0, 1.95, 0], c); } cyl(q, 0, 1.38, 0, 1.0, 0.08, FGO, 18); starPts(q, 0, 2.05, 0, 0.12, FGO, 0.6); const hc = [FWH, [0.6, 0.75, 1], [1, 0.8, 0.5], [0.85, 0.6, 1]]; for (let i = 0; i < 4; i++) { const a = i * 1.571, x = Math.cos(a) * 0.68, z = Math.sin(a) * 0.68, y = 0.55 + (i % 2) * 0.15; q.box(x, 0.8, z, 0.03, 1.2, 0.03, FGO); q.sphere(x, y, z, 0.16, hc[i], 0.7, 8, 1.5); q.sphere(x + Math.cos(a + 1.57) * 0.2, y + 0.14, z + Math.sin(a + 1.57) * 0.2, 0.08, hc[i], 1.2, 7); } },
  ferris: q => { for (const s of [-1, 1]) { bead(q, -0.6, 0, s * 0.18, 0, 1.25, s * 0.18, 0.035, FME, 9); bead(q, 0.6, 0, s * 0.18, 0, 1.25, s * 0.18, 0.035, FME, 9); } for (let i = 0; i < 24; i++) { const a = i / 24 * 6.283; q.box(Math.cos(a) * 1.0, 1.25 + Math.sin(a) * 1.0, 0, 0.12, 0.12, 0.08, FWH); } const cc = [[1, 0.5, 0.55], [0.5, 0.75, 1], [1, 0.85, 0.35], [0.6, 0.9, 0.55], [0.85, 0.6, 1], [1, 0.65, 0.35]]; for (let i = 0; i < 6; i++) { const a = i / 6 * 6.283; bead(q, 0, 1.25, 0, Math.cos(a) * 0.95, 1.25 + Math.sin(a) * 0.95, 0, 0.02, FWH, 6); q.box(Math.cos(a) * 1.0, 1.25 + Math.sin(a) * 1.0 - 0.18, 0, 0.24, 0.22, 0.24, cc[i]); } q.sphere(0, 1.25, 0, 0.1, FGO, 1, 8); },
  chapel: q => { q.box(0, 0.5, 0, 1.0, 1.0, 1.2, FWH); q.cone(0, 1.0, 0, 0.85, 0.5, 4, [0.85, 0.45, 0.5]); q.box(0, 1.1, 0.45, 0.35, 0.6, 0.35, FWH); q.cone(0, 1.4, 0.45, 0.3, 0.45, 4, [0.85, 0.45, 0.5]); q.box(0, 1.95, 0.45, 0.04, 0.2, 0.04, FGO); q.box(0, 1.98, 0.45, 0.12, 0.04, 0.04, FGO); q.box(0, 0.3, 0.61, 0.3, 0.6, 0.02, FW); heartPts(q, 0, 0.82, 0.62, 0.08, [1, 0.5, 0.6], 0.6); },
  castle: q => { const s = [0.85, 0.82, 0.78]; q.box(0, 0.4, 0, 1.2, 0.8, 0.8, s); for (const a of [-1, 1]) for (const b of [-1, 1]) { cyl(q, a * 0.6, 0, b * 0.4, 0.2, 1.05, s, 10); q.cone(a * 0.6, 1.05, b * 0.4, 0.25, 0.45, 10, [0.55, 0.5, 0.85]); q.box(a * 0.6, 1.6, b * 0.4, 0.02, 0.15, 0.02, FD); q.box(a * 0.6 + 0.06, 1.63, b * 0.4, 0.1, 0.06, 0.01, [1, 0.45, 0.55]); } cyl(q, 0, 0.8, 0, 0.25, 0.5, s, 10); q.cone(0, 1.3, 0, 0.3, 0.55, 10, [0.9, 0.45, 0.55]); q.box(0, 0.25, 0.41, 0.3, 0.5, 0.02, FD); for (let i = 0; i < 5; i++) q.box(-0.4 + i * 0.2, 0.86, 0.38, 0.1, 0.12, 0.06, s); heartPts(q, 0, 1.0, 0.25, 0.06, [1, 0.5, 0.6], 0.5); },
  globe: q => { cylCap(q, 0, 0, 0, 0.28, 0.16, FW, 14); q.sphere(0, 0.45, 0, 0.3, [0.75, 0.88, 1], 1, 14); q.box(0, 0.35, 0, 0.16, 0.12, 0.14, [0.95, 0.6, 0.5]); q.cone(0, 0.41, 0, 0.13, 0.1, 4, [0.6, 0.35, 0.3]); q.cone(0.12, 0.2, 0.05, 0.06, 0.18, 6, [0.25, 0.55, 0.35]); },
  sled: q => { for (const s of [-1, 1]) { q.box(s * 0.3, 0.04, 0, 0.05, 0.05, 1.2, [0.75, 0.2, 0.25]); q.box(s * 0.3, 0.12, 0.6, 0.05, 0.2, 0.05, [0.75, 0.2, 0.25]); for (const z of [-0.35, 0.35]) q.box(s * 0.3, 0.14, z, 0.05, 0.2, 0.05, FD); } for (let i = 0; i < 4; i++) q.box(0, 0.27, -0.4 + i * 0.26, 0.75, 0.05, 0.2, FW); q.box(0, 0.45, -0.52, 0.75, 0.3, 0.05, FW); },
  deer: q => { const b = [0.7, 0.48, 0.3]; q.sphere(0, 0.62, 0, 0.26, b, 0.85, 12, 1); q.sphere(0, 0.62, -0.25, 0.22, b, 0.85, 10, 1); for (const a of [-1, 1]) for (const z of [-0.25, 0.15]) q.box(a * 0.12, 0.25, z, 0.07, 0.5, 0.07, b); q.sphere(0, 1.0, 0.25, 0.15, b, 1, 10); q.sphere(0, 0.95, 0.4, 0.07, [1, 0.25, 0.25], 1, 8); bead(q, 0, 0.75, 0.15, 0, 0.92, 0.22, 0.09, b, 3); for (const s of [-1, 1]) { bead(q, s * 0.08, 1.12, 0.22, s * 0.22, 1.4, 0.18, 0.025, [0.45, 0.3, 0.2], 6); bead(q, s * 0.15, 1.27, 0.2, s * 0.26, 1.32, 0.3, 0.02, [0.45, 0.3, 0.2], 3); q.sphere(s * 0.06, 1.04, 0.37, 0.025, [0.1, 0.07, 0.05], 1, 5); } },
  santa: q => { const r = [0.85, 0.2, 0.22]; q.cone(0, 0, 0, 0.32, 0.7, 12, r, 0, 0.18); q.sphere(0, 0.35, 0.05, 0.27, r, 1, 10); q.box(0, 0.36, 0, 0.6, 0.06, 0.56, [0.15, 0.12, 0.1]); q.box(0, 0.36, 0.28, 0.1, 0.08, 0.02, FGO); q.sphere(0, 0.82, 0, 0.17, [1, 0.82, 0.7], 1, 10); q.sphere(0, 0.72, 0.1, 0.15, FWH, 0.9, 10); q.cone(0, 0.92, 0, 0.17, 0.3, 10, r); q.sphere(0, 1.23, 0, 0.05, FWH, 1, 6); cyl(q, 0, 0.9, 0, 0.18, 0.05, FWH, 10); for (const s of [-1, 1]) q.sphere(s * 0.06, 0.85, 0.15, 0.02, [0.1, 0.1, 0.1], 1, 5); },
  logbench: q => { for (const s of [-1, 1]) q.box(s * 0.55, 0.18, 0, 0.3, 0.36, 0.36, FD); q.box(0, 0.42, 0, 1.5, 0.14, 0.4, FW); q.box(0, 0.42, 0.2, 1.5, 0.12, 0.02, [0.5, 0.33, 0.2]); for (const s of [-1, 1]) q.box(s * 0.75, 0.42, 0, 0.02, 0.12, 0.38, [0.85, 0.7, 0.5]); },
  woodbox: q => { q.box(0, 0.35, 0, 0.7, 0.7, 0.7, FW); for (const y of [0.06, 0.64]) q.box(0, y, 0, 0.74, 0.1, 0.74, FD); for (const a of [-1, 1]) q.box(a * 0.33, 0.35, 0.36, 0.08, 0.7, 0.02, FD); q.box(0, 0.35, 0.36, 0.7, 0.08, 0.02, FD, 0); },
  moai: q => { const s = [0.55, 0.55, 0.58]; q.box(0, 0.12, 0, 0.6, 0.24, 0.5, s); q.box(0, 0.75, 0, 0.5, 1.05, 0.42, s); q.box(0, 1.05, 0.22, 0.48, 0.1, 0.06, s.map(v => v * 0.85)); q.box(0, 0.86, 0.25, 0.1, 0.3, 0.1, s.map(v => v * 0.95)); q.box(0, 0.6, 0.22, 0.24, 0.05, 0.03, s.map(v => v * 0.75)); for (const x of [-1, 1]) q.box(x * 0.13, 0.98, 0.22, 0.12, 0.06, 0.02, [0.3, 0.3, 0.32]); },
  anvil: q => { cylCap(q, 0, 0, 0, 0.3, 0.45, FD, 10); const m = [0.3, 0.3, 0.33]; q.box(0, 0.52, 0, 0.3, 0.14, 0.24, m); q.box(0, 0.66, 0, 0.6, 0.16, 0.28, m); q.box(0.38, 0.69, 0, 0.18, 0.1, 0.16, m); q.box(-0.1, 0.8, 0.1, 0.08, 0.08, 0.35, FME, 0.5); q.box(-0.1, 0.8, 0.3, 0.06, 0.06, 0.2, FW, 0.5); },
  crown: q => { cylCap(q, 0, 0, 0, 0.32, 0.12, [0.85, 0.3, 0.4], 12); cyl(q, 0, 0.12, 0, 0.22, 0.14, FGO, 14); for (let i = 0; i < 6; i++) { const a = i * 1.047; q.cone(Math.cos(a) * 0.2, 0.26, Math.sin(a) * 0.2, 0.05, 0.14, 6, FGO); q.sphere(Math.cos(a) * 0.2, 0.42, Math.sin(a) * 0.2, 0.03, FWH, 1, 5); q.sphere(Math.cos(a) * 0.22, 0.19, Math.sin(a) * 0.22, 0.03, i % 2 ? [0.4, 0.6, 1] : [1, 0.3, 0.4], 1, 5); } },
  crystallamp: q => { cylCap(q, 0, 0, 0, 0.22, 0.12, [0.3, 0.28, 0.35], 10); for (let i = 0; i < 4; i++) { const a = i * 1.57; q.cone(Math.cos(a) * 0.08, 0.12, Math.sin(a) * 0.08, 0.08, 0.35 + (i % 2) * 0.15, 6, [0.75, 0.55, 1], 0, 0); } q.cone(0, 0.12, 0, 0.11, 0.7, 6, [0.8, 0.65, 1], 0, 0); },
  geode: q => { q.blob(0, 0.25, 0, 0.42, [0.5, 0.45, 0.48], () => 0.5, 0.75); for (let i = 0; i < 6; i++) { const a = i * 1.05; q.cone(Math.cos(a) * 0.15, 0.4, Math.sin(a) * 0.15 + 0.1, 0.07, 0.3, 6, [0.55, 0.8, 1], 0, 0); } q.cone(0, 0.42, 0.1, 0.1, 0.45, 6, [0.7, 0.9, 1], 0, 0); },
  jellylamp: q => { cylCap(q, 0, 0, 0, 0.22, 0.1, FW, 12); q.sphere(0, 0.38, 0, 0.27, [0.45, 0.95, 0.5], 1.05, 14); for (const s of [-1, 1]) q.sphere(s * 0.09, 0.45, 0.24, 0.035, [0.08, 0.1, 0.08], 1, 6); },
  relic_vase: q => { const c = [0.78, 0.5, 0.32]; q.sphere(0, 0.35, 0, 0.3, c, 1.1, 14); cyl(q, 0, 0.62, 0, 0.12, 0.2, c, 12); q.cone(0, 0.8, 0, 0.12, 0.06, 12, c, 0, 0.17); for (const y of [0.3, 0.45]) cyl(q, 0, y, 0, 0.305, 0.03, [0.3, 0.2, 0.15], 16); for (const s of [-1, 1]) q.sphere(s * 0.17, 0.67, 0, 0.05, c, 1.3, 6); },
  relic_cup: q => { cylCap(q, 0, 0, 0, 0.24, 0.08, FGO, 12); cyl(q, 0, 0.08, 0, 0.05, 0.3, FGO, 8); q.sphere(0, 0.38, 0, 0.08, FGO, 0.7, 8); q.cone(0, 0.4, 0, 0.08, 0.32, 14, FGO, 0, 0.24); for (const s of [-1, 1]) bead(q, s * 0.2, 0.68, 0, s * 0.32, 0.52, 0, 0.03, FGO, 4); q.sphere(0, 0.55, 0.2, 0.04, [1, 0.3, 0.4], 1, 6); },
  relic_urn: q => { const c = [0.2, 0.25, 0.45]; q.sphere(0, 0.38, 0, 0.3, c, 1.2, 14); cyl(q, 0, 0.7, 0, 0.14, 0.12, c, 12); q.sphere(0, 0.86, 0, 0.14, FGO, 0.6, 10); q.sphere(0, 0.97, 0, 0.04, FGO, 1, 6); for (let i = 0; i < 8; i++) { const a = i * 0.785; q.sphere(Math.cos(a) * 0.3, 0.38 + (i % 2) * 0.12, Math.sin(a) * 0.3, 0.035, [1, 0.9, 0.5], 1, 5); } },
  // ---- 벽장식 ----
  frame: q => { q.box(0, 0, 0.03, 1.0, 0.8, 0.06, FW); q.box(0, 0.12, 0.065, 0.86, 0.42, 0.01, [0.6, 0.8, 1]); q.box(0, -0.18, 0.066, 0.86, 0.24, 0.01, [0.5, 0.78, 0.45]); q.sphere(0.25, 0.2, 0.07, 0.06, [1, 0.9, 0.5], 1, 6); q.box(-0.2, -0.05, 0.07, 0.22, 0.2, 0.01, [0.95, 0.85, 0.75]); q.box(-0.2, 0.08, 0.072, 0.26, 0.06, 0.01, [0.85, 0.4, 0.4]); },
  clock: q => { q.box(0, 0, 0.06, 0.5, 0.95, 0.12, FW); q.box(0, 0.23, 0.125, 0.4, 0.4, 0.01, FWH); for (let i = 0; i < 12; i++) { const a = i * 0.5236; q.box(Math.cos(a) * 0.16, 0.23 + Math.sin(a) * 0.16, 0.132, 0.025, 0.025, 0.005, FD); } q.box(0, 0.28, 0.135, 0.02, 0.1, 0.005, [0.1, 0.1, 0.1]); q.box(0.05, 0.23, 0.135, 0.1, 0.02, 0.005, [0.1, 0.1, 0.1]); q.box(0, -0.2, 0.125, 0.3, 0.42, 0.01, [0.3, 0.2, 0.14]); q.box(0, -0.2, 0.13, 0.02, 0.3, 0.01, FGO); q.sphere(0, -0.36, 0.135, 0.06, FGO, 1, 8, 1); },
  mirror: q => { q.box(0, 0, 0.03, 0.75, 1.0, 0.06, FGO); q.box(0, 0, 0.062, 0.62, 0.86, 0.01, [0.85, 0.92, 1], 0, 0, 0.4); q.box(-0.15, 0.2, 0.068, 0.06, 0.4, 0.005, [1, 1, 1], 0, 0, 0.6); },
  window: q => { q.box(0, 0, 0.03, 1.05, 0.95, 0.06, FWH); q.box(0, 0, 0.062, 0.9, 0.8, 0.01, [0.6, 0.82, 1], 0, 0, 0.7); q.box(0, 0, 0.07, 0.05, 0.8, 0.02, FWH); q.box(0, 0, 0.07, 0.9, 0.05, 0.02, FWH); for (const s of [-1, 1]) q.box(s * 0.55, -0.05, 0.1, 0.22, 1.1, 0.04, [1, 0.72, 0.78]); q.box(0, 0.55, 0.1, 1.4, 0.06, 0.06, FW); q.box(0, -0.5, 0.09, 1.15, 0.05, 0.16, FWH); },
  star: q => starPts(q, 0, 0, 0.05, 0.4, [1, 0.88, 0.35], 0.7),
  heartwall: q => heartPts(q, 0, 0.05, 0.08, 0.3, [1, 0.42, 0.55], 0.15),
  sock: q => { const r = [0.85, 0.22, 0.25]; q.box(0, 0.1, 0.06, 0.25, 0.55, 0.1, r); q.box(0.1, -0.2, 0.06, 0.42, 0.22, 0.1, r); q.box(0, 0.38, 0.06, 0.29, 0.12, 0.12, FWH); q.box(0.27, -0.2, 0.06, 0.1, 0.2, 0.11, FWH); q.box(0, 0.6, 0.03, 0.03, 0.1, 0.03, FGO); },
  bell: q => { q.sphere(0, 0.1, 0.18, 0.22, FGO, 1, 12); q.cone(0, -0.18, 0.18, 0.28, 0.3, 14, FGO, 0, 0.2); q.sphere(0, -0.22, 0.18, 0.06, [0.75, 0.55, 0.2], 1, 6); for (const s of [-1, 1]) q.sphere(s * 0.12, 0.35, 0.18, 0.1, [0.9, 0.25, 0.3], 0.7, 8, 1.4); q.sphere(0, 0.35, 0.18, 0.05, [0.9, 0.25, 0.3], 1, 6); },
  bigstar: q => starPts(q, 0, 0, 0.08, 0.6, [1, 0.85, 0.3], 0.9),
  relic_scroll: q => { q.box(0, 0, 0.03, 1.0, 0.7, 0.02, [0.92, 0.84, 0.66]); for (const y of [-0.37, 0.37]) q.box(0, y, 0.05, 1.12, 0.08, 0.08, FD); for (let i = 0; i < 6; i++) q.box(-0.3 + i * 0.1, -0.1 + Math.sin(i) * 0.12, 0.045, 0.07, 0.02, 0.005, [0.55, 0.4, 0.3]); q.box(0.28, 0.12, 0.046, 0.12, 0.025, 0.005, [0.9, 0.2, 0.2], 0.785); q.box(0.28, 0.12, 0.047, 0.12, 0.025, 0.005, [0.9, 0.2, 0.2], -0.785); },
  relic_mask: q => { q.sphere(0, 0, 0.06, 0.32, FGO, 1.25, 12, 1); for (const s of [-1, 1]) { q.sphere(s * 0.12, 0.08, 0.3, 0.06, [0.1, 0.08, 0.06], 0.7, 8, 1.3); q.cone(s * 0.18, 0.3, 0.06, 0.06, 0.35, 6, [0.9, 0.3, 0.4]); } q.box(0, -0.18, 0.33, 0.16, 0.04, 0.02, [0.5, 0.2, 0.15]); q.sphere(0, 0.3, 0.32, 0.05, [0.3, 0.6, 1], 1, 6); },
  woodsign: q => { q.box(0, 0, 0.04, 0.95, 0.5, 0.06, FW); for (let i = 0; i < 3; i++) q.box(-0.1 + (i % 2) * 0.1, 0.12 - i * 0.12, 0.075, 0.6 - i * 0.12, 0.04, 0.005, FD); q.box(0, 0.38, 0.03, 0.02, 0.3, 0.02, [0.8, 0.75, 0.6]); },
};
// 박물관·손에 드는 것: 물고기·곤충·화석·열매 입체 (색은 이름마다 조금씩 달라요)
const LIFE_COL = [[0.95, 0.55, 0.35], [0.45, 0.7, 0.95], [0.95, 0.8, 0.35], [0.55, 0.85, 0.55], [0.85, 0.55, 0.9], [0.95, 0.45, 0.5], [0.6, 0.6, 0.7], [0.4, 0.8, 0.8]];
const FRUIT_COL = { r_apple: [0.9, 0.2, 0.2], r_peach: [1, 0.7, 0.65], r_pear: [0.85, 0.85, 0.4], r_orange: [1, 0.6, 0.15], r_coconut: [0.5, 0.33, 0.2] };
function lifeMesh(k, cat) {
  figs.life3 = figs.life3 || {}; if (figs.life3[k]) return figs.life3[k];
  const h = C.hash ? C.hash(k) : 7, c = LIFE_COL[h % LIFE_COL.length], c2 = LIFE_COL[(h >> 3) % LIFE_COL.length];
  return (figs.life3[k] = mk3(q => {
    if (cat === 'fish') { const L = 0.8 + (h % 5) * 0.12; q.sphere(0, 0, 0, 0.17, c, 0.9, 12, L * 1.6); q.sphere(0, -0.04, 0, 0.13, c.map(v => Math.min(1, v * 1.25)), 0.6, 10, L * 1.3); q.box(-0.3 * L - 0.08, 0, 0, 0.16, 0.28, 0.03, c2); q.box(0, 0.16, 0, 0.18, 0.08, 0.03, c2); for (const s of [-1, 1]) { q.sphere(0.2 * L, 0.04, s * 0.11, 0.035, FWH, 1, 6); q.sphere(0.215 * L, 0.04, s * 0.13, 0.018, [0.05, 0.05, 0.05], 1, 5); } }
    else if (cat === 'bug') { q.sphere(0, 0, 0, 0.07, [0.2, 0.15, 0.12], 1, 8, 2.2); q.sphere(0.15, 0, 0, 0.06, [0.2, 0.15, 0.12], 1, 8); for (const s of [-1, 1]) { q.sphere(0.02, 0.02, s * 0.18, 0.15, c, 0.12, 10, 1.1); q.sphere(-0.1, 0.01, s * 0.13, 0.1, c2, 0.12, 8, 1); bead(q, 0.18, 0.04, s * 0.02, 0.3, 0.14, s * 0.08, 0.008, [0.2, 0.15, 0.12], 4); } }
    else if (cat === 'dig') { const b = [0.92, 0.88, 0.78]; if (h % 3 === 0) { q.sphere(0, 0.2, 0, 0.22, b, 0.9, 12, 1.2); for (const s of [-1, 1]) q.sphere(s * 0.09, 0.24, 0.17, 0.06, [0.25, 0.2, 0.18], 1, 6); q.box(0, 0.05, 0.12, 0.25, 0.08, 0.12, b); } else if (h % 3 === 1) { bead(q, -0.35, 0.08, 0, 0.35, 0.08, 0, 0.05, b, 10); for (const s of [-1, 1]) for (const z of [-1, 1]) q.sphere(s * 0.38, 0.1, z * 0.05, 0.07, b, 1, 7); } else { q.sphere(0, 0.18, 0, 0.22, [0.95, 0.65, 0.2], 1, 10); q.sphere(0.03, 0.18, 0.05, 0.08, [0.35, 0.25, 0.15], 0.6, 6, 1.5); } }
    else { const fc = FRUIT_COL[k] || c; q.sphere(0, 0, 0, 0.17, fc, 0.95, 12); q.box(0, 0.17, 0, 0.025, 0.08, 0.025, [0.4, 0.28, 0.15]); q.sphere(0.05, 0.19, 0, 0.05, FGR, 0.4, 6, 1.6); }
  }));
}
const museEmpty = () => figs.museE || (figs.museE = mk3(q => { q.sphere(0, 0.12, 0, 0.32, [0.75, 0.85, 0.95], 0.7, 12); cyl(q, 0, 0, 0, 0.36, 0.06, [0.55, 0.45, 0.35], 12); q.box(0, 0.47, 0, 0.12, 0.12, 0.02, [0.4, 0.4, 0.45]); }));
function furnMesh(kind) {
  figs.furn3 = figs.furn3 || {}; if (figs.furn3[kind]) return figs.furn3[kind];
  const it = C.ITEMS[kind] || {}, f = FURN3D[kind];
  return (figs.furn3[kind] = mk3(q => {
    if (f) f(q, it);
    else if (it.layer === 'wall') { q.box(0, 0, 0.03, 0.8, 0.6, 0.06, FW); q.box(0, 0, 0.065, 0.68, 0.48, 0.01, hexC(it.color || '#f0d0a0')); }
    else { q.box(0, 0.3, 0, 0.6, 0.6, 0.6, hexC(it.color || '#d9b48a')); q.box(0, 0.62, 0, 0.66, 0.06, 0.66, FD); }
  }));
}
// 가구 하나 그리기: 바닥 가구는 (x, y바닥, z, 돌림), 벽장식은 벽 앞 (x, 높이, 벽z)
function drawFurn(drawMesh, kind, x, y, z, ry, lt) {
  const it = C.ITEMS[kind] || {}, s = it.scale || 1;
  drawMesh(furnMesh(kind), M.mul(M.mul(M.tr(x, y, z), M.rotY(ry || 0)), M.sc(s, s, s)), lt);
}

// ☀️ 진짜 그림자: 해 쪽에서 본 깊이 지도 (지난 프레임에 그린 것들로) · 0 키로 그래픽 좋게/가볍게
let gfxHi = localStorage.getItem('ourhome.gfx') !== 'lo';
let SHD = null, shList = [], shNext = [], shRec = false, shLV = null, shK = 0, slowT = 0;
const SH_N = 2048, SH_R = 36;
window.__shadowInfo = () => ({ hi: gfxHi, k: shK, n: shList.length / 2, ok: SHD && SHD.ok, on: !!shLV });
const VS_SH = `attribute vec3 aP; attribute vec2 aE; uniform mat4 uLV; uniform mat4 uM; uniform float uT;
void main(){ vec4 w = uM * vec4(aP,1.0); float s = aE.x; w.x += s * sin(uT*1.3 + w.x*0.35 + w.z*0.2) * 0.12; w.z += s * cos(uT*1.1 + w.z*0.3) * 0.08; gl_Position = uLV * w; }`;
const FS_SH = `precision highp float;
void main(){ vec4 e = fract(gl_FragCoord.z * vec4(1.0, 255.0, 65025.0, 16581375.0)); e -= e.yzww * vec4(1.0/255.0, 1.0/255.0, 1.0/255.0, 0.0); gl_FragColor = e; }`;
function shadowInit() {
  if (SHD) return SHD;
  try {
    const p = compile(VS_SH, FS_SH), tex = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, tex); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, SH_N, SH_N, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
    for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.NEAREST], [gl.TEXTURE_MAG_FILTER, gl.NEAREST], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
    const rb = gl.createRenderbuffer(); gl.bindRenderbuffer(gl.RENDERBUFFER, rb); gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH_COMPONENT16, SH_N, SH_N);
    const fb = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, fb);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex, 0); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, rb);
    const ok = gl.checkFramebufferStatus(gl.FRAMEBUFFER) === gl.FRAMEBUFFER_COMPLETE;
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    SHD = { p, tex, fb, ok };
  } catch (e) { console.warn('shadow off', e); SHD = { ok: false }; }
  return SHD;
}
function lightMat(sun, cx, cz, D = 90, n = 1) {
  const st = 2 * SH_R / SH_N; cx = Math.round(cx / st) * st; cz = Math.round(cz / st) * st;
  const cy = groundY(cx, cz), f = sun, e = [cx + f[0] * D, cy + f[1] * D, cz + f[2] * D];
  const up = Math.abs(f[1]) > 0.98 ? [0, 0, 1] : [0, 1, 0];
  const nz = f, nx = (() => { const v = [up[1] * nz[2] - up[2] * nz[1], up[2] * nz[0] - up[0] * nz[2], up[0] * nz[1] - up[1] * nz[0]], l = Math.hypot(...v); return v.map(a => a / l); })();
  const ny = [nz[1] * nx[2] - nz[2] * nx[1], nz[2] * nx[0] - nz[0] * nx[2], nz[0] * nx[1] - nz[1] * nx[0]];
  const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
  const view = new Float32Array([nx[0], ny[0], nz[0], 0, nx[1], ny[1], nz[1], 0, nx[2], ny[2], nz[2], 0, -dot(nx, e), -dot(ny, e), -dot(nz, e), 1]);
  const fa = 200, R = SH_R;
  const ortho = new Float32Array([1 / R, 0, 0, 0, 0, 1 / R, 0, 0, 0, 0, -2 / (fa - n), 0, 0, 0, -(fa + n) / (fa - n), 1]);
  return M.mul(ortho, view);
}
function shadowPass(sun, T, dtReal) {
  if (xrView && !xrView.first) { shRec = false; return; }
  const sci = gl.isEnabled(gl.SCISSOR_TEST); if (sci) gl.disable(gl.SCISSOR_TEST);
  try { shadowPass0(sun, T, dtReal); } finally { if (sci) gl.enable(gl.SCISSOR_TEST); if (xrView) { gl.bindFramebuffer(gl.FRAMEBUFFER, xrView.fb); gl.viewport(...xrView.vp); } }
}
function shadowPass0(sun, T, dtReal) {
  // 느린 PC면 알아서 가볍게
  if (gfxHi && !xrS && dtReal > 0.05) { slowT += dtReal; if (slowT > 6) { gfxHi = false; localStorage.setItem('ourhome.gfx', 'lo'); say('⚡ 화면이 느려서 그래픽을 가볍게 바꿨어요 · 0 키로 다시 좋게'); } } else slowT = Math.max(0, slowT - dtReal * 0.5);
  const want = !gfxHi ? 0 : indoor ? 0.75 : sun[1] > 0.06 ? Math.min(1, (sun[1] - 0.06) * 6) * (1 - cur.stars) : 0;
  shK += (want - shK) * 0.1;
  shList = shNext; shNext = []; shRec = shK > 0.01;
  if (shK < 0.01 || !shList.length) { shLV = null; return; }
  const S = shadowInit(); if (!S.ok) { shK = 0; shRec = false; shLV = null; return; }
  shLV = indoor ? lightMat([0.079, 0.99, 0.099], 0, 0, 2.95, 0.02) : lightMat(sun, me3.x - Math.sin(me3.yaw) * 10, me3.z - Math.cos(me3.yaw) * 10);
  gl.bindFramebuffer(gl.FRAMEBUFFER, S.fb); gl.viewport(0, 0, SH_N, SH_N);
  gl.clearColor(1, 1, 1, 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
  gl.useProgram(S.p.p); gl.uniformMatrix4fv(S.p.u.uLV, false, shLV); gl.uniform1f(S.p.u.uT, T);
  const aP = S.p.a.aP, aE = S.p.a.aE;
  gl.enableVertexAttribArray(aP); if (aE >= 0) gl.enableVertexAttribArray(aE);
  for (let i = 0; i < shList.length; i += 2) {
    const m = shList[i]; gl.uniformMatrix4fv(S.p.u.uM, false, shList[i + 1]);
    gl.bindBuffer(gl.ARRAY_BUFFER, m.p); gl.vertexAttribPointer(aP, 3, gl.FLOAT, false, 0, 0);
    if (aE >= 0) { gl.bindBuffer(gl.ARRAY_BUFFER, m.e); gl.vertexAttribPointer(aE, 2, gl.FLOAT, false, 0, 0); }
    gl.drawArrays(gl.TRIANGLES, 0, m.count);
  }
  gl.disableVertexAttribArray(aP); if (aE >= 0) gl.disableVertexAttribArray(aE);
  gl.bindFramebuffer(gl.FRAMEBUFFER, ppOn ? PP.sc.fb : null); gl.viewport(0, 0, cv.width, cv.height);
}

// 🎬 화면 후처리: 빛 번짐 · 해 빛줄기 · 색감 · 가장자리 매끄럽게 · 비네트 (좋은 그래픽일 때)
let PP = null, ppOn = false, ppSun = [0, 0, 0];
const VS_Q = `attribute vec2 aP; varying vec2 vU; void main(){ vU = aP * 0.5 + 0.5; gl_Position = vec4(aP, 0.0, 1.0); }`;
const FS_BRIGHT = `precision mediump float; varying vec2 vU; uniform sampler2D uTex; uniform vec2 uPx; uniform float uNight;
void main(){ vec3 c = vec3(0.0);
  for (int i = -1; i <= 1; i += 2) for (int j = -1; j <= 1; j += 2) c += texture2D(uTex, vU + vec2(float(i), float(j)) * uPx).rgb;
  c *= 0.25; float l = dot(c, vec3(0.299, 0.587, 0.114));
  float mx = max(c.r, max(c.g, c.b)), sat = (mx - min(c.r, min(c.g, c.b))) / max(mx, 0.001);
  gl_FragColor = vec4(c * smoothstep(0.8, 1.0, l) * clamp(sat * 2.5 + uNight * 1.2, 0.08, 1.0), 1.0); }`;
const FS_BLUR = `precision mediump float; varying vec2 vU; uniform sampler2D uTex; uniform vec2 uDir;
void main(){ vec3 c = texture2D(uTex, vU).rgb * 0.227;
  c += (texture2D(uTex, vU + uDir * 1.385).rgb + texture2D(uTex, vU - uDir * 1.385).rgb) * 0.316;
  c += (texture2D(uTex, vU + uDir * 3.231).rgb + texture2D(uTex, vU - uDir * 3.231).rgb) * 0.07;
  gl_FragColor = vec4(c, 1.0); }`;
const FS_COMP = `precision highp float; varying vec2 vU; uniform sampler2D uTex; uniform sampler2D uBloom; uniform sampler2D uBright;
uniform vec2 uPx; uniform vec3 uSunP; uniform vec3 uSunC; uniform float uNight; uniform float uT; uniform float uWarm;
float L(vec3 c){ return dot(c, vec3(0.299, 0.587, 0.114)); }
void main(){
  // 가장자리 매끄럽게 (간단 FXAA)
  vec3 cM = texture2D(uTex, vU).rgb;
  vec3 cN = texture2D(uTex, vU + vec2(0.0, uPx.y)).rgb, cS = texture2D(uTex, vU - vec2(0.0, uPx.y)).rgb, cE = texture2D(uTex, vU + vec2(uPx.x, 0.0)).rgb, cW = texture2D(uTex, vU - vec2(uPx.x, 0.0)).rgb;
  float lM = L(cM), lN = L(cN), lS = L(cS), lE = L(cE), lW = L(cW);
  float mn = min(lM, min(min(lN, lS), min(lE, lW))), mx = max(lM, max(max(lN, lS), max(lE, lW)));
  vec3 col = cM;
  if (mx - mn > max(0.05, mx * 0.12)) {
    vec2 dir = vec2(-((lN) - (lS)), (lE) - (lW)); float dl = max(abs(dir.x), abs(dir.y)); dir = clamp(dir / max(dl, 0.0001), -1.5, 1.5) * uPx;
    vec3 a = 0.5 * (texture2D(uTex, vU + dir * -0.17).rgb + texture2D(uTex, vU + dir * 0.17).rgb);
    vec3 b = a * 0.5 + 0.25 * (texture2D(uTex, vU + dir * -0.5).rgb + texture2D(uTex, vU + dir * 0.5).rgb);
    float lb = L(b); col = (lb < mn || lb > mx) ? a : b;
  }
  // 빛 번짐
  vec3 bl = texture2D(uBloom, vU).rgb;
  col += bl * (0.55 + uNight * 0.6);
  // 해 빛줄기 (해가 화면 안이나 가까이 있을 때)
  if (uSunP.z > 0.0) {
    vec2 d = (uSunP.xy - vU) / 24.0; vec2 p = vU; float w = 1.0; vec3 r = vec3(0.0);
    for (int i = 0; i < 24; i++) { p += d; r += texture2D(uBright, p).rgb * w; w *= 0.93; }
    float fall = 1.0 - smoothstep(0.0, 0.9, distance(vU, uSunP.xy));
    col += r / 10.0 * uSunC * uSunP.z * fall * 0.9;
  }
  // 색감: 부드러운 S 곡선, 따뜻한 밝은 곳 · 시원한 그늘
  float l = L(col);
  col = mix(col, col * vec3(1.04, 1.0, 0.95), smoothstep(0.4, 1.0, l) * (0.6 + uWarm));
  col = mix(col, col * vec3(0.95, 0.99, 1.05), (1.0 - smoothstep(0.0, 0.4, l)) * 0.6);
  col = clamp(col, 0.0, 1.2); col = col - 0.08 * col * (1.0 - col) * (1.0 - 2.0 * col);   // 살짝 대비
  col = mix(vec3(L(col)), col, 1.08);
  // 비네트 · 아주 옅은 필름 결
  vec2 q = vU - 0.5; col *= 1.0 - dot(q, q) * 0.55;
  col += (fract(sin(dot(vU * 917.0 + uT, vec2(12.9898, 78.233))) * 43758.5453) - 0.5) * 0.012;
  gl_FragColor = vec4(col, 1.0);
}`;
function ppTex(w, h) { const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, null); for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v); return t; }
function ppFb(t, depth, w, h) { const fb = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, fb); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t, 0); if (depth) { const rb = gl.createRenderbuffer(); gl.bindRenderbuffer(gl.RENDERBUFFER, rb); gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH_COMPONENT16, w, h); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, rb); fb.rb = rb; } const ok = gl.checkFramebufferStatus(gl.FRAMEBUFFER) === gl.FRAMEBUFFER_COMPLETE; gl.bindFramebuffer(gl.FRAMEBUFFER, null); return ok ? fb : null; }
function ppSetup(W, H) {
  if (PP && PP.W === W && PP.H === H) return PP;
  try {
    if (!PP || !PP.pb) { PP = { pb: compile(VS_Q, FS_BRIGHT), pl: compile(VS_Q, FS_BLUR), pc: compile(VS_Q, FS_COMP) }; }
    if (PP.list) for (const o of PP.list) { if (o.t) gl.deleteTexture(o.t); if (o.fb) { if (o.fb.rb) gl.deleteRenderbuffer(o.fb.rb); gl.deleteFramebuffer(o.fb); } }
    const w4 = Math.max(32, W >> 2), h4 = Math.max(32, H >> 2);
    const sc = { t: ppTex(W, H) }; sc.fb = ppFb(sc.t, true, W, H);
    const br = { t: ppTex(w4, h4) }; br.fb = ppFb(br.t, false, w4, h4);
    const b1 = { t: ppTex(w4, h4) }; b1.fb = ppFb(b1.t, false, w4, h4);
    const b2 = { t: ppTex(w4, h4) }; b2.fb = ppFb(b2.t, false, w4, h4);
    Object.assign(PP, { W, H, w4, h4, sc, br, b1, b2, list: [sc, br, b1, b2], ok: !!(sc.fb && br.fb && b1.fb && b2.fb) });
  } catch (e) { console.warn('post off', e); PP = { ok: false, W, H, pb: 1 }; }
  return PP;
}
// 그리기 전에: 좋은 그래픽이면 화면 대신 그림판에
function ppBegin(W, H) {
  ppOn = false;
  if (!gfxHi || window.__noPost) return null;
  const P = ppSetup(W, H); if (!P.ok) return null;
  ppOn = true; return P.sc.fb;
}
function ppQuad(prog, set) { gl.useProgram(prog.p); set(prog.u); gl.bindBuffer(gl.ARRAY_BUFFER, skyBuf); gl.enableVertexAttribArray(prog.a.aP); gl.vertexAttribPointer(prog.a.aP, 2, gl.FLOAT, false, 0, 0); gl.drawArrays(gl.TRIANGLES, 0, 3); gl.disableVertexAttribArray(prog.a.aP); }
function ppEnd(T) {
  if (!ppOn) return; ppOn = false;
  const P = PP, bindT = (u, unit, t) => { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, t); gl.uniform1i(u, unit); };
  gl.disable(gl.DEPTH_TEST); gl.disable(gl.BLEND);
  gl.bindFramebuffer(gl.FRAMEBUFFER, P.br.fb); gl.viewport(0, 0, P.w4, P.h4);
  ppQuad(P.pb, u => { bindT(u.uTex, 0, P.sc.t); gl.uniform2f(u.uPx, 1 / P.W, 1 / P.H); gl.uniform1f(u.uNight, Math.max(cur.stars || 0, indoor ? 0.6 : 0)); });
  gl.bindFramebuffer(gl.FRAMEBUFFER, P.b1.fb); ppQuad(P.pl, u => { bindT(u.uTex, 0, P.br.t); gl.uniform2f(u.uDir, 1.6 / P.w4, 0); });
  gl.bindFramebuffer(gl.FRAMEBUFFER, P.b2.fb); ppQuad(P.pl, u => { bindT(u.uTex, 0, P.b1.t); gl.uniform2f(u.uDir, 0, 1.6 / P.h4); });
  gl.bindFramebuffer(gl.FRAMEBUFFER, P.b1.fb); ppQuad(P.pl, u => { bindT(u.uTex, 0, P.b2.t); gl.uniform2f(u.uDir, 3.2 / P.w4, 0); });
  gl.bindFramebuffer(gl.FRAMEBUFFER, P.b2.fb); ppQuad(P.pl, u => { bindT(u.uTex, 0, P.b1.t); gl.uniform2f(u.uDir, 0, 3.2 / P.h4); });
  gl.bindFramebuffer(gl.FRAMEBUFFER, ppTarget); gl.viewport(ppVP[0], ppVP[1], ppVP[2], ppVP[3]);
  ppQuad(P.pc, u => { bindT(u.uTex, 0, P.sc.t); bindT(u.uBloom, 1, P.b2.t); bindT(u.uBright, 2, P.br.t); gl.uniform2f(u.uPx, 1 / P.W, 1 / P.H); gl.uniform3f(u.uSunP, ppSun[0], ppSun[1], ppSun[2]); gl.uniform3fv(u.uSunC, cur.sunC || [1, 1, 1]); gl.uniform1f(u.uNight, cur.stars || 0); gl.uniform1f(u.uT, T % 100); gl.uniform1f(u.uWarm, indoor ? 0.4 : 0); });
  for (let u = 3; u >= 0; u--) { gl.activeTexture(gl.TEXTURE0 + u); gl.bindTexture(gl.TEXTURE_2D, null); } // 다음 장면을 그릴 때 그림판 텍스처가 남아 있지 않게
  gl.enable(gl.DEPTH_TEST);
}
let ppTarget = null, ppVP = [0, 0, 1, 1];

window.__rebuild3d = () => { for (const k of Object.keys(worlds)) delete worlds[k]; setPlace(PL); };
window.__walkLife = () => ({ doAct, surv: () => surv, trInfo, trNear, delivNow, walkNews, bikeToggle, bike: () => bike, emoteAct, fw: () => fw, bow: () => bowK, puddleList, enterDgn, exitDgn, enterMuse, exitMuse, dgn: () => ({ dgnInfo, slimes, dgnFl }), yardCursor, yardItems, life, fishing, dlg, me3, treeList, rockList, interact, lifeHint, pets3, gatherHit, openPanel, setPlace: p => setPlace(p) });
window.closeWalk = closeWalk;
// 들어오면 3D 세상을 바로 열어요 (Esc·✕로 2D 화면, 🌳 버튼으로 다시 3D)
let autoOpened = false;
const autoIv = setInterval(() => {
  const o = OH(); if (autoOpened) return clearInterval(autoIv);
  if (!o || !o.me() || !o.pid() || !o.S() || document.getElementById('login') && !document.getElementById('login').classList.contains('hide')) return;
  autoOpened = true; clearInterval(autoIv);
  if (localStorage.getItem('ourhome.main3d') !== '0') openWalk();
}, 500);

// ---------- 소리 ----------
let amb = null;
function ambience(on) {
  const o = OH();
  if (amb) { clearInterval(amb.iv); try { amb.src.stop(); } catch (e) { } amb = null; }
  if (!on || !o.sound()) return;
  try {
    const a = o.audio();
    const len = a.sampleRate * 2, buf = a.createBuffer(1, len, a.sampleRate), d = buf.getChannelData(0);
    let last = 0; for (let i = 0; i < len; i++) { last = (last + 0.02 * (Math.random() * 2 - 1)) / 1.02; d[i] = last * 3.5; }
    const src = a.createBufferSource(); src.buffer = buf; src.loop = true;
    const f = a.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = 500;
    const g = a.createGain(); g.gain.value = 0.05;
    src.connect(f); f.connect(g); g.connect(a.destination); src.start();
    const SC = [261.6, 293.7, 329.6, 392, 440, 523.3, 587.3, 659.3];
    let n = 0;
    const iv = setInterval(() => {
      if (!open) return;
      const t = a.currentTime + 0.05; n++;
      if (PL === 'beach') g.gain.setTargetAtTime(0.03 + Math.max(0, 1 - Math.max(0, me3.z) / 40) * (0.05 + 0.04 * Math.sin(t * 0.8)), t, 1.2);   // 철썩철썩
      else g.gain.setTargetAtTime(0.035 + 0.03 * Math.max(0, 1 - lakeD(me3.x, me3.z) / 30), t, 1.5);   // 물가에선 물소리 조금 크게
      if (n % 6 === 0) for (const fq of ({ beach: [[146.8, 220, 293.7], [130.8, 196, 261.6], [164.8, 246.9, 329.6], [110, 164.8, 220]], field: [[196, 246.9, 293.7], [174.6, 220, 261.6], [130.8, 164.8, 196], [146.8, 174.6, 220]], snow: [[110, 130.8, 164.8], [87.3, 110, 130.8], [130.8, 164.8, 196], [98, 123.5, 146.8]] }[PL] || [[130.8, 196, 261.6], [110, 164.8, 220], [146.8, 220, 293.7], [98, 146.8, 196]])[(n / 6) % 4]) o.tone(fq, t, 5.5, 0.016, 'sine');
      if (Math.random() < 0.35) o.tone(SC[Math.floor(Math.random() * SC.length)] * (PL === 'snow' ? 4 : 2), t + Math.random() * 0.3, PL === 'snow' ? 2.6 : 1.8, PL === 'snow' ? 0.012 : 0.018, PL === 'snow' ? 'sine' : 'triangle');
      if (mood === 'night') { if (Math.random() < 0.5) for (let k = 0; k < 3; k++) o.tone(4100 + Math.random() * 200, t + k * 0.06, 0.04, 0.004, 'square'); }
      else if (Math.random() < 0.3) { const b = 1800 + Math.random() * 1400; for (let k = 0; k < 2 + Math.floor(Math.random() * 3); k++) o.tone(b + k * 160 * (Math.random() < 0.5 ? 1 : -1), t + k * 0.09, 0.08, 0.012, 'sine'); }
    }, 1000);
    amb = { src, iv };
  } catch (e) { }
}
function chime(i) { const o = OH(); if (!o.sound()) return; try { const a = o.audio(); o.tone([523.3, 587.3, 659.3, 784, 880, 1046.5, 1174.7][i % 7], a.currentTime + 0.02, 1.2, 0.05, 'triangle'); } catch (e) { } }
let stepSide = 1;
function footstep() { try { const sf = surfaceAt(me3.x, me3.z); footstepSnd(sf, keys.has('shift') ? 1.3 : 1); stepSide = -stepSide; if ((sf === 'snow' || sf === 'sand') && me3.jy === 0) { const fx = -Math.sin(me3.face), fz = -Math.cos(me3.face); addPrint(me3.x + fx * 0.42, me3.z + fz * 0.42, me3.face, stepSide); addPrint(me3.x - fx * 0.42, me3.z - fz * 0.42, me3.face, -stepSide); } if (sf === 'water') addSplash(me3.x, Math.max(0.05, groundY(me3.x, me3.z)) + 0.05, me3.z, 9, 0.55); } catch (e) { } }

// ---------- 움직임 ----------
const fwd = () => [-Math.sin(me3.yaw), 0, -Math.cos(me3.yaw)];
function onDeck(x, z) { const d = me3.deck; if (!d) return false; const px = x - d.x0, pz = z - d.z0, along = px * d.ux + pz * d.uz, side = Math.abs(-px * d.uz + pz * d.ux); return along > -1 && along < d.len + 0.5 && side < 1.2; }
function groundY(x, z) { if (indoor) return 0; const bg = onBridge(x, z); if (bg != null) return Math.max(bg, height(x, z)); return onDeck(x, z) ? Math.max(0.42, height(x, z)) : height(x, z); }
function walkable(x, z) {
  if (!indoor && PL === 'dgn') return !!dgnFree(x, z, 0.3);
  if (!indoor && PL === 'muse') return x > -17.6 && x < 17.6 && z > -25.6 && z < 11.6;
  if (indoor) { const B = roomB(); return x > B.X0 + 0.45 && x < B.X1 - 0.45 && z > B.Z0 + 0.45 && z < 5.3; }
  if (boat) return height(x, z) < -0.45 && !onDeck(x, z) && (PL === 'beach' ? Math.abs(x) < 100 && z > -100 : Math.hypot(x, z) < 95);
  if (PL === 'beach' ? (Math.abs(x) > 86 || z > 54) : Math.hypot(x, z) > rimR(x, z) + 4) return false;
  if (height(x, z) < -0.15 && !onDeck(x, z) && onBridge(x, z) == null) return false;
  return true;
}
let xSaid = {};
// 🐝 벌집 · 🎈 풍선 선물
let hive = null, bees = null, balloon = null, gift = null, shot = null, balloonNext = 0;
function critterMeshes() {
  if (figs.hive) return figs;
  const rnd = mulberry(77);
  figs.hive = mk3(q => { for (let i = 0; i < 5; i++) q.cone(0, i * 0.13, 0, 0.3 - Math.abs(i - 2) * 0.05 + 0.02, 0.14, 10, i % 2 ? [0.62, 0.42, 0.18] : [0.85, 0.65, 0.3], 0, 0.3 - Math.abs(i - 1.5) * 0.05); q.sphere(0, 0.1, -0.27, 0.07, [0.15, 0.1, 0.05], 0.8, 6); });
  figs.balloon = mk3(q => { q.sphere(0, 1.6, 0, 0.55, [1, 1, 1], 1.15, 14); q.cone(0, 0.95, 0, 0.1, 0.12, 8, [1, 1, 1], 0, 0.02); q.box(0, 0.5, 0, 0.02, 0.9, 0.02, [0.95, 0.95, 0.95]); });
  figs.gbox = mk3(q => { q.box(0, 0, 0, 0.5, 0.42, 0.5, [0.95, 0.4, 0.5]); q.box(0, 0, 0, 0.52, 0.44, 0.08, [1, 0.88, 0.4]); q.box(0, 0, 0, 0.08, 0.44, 0.52, [1, 0.88, 0.4]); q.blob(0, 0.27, 0, 0.09, [1, 0.88, 0.4], rnd, 0.6); });
  figs.chute = mk3(q => { q.cone(0, 1.2, 0, 0.7, 0.45, 10, [1, 0.95, 0.85], 0, 0.15); for (const a of [0.4, 2.0, 3.6, 5.2]) q.box(Math.cos(a) * 0.32, 0.65, Math.sin(a) * 0.32, 0.015, 1.1, 0.015, [0.8, 0.8, 0.8]); });
  return figs;
}
function outdoorPL() { return !indoor && !/^(cave|dgn|muse)$/.test(PL); }
function hiveDrop(t) {
  if (hive || bees || !outdoorPL() || t.kind === 'palm' || Math.random() > (window.__bee || 0.12)) return;
  hive = { x: t.x + (Math.random() - 0.5) * 1.2, z: t.z + 1.0, y: groundY(t.x, t.z) + 3.2, vy: 0, pl: PL, landed: false };
  setTimeout(() => { if (!hive) return; bees = { x: hive.x, y: hive.y, z: hive.z, t: 0, pl: PL }; say('🐝 앗, 벌집이 떨어졌어요! 벌이 쫓아와요 · 달리거나(Shift) 물로 피해요!'); }, 650);
}
function buzz() { try { const o = OH(), a = o.audio(); o.tone(190 + Math.random() * 40, a.currentTime, 0.12, 0.02, 'sawtooth'); } catch (e) { } }
function critterTick(dt) {
  const T = nowT;
  if (hive && hive.pl !== PL) hive = null; if (bees && bees.pl !== PL) bees = null;
  if (hive && !hive.landed) { hive.vy -= 14 * dt; hive.y += hive.vy * dt; const gy = groundY(hive.x, hive.z) + 0.05; if (hive.y <= gy) { hive.y = gy; hive.landed = true; shake = 0.2; } }
  if (bees) {
    bees.t += dt; const ty = groundY(me3.x, me3.z) + 1.4, dx = me3.x - bees.x, dz = me3.z - bees.z, dy = ty - bees.y, l = Math.hypot(dx, dz, dy) || 1;
    const sp = 4.6 + Math.min(1.5, bees.t * 0.1), safe = indoor || boat || surfaceAt(me3.x, me3.z) === 'water';
    if (!safe) { bees.x += dx / l * Math.min(l, sp * dt); bees.y += dy / l * Math.min(l, sp * dt); bees.z += dz / l * Math.min(l, sp * dt); }
    if (Math.random() < dt * 5) buzz();
    if (!safe && l < 1.0 && bees.t > 1.6) { surv.e = Math.max(0, surv.e - 15); surv.h = Math.max(0, surv.h - 3); shake = 0.35; camFx.land = 0.5; doAct('shake', 0.8, null); say('🐝 앗 따가워! 벌에 쏘였어요 · 기운 -15 · 벌집은 이제 주울 수 있어요'); bees = null; }
    else if (bees.t > 10 || (safe && bees.t > 2)) { say(safe ? '🐝 벌들이 포기하고 돌아갔어요! 벌집을 주워요 🍯' : '🐝 휴, 벌들을 따돌렸어요! 벌집을 주워요 🍯'); bees = null; }
  }
  // 🎈 풍선: 낮에 가끔 하늘을 가로질러 떠가요
  if (!balloon && outdoorPL() && mood !== 'night' && (T > balloonNext || window.__balloon)) {
    if (balloonNext === 0 && !window.__balloon) balloonNext = T + 60 + Math.random() * 120;
    else { window.__balloon = 0; balloonNext = T + 180 + Math.random() * 180; const a = Math.random() * 6.283, side = (Math.random() < 0.5 ? -1 : 1) * (5 + Math.random() * 6);
      balloon = { x: me3.x - Math.cos(a) * 40 - Math.sin(a) * side, z: me3.z - Math.sin(a) * 40 + Math.cos(a) * side, vx: Math.cos(a) * 1.7, vz: Math.sin(a) * 1.7, y: groundY(me3.x, me3.z) + 8.5, col: [[1, 0.45, 0.55], [0.45, 0.7, 1], [1, 0.82, 0.35], [0.6, 0.85, 0.5]][Math.floor(Math.random() * 4)], t: 0, pl: PL };
      say('🎈 하늘에 선물 풍선이 떠 와요! 가까이 가서 [E]로 새총을 쏴 봐요'); }
  }
  if (balloon) { balloon.t += dt; balloon.x += balloon.vx * dt; balloon.z += balloon.vz * dt; if (balloon.pl !== PL || balloon.t > 60) balloon = null; }
  if (shot) { shot.t += dt / 0.45; if (shot.t >= 1) { const hit = shot.hit && balloon; shot = null;
    if (hit) { try { const o = OH(), a = o.audio(); o.tone(900, a.currentTime, 0.05, 0.08, 'square'); o.tone(300, a.currentTime + 0.03, 0.1, 0.06, 'triangle'); } catch (e) { } gift = { x: balloon.x, y: balloon.y + 0.6, z: balloon.z, landed: false, pl: PL, pop: nowT, pc: balloon.col }; balloon = null; say('💥 펑! 선물 상자가 낙하산을 타고 내려와요'); }
    else say('😅 빗나갔어요! 다시 [E]'); } }
  if (gift) { if (gift.pl !== PL) gift = null; else if (!gift.landed) { gift.y -= 1.6 * dt; gift.x += Math.sin(nowT * 1.3) * 0.3 * dt; const gy = groundY(gift.x, gift.z) + 0.21; if (gift.y <= gy) { gift.y = gy; gift.landed = true; } } }
}
window.__crit = () => ({ balloon, gift, hive, bees: !!bees, mood, me: [me3.x, me3.z], next: balloonNext - nowT });
function critterHint() {
  if (hive && hive.landed && !bees && Math.hypot(hive.x - me3.x, hive.z - me3.z) < 2) return '🍯 [E] 벌집 줍기 (꿀)';
  if (gift && gift.landed && Math.hypot(gift.x - me3.x, gift.z - me3.z) < 2.2) return '🎁 [E] 풍선 선물 줍기';
  if (balloon && !shot && Math.hypot(balloon.x - me3.x, balloon.z - me3.z) < 16) return '🎈 [E] 새총으로 풍선 맞히기';
  return '';
}
function critterInteract() {
  if (hive && hive.landed && !bees && Math.hypot(hive.x - me3.x, hive.z - me3.z) < 2) { hive = null; surv.h = Math.min(100, surv.h + 25); doAct('hold', 1.6, '🍯'); OH().act('walk', { kind: 'honey' }); return true; }
  if (gift && gift.landed && Math.hypot(gift.x - me3.x, gift.z - me3.z) < 2.2) { gift = null; doAct('hold', 1.8, '🎁'); fanfare(); OH().act('walk', { kind: 'balloon' }); return true; }
  if (balloon && !shot && Math.hypot(balloon.x - me3.x, balloon.z - me3.z) < 16) {
    const d = Math.hypot(balloon.x - me3.x, balloon.z - me3.z); me3.face = Math.atan2(-(balloon.x - me3.x), -(balloon.z - me3.z));
    shot = { x0: me3.x, y0: groundY(me3.x, me3.z) + 1.5, z0: me3.z, t: 0, hit: Math.random() < 0.95 - d * 0.03 }; doAct('clap', 0.4, null);
    try { const o = OH(), a = o.audio(); o.tone(500, a.currentTime, 0.06, 0.06, 'triangle'); } catch (e) { } return true;
  }
  return false;
}
function critterDraw(drawMesh, T) {
  if (!hive && !balloon && !gift) return; const F = critterMeshes();
  if (hive) drawMesh(F.hive, M.mul(M.tr(hive.x, hive.y, hive.z), M.rotZ(hive.landed ? 1.3 : Math.sin(T * 9) * 0.2)));
  if (balloon) drawMesh(F.balloon, M.mul(M.mul(M.tr(balloon.x, balloon.y + Math.sin(T * 1.3) * 0.3, balloon.z), M.rotZ(Math.sin(T * 0.9) * 0.12)), M.sc(1.4, 1.4, 1.4)), balloon.col), drawMesh(F.gbox, M.tr(balloon.x, balloon.y + Math.sin(T * 1.3) * 0.3 - 0.1, balloon.z));
  if (gift) { drawMesh(F.gbox, M.mul(M.tr(gift.x, gift.y, gift.z), M.rotY(T * (gift.landed ? 0.8 : 0.3)))); if (!gift.landed) drawMesh(F.chute, M.mul(M.tr(gift.x, gift.y, gift.z), M.rotZ(Math.sin(T * 1.3) * 0.12)), gift.pc); }
}
function critterPts(pts, T) {
  if (bees) for (let i = 0; i < 14; i++) { const a = T * (6 + i % 3) + i * 1.9, r = 0.35 + (i % 4) * 0.15; pts.push(bees.x + Math.cos(a) * r, bees.y + Math.sin(T * 9 + i) * 0.3, bees.z + Math.sin(a) * r, i % 2 ? 1 : 0.15, i % 2 ? 0.82 : 0.12, i % 2 ? 0.15 : 0.05, 1, 0.16); }
  if (shot && balloon) { const k = shot.t, x = shot.x0 + (balloon.x - shot.x0) * k, y = shot.y0 + (balloon.y + 1.3 - shot.y0) * k + Math.sin(k * Math.PI) * 1.5, z = shot.z0 + (balloon.z - shot.z0) * k; pts.push(x, y, z, 0.5, 0.4, 0.3, 1, 0.22); }
  if (gift && nowT - gift.pop < 1.2) { const k = (nowT - gift.pop) / 1.2; for (let i = 0; i < 20; i++) { const a = i * 2.4, e = i * 1.3; pts.push(gift.x + Math.cos(a) * k * 2.4, gift.y + 1 + Math.sin(e) * k * 1.6, gift.z + Math.sin(a) * k * 2.4, ...gift.pc, 1 - k, 0.3); } }
  if (hive && hive.landed && !bees) for (let i = 0; i < 3; i++) { const a = T * 3 + i * 2.1; pts.push(hive.x + Math.cos(a) * 0.5, hive.y + 0.5 + Math.sin(T * 5 + i) * 0.1, hive.z + Math.sin(a) * 0.5, 1, 0.82, 0.15, 0.9, 0.12); }
}
// 💞 둘이 함께: 같이 춤추기 · 커플 사진 · 나란히 앉아 쉬기
const duoT = { dance: -99, sit: 0, sitDone: -999, fx: -99 };
function couplePhoto() {
  if (boat || fishing || chop) return;
  const m = mateNear(), duo = !!(m && m.d < 6);
  if (!me3.sit) doAct('heart', 2.2, null);
  say(duo ? '📸 하나, 둘… 💞 (같이 하트!)' : '🤳 셀카 찰칵! · 둘이 가까이 있으면 커플 사진이 돼요');
  setTimeout(() => { shotPending = { name: duo ? '💞 커플 사진' : '🤳 셀카', duo }; }, 1100);
}
function duoTick(dt) {
  const m = mateNear(); if (!m) { duoT.sit = 0; return; }
  if (act3 && act3.k === 'dance' && m.d < 5 && m.ac === 'dance' && nowT - duoT.dance > 8) {
    duoT.dance = duoT.fx = nowT; chime(2); say('💞 둘이 함께 춤춰요!');
    OH().act('walk', { kind: 'duo', op: 'dance' });
  }
  if (me3.sit && m.sit && m.d < 3.2) { duoT.sit += dt; if (duoT.sit > 4 && nowT - duoT.sitDone > 300) { duoT.sitDone = duoT.fx = nowT; chime(2); say('🧺 나란히 앉아 쉬어요 · 소풍 기분!'); OH().act('walk', { kind: 'duo', op: 'picnic' }); } }
  else duoT.sit = 0;
}
// 🎄 크리스마스: 12월 한 달~1월 6일엔 마을에 큰 트리, 12월 20~26일엔 트리 아래 선물 (하루 한 번)
const XMAS3 = { x: -7, z: 44 };
function xmasSeason() { const d = new Date(), m = d.getMonth() + 1; return m === 12 || (m === 1 && d.getDate() <= 6) || !!window.__xmas; }
function xmasGiftDays() { const d = new Date(); return (d.getMonth() === 11 && d.getDate() >= 20 && d.getDate() <= 26) || !!window.__xmas; }
let xmasGot = '', xmasOrn = [];
function buildXmas(g) {
  const { x, z } = XMAS3, y = height(x, z), rnd = mulberry(1225);
  g.cone(x, y, z, 0.62, 0.55, 12, [0.72, 0.2, 0.22], 0, 0.5); g.box(x, y + 0.7, z, 0.34, 0.6, 0.34, [0.42, 0.28, 0.18]);
  xmasOrn = [];
  for (let i = 0; i < 5; i++) {
    const by = y + 0.85 + i * 0.95, r = 2.3 - i * 0.42, h = 1.55 - i * 0.08;
    g.cone(x, by, z, r, h, 16, [0.1, 0.34 + i * 0.025, 0.18], 1);
    g.cone(x, by + 0.02, z, r * 1.01, 0.14, 16, [0.92, 0.95, 1], 0, r * 0.88); // 끝에 쌓인 눈
    for (let k = 0; k < 9 - i; k++) { const a = k / (9 - i) * 6.283 + i * 0.7, t = 0.15 + rnd() * 0.3, rr = r * (1 - t) + 0.06, oy = by + h * t;
      const col = [[0.92, 0.18, 0.22], [1, 0.8, 0.3], [0.3, 0.5, 0.95], [0.9, 0.9, 0.95]][(k + i) % 4];
      g.blob(x + Math.cos(a) * rr, oy, z + Math.sin(a) * rr, 0.12, col, rnd, 1, 0, 0.35); xmasOrn.push([x + Math.cos(a + 0.35) * (rr + 0.05), oy + 0.2, z + Math.sin(a + 0.35) * (rr + 0.05), (k + i) % 3]); }
  }
  // ⭐ 꼭대기 별 (빛나요)
  const sy = y + 0.85 + 5 * 0.95 + 0.35;
  g.blob(x, sy, z, 0.34, [1, 0.86, 0.35], rnd, 1, 0, 1); for (const a of [0, 1.05, 2.1]) g.box(x, sy, z, 0.12, 0.85, 0.12, [1, 0.88, 0.4], a, 0, 1);
  // 🎁 선물 상자
  [[1.6, 0.3, [0.9, 0.25, 0.3], [1, 0.85, 0.4]], [-1.4, 1.1, [0.3, 0.6, 0.9], [1, 1, 1]], [0.4, -1.7, [0.35, 0.7, 0.4], [0.95, 0.3, 0.3]], [-0.9, -1.3, [1, 0.8, 0.3], [0.85, 0.2, 0.25]], [1.2, 1.5, [0.75, 0.45, 0.85], [1, 0.9, 0.5]]].forEach(([dx, dz, c1, c2], i) => {
    const s = 0.42 + (i % 3) * 0.1, gx = x + dx, gz = z + dz, gy = height(gx, gz) + s / 2;
    g.box(gx, gy, gz, s, s, s, c1, i * 0.5); g.box(gx, gy, gz, s * 1.02, s * 1.02, 0.08, c2, i * 0.5); g.box(gx, gy, gz, 0.08, s * 1.02, s * 1.02, c2, i * 0.5);
    g.blob(gx, gy + s / 2 + 0.06, gz, 0.1, c2, rnd, 0.6); });
  colliders.push([x, z, 1.7]); lamps.push([x, y + 3.2, z, 1.4]);
}
function xmasPts(pts, T) {
  if (PL !== 'valley' || indoor || !xmasSeason() || Math.hypot(XMAS3.x - me3.x, XMAS3.z - me3.z) > 60) return;
  const C3 = [[1, 0.35, 0.35], [1, 0.85, 0.35], [0.45, 0.7, 1]];
  for (let i = 0; i < xmasOrn.length; i++) { const o = xmasOrn[i], on = 0.55 + 0.45 * Math.sin(T * 2.2 + i * 1.7); const c = C3[o[3]]; pts.push(o[0], o[1], o[2], c[0], c[1], c[2], on, 0.32); }
  const sy = height(XMAS3.x, XMAS3.z) + 0.85 + 5 * 0.95 + 0.35; pts.push(XMAS3.x, sy, XMAS3.z, 1, 0.92, 0.6, 0.7 + 0.3 * Math.sin(T * 3), 1.4);
}
function nearXmas() { return PL === 'valley' && !indoor && xmasSeason() && Math.hypot(XMAS3.x - me3.x, XMAS3.z - me3.z) < 3.2; }
function xmasHint() { return xmasGiftDays() ? (xmasGot === OH().today() ? '🎄 메리 크리스마스! 오늘 선물은 받았어요 · P로 트리 앞 사진' : '🎁 [E] 트리 아래 선물 열기') : '🎄 크리스마스 트리 · 20~26일엔 선물이 놓여요'; }
async function xmasOpen() {
  if (!xmasGiftDays()) { say('🎄 12월 20일부터 26일까지 트리 아래에 선물이 놓여요'); return; }
  if (xmasGot === OH().today()) { say('🎁 오늘 선물은 이미 열었어요 · 내일 또 와요'); return; }
  const r = await OH().act('walk', { kind: 'xmas' }); xmasGot = OH().today();
  if (r) { doAct('hold', 2, '🎁'); fanfare(); duoT.fx = nowT; }
}
function update(dt) {
  try { duoTick(dt); critterTick(dt); } catch (e) { console.warn(e); }
  if (PL === 'valley' && !indoor) { const near = (k, x, z, r, msg) => { const d = Math.hypot(me3.x - x, me3.z - z); if (d < r && !xSaid[k]) { xSaid[k] = 1; say(msg); } else if (d > r + 12) xSaid[k] = 0; };
    near('look', LOOK3.x, LOOK3.z, 4.5, '🔭 언덕 전망대 · 골짜기와 호수가 한눈에 보여요 (벤치에 앉아 쉬어 가요)');
    if (BRIDGE3) near('bridge', BRIDGE3.x, BRIDGE3.z, 3, '🌉 개울 나무다리 · 졸졸 물소리');
    near('trail', TRAIL3[0][0], TRAIL3[0][1], 3, '🌲 소나무 숲길 · 이 길 끝에 언덕 전망대가 있어요');
    near('pond', POND3.x, POND3.z, POND3.r + 3, '🪷 숲속 작은 연못'); }
  const ff = fwd(), rt = [Math.cos(me3.yaw), 0, -Math.sin(me3.yaw)];
  let mx = 0, mz = 0;
  if (keys.has('w') || keys.has('arrowup')) { mx += ff[0]; mz += ff[2]; }
  if (keys.has('s') || keys.has('arrowdown')) { mx -= ff[0]; mz -= ff[2]; }
  if (keys.has('d') || keys.has('arrowright')) { mx += rt[0]; mz += rt[2]; }
  if (keys.has('a') || keys.has('arrowleft')) { mx -= rt[0]; mz -= rt[2]; }
  if ((mx || mz) && auto) { auto = false; say('🚶 자동 산책을 멈췄어요'); }
  if (auto) {   // 길을 따라 천천히
    const n = PATH.length; let i = me3.autoAt;
    let p = PATH[i];
    while (Math.hypot(p[0] - me3.x, p[1] - me3.z) < 2.5) { i = (i + autoI + n) % n; p = PATH[i]; }
    me3.autoAt = i;
    const dx = p[0] - me3.x, dz = p[1] - me3.z, l = Math.hypot(dx, dz) || 1;
    mx = dx / l * 0.72; mz = dz / l * 0.72;
    if (performance.now() - (me3.lookAt || 0) > 2500) { const want = Math.atan2(-dx, -dz); let dd = want - me3.yaw; dd = Math.atan2(Math.sin(dd), Math.cos(dd)); me3.yaw += dd * Math.min(1, dt * 1.2); me3.pitch = lerp(me3.pitch, -0.05, dt); }
  }
  const moving = mx || mz;
  if (moving && me3.sit) me3.sit = null;
  const running = keys.has('shift') && surv.e > 3 && !boat;
  if (bike && (indoor || boat)) bike = false;
  const sp = bike ? (keys.has('shift') ? 13 : 9.5) : (boat ? (keys.has('shift') ? 5 : 3) : (running ? 7.5 : 3.6) * (auto ? 0.72 : 1)) * (surv.h < 15 ? 0.65 : 1);
  const l = Math.hypot(mx, mz) || 1;
  me3.vx = lerp(me3.vx, moving ? mx / l * sp : 0, Math.min(1, dt * (auto ? 3 : 8)));
  me3.vz = lerp(me3.vz, moving ? mz / l * sp : 0, Math.min(1, dt * (auto ? 3 : 8)));
  // 손잡고 걷기: 내가 가만히 있으면 상대 옆으로 살짝 따라감
  const m = mateNear();
  if (m && !indoor && !boat && !moving && !me3.sit && m.d > 2.0 && m.d < 6) { me3.vx = lerp(me3.vx, (m.x - me3.x) / m.d * 3.4, dt * 3); me3.vz = lerp(me3.vz, (m.z - me3.z) / m.d * 3.4, dt * 3); }
  let nx = me3.x + me3.vx * dt, nz = me3.z + me3.vz * dt;
  for (const [cx, cz, r] of (indoor ? indoorCol : PL === 'valley' && yardCol.length ? colliders.concat(yardCol) : colliders)) { const dx = nx - cx, dz = nz - cz, d = Math.hypot(dx, dz), rr = r + 0.35; if (d < rr && d > 0.001) { nx = cx + dx / d * rr; nz = cz + dz / d * rr; } }
  if (walkable(nx, me3.z)) me3.x = nx; if (walkable(me3.x, nz)) me3.z = nz;
  const spd = Math.hypot(me3.vx, me3.vz);
  survTick(dt, spd, running && spd > 4);
  me3.bob += spd * dt * 2.2;
  stepAcc += spd * dt; if (stepAcc > (boat ? 2.6 : 1.7)) { stepAcc = 0; if (boat) { plop(0.2); addSplash(me3.x + Math.cos(me3.face) * 0.9, 0.1, me3.z - Math.sin(me3.face) * 0.9, 6, 0.5); } else footstep(); }
  if (boat) { boat.x = me3.x; boat.z = me3.z; if (spd > 0.3) { const want = Math.atan2(-me3.vx, -me3.vz); let dd = want - boat.yaw; dd = Math.atan2(Math.sin(dd), Math.cos(dd)); boat.yaw += dd * Math.min(1, dt * 2); } }
  if (me3.sit) { me3.x = lerp(me3.x, me3.sit.x, dt * 4); me3.z = lerp(me3.z, me3.sit.z, dt * 4); }
  const eye = me3.sit ? 1.15 : 1.65;
  me3.jv -= 16 * dt; me3.jy = Math.max(0, me3.jy + me3.jv * dt);
  if (me3.jy === 0 && me3.jv < 0) { if (me3.jv < -4) { footstep(); camFx.land = 0.28; } me3.jv = 0; }
  if (spd > 0.3) { const want = Math.atan2(-me3.vx, -me3.vz); me3.face += Math.atan2(Math.sin(want - me3.face), Math.cos(want - me3.face)) * Math.min(1, dt * 10); me3.ph += dt * Math.min(spd, 7) * 2.4; }
  else if (!cam3 || me3.sit) me3.face = me3.sit ? me3.yaw : me3.face;
  const ty = boat ? 1.2 + Math.sin(performance.now() / 700) * 0.05 : groundY(me3.x, me3.z) + eye + me3.jy + (cam3 ? 0 : Math.sin(me3.bob) * 0.04 * Math.min(1, spd / 3));
  me3.y = me3.y ? lerp(me3.y, ty, Math.min(1, dt * 10)) : ty;
  // 시간대 부드럽게
  const tgt = !indoor && PL === 'cave' ? CAVE_MOOD : !indoor && PL === 'muse' ? MUSE_MOOD : !indoor && PL === 'dgn' ? DGN_MOOD : moodManual ? MOODS[mood] : timeMood();
  if (!moodManual && (!update.mAt || performance.now() - update.mAt > 20000)) { update.mAt = performance.now(); mood = moodNow(); }
  for (const k of Object.keys(tgt)) if (Array.isArray(tgt[k])) cur[k] = cur[k].map((v, i) => lerp(v, tgt[k][i], Math.min(1, dt * 1.2))); else if (typeof tgt[k] === 'number') cur[k] = lerp(cur[k], tgt[k], Math.min(1, dt * 1.2));
  // 클로버 줍기
  const got = gotClovers();
  for (const c of clovers) if (!indoor && !got.has(c.id) && !c.taking && Math.hypot(c.x - me3.x, c.z - me3.z) < 1.6) {
    c.taking = true; chime(c.id);
    OH().act('walk', { kind: 'clover', id: c.id }).then(() => { c.taking = false; });
  }
  // 물가: 가끔 물고기가 퐁
  if (Math.random() < dt * 0.25) { if (PL === 'beach') addRipple(me3.x + (Math.random() - 0.5) * 40, -12 - Math.random() * 20, false); else { const a = Math.random() * 6.28, r = Math.random() * 12; addRipple(LAKE.x + Math.cos(a) * r * 1.2, LAKE.z + Math.sin(a) * r, false); } }
  // 반딧불: 가까이 가면 주위를 맴돌아요
  const tt = performance.now() / 1000;
  for (const f of flies) {
    const d = Math.hypot(f.x - me3.x, f.z - me3.z);
    if (d < 5) { const a = tt * f.sp + f.ph; f.x = lerp(f.x, me3.x + Math.cos(a) * 1.6, dt * 0.8); f.z = lerp(f.z, me3.z + Math.sin(a) * 1.6, dt * 0.8); f.y = lerp(f.y, me3.y - 0.2 + Math.sin(a * 1.7) * 0.5, dt); }
    else { f.x = lerp(f.x, f.hx + Math.sin(tt * f.sp + f.ph) * 2, dt * 0.3); f.z = lerp(f.z, f.hz + Math.cos(tt * f.sp * 0.8 + f.ph) * 2, dt * 0.3); f.y = Math.max(height(f.x, f.z) + 0.4, f.y + Math.sin(tt + f.ph) * dt * 0.3); }
  }
  // 꽃잎: 가까운 벚나무에서 살랑
  for (const p of petals) {
    if (p.y < height(p.x, p.z) || p.y < 0) {
      const near = cherryPts.filter(c => Math.abs(c[0] - me3.x) < 30 && Math.abs(c[2] - me3.z) < 30);
      if (!near.length) { p.y = -99; continue; }
      const c = near[Math.floor(Math.random() * near.length)];
      p.x = c[0] + (Math.random() - 0.5) * 3; p.z = c[2] + (Math.random() - 0.5) * 3; p.y = c[1] + Math.random();
    }
    p.y -= dt * 0.6; p.x += Math.sin(tt * 1.3 + p.ph) * dt * 0.8 + dt * 0.3; p.z += Math.cos(tt + p.ph) * dt * 0.5;
  }
  lifeUpdate(dt, spd);
  if (dlg && Math.hypot(dlg.n.x - me3.x, dlg.n.z - me3.z) > 4.5) dlg = null;
  // 상대에게 내 위치 보내기
  const now = performance.now();
  if (!indoor && now - liveAt > 400) { liveAt = now; OH().act('walkLive', { pl: PL, x: +me3.x.toFixed(2), z: +me3.z.toFixed(2), ry: +(cam3 ? me3.face : me3.yaw).toFixed(2), j: +me3.jy.toFixed(2), mv: spd > 5.2 ? 2 : spd > 0.5 ? 1 : 0, sit: me3.sit ? 1 : 0, em: myEm && now - myEm.at < 3000 ? myEm.e : '', lk: myLook, ac: myAc() }); }
  // 손잡기 표시
  const was = hand; hand = !!(m && m.d < 3.2);
  if (hand && !was) { handAt = now; say(`🤝 ${m.name}님과 손잡고 걷는 중`); chime(4); }
}
function gotClovers() { const S = OH().S(); const w = S && S.walk && S.walk.day; const name = OH().me().name; return new Set(w && w.date === OH().today() ? (w.got[name] || []) : []); }
function mates3() {
  const o = OH(), meName = o.me().name, t = o.now();
  const out = [];
  for (const p of o.others()) {
    if (p.name === meName || !p.walk || t - p.walk.at > 6000 || (p.walk.pl || 'valley') !== PL) continue;
    const s = mates[p.name] || (mates[p.name] = { x: p.walk.x, z: p.walk.z, ry: p.walk.ry, ph: 0 });
    s.tx = p.walk.x; s.tz = p.walk.z; s.try = p.walk.ry; s.mv = p.walk.mv; s.sit = p.walk.sit; s.name = p.name; s.color = p.color; s.em = p.walk.em; s.j = p.walk.j || 0; s.acc = p.acc; s.lk = p.walk.lk || ''; s.ac = p.walk.ac || ''; s.say = p.say && t - (p.sayAt || 0) < 6000 ? p.say : ''; s.talk = !!(p.say && t - (p.sayAt || 0) < 2200);
    out.push(s);
  }
  return out;
}
function mateNear() { let best = null; for (const s of mates3()) { const d = Math.hypot(s.x - me3.x, s.z - me3.z); if (!best || d < best.d) best = { ...s, d }; } return best; }
function addRipple(x, z, loud) { ripples[ripI] = [x, z, performance.now() / 1000 - t0 / 1000, 0]; ripI = (ripI + 1) % 4; if (loud) chime(2); }
function interact() {
  if (me3.sit) { me3.sit = null; return; }
  if (indoor) { homeInteract(); return; }
  if (nearHomeDoor()) { enterHome(); return; }
  if (nearXmas()) { xmasOpen(); return; }
  if (critterInteract()) return;
  if (lifeInteract()) return;
  const ys = PL === 'valley' && yardSeats.find(b => Math.hypot(b.x - me3.x, b.z - me3.z) < 1.5);
  if (ys) { me3.sit = { x: ys.x, z: ys.z }; me3.yaw = ys.face; me3.face = ys.face; say(ys.swing ? '🎠 그네에 앉았어요~' : '🪑 정원 벤치에서 쉬어요'); return; }
  const v = VIEWS.find(v => Math.hypot(v.x - me3.x, v.z - me3.z) < 3.2);
  if (v) { shotPending = v; return; }
  const b = benches.find(b => Math.hypot(b.x - me3.x, b.z - me3.z) < 2.6);
  if (b) { me3.sit = { x: b.x - Math.sin(b.face) * 0.1, z: b.z - Math.cos(b.face) * 0.1 }; me3.yaw = b.face + Math.PI; me3.pitch = 0.05; say('🪑 잠깐 쉬어 가요 · 아무 키나 움직이면 일어나요'); return; }
  if (waterNear(me3.x, me3.z) || onDeck(me3.x, me3.z)) startFish();
}
function say(t) { msg = { t, at: performance.now() }; }

// ---------- 🎣🦋🍎🦴🐾 산책 생활 (낚시 · 곤충 · 열매 · 화석 · 주민) ----------
const LIFE = () => C.LIFE || {};
const jo = (w, a, b) => { const c = String(w).charCodeAt(String(w).length - 1); return w + (c >= 0xAC00 && c <= 0xD7A3 && (c - 0xAC00) % 28 ? a : b); };
const tod = () => mood === 'night' ? 'night' : 'day';
const wst = () => { const S = OH().S(); return (S && S.walk) || {}; };
const todayList = k => { const w = wst()[k]; return w && w.date === OH().today() ? (w.got || []) : []; };
let life = null;            // 지금 여행지의 생활 상태
let cam3 = localStorage.getItem('ourhome.cam3') !== '0', camP = [0, 0, 0];
// 🍎 생존: 배부름·기운 (0~100, 내 PC에 저장) — 걸으면 배가 고프고, 뛰면 지쳐요. 먹고(F) 쉬면(앉기·집) 회복
const surv = (() => { try { const v = JSON.parse(localStorage.getItem('ourhome.surv')); if (v && isFinite(v.h)) return { h: v.h, e: v.e }; } catch (e) {} return { h: 80, e: 100 }; })();
let survSaveAt = 0, survWarnAt = 0;
function survTick(dt, spd, running) {
  surv.h = Math.max(0, surv.h - dt * (0.05 + (spd > 0.5 ? 0.06 : 0) + (running ? 0.12 : 0)));
  const fire = camp && !indoor && Math.hypot(me3.x - camp[0], me3.z - camp[2]) < 4;
  const rest = (me3.sit ? 8 : indoor ? 5 : spd < 0.3 ? 3.2 : !running ? 0.6 : 0) * (fire ? 1.6 : 1);
  surv.e = Math.max(0, Math.min(100, surv.e + dt * (rest * (surv.h > 0 ? 1 : 0.3) - (running ? 5 : 0))));
  const now = performance.now();
  if (now - survSaveAt > 3000) { survSaveAt = now; localStorage.setItem('ourhome.surv', JSON.stringify({ h: +surv.h.toFixed(1), e: +surv.e.toFixed(1) })); }
  if (now - survWarnAt > 30000 && (surv.h < 15 || surv.e < 10)) { survWarnAt = now; say(surv.h < 15 ? '🍎 배가 고파서 느려졌어요 · F로 열매·물고기를 먹어요' : '😮‍💨 지쳤어요 · 벤치에 앉거나 집에서 쉬어요'); }
}
async function eatSomething() {
  const bag = wst().bag || {}, L = LIFE();
  const ks = Object.keys(bag).filter(k => bag[k] > 0 && L[k] && (L[k].cat === 'fruit' || L[k].cat === 'fish')).sort((a, b) => (L[a].cat === 'fruit' ? 0 : 1) - (L[b].cat === 'fruit' ? 0 : 1) || L[a].sell - L[b].sell);
  if (!ks.length) {
    const D = (OH().S() || {}).dishes || {}, dk = Object.keys(D).filter(k => D[k] > 0 && C.RECIPES[k]).sort((a, b) => C.RECIPES[a].sell - C.RECIPES[b].sell)[0];
    if (dk && surv.h <= 95) { const r = await OH().act('walk', { kind: 'eatdish', key: dk }); if (r && r.data) { surv.h = Math.min(100, surv.h + r.data.food); surv.e = Math.min(100, surv.e + 20); chime(4); doAct('eat', 1.6, C.RECIPES[dk].icon); } return; }
    say('🍎 먹을 게 없어요 · 나무를 흔들어 열매를 따거나 낚시해요 · 집에서 요리해도 돼요'); return;
  }
  if (surv.h > 95) { say('😊 아직 배불러요'); return; }
  const r = await OH().act('walk', { kind: 'eat', key: ks[0] });
  if (r && r.data && r.data.food) { surv.h = Math.min(100, surv.h + r.data.food); surv.e = Math.min(100, surv.e + 10); chime(4); doAct('eat', 1.6, (LIFE()[ks[0]] || {}).icon); }
}
let star = null, starNext = 0, boat = null, myEm = null, pets3 = [], petsKey = '';
const EMS = ['❤️', '😊', '👋', '😂', '🎵'];
const PET_LOOK = { cat: ['cat', [1, 0.75, 0.4], [1, 0.92, 0.8]], blackcat: ['cat', [0.2, 0.2, 0.22], [0.95, 0.8, 0.3]], dog: ['bear', [0.85, 0.65, 0.4], [1, 0.9, 0.8]], poodle: ['sheep', [0.98, 0.9, 0.88], [0.95, 0.78, 0.78]],
  hamster: ['squirrel', [1, 0.8, 0.55], [1, 1, 0.95]], rabbit: ['rabbit', [1, 1, 1], [1, 0.7, 0.75]], chick: ['penguin', [1, 0.88, 0.3], [1, 0.6, 0.2]], duck: ['penguin', [1, 1, 1], [1, 0.65, 0.15]],
  penguin: ['penguin', [0.2, 0.22, 0.3], [1, 0.75, 0.2]], fox: ['cat', [0.95, 0.5, 0.2], [1, 1, 1]], panda: ['bear', [1, 1, 1], [0.15, 0.15, 0.15]], unicorn: ['sheep', [1, 0.97, 1], [1, 0.75, 0.9]] };
function petsSync() {
  const S = OH().S(), list = ((S && S.pets) || []).slice(0, 3), key = list.map(p => p.id + p.kind).join();
  if (key === petsKey) return;
  petsKey = key;
  pets3 = list.map((p, i) => { const L = PET_LOOK[p.kind] || PET_LOOK.dog; return { p, i, x: me3.x, z: me3.z + 2, ry: 0, ph: Math.random() * 9, mesh: npcMesh({ id: 'pet' + p.id, kind: L[0], body: L[1], acc: L[2] }) }; });
}
const boats = {};   // 여행지마다 매어 둔 배
function dockFor() {
  if (SPECIAL3()) return { x: 999, z: 999, yaw: 0 };
  if (boats[PL]) return boats[PL];
  let x, z;
  if (me3.deck && (PL === 'valley' || PL === 'beach')) { const d = me3.deck; x = d.x0 + d.ux * (d.len + 1.6); z = d.z0 + d.uz * (d.len + 1.6); }
  else { const p = pathPt(Math.PI / 2), dx = p[0] - LAKE.x, dz = p[1] - LAKE.z, l = Math.hypot(dx, dz); let r = 0; while (r < 40 && height(LAKE.x + dx / l * r, LAKE.z + dz / l * r) < -0.5) r += 0.5; r = Math.max(2, r - 1.6); x = LAKE.x + dx / l * r; z = LAKE.z + dz / l * r; }
  return (boats[PL] = { x, z, yaw: 0 });
}
function shoreNear() { for (let r = 1.6; r <= 3.4; r += 0.6) for (let a = 0; a < 6.28; a += 0.35) { const x = me3.x + Math.cos(a) * r, z = me3.z + Math.sin(a) * r; if ((height(x, z) > -0.1 || onDeck(x, z)) && (PL !== 'beach' || Math.abs(x) < 86)) return [x, z]; } return null; }
let fishing = null, dlg = null, banner = null, net = null, shake = 0, digAnim = 0, panel = null, fleeSaid = 0;
const pickW = (list, rnd = Math.random) => { const tot = list.reduce((a, [, it]) => a + (it.w || 1), 0); let r = rnd() * tot; for (const e of list) if ((r -= e[1].w || 1) < 0) return e; return list[0]; };
const speciesFor = (cat, extra) => Object.entries(LIFE()).filter(([k, it]) => it.cat === cat && (it.pl || []).includes(PL) && (it.when === '*' || it.when === tod()) && (!extra || extra(it)));
function lifeMeshes() {
  if (figs.bob) return;
  const part = f => { const q = new Geo(); f(q); return upload(q); };
  figs.bob = part(q => { q.blob(0, 0.08, 0, 0.13, [0.95, 0.2, 0.2], mulberry(5)); q.blob(0, -0.05, 0, 0.12, [1, 1, 1], mulberry(6)); });
  figs.shadow = part(q => q.cone(0, 0, 0, 1, 0.01, 14, [0.04, 0.07, 0.1]));
  figs.fruit = part(q => q.blob(0, 0, 0, 0.2, [1, 1, 1], mulberry(7)));
  figs.wing = part(q => { q.tri([0, 0, 0], [0.28, 0, -0.16], [0.26, 0, 0.12], [1, 1, 1]); q.tri([0, 0, 0], [0.18, 0, 0.12], [0.1, 0, 0.24], [1, 1, 1]); });
  figs.bug = part(q => { q.blob(0, 0, 0, 0.1, [1, 1, 1], mulberry(8), 0.7); q.blob(0, 0.01, -0.09, 0.055, [0.15, 0.12, 0.1], mulberry(9)); });
  figs.x = part(q => { q.box(0, 0.03, 0, 1.0, 0.05, 0.2, [0.36, 0.24, 0.15], 0.785); q.box(0, 0.03, 0, 1.0, 0.05, 0.2, [0.36, 0.24, 0.15], -0.785); });
  figs.boat = part(q => { q.box(0, 0.25, 0, 1.5, 0.4, 3.4, [0.62, 0.42, 0.28]); q.box(0, 0.48, 0, 1.6, 0.08, 3.5, [0.75, 0.55, 0.38]); q.box(0, 0.32, -1.85, 1.0, 0.36, 0.5, [0.62, 0.42, 0.28]); q.box(0, 0.5, 0.6, 1.4, 0.08, 0.4, [0.85, 0.7, 0.5]); q.box(0, 0.5, -0.7, 1.4, 0.08, 0.4, [0.85, 0.7, 0.5]); for (const s of [-1, 1]) q.box(s * 0.95, 0.6, 0, 0.08, 0.08, 2.2, [0.5, 0.36, 0.25], s * 0.35); });
  figs.soil = part(q => { q.box(0, 0.06, 0, 2.2, 0.14, 2.2, [0.45, 0.31, 0.2]); for (let k = -1; k <= 1; k += 2) q.box(0, 0.14, k * 0.45, 2.0, 0.06, 0.3, [0.4, 0.27, 0.17]); });
  figs.sprout = part(q => { q.box(0, 0.15, 0, 0.05, 0.3, 0.05, [0.35, 0.65, 0.3]); q.box(0.08, 0.28, 0, 0.18, 0.04, 0.1, [0.4, 0.75, 0.35], 0.3); q.box(-0.08, 0.25, 0, 0.18, 0.04, 0.1, [0.4, 0.75, 0.35], -0.3); });
  figs.leafy = part(q => q.blob(0, 0.3, 0, 0.35, [0.3, 0.6, 0.28], mulberry(11), 0.9));
  figs.hole = part(q => { q.cone(0, 0.01, 0, 0.55, 0.01, 10, [0.25, 0.17, 0.1]); q.blob(0.55, 0.05, 0.2, 0.3, [0.5, 0.36, 0.24], mulberry(10), 0.4); });
}
// 주민 모양 (앞쪽 = -z)
// 🐾 동물 주민·펫 (부위별 몸: 다리로 걷고, 팔 흔들고, 고개 돌리고, 꼬리 흔들어요)
const rigCache = {};
const lit = (c, k) => c.map(v => Math.min(1, v * k));
const mixC = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
function limbM(q, r0, r1, L, col, seg = 10, x = 0, z = 0) { q.cone(x, -L, z, r1, L, seg, col, 0, r0); q.sphere(x, 0, z, r0, col, 1, seg); q.sphere(x, -L, z, r1, col, 1, seg); }
function eyePair(q, ex, ey, ez, r, gap) {
  for (const s of [-1, 1]) { q.sphere(s * gap, ey, ez, r, [0.06, 0.05, 0.05], 1, 10); q.sphere(s * gap + r * 0.3, ey + r * 0.35, ez - r * 0.75, r * 0.3, [1, 1, 1], 1, 6); }
}
// 서서 다니는 주민
function villagerRig(v) {
  const key = 'v' + v.kind + v.body + v.acc + (v.shop ? 1 : 0);
  if (rigCache[key]) return rigCache[key];
  const B = v.body, A = v.acc, k = v.kind, bird = k === 'penguin' || k === 'gull', r = mulberry(key.length * 17 + 3);
  const belly = bird ? [0.98, 0.98, 0.96] : k === 'sheep' ? A : mixC(B, [1, 0.97, 0.92], 0.45), dk = lit(B, 0.78), nose = [0.12, 0.08, 0.08];
  const R = {};
  R.torso = mk3(q => {
    q.sphere(0, 0.22, 0, 0.42, B, 1.0, 16, 1.0); q.sphere(0, 0.55, 0.01, 0.33, B, 1.0, 14, 1.06);
    q.sphere(0, 0.28, -0.14, 0.3, belly, 1.15, 12, 0.92);
    if (k === 'sheep') for (let i = 0; i < 14; i++) { const a = i * 0.9, y = 0.1 + (i % 4) * 0.17; q.blob(Math.cos(a) * 0.36, y, Math.sin(a) * 0.33, 0.2, lit(B, 0.96 + r() * 0.06), r, 1); }
    if (k === 'gull') q.box(0, 0.75, 0, 0.5, 0.06, 0.44, [0.4, 0.55, 0.8]);
    if (v.shop) { q.box(0, 0.3, -0.36, 0.5, 0.48, 0.04, [0.95, 0.9, 0.8]); q.box(0, 0.36, -0.385, 0.2, 0.12, 0.02, [0.85, 0.75, 0.6]); for (const s of [-1, 1]) q.box(s * 0.2, 0.62, -0.25, 0.04, 0.3, 0.04, [0.95, 0.9, 0.8]); }
  });
  R.head = mk3(q => {
    const hr = k === 'sheep' ? 0.3 : 0.36, hy = 0.26;
    q.sphere(0, hy, 0, hr, k === 'sheep' ? A : B, 0.94, 16, 1.05);
    if (k === 'sheep') { for (let i = 0; i < 9; i++) { const a = i / 9 * 6.283; q.blob(Math.cos(a) * 0.26, hy + 0.22 + Math.sin(a * 2) * 0.03, Math.sin(a) * 0.2 + 0.04, 0.15, B, r, 1); } q.blob(0, hy + 0.3, -0.05, 0.16, B, r); for (const s of [-1, 1]) q.sphere(s * 0.33, hy + 0.02, 0.02, 0.07, A, 0.5, 8, 2.2); }
    // 주둥이
    if (k === 'bear') { q.sphere(0, hy - 0.09, -0.27, 0.15, A, 0.75, 12, 1.15); q.sphere(0, hy - 0.04, -0.4, 0.055, nose, 0.75, 8, 1.3); q.box(0, hy - 0.15, -0.39, 0.05, 0.05, 0.02, nose); }
    if (k === 'cat') { for (const s of [-1, 1]) q.sphere(s * 0.06, hy - 0.08, -0.31, 0.07, lit(belly, 1.02), 0.8, 8); q.sphere(0, hy - 0.04, -0.35, 0.03, [1, 0.55, 0.6], 0.8, 6); for (const s of [-1, 1]) for (const dy of [-0.02, -0.07]) q.box(s * 0.2, hy - 0.06 + dy, -0.3, 0.2, 0.008, 0.008, [0.95, 0.95, 0.95], s * 0.15); }
    if (k === 'rabbit') { for (const s of [-1, 1]) q.sphere(s * 0.055, hy - 0.08, -0.31, 0.07, belly, 0.85, 8); q.sphere(0, hy - 0.03, -0.35, 0.03, [1, 0.55, 0.65], 0.8, 6); q.box(0, hy - 0.15, -0.33, 0.06, 0.05, 0.02, [1, 1, 1]); }
    if (k === 'squirrel') { for (const s of [-1, 1]) q.sphere(s * 0.16, hy - 0.08, -0.2, 0.13, belly, 0.85, 10); q.sphere(0, hy - 0.04, -0.34, 0.04, nose, 0.8, 6); }
    if (k === 'sheep') { q.sphere(0, hy - 0.1, -0.22, 0.13, lit(A, 0.95), 0.8, 10); q.sphere(0, hy - 0.08, -0.33, 0.035, [0.35, 0.25, 0.25], 0.7, 6); }
    if (k === 'penguin') { q.sphere(0, hy - 0.02, -0.1, 0.27, [0.98, 0.98, 0.96], 0.9, 12, 1.1); q.sphere(0, hy - 0.05, -0.38, 0.07, A, 0.6, 8, 1.2); q.sphere(0, hy - 0.06, -0.44, 0.045, A, 0.55, 8, 1); }
    if (k === 'gull') { q.sphere(0, hy - 0.05, -0.38, 0.07, A, 0.6, 8, 1); q.sphere(0, hy - 0.06, -0.47, 0.05, A, 0.5, 8, 0.9); q.sphere(0, hy - 0.08, -0.54, 0.03, [0.9, 0.3, 0.2], 0.8, 6); }
    eyePair(q, 0, hy + 0.04, k === 'sheep' ? -0.26 : -0.31, 0.05, k === 'squirrel' ? 0.15 : 0.13);
    if (!bird) for (const s of [-1, 1]) q.sphere(s * 0.22, hy - 0.08, -0.27, 0.055, [1, 0.62, 0.66], 0.5, 8);
    // 귀
    if (k === 'bear') for (const s of [-1, 1]) { q.sphere(s * 0.27, hy + 0.27, 0.02, 0.11, B, 1, 10, 1); q.sphere(s * 0.27, hy + 0.27, -0.04, 0.065, A, 1, 8, 1); }
    if (k === 'cat') for (const s of [-1, 1]) { q.cone(s * 0.2, hy + 0.2, 0.02, 0.11, 0.24, 8, B); q.cone(s * 0.2, hy + 0.21, -0.02, 0.06, 0.16, 6, [1, 0.7, 0.72]); }
    if (k === 'squirrel') for (const s of [-1, 1]) { q.cone(s * 0.19, hy + 0.22, 0.04, 0.08, 0.2, 8, B); q.cone(s * 0.19, hy + 0.38, 0.04, 0.03, 0.08, 6, dk); }
  });
  R.ear = k === 'rabbit' ? mk3(q => { q.sphere(0, 0.28, 0, 0.09, B, 3.2, 10, 1); q.sphere(0, 0.28, -0.035, 0.05, [1, 0.7, 0.75], 3.6, 8, 1); }) : null;
  R.arm = bird ? mk3(q => q.sphere(0, -0.22, 0.02, 0.12, k === 'gull' ? [0.7, 0.72, 0.76] : B, 2.3, 10, 0.4)) : mk3(q => { limbM(q, 0.1, 0.085, 0.3, B); q.sphere(0, -0.37, 0, 0.1, k === 'sheep' ? A : lit(B, 0.92), 0.95, 10); });
  R.leg = bird ? mk3(q => { limbM(q, 0.05, 0.04, 0.38, A, 8); q.box(0, -0.42, -0.08, 0.2, 0.04, 0.24, A); }) : mk3(q => { limbM(q, 0.14, 0.12, 0.32, k === 'sheep' ? A : B); q.sphere(0, -0.44, -0.07, 0.14, k === 'sheep' ? [0.25, 0.22, 0.22] : dk, 0.55, 10, 0.95); });
  R.tail = mk3(q => {
    if (k === 'bear' || k === 'sheep') q.sphere(0, 0, 0.05, 0.1, B, 1, 8);
    if (k === 'rabbit') q.blob(0, 0, 0.06, 0.13, [1, 1, 1], r);
    if (k === 'cat') for (let i = 0; i < 9; i++) { const t = i / 8; q.sphere(0, 0.05 + Math.sin(t * 2.4) * 0.5, 0.08 + t * 0.45 - t * t * 0.25, 0.065 - t * 0.015, i > 6 ? lit(B, 0.85) : B, 1, 8); }
    if (k === 'squirrel') for (let i = 0; i < 8; i++) { const t = i / 7; q.blob(0, 0.05 + t * 0.95, 0.25 + Math.sin(t * 3) * 0.22, 0.2 + Math.sin(t * 3.1) * 0.1, i % 2 ? B : lit(B, 1.08), r, 1.1); }
    if (k === 'penguin') q.sphere(0, -0.1, 0.05, 0.1, B, 0.6, 8, 1.2);
    if (k === 'gull') q.box(0, 0.05, 0.12, 0.32, 0.05, 0.3, [0.75, 0.77, 0.8]);
  });
  return (rigCache[key] = R);
}
function drawVillager(drawMesh, n, T, x, y, z, ry, talk) {
  const R = villagerRig(n.v), mv = n.mv, p = n.ph, sw = mv ? Math.sin(p) : 0, bird = n.v.kind === 'penguin' || n.v.kind === 'gull';
  const joy = n.joy ? 1 : 0, br = 1 + Math.sin(T * 2.3 + p) * 0.02;
  const root = M.mul(M.tr(x, y, z), M.rotY(ry));
  const hipY = bird ? 0.46 : 0.55;
  const hips = M.mul(M.mul(M.mul(root, M.tr(0, hipY + (mv ? Math.abs(Math.cos(p)) * 0.05 : 0), 0)), M.rotZ(bird && mv ? sw * 0.14 : sw * 0.05)), M.rotY(sw * 0.1));
  for (const sd of [-1, 1]) drawMesh(R.leg, M.mul(M.mul(hips, M.tr(sd * (bird ? 0.14 : 0.18), 0.04, 0)), M.rotX(bird ? 0 : sd * sw * 0.6)));
  drawMesh(R.torso, M.mul(hips, M.sc(1, br, 1)));
  for (const sd of [-1, 1]) {
    const up = joy ? 2.5 + Math.sin(T * 11 + sd) * 0.35 : talk ? (sd > 0 ? 0.5 + Math.sin(T * 3) * 0.25 : 0.2) : 0.22;
    const fw = joy ? 0 : talk && sd > 0 ? 0.5 : -sd * sw * 0.65;
    drawMesh(R.arm, M.mul(M.mul(M.mul(hips, M.tr(sd * (bird ? 0.36 : 0.36), bird ? 0.55 : 0.66, 0)), M.rotZ(sd * (bird ? up * 0.5 + 0.1 + (mv ? Math.abs(sw) * 0.3 : 0) : up))), M.rotX(fw)));
  }
  const look = talk ? 0 : Math.sin(T * 0.5 + p * 2) * 0.35 * (mv ? 0.3 : 1), tilt = talk ? Math.sin(T * 1.3) * 0.12 : Math.sin(T * 0.7 + p) * 0.05, nod = mv ? Math.sin(p * 2) * 0.05 : joy ? -0.25 : 0;
  const head = M.mul(M.mul(M.mul(M.mul(hips, M.tr(0, 0.86, 0)), M.rotY(look)), M.rotZ(tilt)), M.rotX(nod));
  drawMesh(R.head, head);
  if (R.ear) for (const sd of [-1, 1]) drawMesh(R.ear, M.mul(M.mul(M.mul(head, M.tr(sd * 0.13, 0.5, 0.04)), M.rotZ(-sd * (0.12 + Math.sin(T * 2 + p + sd) * 0.06))), M.rotX(0.15 + (mv ? Math.abs(sw) * 0.25 : 0))));
  drawMesh(R.tail, M.mul(M.mul(hips, M.tr(0, 0.12, 0.36)), M.rotY(Math.sin(T * (mv ? 9 : 2.5) + p) * (joy ? 0.6 : 0.25))));
}
// 펫 (네 발 · 새)
const PET_BODY = {
  cat: { B: [1, 0.75, 0.4], A: [1, 0.92, 0.8], f: 'cat' }, blackcat: { B: [0.2, 0.2, 0.22], A: [0.95, 0.8, 0.3], f: 'cat' }, fox: { B: [0.95, 0.5, 0.2], A: [1, 1, 1], f: 'fox' },
  dog: { B: [0.85, 0.65, 0.4], A: [1, 0.9, 0.8], f: 'dog' }, poodle: { B: [0.98, 0.9, 0.88], A: [0.95, 0.78, 0.78], f: 'poodle' }, panda: { B: [1, 1, 1], A: [0.15, 0.15, 0.15], f: 'panda' },
  hamster: { B: [1, 0.8, 0.55], A: [1, 1, 0.95], f: 'hamster' }, rabbit: { B: [1, 1, 1], A: [1, 0.7, 0.75], f: 'rabbit' }, unicorn: { B: [1, 0.97, 1], A: [1, 0.75, 0.9], f: 'unicorn' },
  chick: { B: [1, 0.88, 0.3], A: [1, 0.6, 0.2], f: 'bird' }, duck: { B: [1, 1, 1], A: [1, 0.65, 0.15], f: 'bird' }, penguin: { B: [0.2, 0.22, 0.3], A: [1, 0.75, 0.2], f: 'peng' },
};
function petRig(kind) {
  const P = PET_BODY[kind] || PET_BODY.dog, key = 'p' + kind;
  if (rigCache[key]) return rigCache[key];
  const { B, A, f } = P, r = mulberry(key.length * 13 + 5), R = { f }, belly = mixC(B, [1, 0.97, 0.92], 0.5), dk = lit(B, 0.75), nose = [0.1, 0.07, 0.07];
  const S = { cat: [0.5, 0.26, 0.17], fox: [0.55, 0.28, 0.18], dog: [0.6, 0.3, 0.2], poodle: [0.55, 0.32, 0.19], panda: [0.62, 0.26, 0.28], hamster: [0.32, 0.08, 0.2], rabbit: [0.42, 0.14, 0.2], unicorn: [0.95, 0.62, 0.27], bird: [0.3, 0.16, 0.2], peng: [0.3, 0.14, 0.24] }[f];
  const [len, legL, bw] = S; R.len = len; R.legL = legL; R.bw = bw;
  if (f === 'bird' || f === 'peng') {
    R.body = mk3(q => { q.sphere(0, 0.2, 0.02, 0.2, B, 1.0, 14, 0.95); if (f === 'peng') q.sphere(0, 0.18, -0.08, 0.15, [0.98, 0.98, 0.96], 1.15, 12, 0.9); q.sphere(0, 0.42, -0.04, 0.14, B, 1, 14); if (f === 'peng') q.sphere(0, 0.41, -0.1, 0.1, [0.98, 0.98, 0.96], 0.9, 10); q.sphere(0, 0.4, -0.18, 0.045, A, 0.55, 8, 1.2); q.sphere(0, 0.39, -0.22, 0.03, A, 0.5, 8, 1); eyePair(q, 0, 0.45, -0.12, 0.025, 0.07); q.sphere(0, 0.2, 0.2, 0.06, B, 0.6, 8, 1.4); if (kind === 'chick') q.blob(0, 0.57, -0.02, 0.04, B, r); });
    R.leg = mk3(q => { limbM(q, 0.022, 0.018, 0.1, A, 6); q.box(0, -0.115, -0.04, 0.09, 0.02, 0.11, A); });
    R.wing = mk3(q => q.sphere(0, -0.08, 0.03, 0.06, f === 'peng' ? B : lit(B, 0.94), 2.0, 8, 0.4));
    return (rigCache[key] = R);
  }
  R.body = mk3(q => {
    const n = 4; for (let i = 0; i < n; i++) { const t = i / (n - 1), z = -len / 2 + t * len; q.sphere(0, 0, z, bw * (1 - Math.abs(t - 0.45) * 0.35), f === 'panda' && t < 0.4 ? A : B, 0.92, 12, 0.95); }
    q.sphere(0, -bw * 0.35, 0, bw * 0.75, belly, 0.6, 10, 0.85);
    if (f === 'poodle') for (let i = 0; i < 6; i++) q.blob((r() - 0.5) * bw, (r() - 0.3) * bw, (r() - 0.5) * len, bw * 0.55, B, r, 1);
    if (f === 'unicorn') for (let i = 0; i < 8; i++) q.blob(0, bw * 0.95 + i * 0.07, -len / 2 - 0.02 - i * 0.03, 0.07, [[1, 0.6, 0.8], [0.7, 0.75, 1], [0.85, 0.65, 1]][i % 3], r, 1);
  });
  R.head = mk3(q => {
    const hr = f === 'unicorn' ? 0.15 : f === 'hamster' ? 0.13 : f === 'panda' ? 0.17 : 0.15;
    q.sphere(0, 0, 0, hr, B, 0.95, 14, 1.05);
    const sn = f === 'fox' ? 0.16 : f === 'dog' || f === 'poodle' ? 0.12 : f === 'unicorn' ? 0.2 : f === 'panda' ? 0.07 : 0.05;
    q.sphere(0, -hr * 0.3, -hr * 0.75, hr * 0.55, f === 'fox' || f === 'cat' || f === 'panda' ? belly : f === 'unicorn' ? lit(B, 0.96) : lit(B, 1.02), 0.75, 10, 0.9);
    if (sn > 0.06) q.sphere(0, -hr * 0.3, -hr * 0.75 - sn * 0.6, hr * 0.45, f === 'fox' ? belly : lit(B, 0.98), 0.72, 10, 0.85);
    q.sphere(0, -hr * 0.15, -hr * 0.9 - sn, hr * 0.17, f === 'unicorn' ? [0.8, 0.55, 0.6] : f === 'rabbit' || f === 'hamster' ? [1, 0.55, 0.65] : nose, 0.75, 8, 1.2);
    if (f === 'panda') for (const s of [-1, 1]) q.sphere(s * hr * 0.38, hr * 0.12, -hr * 0.72, hr * 0.26, A, 1.25, 8, 0.9);
    eyePair(q, 0, hr * 0.15, -hr * 0.86, hr * 0.16, hr * 0.38);
    // 귀
    for (const s of [-1, 1]) {
      if (f === 'cat' || f === 'fox') { q.cone(s * hr * 0.55, hr * 0.6, 0.01, hr * 0.38, hr * (f === 'fox' ? 1.1 : 0.85), 8, B); q.cone(s * hr * 0.55, hr * 0.64, -0.015, hr * 0.2, hr * 0.6, 6, [1, 0.75, 0.75]); }
      if (f === 'dog') q.sphere(s * hr * 0.88, -hr * 0.05, 0.02, hr * 0.32, dk, 2.0, 8, 0.45);
      if (f === 'poodle') q.blob(s * hr * 0.9, -hr * 0.1, 0.02, hr * 0.45, B, r, 1.5);
      if (f === 'panda' || f === 'hamster') q.sphere(s * hr * 0.62, hr * 0.72, 0.01, hr * 0.28, f === 'panda' ? A : lit(B, 0.9), 1, 8);
      if (f === 'unicorn') q.cone(s * hr * 0.5, hr * 0.7, 0.05, hr * 0.22, hr * 0.7, 6, B);
      if (f === 'rabbit') { q.sphere(s * hr * 0.32, hr * 1.7, 0.03, hr * 0.28, B, 3.2, 8, 0.9); q.sphere(s * hr * 0.32, hr * 1.7, 0.0, hr * 0.15, A, 3.4, 6, 0.9); }
      if (f === 'hamster') q.sphere(s * hr * 0.6, -hr * 0.25, -hr * 0.45, hr * 0.42, belly, 0.9, 8);
    }
    if (f === 'poodle') q.blob(0, hr * 0.7, 0, hr * 0.6, B, r, 1);
    if (f === 'unicorn') { q.cone(0, hr * 0.75, -hr * 0.45, hr * 0.13, hr * 1.5, 8, [1, 0.85, 0.4]); }
  });
  R.leg = mk3(q => { limbM(q, bw * 0.3, bw * 0.24, legL, f === 'panda' ? A : f === 'unicorn' ? lit(B, 0.97) : B, 8); q.sphere(0, -legL - bw * 0.05, -bw * 0.12, bw * 0.28, f === 'panda' ? A : f === 'unicorn' ? [0.75, 0.65, 0.7] : lit(B, f === 'fox' ? 0.55 : 0.95), 0.6, 8); if (f === 'poodle') q.blob(0, -legL * 0.85, 0, bw * 0.38, B, r, 1); });
  R.tail = mk3(q => {
    if (f === 'cat' || f === 'dog') for (let i = 0; i < 7; i++) { const t = i / 6; q.sphere(0, t * (f === 'cat' ? 0.32 : 0.2), t * (f === 'cat' ? 0.12 : 0.15), (f === 'cat' ? 0.04 : 0.045) * (1 - t * 0.3), B, 1, 6); }
    if (f === 'fox') for (let i = 0; i < 6; i++) { const t = i / 5; q.blob(0, t * 0.12, 0.05 + t * 0.32, 0.08 + Math.sin(t * 3) * 0.05, i === 5 ? [1, 1, 1] : B, r, 1); }
    if (f === 'poodle' || f === 'rabbit' || f === 'hamster' || f === 'panda') q.blob(0, 0.02, 0.04, f === 'hamster' ? 0.03 : 0.07, f === 'panda' ? B : f === 'rabbit' ? [1, 1, 1] : B, r, 1);
    if (f === 'unicorn') for (let i = 0; i < 8; i++) { const t = i / 7; q.blob(0, -t * 0.4, 0.05 + t * 0.12, 0.07, [[1, 0.6, 0.8], [0.7, 0.75, 1], [0.85, 0.65, 1]][i % 3], r, 1.3); }
  });
  return (rigCache[key] = R);
}
function drawPet(drawMesh, q, T, x, y, z, ry, hopK) {
  const R = petRig(q.p.kind), mv = q.mv, p = q.ph, root = M.mul(M.mul(M.tr(x, y, z), M.rotY(ry)), M.rotZ(hopK));
  if (R.f === 'bird' || R.f === 'peng') {
    const sw = mv ? Math.sin(p) : 0, body = M.mul(M.mul(root, M.tr(0, 0.12 + (mv ? Math.abs(Math.cos(p)) * 0.03 : 0), 0)), M.rotZ(sw * 0.12));
    for (const sd of [-1, 1]) drawMesh(R.leg, M.mul(M.mul(body, M.tr(sd * 0.07, 0.02, 0)), M.rotX(sd * sw * 0.5)));
    drawMesh(R.body, M.mul(body, M.rotX(mv ? 0 : Math.sin(T * 1.7 + p) * 0.08 - Math.max(0, Math.sin(T * 0.6 + p) - 0.85) * 2.5)));
    for (const sd of [-1, 1]) drawMesh(R.wing, M.mul(M.mul(body, M.tr(sd * 0.18, 0.3, 0.02)), M.rotZ(sd * (0.12 + (mv ? Math.abs(Math.sin(p * 1.5)) * 0.6 : Math.max(0, Math.sin(T * 3 + p)) * 0.2)))));
    return;
  }
  const hop = R.f === 'rabbit' || R.f === 'hamster', g = mv ? p : 0, legL = R.legL, bw = R.bw, len = R.len;
  const bob = mv ? (hop ? Math.max(0, Math.sin(g)) * 0.12 : Math.abs(Math.cos(g)) * 0.025) : Math.sin(T * 2.2 + p) * 0.005;
  const body = M.mul(M.mul(root, M.tr(0, legL + bw * 0.55 + bob, 0)), M.rotX(hop && mv ? -Math.cos(g) * 0.18 : 0));
  // 다리: 대각선끼리 같이 (토끼·햄스터는 깡충)
  const legs = [[-1, -1, 0], [1, -1, Math.PI], [-1, 1, Math.PI], [1, 1, 0]];
  for (const [sx, sz, off] of legs) { const a = mv ? (hop ? Math.sin(g + (sz < 0 ? 0 : 0.8)) * 0.6 : Math.sin(g + off) * 0.55) : sz > 0 && R.f === 'dog' ? 0 : 0; drawMesh(R.leg, M.mul(M.mul(body, M.tr(sx * bw * 0.55, -bw * 0.35, sz * len * 0.42)), M.rotX(a))); }
  drawMesh(R.body, M.mul(body, M.sc(1, 1 + Math.sin(T * 2.4 + p) * 0.02, 1)));
  const sniff = !mv && Math.sin(T * 0.4 + p) > 0.7 ? 0.45 : 0, look = mv ? 0 : Math.sin(T * 0.5 + p * 3) * 0.5;
  const hy = R.f === 'unicorn' ? bw * 1.5 : bw * 0.75, hz = -len / 2 - bw * (R.f === 'unicorn' ? 0.6 : 0.55);
  drawMesh(R.head, M.mul(M.mul(M.mul(M.mul(body, M.tr(0, hy, hz)), M.rotY(look)), M.rotX(sniff + (mv ? Math.sin(g * 2) * 0.05 : 0))), M.rotZ(mv ? 0 : Math.sin(T * 0.8 + p) * 0.1)));
  drawMesh(R.tail, M.mul(M.mul(M.mul(body, M.tr(0, bw * 0.3, len / 2 + bw * 0.4)), M.rotY(Math.sin(T * (mv ? 12 : R.f === 'dog' ? 9 : 2) + p) * 0.45)), M.rotX(-0.3)));
}
function npcMesh(v) {
  const q = new Geo(), r = mulberry(v.id.length * 31 + 7), B = v.body, A = v.acc, dark = [0.12, 0.1, 0.1];
  q.blob(0, 0.62, 0, 0.44, B, r, 1.15);
  q.blob(0, 1.35, 0, 0.44, B, r, 0.95);
  for (const s of [-1, 1]) {
    q.box(s * 0.15, 1.4, -0.39, 0.08, 0.12, 0.05, dark);          // 눈
    q.box(s * 0.25, 1.27, -0.36, 0.1, 0.05, 0.04, [1, 0.6, 0.65]); // 볼
    q.box(s * 0.18, 0.12, -0.05, 0.18, 0.2, 0.28, v.kind === 'penguin' || v.kind === 'gull' ? A : B.map(x => x * 0.8)); // 발
  }
  if (v.kind === 'bear') { for (const s of [-1, 1]) q.blob(s * 0.32, 1.72, 0, 0.14, B.map(x => x * 0.85), r); q.blob(0, 1.25, -0.38, 0.15, A, r, 0.8); q.box(0, 1.3, -0.52, 0.08, 0.06, 0.04, dark); }
  if (v.kind === 'rabbit') { for (const s of [-1, 1]) { q.box(s * 0.15, 1.95, 0, 0.14, 0.62, 0.1, B, s * 0.12); q.box(s * 0.15, 1.95, -0.055, 0.08, 0.5, 0.02, A, s * 0.12); } q.blob(0, 0.55, 0.42, 0.14, [1, 1, 1], r); }
  if (v.kind === 'cat') { for (const s of [-1, 1]) q.cone(s * 0.24, 1.66, 0, 0.13, 0.28, 4, B); q.box(0, 1.27, -0.43, 0.06, 0.05, 0.03, [1, 0.55, 0.6]); q.box(0, 0.95, -0.02, 0.5, 0.08, 0.5, A); q.box(0.32, 0.5, 0.4, 0.09, 0.09, 0.6, B, 0.5); }
  if (v.kind === 'squirrel') { for (const s of [-1, 1]) q.cone(s * 0.22, 1.66, 0, 0.1, 0.24, 4, B); q.blob(0, 0.95, 0.55, 0.42, B, r, 1.4); q.blob(0, 0.6, -0.25, 0.28, A, r); q.box(0, 1.27, -0.43, 0.07, 0.05, 0.03, dark); }
  if (v.kind === 'penguin') { q.blob(0, 0.6, -0.2, 0.32, [1, 1, 1], r, 1.1); q.box(0, 1.25, -0.46, 0.14, 0.08, 0.2, A); for (const s of [-1, 1]) q.box(s * 0.46, 0.7, 0, 0.08, 0.45, 0.28, B, s * 0.3); }
  if (v.kind === 'gull') { q.box(0, 1.27, -0.5, 0.12, 0.1, 0.28, A); for (const s of [-1, 1]) q.box(s * 0.46, 0.75, 0.05, 0.08, 0.4, 0.55, [0.7, 0.72, 0.76]); q.box(0, 1.72, 0, 0.5, 0.06, 0.4, [0.4, 0.55, 0.8]); }
  if (v.kind === 'sheep') { for (let i = 0; i < 9; i++) { const a = i * 0.7; q.blob(Math.cos(a) * 0.35, 0.6 + (i % 3) * 0.25, Math.sin(a) * 0.32, 0.26, B, r); } for (let i = 0; i < 5; i++) q.blob(Math.cos(i * 1.3) * 0.25, 1.62, Math.sin(i * 1.3) * 0.2 + 0.05, 0.17, B, r); q.box(0, 1.33, -0.35, 0.44, 0.4, 0.06, A); for (const s of [-1, 1]) q.box(s * 0.36, 1.45, -0.1, 0.24, 0.08, 0.14, A); }
  if (v.shop) q.box(0, 0.95, -0.42, 0.5, 0.45, 0.06, [0.95, 0.9, 0.8]);   // 앞치마
  return upload(q);
}
function stallMesh(x, z, ang, col) {
  const q = new Geo(), y = groundY(x, z), fx = -Math.sin(ang), fz = -Math.cos(ang), cx = x + fx * 1.1, cz = z + fz * 1.1;
  q.box(cx, y + 0.5, cz, 2.6, 1.0, 0.7, [0.7, 0.5, 0.32], ang);
  q.box(cx, y + 1.02, cz, 2.8, 0.08, 0.9, [0.85, 0.68, 0.45], ang);
  const rx = Math.cos(ang), rz = -Math.sin(ang);
  for (const s of [-1.3, 1.3]) q.box(x + rx * s, y + 1.3, z + rz * s, 0.12, 2.6, 0.12, [0.55, 0.4, 0.28]);
  for (let i = 0; i < 6; i++) { const s = -1.4 + i * 0.56 + 0.28; q.box(x + rx * s + fx * 0.3, y + 2.6, z + rz * s + fz * 0.3, 0.56, 0.1, 1.9, i % 2 ? [1, 1, 1] : col, ang); }
  // 상품 (작은 상자들)
  for (let i = 0; i < 4; i++) { const s = -0.9 + i * 0.6; q.box(cx + rx * s, y + 1.15, cz + rz * s, 0.3, 0.2, 0.3, [[0.9, 0.3, 0.3], [1, 0.8, 0.3], [0.4, 0.7, 1], [0.5, 0.85, 0.5]][i], ang); }
  return upload(q);
}
function lifeSetup() {
  lifeMeshes();
  const w = worlds[PL] || {};
  if (!w.life) {
    const mt = C.merchantToday && C.merchantToday(OH().today());
    const vs = (C.VILLAGERS || []).filter(v => v.pl === PL);
    if (mt && mt.pl === PL && C.MERCHANT) { const p = pathPt(Math.PI / 2 + 0.45), dx = -p[0], dz = -p[1], l = Math.hypot(dx, dz) || 1; vs.push({ ...C.MERCHANT, pl: PL, home: [p[0] + dx / l * 6, p[1] + dz / l * 6], merchant: true, shop: true }); }
    const npcs = vs.map(v => {
      const [x, z] = v.home;
      let b = 0, bd = 1e9; PATH.forEach((p, i) => { const d = Math.hypot(p[0] - x, p[1] - z); if (d < bd) { bd = d; b = i; } });
      const face = Math.atan2(-(PATH[b][0] - x), -(PATH[b][1] - z));
      const n = { v, x, z, ry: face, face, tx: x, tz: z, wait: 1 + Math.random() * 3, ph: Math.random() * 9, mesh: npcMesh(v) };
      if (v.shop) { n.stall = stallMesh(x, z, face, ({ beach: [0.4, 0.7, 1], field: [1, 0.75, 0.2], snow: [0.5, 0.75, 0.95], mount: [0.85, 0.45, 0.25] })[v.pl] || [0.95, 0.45, 0.45]); colliders.push([x - Math.sin(face) * 1.1, z - Math.cos(face) * 1.1, 1.3]); }
      return n;
    });
    // 열매 나무: 활엽수 둘 중 하나, 야자수는 모두
    const kinds = ['r_apple', 'r_peach', 'r_pear', 'r_orange'];
    const ftrees = [];
    (w.trees || treeList).forEach((t, i) => {
      if (t.kind === 'palm') ftrees.push({ i, x: t.x, z: t.z, key: 'r_coconut', pos: [0, 1, 2].map(k => [t.top[0] + Math.cos(k * 2.1) * 0.35, t.top[1] - 0.35, t.top[2] + Math.sin(k * 2.1) * 0.35]), r: 0.45 });
      else if (t.kind === 'leaf' || ((t.kind === 'cherry' || t.kind === 'maple') && i % 3 === 0)) ftrees.push({ i, x: t.x, z: t.z, key: kinds[i % 4], pos: [0, 1, 2].map(k => { const a = k * 2.1 + i; return [t.x + Math.cos(a) * 1.15 * t.s, t.y + 2.4 * t.s, t.z + Math.sin(a) * 1.15 * t.s]; }), r: 0.55 * t.s });
    });
    w.life = { npcs, ftrees, bugs: [], fish: [], digs: [], digDate: '', falling: [] };
    worlds[PL] = Object.assign(worlds[PL] || {}, w);
  }
  life = w.life;
  if (life.digDate !== OH().today()) {
    life.digDate = OH().today(); life.digs = [];
    const r = mulberry(C.hash ? C.hash('dig' + PL + life.digDate) : 99);
    for (let i = 0; i < (C.LIFE_DIG || 4); i++) {
      let x = 0, z = 0, ok = false;
      for (let t = 0; t < 200 && !ok; t++) {
        x = (r() - 0.5) * 150; z = PL === 'beach' ? 6 + r() * 36 : (r() - 0.5) * 150;
        ok = height(x, z) > 0.7 && pathDist(x, z) > 2.5 && Math.hypot(x, z) < 82 && !colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 1.2);
      }
      life.digs.push({ i, x, z });
    }
  }
  fishing = null; dlg = null;
}
function land(x, z) { return height(x, z) > 0.6 && Math.hypot(x, z) < rimR(x, z) && (PL !== 'beach' || (z > 2 && z < 50 && Math.abs(x) < 84)); }
function deep(x, z) { return height(x, z) < -0.6 && (PL === 'beach' ? z > -60 && Math.abs(x) < 100 : true); }
function spawnBug() {
  const list = speciesFor('bug'); if (!list.length) return;
  const [key, it] = pickW(list);
  const a = Math.random() * 6.28, d = 12 + Math.random() * 26;
  let x = me3.x + Math.cos(a) * d, z = me3.z + Math.sin(a) * d, y;
  if (it.m === 'tree') {
    const near = treeList.filter(t => t.kind !== 'palm' && t.kind !== 'snowpine' && Math.hypot(t.x - me3.x, t.z - me3.z) < 40 && Math.hypot(t.x - me3.x, t.z - me3.z) > 8);
    if (!near.length) return;
    const t = near[Math.floor(Math.random() * near.length)], ta = Math.random() * 6.28;
    x = t.x + Math.cos(ta) * 0.32 * t.s; z = t.z + Math.sin(ta) * 0.32 * t.s; y = t.y + 1.1 + Math.random() * 0.6;
  } else {
    if (!land(x, z) || colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 0.7)) return;
    y = groundY(x, z) + (it.m === 'fly' ? 0.8 + Math.random() * 1.2 : 0.06);
  }
  life.bugs.push({ key, it, x, z, y, hx: x, hz: z, hy: y, ph: Math.random() * 9, dir: Math.random() * 6.28, flee: 0 });
}
function spawnFish(nearX, nearZ, rad = 26) {
  const list = speciesFor('fish'); if (!list.length) return null;
  for (let t = 0; t < 20; t++) {
    const a = Math.random() * 6.28, d = (rad < 10 ? 3 : 6) + Math.random() * rad;
    const x = nearX + Math.cos(a) * d, z = nearZ + Math.sin(a) * d;
    if (!deep(x, z)) continue;
    const [key, it] = pickW(list), sk = Math.random();
    const f = { key, it, x, z, dir: Math.random() * 6.28, sk, len: 0.25 + (it.sz[1] / 220) * 1.2 * (0.7 + sk * 0.5), ph: Math.random() * 9 };
    life.fish.push(f); return f;
  }
  return null;
}
// 🕰️ 주민 하루: 아침엔 길 따라 멀리 산책, 낮엔 동네 구경, 노을엔 집 쪽으로, 밤엔 집 앞에서 쉬어요
function npcRoutine(n) {
  const h = new Date().getHours(), [hx, hz] = n.v.home;
  if (mood === 'night' || (!moodManual && (h >= 23 || h < 6))) return { cx: hx, cz: hz, r: 1.2, w: 3 };
  if (mood === 'sunset') return { cx: hx, cz: hz, r: 4, w: 1.5 };
  if (!moodManual && h >= 6 && h < 10) { const p = PATH[Math.floor(Math.random() * PATH.length)]; if (Math.hypot(p[0] - hx, p[1] - hz) < 30) return { cx: p[0], cz: p[1], r: 2, w: 0.6 }; }
  return { cx: hx, cz: hz, r: 8, w: 1 };
}
// 👋 주민끼리 마주치면 멈춰서 인사해요
const MEET_SAY = { morning: ['좋은 아침!', '산책 나왔어요?', '☀️ 상쾌해요'], day: ['안녕!', '👋', '오늘 날씨 좋다', '뭐 해요?'], eve: ['노을 예쁘다', '집에 가요?'], night: ['잘 자요', '🌙 쉿'] };
function npcMeet(n, T) {
  if (n.v.shop || (n.meetT && T - n.meetT < 40)) return;
  for (const o of life.npcs) { if (o === n || o.v.shop || (o.meetT && T - o.meetT < 40)) continue; const d = Math.hypot(o.x - n.x, o.z - n.z); if (d > 2.4 || d < 0.3) continue;
    n.meetT = o.meetT = T; n.wait = o.wait = 3; n.tx = n.x; n.tz = n.z; o.tx = o.x; o.tz = o.z; n.ry = Math.atan2(-(o.x - n.x), -(o.z - n.z)); o.ry = n.ry + Math.PI; n.joy = o.joy = 2;
    const h = new Date().getHours(), L = MEET_SAY[mood === 'night' ? 'night' : mood === 'sunset' ? 'eve' : h < 10 ? 'morning' : 'day'];
    if (Math.hypot(n.x - me3.x, n.z - me3.z) < 25) { pops.push({ x: n.x, y: groundY(n.x, n.z) + 2.5, z: n.z, txt: L[Math.floor(Math.random() * L.length)], t: -1.5 }); setTimeout(() => { if (life) pops.push({ x: o.x, y: groundY(o.x, o.z) + 2.5, z: o.z, txt: L[Math.floor(Math.random() * L.length)], t: -1.5 }); }, 700); }
    return; }
}
function lifeUpdate(dt, spd) {
  if (!life) return;
  const now = performance.now(), T = now / 1000;
  shake = Math.max(0, shake - dt); digAnim = Math.max(0, digAnim - dt);
  // 🌠 밤하늘 별똥별: 올려다보고 E
  if (star && T - star.t0 > 1.6) star = null;
  if (!star && tod() === 'night' && T > starNext) { if (starNext) star = { t0: T, x: 0.15 + Math.random() * 0.6, y: 0.08 + Math.random() * 0.2, dx: 0.25 + Math.random() * 0.15, dy: 0.1 + Math.random() * 0.06, wished: false }; starNext = T + 12 + Math.random() * 22; }
  // 주민: 천천히 돌아다니고, 가까이 가면 나를 봐요
  for (const n of life.npcs) {
    const dme = Math.hypot(me3.x - n.x, me3.z - n.z);
    const talking = dlg && dlg.n === n; n.joy = Math.max(0, (n.joy || 0) - dt);
    if (dme < 4.5 || talking) {
      const want = Math.atan2(-(me3.x - n.x), -(me3.z - n.z)); let dd = want - n.ry; dd = Math.atan2(Math.sin(dd), Math.cos(dd)); n.ry += dd * Math.min(1, dt * 5); n.mv = 0;
    } else if (n.v.shop) { let dd = n.face - n.ry; dd = Math.atan2(Math.sin(dd), Math.cos(dd)); n.ry += dd * Math.min(1, dt * 2); n.mv = 0; }
    else if (n.wait > 0) { n.wait -= dt; n.mv = 0; }
    else {
      const dx = n.tx - n.x, dz = n.tz - n.z, l = Math.hypot(dx, dz);
      if (l < 0.3) { n.wait = 2 + Math.random() * 5; if (n.yv) { n.yv = 0; n.wait = 8; yardVisitSay(n); } else if (PL === 'valley' && !n.v.shop && yardItems().length >= 3 && Math.random() < (window.__yardVisit || 0.15)) { const ys = yardItems(), o = ys[Math.floor(Math.random() * ys.length)], a = Math.random() * 6.28; n.tx = o.x + Math.cos(a) * 1.3; n.tz = o.z + Math.sin(a) * 1.3; n.yv = 1; n.wait = 0.3; } else for (let t = 0; t < 10; t++) { const rt = npcRoutine(n), a = Math.random() * 6.28, r = Math.random() * rt.r; const x = rt.cx + Math.cos(a) * r, z = rt.cz + Math.sin(a) * r; if (!t) n.wait *= rt.w; if (land(x, z) && !colliders.some(c => Math.hypot(c[0] - x, c[1] - z) < c[2] + 0.6)) { n.tx = x; n.tz = z; break; } } }
      else { n.x += dx / l * 1.1 * dt; n.z += dz / l * 1.1 * dt; const want = Math.atan2(-dx, -dz); let dd = want - n.ry; dd = Math.atan2(Math.sin(dd), Math.cos(dd)); n.ry += dd * Math.min(1, dt * 4); n.mv = 1; n.ph += dt * 8; }
    }
    npcMeet(n, T);
    if (dme < 0.95 && dme > 0.01) { me3.x = n.x + (me3.x - n.x) / dme * 0.95; me3.z = n.z + (me3.z - n.z) / dme * 0.95; }
  }
  // 우리 펫: 뒤에서 졸졸
  petsSync();
  pets3.forEach((q, i) => {
    const keep = 1.8 + i * 0.6, ra = [-0.5, 0.5, 0][i], ex0 = q.x - me3.x, ez0 = q.z - me3.z, ex = ex0 * Math.cos(ra) - ez0 * Math.sin(ra), ez = ex0 * Math.sin(ra) + ez0 * Math.cos(ra), el = Math.hypot(ex, ez) || 1;
    let tx = el > keep ? me3.x + ex / el * keep : q.x, tz = el > keep ? me3.z + ez / el * keep : q.z;
    for (const o of pets3) if (o !== q) { const ox = q.x - o.x, oz = q.z - o.z, od = Math.hypot(ox, oz); if (od < 0.9 && od > 0.01) { tx += ox / od * 0.5; tz += oz / od * 0.5; } }
    if (boat) { const d = dockFor(); tx = d.x + 2 + i; tz = d.z + 2; }
    const dx = tx - q.x, dz = tz - q.z, l = Math.hypot(dx, dz);
    if (l > 30) { q.x = tx; q.z = tz; }
    else if (l > 0.4 && (land(q.x + dx / l * 0.5, q.z + dz / l * 0.5) || onDeck(q.x, q.z))) { const sp = Math.min(7, l * 2); q.x += dx / l * sp * dt; q.z += dz / l * sp * dt; q.ry += Math.atan2(Math.sin(Math.atan2(-dx, -dz) - q.ry), Math.cos(Math.atan2(-dx, -dz) - q.ry)) * Math.min(1, dt * 6); q.ph += dt * 12; q.mv = 1; }
    else { q.mv = 0; const want = Math.atan2(-(me3.x - q.x), -(me3.z - q.z)); q.ry += Math.atan2(Math.sin(want - q.ry), Math.cos(want - q.ry)) * Math.min(1, dt * 3); }
  });
  // 곤충
  if (life.bugs.length < 8 && Math.random() < dt * 1.5) spawnBug();
  for (const b of life.bugs) {
    const d = Math.hypot(b.x - me3.x, b.z - me3.z);
    if (!b.flee && d < 6 && spd > 5) { b.flee = 0.01; if (now - fleeSaid > 8000) { fleeSaid = now; say(`앗, ${b.it.icon} ${jo(b.it.name, '이', '가')} 도망갔어요 · 뛰지 말고 살금살금!`); } }
    if (b.flee) { b.flee += dt; const ax = b.x - me3.x, az = b.z - me3.z, l = Math.hypot(ax, az) || 1; b.x += ax / l * 6 * dt; b.z += az / l * 6 * dt; if (b.it.m === 'fly' || b.it.m === 'tree') b.y += 2.5 * dt; continue; }
    if (b.it.m === 'fly') { b.x = b.hx + Math.sin(T * 0.6 + b.ph) * 2.2; b.z = b.hz + Math.cos(T * 0.47 + b.ph * 1.3) * 2.2; b.y = Math.max(groundY(b.x, b.z) + 0.4, b.hy + Math.sin(T * 1.7 + b.ph) * 0.4); b.dir = T * 0.6 + b.ph; }
    else if (b.it.m === 'ground') { if (Math.random() < dt * 0.6) b.dir += (Math.random() - 0.5) * 2; const nx = b.x - Math.sin(b.dir) * 0.35 * dt, nz = b.z - Math.cos(b.dir) * 0.35 * dt; if (land(nx, nz) && !colliders.some(c => Math.hypot(c[0] - nx, c[1] - nz) < c[2] + 0.7)) { b.x = nx; b.z = nz; } else b.dir += 2; b.y = groundY(b.x, b.z) + 0.06; }
  }
  life.bugs = life.bugs.filter(b => !(b.flee > 2.5 || b.gone || Math.hypot(b.x - me3.x, b.z - me3.z) > 70));
  // 물고기 그림자
  if (life.fish.length < 6 && Math.random() < dt * 0.8) spawnFish(me3.x, me3.z);
  for (const f of life.fish) {
    if (fishing && fishing.f === f) {
      const dx = fishing.x - f.x, dz = fishing.z - f.z, l = Math.hypot(dx, dz);
      if (l > 0.5 + f.len * 0.4) { f.dir = Math.atan2(-dx, -dz); f.x += dx / l * 1.2 * dt; f.z += dz / l * 1.2 * dt; }
      continue;
    }
    if (f.flee) { f.flee += dt; f.x -= Math.sin(f.dir) * 5 * dt; f.z -= Math.cos(f.dir) * 5 * dt; continue; }
    if (Math.random() < dt * 0.5) f.dir += (Math.random() - 0.5) * 1.6;
    const nx = f.x - Math.sin(f.dir) * 0.6 * dt, nz = f.z - Math.cos(f.dir) * 0.6 * dt;
    if (deep(nx, nz)) { f.x = nx; f.z = nz; } else f.dir += Math.PI * 0.7;
  }
  life.fish = life.fish.filter(f => !(f.flee > 2 || Math.hypot(f.x - me3.x, f.z - me3.z) > 60));
  // 낚시
  if (fishing) {
    const F = fishing; F.t += dt;
    if (keys.size && ['w', 'a', 's', 'd', 'arrowup', 'arrowdown', 'arrowleft', 'arrowright'].some(k => keys.has(k))) { endFish('🎣 낚싯대를 거뒀어요'); }
    else {
      if (!F.f && F.t > F.spawnAt) { F.f = spawnFish(F.x, F.z, 6); if (!F.f) F.spawnAt = F.t + 2; }
      const f = F.f;
      if (f && Math.hypot(f.x - F.x, f.z - F.z) < 0.6 + f.len * 0.45 + 0.05) {
        if (F.phase === 'wait') { F.phase = 'nibble'; F.next = F.t + 0.8 + Math.random() * 1.2; F.nib = 1 + Math.floor(Math.random() * 3); }
        if (F.phase === 'nibble' && F.t > F.next) { if (F.nib-- > 0) { F.dip = 0.25; plop(0.4); F.next = F.t + 0.7 + Math.random() * 1.3; } else { F.phase = 'bite'; F.dip = 1; F.biteT = F.t; plop(1); addRipple(F.x, F.z, false); } }
        if (F.phase === 'bite' && F.t - F.biteT > 0.8) { f.flee = 0.01; endFish('놓쳤어요… 다음엔 찌가 쑥 들어갈 때 바로!'); }
      }
      if (fishing) fishing.dip = Math.max(0, (fishing.dip || 0) - dt * 2.5);
    }
  }
  // 떨어지는 열매
  for (const p of life.falling) { p.vy -= 12 * dt; p.y += p.vy * dt; const g = groundY(p.x, p.z) + 0.15; if (p.y < g) { p.y = g; p.vy = Math.abs(p.vy) > 2 ? -p.vy * 0.3 : 0; } p.t += dt; }
  life.falling = life.falling.filter(p => p.t < 1.6);
  if (net) { net.t += dt; if (net.t > 0.45) net = null; }
  if (chop) { chop.t += dt; if (chop.t > 0.35) chop = null; }
  dgnTick(dt);
  if (act3) { act3.t += dt; if (act3.t > act3.dur) { act3 = null; liveAt = 0; } }
  idleT = myMv() || me3.sit || act3 || fishing || chop || net ? 0 : idleT + dt;
  for (const p of pops) { p.t += dt; p.y += dt * 0.9; }
  if (pops.length && pops[0].t > 1.6) pops.shift();
}
function plop(k) { const o = OH(); if (!o.sound()) return; try { const a = o.audio(); o.tone(260 + k * 140, a.currentTime, 0.12, 0.05 * k + 0.01, 'sine'); o.tone(520, a.currentTime + 0.05, 0.08, 0.02 * k, 'sine'); } catch (e) { } }
function fanfare() { [0, 2, 4, 7].forEach((n, i) => setTimeout(() => chime(n), i * 110)); }
function rustle() { const o = OH(); if (!o.sound()) return; try { const a = o.audio(); for (let i = 0; i < 6; i++) o.tone(180 + Math.random() * 300, a.currentTime + i * 0.05, 0.08, 0.012, 'triangle'); } catch (e) { } }
function endFish(t) { if (fishing && fishing.f && !fishing.got) fishing.f.flee = fishing.f.flee || 0.01; fishing = null; if (t) say(t); }
function startFish() {
  const d = fwd();
  for (const dist of [5.5, 4, 7.5, 3, 9.5]) {
    const x = me3.x + d[0] * dist, z = me3.z + d[2] * dist;
    if (deep(x, z) || (height(x, z) < -0.3 && !onDeck(x, z))) {
      const near = life.fish.filter(f => !f.flee && Math.hypot(f.x - x, f.z - z) < 7).sort((a, b) => Math.hypot(a.x - x, a.z - z) - Math.hypot(b.x - x, b.z - z))[0];
      fishing = { x, z, t: 0, phase: 'wait', f: near || null, spawnAt: 3 + Math.random() * 5, dip: 0 };
      addRipple(x, z, false); plop(0.3);
      say('🎣 휙~ 찌가 쑥 들어가면 [E]!');
      return true;
    }
  }
  say('물 쪽을 바라보고 [E]를 눌러 낚싯대를 던져요');
  return true;
}
const BANTER = {
  fish: ['손맛 최고!', '오늘 저녁은 이거다!', '물 밖 세상은 처음이지?', '팔딱팔딱 힘이 좋아요'],
  bug: ['살금살금 성공!', '잡았다, 요 녀석!', '도망 못 가지~', '조심조심 잡았어요'],
  fruit: ['툭툭 떨어지는 소리가 좋아요', '달콤한 냄새~', '오늘 간식은 이거!'],
  dig: ['우와, 땅속에 이런 게!', '보물 발견!', '옛날 옛적 이야기가 담겨 있을 것 같아요'],
};
async function lifeCatch(cat, key, extra = {}) {
  const r = await OH().act('walk', { kind: 'catch', cat, key, pl: PL, ...extra });
  if (!r || !r.data) return null;
  const d = r.data;
  if (d.coins && !d.key) { banner = { icon: '💰', title: `코인 주머니! +${d.coins}코인`, sub: '땅속에 누가 숨겨 뒀을까요?', at: performance.now() }; fanfare(); return d; }
  const it = LIFE()[d.key];
  if (it) doAct('hold', 1.8, it.icon);
  const sub = [d.size ? `${d.size}cm` : '', d.n > 1 ? `${d.n}개` : '', BANTER[cat][Math.floor(Math.random() * BANTER[cat].length)]].filter(Boolean).join(' · ');
  const extraT = [d.first ? `📖 도감에 새로 등록! +${d.bonus}코인` : d.record ? '🏅 최고 기록!' : '', d.done ? '🏆 도감 완성!' : '', d.love ? '💗+1 (같이 있어서)' : ''].filter(Boolean).join('  ');
  banner = { icon: it.icon, title: cat === 'fish' ? `${jo(it.name, '을', '를')} 낚았다!` : cat === 'bug' ? `${jo(it.name, '을', '를')} 잡았다!` : cat === 'fruit' ? `${jo(it.name, '이', '가')} 떨어졌어요!` : `${jo(it.name, '을', '를')} 캤어요!`, sub, extra: extraT, at: performance.now(), rare: it.sell >= 200 };
  fanfare(); if (it.sell >= 200) setTimeout(fanfare, 450);
  if (panel) renderPanel();
  return d;
}
const SEED_C = { strawberry: [1, 0.25, 0.3], carrot: [1, 0.55, 0.1], grape: [0.55, 0.3, 0.75], tomato: [0.95, 0.2, 0.15], corn: [1, 0.85, 0.2], pumpkin: [1, 0.6, 0.1], sunflower: [1, 0.85, 0.1], rose: [0.95, 0.25, 0.4] };
const plotPos = i => [8 + (i % 5) * 2.6, 50 + Math.floor(i / 5) * 2.6];
function farmPlots() { const S = OH().S(); if (PL !== 'valley' || !S || !S.plots) return []; const n = C.plotCount ? C.plotCount(S) : 9; return S.plots.slice(0, n).map((p, i) => ({ i, p, x: plotPos(i)[0], z: plotPos(i)[1] })); }
function nearPlot() { let best = null, bd = 1.6; for (const q of farmPlots()) { const d = Math.hypot(q.x - me3.x, q.z - me3.z); if (d < bd) { bd = d; best = q; } } return best; }
function plotHint(q) {
  if (!q.p) { const s = C.SEEDS[OH().seed ? OH().seed() : 'strawberry']; return `🌱 [E] ${s.icon} ${s.name} 심기 (${s.cost}코인) · Q 씨앗 바꾸기`; }
  const st = C.plotStage(q.p), s = C.SEEDS[q.p.seed];
  if (st === 3) return `🧺 [E] ${s.icon} ${s.name} 수확하기`;
  return q.p.wetUntil > OH().now() ? `💧 촉촉하게 자라는 중 ${Math.round(q.p.growth / s.grow * 100)}%` : `🚿 [E] 물 주기 (${s.name} ${Math.round(q.p.growth / s.grow * 100)}%)`;
}
async function plotAct(q) {
  const o = OH();
  if (!q.p) { doAct('dig', 0.9, null, [q.x, q.z]); const r = await o.act('plant', { plot: q.i, seed: o.seed ? o.seed() : 'strawberry' }); if (r) { chime(2); digAnim = 0.5; } return; }
  const st = C.plotStage(q.p);
  if (st === 3) { doAct('plant', 0.7, null, [q.x, q.z]); const r = await o.act('harvest', { plot: q.i }); if (r) { fanfare(); setTimeout(() => doAct('hold', 1.6, C.SEEDS[q.p.seed].icon), 650); banner = { icon: C.SEEDS[q.p.seed].icon, title: `${jo(C.SEEDS[q.p.seed].name, '을', '를')} 수확했어요!`, sub: '창고에 넣었어요 · 요리하거나 팔 수 있어요', at: performance.now() }; } return; }
  if (q.p.wetUntil > o.now()) { say('💧 아직 촉촉해요 · 조금 있다 또 물 줘요'); return; }
  doAct('water', 1.4, null, [q.x, q.z]); const r = await o.act('water', { plot: q.i }); if (r) { plop(0.5); for (let k = 0; k < 3; k++) addRipple(q.x, q.z, false); }
}
function farmDraw(drawMesh, T) {
  const now = OH().now();
  for (const q of farmPlots()) {
    const y = height(q.x, q.z), wet = q.p && q.p.wetUntil > now;
    drawMesh(figs.soil, M.tr(q.x, y + 0.02, q.z), wet ? [0.6, 0.5, 0.45] : [1, 1, 1]);
    if (!q.p) continue;
    const st = C.plotStage(q.p), c = SEED_C[q.p.seed] || [1, 0.4, 0.4], sw = Math.sin(T * 1.5 + q.i) * 0.05;
    for (const [ox, oz] of [[-0.45, -0.45], [0.45, -0.45], [-0.45, 0.45], [0.45, 0.45]]) {
      const m = M.mul(M.mul(M.tr(q.x + ox, y + 0.12, q.z + oz), M.rotZ(sw)), M.sc(1, 1, 1));
      if (st <= 0) drawMesh(figs.sprout, M.mul(m, M.sc(0.6, 0.6, 0.6)));
      else if (st === 1) drawMesh(figs.sprout, m);
      else { drawMesh(figs.leafy, M.mul(m, M.sc(st === 3 ? 1.15 : 0.9, st === 3 ? 1.15 : 0.9, st === 3 ? 1.15 : 0.9))); if (st === 3) drawMesh(figs.fruit, M.mul(m, M.tr(0, 0.55, 0)), c); }
    }
  }
}
function nearNpc() { return life && life.npcs.find(n => Math.hypot(n.x - me3.x, n.z - me3.z) < (n.v.shop ? 3.3 : 2.6)); }
function nearDig() { if (!life) return null; const got = todayList('dig'); return life.digs.find(s => !got.includes(PL + ':' + s.i) && Math.hypot(s.x - me3.x, s.z - me3.z) < 1.8); }
function nearBug() { if (!life) return null; const f = fwd(); return life.bugs.filter(b => !b.flee).map(b => ({ b, d: Math.hypot(b.x - me3.x, b.z - me3.z) })).filter(o => o.d < 2.6 && (o.d < 1.4 || ((o.b.x - me3.x) * f[0] + (o.b.z - me3.z) * f[2]) / o.d > 0.35)).sort((a, b) => a.d - b.d).map(o => o.b)[0] || null; }
function nearTree() { if (!life) return null; let best = null, bd = 1e9; for (const t of treeList) { const d = Math.hypot(t.x - me3.x, t.z - me3.z); if (d < (t.kind === 'palm' ? 1.4 : 0.55 * t.s + 1.4) && d < bd) { bd = d; best = t; } } return best; }
function lifeInteract() {
  if (!life) return false;
  if (panel) { closePanel(); return true; }
  if (dlg) { nextLine(); return true; }
  if (star && !star.wished && me3.pitch > 0.18) { star.wished = true; fanfare(); OH().act('walk', { kind: 'wish', pl: PL }); say('🌠 두 손 모아 소원을 빌었어요…'); return true; }
  if (fishing) {
    const F = fishing;
    if (F.phase === 'bite') {
      const f = F.f, it = f.it, mm = mateNear(), size = Math.round(it.sz[0] + (it.sz[1] - it.sz[0]) * Math.min(1, f.sk * 0.8 + Math.random() * 0.35 + (mm && mm.d < 14 ? 0.15 : 0) + (myTools().rod ? 0.12 : 0)));
      F.got = true; life.fish = life.fish.filter(x => x !== f); fishing = null; shake = 0.25;
      lifeCatch('fish', f.key, { size });
    } else endFish('너무 일찍 당겼어요! 물고기가 놀라서 도망갔어요');
    return true;
  }
  if (boat) {
    const s = shoreNear();
    if (s && !fishing) { boats[PL] = { x: me3.x, z: me3.z, yaw: boat.yaw }; boat = null; me3.x = s[0]; me3.z = s[1]; say('🚣 배에서 내렸어요'); return true; }
    startFish(); return true;
  }
  const bt = dockFor();
  if (Math.hypot(bt.x - me3.x, bt.z - me3.z) < 2.6) { boat = { x: bt.x, z: bt.z, yaw: bt.yaw }; me3.x = bt.x; me3.z = bt.z; me3.sit = null; auto = false; say('🚣 배를 탔어요 · WASD로 노 젓기 · E 낚시 · 물가에서 E 내리기'); chime(3); return true; }
  if (dgnInteract()) return true;
  if (nearDgnGate()) { enterDgn(1); return true; }
  if (PL === 'muse') {
    if (me3.z > 9.3 && Math.abs(me3.x) < 2.2) { exitMuse(); return true; }
    if (Math.hypot(me3.x - 7, me3.z - 8) < 2.4) { openPanel('muse'); return true; }
    const s = museSlotNear();
    if (s) { const mu = wst().museum || {}, bag = wst().bag || {}, it = LIFE()[s.k]; if (!mu[s.k] && bag[s.k] > 0) { doAct('hold', 1.4, it.icon, [s.x, s.z]); OH().act('walk', { kind: 'donate', key: s.k }).then(r => { if (r) fanfare(); }); } else if (mu[s.k]) say(`${it.icon} ${it.name} · ${mu[s.k].by}님이 기증했어요`); else say('❔ 아직 못 찾은 자리예요 · 잡아 오면 여기 전시돼요'); return true; }
  }
  if (nearMineDoor()) { enterCave(); return true; }
  if (nearCaveExit()) { exitCave(); return true; }
  if (nearMail()) { openPanel('mail'); return true; }
  if (nearMuse()) { enterMuse(); return true; }
  if (nearCamp()) { roastSomething(); return true; }
  if (nearShop3()) { openPanel('furn'); return true; }
  const n = nearNpc(); if (n) { talkTo(n); return true; }
  const fp = nearPlot(); if (fp) { plotAct(fp); return true; }
  const pq = pets3.find(q => Math.hypot(q.x - me3.x, q.z - me3.z) < 1.6);
  if (pq) { const P = C.PETS[pq.p.kind] || {}; say(`${P.icon || '🐾'} ${pq.p.name}: ${P.sound || '💕'} 💕`); pq.ph += 3; pq.hop = 1.2; chime(6); doAct('pet', 1.8, null, [pq.x, pq.z]); for (let i = 0; i < 4; i++) pops.push({ x: pq.x + (Math.random() - 0.5) * 0.6, y: 0.9 + groundY(pq.x, pq.z) + i * 0.25, z: pq.z, txt: '💕', t: -i * 0.25 }); return true; }
  const tq = trNear(); if (tq) { trDig(tq); return; }
  const dg = nearDig();
  if (dg) { digAnim = 0.7; shake = 0.2; doAct('dig', 1.1, null, [dg.x, dg.z]); const o = OH(); try { const a = o.audio(); for (let i = 0; i < 3; i++) o.tone(120 + Math.random() * 60, a.currentTime + i * 0.12, 0.1, 0.04, 'triangle'); } catch (e) { } setTimeout(() => lifeCatch('dig', '', { spot: dg.i }), 600); return true; }
  const b = nearBug();
  if (b) {
    net = { t: 0 }; me3.face = Math.atan2(-(b.x - me3.x), -(b.z - me3.z));
    const p = (b.it.w < 8 ? 0.72 : 0.93) + (myTools().net ? 0.12 : 0);
    if (Math.random() < p) { b.gone = true; setTimeout(() => lifeCatch('bug', b.key), 250); }
    else { b.flee = 0.01; say(`놓쳤다! ${b.it.icon} ${jo(b.it.name, '이', '가')} 휙~`); }
    return true;
  }
  const t = nearTree();
  if (t) {
    shake = 0.45; rustle(); doAct('shake', 1.0, null, [t.x, t.z]);
    const ft = life.ftrees.find(f => f.i === treeList.indexOf(t));
    if (ft && !todayList('fruit').includes(PL + ':' + ft.i)) {
      for (const p of ft.pos) life.falling.push({ x: p[0], y: p[1], z: p[2], vy: 0, t: 0, c: LIFE()[ft.key].c });
      ft.shook = OH().today();
      setTimeout(() => lifeCatch('fruit', ft.key, { tree: ft.i }), 700);
    } else say(ft ? '오늘은 열매를 다 땄어요 · 내일 또 열려요' : '사락사락… 이 나무엔 열매가 없어요');
    hiveDrop(t);
    return true;
  }
  return false;
}
// ---- 🪵🪨 채집 · 🔨 만들기 ----
const myTools = () => wst().tools || {};
const myMat = () => wst().mat || {};
function nearRock() { let best = null, bd = 1e9; for (const r of rockList) { const d = Math.hypot(r.x - me3.x, r.z - me3.z); if (d < r.s + 1.5 && d < bd) { bd = d; best = r; } } return best; }
function gatLeft(res, node) { const g = wst().gat; const n = g && g.date === OH().today() ? (g.by[PL + ':' + res[0] + node] || 0) : 0; return C.GATHER.perNode - n; }
let gatherBusy = false;
async function gatherHit() {
  if (indoor || boat || fishing || dlg || gatherBusy) return;
  if (PL === 'dgn') { dgnHit(); return; }
  const rk = nearRock(), t = rk ? null : nearTree();
  if (!rk && !t) { say('🪓 나무나 바위 가까이에서 G를 눌러요'); return; }
  if (t && t.kind === 'palm') { say('🌴 야자수는 베지 않아요 · E로 흔들어 봐요'); return; }
  if (surv.e < 3) { say('😮‍💨 너무 지쳤어요 · 쉬었다가 해요'); return; }
  const res = rk ? 'stone' : 'wood', node = rk ? rk.i : treeList.indexOf(t), tgt = rk || t;
  if (gatLeft(res, node) <= 0) { say(res === 'wood' ? '🌳 이 나무는 오늘 다 베었어요 · 다른 나무를 찾아봐요' : '🪨 이 바위는 오늘 다 캤어요'); return; }
  me3.face = Math.atan2(-(tgt.x - me3.x), -(tgt.z - me3.z));
  chop = { t: 0, res }; shake = 0.25; surv.e = Math.max(0, surv.e - 2); surv.h = Math.max(0, surv.h - 0.4);
  const o = OH(); try { const a = o.audio(); if (o.sound()) { o.tone(res === 'wood' ? 140 : 420, a.currentTime, 0.09, 0.08, 'square'); o.tone(res === 'wood' ? 90 : 900, a.currentTime + 0.04, 0.12, 0.03, 'triangle'); } } catch (e) { }
  gatherBusy = true;
  const r = await o.act('walk', { kind: 'gather', res, node, pl: PL });
  gatherBusy = false;
  if (!r || !r.data) return;
  const M2 = C.MATS, y0 = (tgt.y || groundY(tgt.x, tgt.z)) + (rk ? 1.3 : 2.4);
  Object.entries(r.data.got).forEach(([k, n], i) => pops.push({ x: tgt.x, y: y0 + i * 0.45, z: tgt.z, txt: `+${n} ${M2[k].icon} ${M2[k].name}`, t: -i * 0.15 }));
  if (r.data.got.gold || r.data.got.iron) { fanfare(); }
  if (!r.data.left) say(res === 'wood' ? '🌳 이 나무는 오늘 다 베었어요' : '🪨 이 바위는 오늘 다 캤어요');
  if (panel) renderPanel();
}
function matLine() { const m = myMat(); return Object.keys(C.MATS).filter(k => m[k] > 0).map(k => `${C.MATS[k].icon}${m[k]}`).join(' '); }
function craftPanelBody() {
  const m = myMat(), tl = myTools(), can = need => Object.entries(need).every(([k, n]) => (m[k] || 0) >= n);
  const needTxt = need => Object.entries(need).map(([k, n]) => `<span class="${(m[k] || 0) >= n ? '' : 'lack'}">${C.MATS[k].icon}${m[k] || 0}/${n}</span>`).join(' ');
  const g = wst().gat, used = g && g.date === OH().today() ? g.n : 0;
  const card = (k, r) => { const it = r.item ? C.ITEMS[r.item] : r, have = r.tool && tl[k];
    return `<div class="wp-it craft${can(r.need) && !have ? ' ok' : ''}"><span class="ic">${it.icon}</span><b>${it.name}</b><span class="need">${needTxt(r.need)}</span>${r.desc ? `<span>${r.desc}</span>` : ''}${have ? '<span class="have">✅ 가지고 있어요</span>' : `<button data-craft="${k}"${can(r.need) ? '' : ' disabled'}>만들기</button>`}</div>`; };
  const ks = Object.keys(C.CRAFT);
  return `<h4>내 재료 <span>오늘 ${used}/${C.GATHER.dayCap}번 일했어요</span></h4><div class="wp-mats">${Object.keys(C.MATS).map(k => `<span title="${C.MATS[k].name}">${C.MATS[k].icon} ${C.MATS[k].name} <b>${m[k] || 0}</b></span>`).join('')}</div>`
    + `<p class="wp-tip">🪓 나무 앞에서 G = 나무 베기 (가끔 🍯 수액) · 🪨 바위 앞에서 G = 돌 캐기 (🔩 철광석 · 🟤 찰흙 · 🥇 금)<br>나무·바위 하나에 하루 ${C.GATHER.perNode}번 · ✨ 반짝이 바위는 광석 바위예요</p>`
    + `<h4>🛠️ 도구</h4><div class="wp-grid">${ks.filter(k => C.CRAFT[k].tool).map(k => card(k, C.CRAFT[k])).join('')}</div>`
    + `<h4>🛋️ 가구 <span>만들면 우리집 꾸미기 가방으로</span></h4><div class="wp-grid">${ks.filter(k => C.CRAFT[k].item).map(k => card(k, C.CRAFT[k])).join('')}</div>`;
}
const nearMuse = () => PL === 'valley' && !indoor && Math.hypot(me3.x - MUSE3.x, me3.z - (MUSE3.z + 3.6)) < 2.2;
const nearCamp = () => camp && !indoor && !boat && Math.hypot(me3.x - camp[0], me3.z - camp[2]) < 2.6;
async function roastSomething() {
  const bag = wst().bag || {}, L = LIFE();
  const ks = Object.keys(bag).filter(k => bag[k] > 0 && L[k] && (L[k].cat === 'fish' || L[k].cat === 'fruit')).sort((a, b) => (L[a].cat === 'fish' ? 0 : 1) - (L[b].cat === 'fish' ? 0 : 1) || L[a].sell - L[b].sell);
  if (!ks.length) { say('🔥 구울 게 없어요 · 물고기를 낚거나 열매를 따 와요'); return; }
  if (surv.h > 95) { say('😊 아직 배불러요 · 통나무에 앉아 불멍해요'); return; }
  doAct('roast', 2.2, LIFE()[ks[0]].icon, [camp[0], camp[2]]);
  await new Promise(r => setTimeout(r, 1500));
  const r = await OH().act('walk', { kind: 'roast', key: ks[0] });
  if (r && r.data) { surv.h = Math.min(100, surv.h + r.data.food); surv.e = Math.min(100, surv.e + 25); chime(4); for (let i = 0; i < 3; i++) pops.push({ x: camp[0], y: camp[1] + 1.4 + i * 0.3, z: camp[2], txt: i ? '✨' : `+${r.data.food} 🍖`, t: -i * 0.2 }); }
}
// 🏛️ 전시관
function museBody() {
  const L = LIFE(), mu = wst().museum || {}, bag = wst().bag || {}, keys = Object.keys(L), n = keys.filter(k => mu[k]).length;
  const can = keys.filter(k => !mu[k] && bag[k] > 0);
  return `<p class="wp-tip">🏛️ 우리가 찾은 물고기·곤충·열매·화석을 전시해요 · ${n}/${keys.length}종<br>기증하면 코인 · 10종마다 +200코인 💗+5</p>`
    + (can.length ? `<button class="wp-big" data-donateall="1">🎁 가방 속 새 것 모두 기증 (${can.length}종)</button>` : '')
    + Object.entries(C.LIFE_CAT).map(([cat, name]) => { const ks = keys.filter(k => L[k].cat === cat); return `<h4>${name} <span>${ks.filter(k => mu[k]).length}/${ks.length}</span></h4><div class="wp-grid dex">${ks.map(k => { const it = L[k], m = mu[k];
      return m ? `<div class="wp-it"><span class="ic">${it.icon}</span><b>${it.name}</b><span>${esc(m.by)} 기증</span></div>` : bag[k] > 0 ? `<div class="wp-it craft ok"><span class="ic">${it.icon}</span><b>${it.name}</b><button data-donate="${k}">기증</button></div>` : `<div class="wp-it unk"><span class="ic">❓</span><b>???</b><span>빈 자리</span></div>`; }).join('')}</div>`; }).join('');
}
const nearMineDoor = () => PL === 'mount' && mineDoor && !indoor && Math.hypot(me3.x - mineDoor[0], me3.z - mineDoor[2]) < 2.6;
const nearCaveExit = () => PL === 'cave' && Math.hypot(me3.x, me3.z - 22.5) < 2.6;
function enterCave() { setPlace('cave'); me3.x = 0; me3.z = 20.5; me3.yaw = 0; me3.face = 0; flash(); chime(1); say('⛏️ 옛 광산 동굴 · 반짝이는 바위를 G로 캐요 (🔮 수정은 여기서만)'); }
function exitCave() { setPlace('mount'); if (mineDoor) { me3.x = mineDoor[0]; me3.z = mineDoor[2]; me3.yaw = Math.atan2(mineDoor[0], mineDoor[2]); } flash(); say('☀️ 밖으로 나왔어요'); }
const nearMail = () => PL === 'valley' && !indoor && Math.hypot(me3.x - MAIL3.x, me3.z - MAIL3.z) < 1.7;
const nearShop3 = () => PL === 'valley' && !indoor && Math.hypot(me3.x - SHOP3.x, me3.z - (SHOP3.z + 3.3)) < 2.2;
const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
// 🍳 요리 (집 안)
function cookBody() {
  const S = OH().S() || {}, st = S.storage || {}, dishes = S.dishes || {}, R = C.RECIPES;
  const can = r => Object.entries(r.need).every(([k, n]) => (st[k] || 0) >= n);
  const have = Object.keys(dishes).filter(k => dishes[k] > 0 && R[k]);
  const ks = Object.keys(R).sort((a, b) => (can(R[b]) ? 1 : 0) - (can(R[a]) ? 1 : 0));
  return (have.length ? `<h4>만든 요리 <span>먹으면 배부름·기운이 차요 (F)</span></h4><div class="wp-grid">${have.map(k => `<div class="wp-it"><span class="ic">${R[k].icon}</span><b>${R[k].name}</b><span>×${dishes[k]}</span><button data-eatdish="${k}">먹기</button></div>`).join('')}</div>` : '')
    + `<h4>🍳 요리하기 <span>밭·낚시로 모은 창고 재료</span></h4><div class="wp-grid">${ks.map(k => { const r = R[k], ok = can(r); return `<div class="wp-it craft${ok ? ' ok' : ''}"><span class="ic">${r.icon}</span><b>${r.name}</b><span class="need">${Object.entries(r.need).map(([g, n]) => { const gi = C.goodInfo(g) || { icon: '?', name: g }; return `<span class="${(st[g] || 0) >= n ? '' : 'lack'}" title="${gi.name}">${gi.icon}${st[g] || 0}/${n}</span>`; }).join(' ')}</span><button data-cook="${k}"${ok ? '' : ' disabled'}>만들기</button></div>`; }).join('')}</div><p class="wp-tip">요리는 2D 창고·요리 탭과 같아요 · 둘이 함께 먹으면 💗 (2D 화면)</p>`;
}
// 💌 편지 (우체통)
function mailBody() {
  const S = OH().S() || {}, L = (S.letters || []).slice(-12).reverse(), me = OH().me().name;
  return vmailHtml() + `<h4>✏️ 편지 쓰기</h4><textarea id="wpLetter" maxlength="500" rows="4" placeholder="${esc(me)}의 마음을 적어요…"></textarea><button class="wp-big" data-letter="1">💌 보내기</button>`
    + `<h4>받은 편지·보낸 편지 <span>최근 ${L.length}통</span></h4>` + (L.length ? L.map(l => `<div class="wp-fr"><b style="color:${esc(l.color || '#5a4036')}">${esc(l.from)}</b> <span class="muted">${new Date(l.at).toLocaleDateString('ko-KR')}</span><div>${esc(l.text)}</div></div>`).join('') : '<p class="wp-tip">아직 편지가 없어요</p>');
}
// 🛒 가구점
function furnBody() {
  const S = OH().S() || {}, lv = C.loveLevel ? C.loveLevel(S.love || 0) + 1 : 1, sea = C.season ? C.season(OH().today()) : '', cats = {};
  for (const [k, it] of Object.entries(C.ITEMS)) if (!it.craft || it.yard) (cats[it.cat] = cats[it.cat] || []).push(k);
  const tools = Object.entries(C.TOOLS || {}).map(([k, t]) => `<div class="wp-it"><span class="ic">${t.icon}</span><b>${t.name}</b><span>🪙 ${t.price}</span><button data-buyf="${k}">사기</button></div>`).join('');
  return `<p class="wp-tip">🛒 어서 오세요! 산 가구는 우리집 꾸미기 가방으로 가요 · 🪙 ${S.coins || 0}코인</p>` + Object.entries(cats).map(([cat, ks]) => `<h4>${cat}</h4><div class="wp-grid">${ks.map(k => { const it = C.ITEMS[k], lock = (it.lv && lv < it.lv) ? `🔒Lv${it.lv}` : (it.season && it.season !== sea) ? '❄️겨울만' : '';
    return `<div class="wp-it${lock ? ' unk' : ''}"><span class="ic">${it.icon || `<i style="display:inline-block;width:20px;height:20px;border-radius:5px;background:${it.color || '#ccc'}"></i>`}</span><b>${it.name}</b><span>${lock || `🪙 ${it.price}`}</span>${lock ? '' : `<button data-buyf="${k}">사기</button>`}</div>`; }).join('')}</div>`).join('') + (tools ? `<h4>소모품 (창고로)</h4><div class="wp-grid">${tools}</div>` : '');
}
function lifeHint() {
  if (indoor) return homeHint();
  if (nearHomeDoor()) return '🏠 [E] 우리집에 들어가기';
  if (dlg) return '💬 [E] 다음';
  if (star && !star.wished && me3.pitch > 0.18) return '🌠 별똥별! [E] 소원 빌기';
  if (fishing) return fishing.phase === 'bite' ? '❗❗ 지금! [E] 당기기' : '🎣 찌를 보고 있어요… 쑥 들어가면 [E] · 움직이면 거둬요';
  if (boat) return shoreNear() ? '🚣 [E] 배에서 내리기' : '🚣 WASD 노 젓기 · [E] 배에서 낚시';
  if (life && Math.hypot(dockFor().x - me3.x, dockFor().z - me3.z) < 2.6) return '🚣 [E] 배 타기';
  if (PL === 'dgn' && dgnInfo) return dgnHint();
  if (nearDgnGate()) return '🗝️ [E] 고대 유적으로 내려가기 · 상자·열쇠·젤리 (5층까지)';
  if (PL === 'muse') { if (me3.z > 9.3 && Math.abs(me3.x) < 2.2) return '🚪 [E] 밖으로 나가기'; if (Math.hypot(me3.x - 7, me3.z - 8) < 2.4) return '🏛️ [E] 전시 목록 보기'; const s = museSlotNear(); if (s) { const mu = wst().museum || {}, it = LIFE()[s.k]; return mu[s.k] ? `${it.icon} ${it.name} · ${mu[s.k].by} 기증` : (wst().bag || {})[s.k] > 0 ? `🎁 [E] ${it.icon} ${it.name} 기증하기` : `🫙 빈 자리 · ${C.LIFE_CAT[s.cat]}`; } return `🏛️ 전시 ${Object.keys(wst().museum || {}).length}/${Object.keys(LIFE()).length}종 · 빈 유리 덮개 앞에서 E`; }
  if (nearMineDoor()) return '⛏️ [E] 옛 광산 동굴로 들어가기 · 광석이 가득해요';
  if (nearCaveExit()) return '☀️ [E] 동굴 밖으로 나가기';
  if (PL === 'cave' && !rockList.length) return '';
  if (nearXmas()) return xmasHint();
  { const ch = critterHint(); if (ch) return ch; }
  if (nearMail()) return '📮 [E] 우체통 · 편지 읽고 쓰기';
  if (nearMuse()) return '🏛️ [E] 작은 전시관 들어가기 · 구경하고 기증해요';
  if (nearCamp()) return '🔥 [E] 모닥불에 구워 먹기 · 통나무에 앉아 쉬면 기운이 빨리 차요';
  if (nearShop3()) return '🛒 [E] 동네 가구점 들어가기';
  const n = nearNpc(); if (n) return `💬 [E] ${n.v.name}에게 말 걸기${n.v.shop ? ' (팔기)' : ''}`;
  const fp = nearPlot(); if (fp) return plotHint(fp);
  if (trNear()) return trHint();
  if (nearDig()) return '🦴 [E] 땅 파기';
  const b = nearBug(); if (b) return `${b.it.icon} [E] ${b.it.name} 잡기`;
  const rk = nearRock(); if (rk) { const n = gatLeft('stone', rk.i); return n > 0 ? `🪨 [G] 돌 캐기 (오늘 ${n}번 더)${rk.ore ? ' · ✨ 광석이 보여요' : ''}` : '🪨 이 바위는 오늘 다 캤어요'; }
  const t = nearTree(); if (t) { const n = gatLeft('wood', treeList.indexOf(t)); return `🌳 [E] 흔들기 · ${n > 0 ? `[G] 나무 베기 (${n}번 더)` : '오늘은 다 베었어요'}`; }
  const pq = pets3.find(q => Math.hypot(q.x - me3.x, q.z - me3.z) < 1.6); if (pq) return `🐾 [E] ${pq.p.name} 쓰다듬기`;
  if (PL === 'valley' && yardSeats.some(b => Math.hypot(b.x - me3.x, b.z - me3.z) < 1.5)) return '🪑 [E] 앉기';
  { const th = trHint(); if (th) return th; }
  if (bike) return '🚲 씽씽~ K로 내려요';
  if (PL === 'valley' && C.inYard(me3.x, me3.z)) return '🏡 [Y] 마당 꾸미기 · 가구·마당 물건 놓기';
  return '';
}
// ---- 대화 ----
function talkTo(n) {
  const v = n.v, o = OH(), m = mateNear();
  const mateName = m ? m.name : (o.others().find(p => p.name !== o.me().name) || {}).name || '짝꿍';
  const fr = (wst().friend || {})[v.id] || 0;
  const lines = [];
  lines.push(tod() === 'night' ? `${o.me().name}! 이 밤에 산책이라니, 낭만적이다~` : fr > 20 ? `${o.me().name}! 기다리고 있었어 💕` : `안녕, ${o.me().name}!`);
  lines.push(v.lines[Math.floor(Math.random() * v.lines.length)].replace('{mate}', mateName));
  dlg = { n, lines, i: 0, at: performance.now() };
  if (!v.merchant) o.act('walk', { kind: 'talk', npc: v.id, pl: PL }).then(r => { if (r && r.data && !r.data.again && dlg && dlg.n === n) { dlg.fr = r.data.friend; if (r.data.gift) dlg.lines.push(`이거 선물이야! ${r.data.gift} 🎁 (우리집 가방에 넣어 뒀어)`); } });
  if (!v.merchant && !v.shop) delivTalk(n, lines);
  if (v.merchant) { lines.push('오늘의 물건을 보여 드릴게요~ 🛍️'); dlg.merchant = true; return; }
  if (v.shop) { lines.push('뭐 팔러 왔어? 가방을 열어 볼게!'); dlg.shop = true; return; }
  const want = C.lifeRequest && C.lifeRequest(v.id, o.today());
  if (!want) return;
  const it = LIFE()[want];
  if (todayList('req').includes(v.id)) { lines.push('오늘 부탁 들어줘서 정말 고마웠어! 💕'); return; }
  const bag = wst().bag || {};
  if (bag[want] > 0) { lines.push(`어! ${it.icon} ${it.name} 가져왔구나? 나 주는 거야?`); dlg.give = want; }
  else lines.push(`있잖아… 오늘은 ${it.icon} ${jo(it.name, '이', '가')} 갖고 싶어. 구하면 가져다줄래?`);
}
function nextLine() {
  const d = dlg; if (performance.now() - d.at < 250) return;
  d.at = performance.now();
  if (d.i < d.lines.length - 1) { d.i++; chime(d.i + 2); return; }
  if (d.give) {
    const want = d.give; d.give = null;
    OH().act('walk', { kind: 'give', npc: d.n.v.id, pl: PL }).then(r => {
      if (!r || !r.data) return;
      d.lines.push(`고마워!! 답례로 ${r.data.coins}코인 줄게 💗 (친해짐 ${r.data.friend})`); if (r.data.gift) d.lines.push(`그리고 이건 선물! ${r.data.gift} 🎁`);
      d.i++; d.at = performance.now(); fanfare();
    });
    return;
  }
  const shop = d.shop, mer = d.merchant; dlg = null;
  if (mer) openPanel('merchant');
  else if (shop) openPanel('shop');
}
// ---- 가방 · 도감 · 팔기 (화면 오른쪽 창) ----
// ---------- 🏠 집 안 (3D로 들어가서 꾸미기) ----------
// 2D 집 칸(x 2~10, y 2~8)을 1.6m 칸으로: X = (x-6)*1.6, Z = (y-5)*1.6. 문은 앞벽(+Z) 가운데.
let roomLights = [];
let indoor = false, room = null, roomKey = '', indoorCol = [], P_BB = null, bbTex = null, bbCanvas = null, bbMap = {}, bbBuf = null;
const CELL = 1.6, cellX = gx => (gx - 6) * CELL, cellZ = gy => (gy - 5) * CELL;
const room3 = () => C.room3(OH().S() || {});
const roomB = () => { const r = room3(); return { X0: cellX(r.x0) - 0.9, X1: cellX(r.x1) + 0.9, Z0: cellZ(r.y0) - 0.9, Z1: 5.7 }; };
const wallZ = () => roomB().Z0 + 0.2;
const VS_BB = `attribute vec3 aP; attribute vec2 aT; uniform mat4 uPV; varying vec2 vT; void main(){ vT = aT; gl_Position = uPV * vec4(aP, 1.0); }`;
const FS_BB = `precision highp float; varying vec2 vT; uniform sampler2D uTex; uniform vec3 uTint; void main(){ vec4 c = texture2D(uTex, vT); if (c.a < 0.35) discard; gl_FragColor = vec4(c.rgb * uTint, 1.0); }`;
function bbCell(e) {
  if (bbMap[e] != null) return bbMap[e];
  if (!bbCanvas) { bbCanvas = document.createElement('canvas'); bbCanvas.width = bbCanvas.height = 1024; }
  const i = Object.keys(bbMap).length % 256, c = bbCanvas.getContext('2d'), x = (i % 16) * 64, y = Math.floor(i / 16) * 64;
  c.clearRect(x, y, 64, 64); c.textAlign = 'center'; c.textBaseline = 'middle'; c.font = "54px 'Segoe UI Emoji','Apple Color Emoji',sans-serif"; c.fillText(e, x + 32, y + 35);
  bbMap[e] = i; bbTex = null;
  return i;
}
function homeItems() { const S = OH().S(); return ((S && S.items) || []).filter(o => C.ITEMS[o.kind] && (C.isInside(o.x, o.y) || (C.ITEMS[o.kind].layer === 'wall' && o.y === C.HOUSE.y0))).concat(((S && S.room3 && S.room3.items) || []).filter(o => C.ITEMS[o.kind]).map(o => ({ ...o, r3: 1 }))); }
function buildRoom() {
  const S = OH().S() || {}, its = homeItems();
  const r = room3(), B = roomB();
  const key = (S.wall || 0) + ':' + (S.floor || 0) + ':' + r.x0 + r.y0 + ':' + its.map(o => o.id + o.kind + o.x + o.y).join();
  if (key === roomKey && room) return;
  roomKey = key;
  const g = new Geo(), wc = hex(C.WALL_COLORS[S.wall || 0]), fc = hex(C.FLOOR_COLORS[S.floor || 0]), wood = [0.55, 0.38, 0.26];
  // 바닥 (넓힌 칸은 나뭇결이 조금 다른 색)
  for (let gx = r.x0; gx <= r.x1; gx++) for (let gy = r.y0; gy <= 8; gy++) g.box(cellX(gx), -0.05, cellZ(gy), CELL, 0.1, CELL, fc.map(v => v * ((gx + gy) % 2 ? 1 : 0.94) * (C.isInside(gx, gy) ? 1 : 0.97)));
  g.box(cellX(6), -0.05, cellZ(9), CELL, 0.1, CELL, fc.map(v => v * 0.85));   // 문 앞 발판
  const RW = B.X1 - B.X0, RD = B.Z1 - B.Z0, MX = (B.X0 + B.X1) / 2, MZ = (B.Z0 + B.Z1) / 2;
  g.box(MX, 1.7, B.Z0 - 0.1, RW + 0.4, 3.4, 0.2, wc);
  for (const s of [-1, 1]) {
    const sx = s < 0 ? B.X0 - 0.1 : B.X1 + 0.1, fw = (s < 0 ? -0.8 - B.X0 : B.X1 - 0.8);
    g.box(sx, 1.7, MZ, 0.2, 3.4, RD + 0.2, wc);
    g.box(s < 0 ? (B.X0 - 0.8) / 2 : (B.X1 + 0.8) / 2, 1.7, 5.7, fw, 3.4, 0.2, wc);
    for (let z = B.Z0 + 2.2; z < B.Z1 - 1; z += 3.6) g.box(sx - s * 0.12, 1.9, z, 0.06, 1.1, 1.3, [1, 0.94, 0.78], 0, 0, 1);   // 창문
    for (let x = s < 0 ? -3 : 3; s < 0 ? x > B.X0 + 1 : x < B.X1 - 1; x += s * 5) g.box(x, 1.9, 5.58, 1.3, 1.1, 0.06, [1, 0.94, 0.78], 0, 0, 1);
  }
  g.box(MX, 3.45, MZ, RW + 0.4, 0.1, RD + 0.2, [1, 0.97, 0.92]);
  roomLights = [];
  for (let x = B.X0 + 3; x < B.X1 - 1; x += 6) for (let z = B.Z0 + 2.8; z < B.Z1 - 1; z += 5.5) { roomLights.push([x, 3.0, z, 0.35]); g.box(x, 3.3, z, 0.5, 0.15, 0.5, [1, 0.95, 0.7], 0, 0, 1); g.box(x, 3.4, z, 0.06, 0.1, 0.06, [0.4, 0.35, 0.3]); }
  g.box(0, 3.0, 5.7, 1.6, 0.8, 0.2, wc); g.box(0, 2.62, 5.62, 1.8, 0.12, 0.3, wood); for (const s of [-0.86, 0.86]) g.box(s, 1.3, 5.62, 0.12, 2.6, 0.3, wood);
  for (const [x, z, sx, sz] of [[MX, B.Z0 + 0.02, RW, 0.06], [B.X1 - 0.02, MZ, 0.06, RD], [B.X0 + 0.02, MZ, 0.06, RD], [MX, 5.58, RW, 0.06]]) { g.box(x, 0.12, z, sx, 0.24, sz, wood); g.box(x, 3.36, z, sx, 0.1, sz, wood); }
  if (r.y0 < 2) for (let x = B.X0 + 0.4; x < B.X1; x += (B.X1 - B.X0 - 0.8) / Math.max(1, Math.round((B.X1 - B.X0) / 6))) g.box(x, 1.7, cellZ(1.5), 0.3, 3.4, 0.3, wood);   // 넓힌 곳 기둥
  for (const o of its) { const it = C.ITEMS[o.kind]; if (it.layer === 'rug') g.box(cellX(o.x), 0.02, cellZ(o.y), CELL * 0.96, 0.02, CELL * 0.96, hex(it.color)); }
  room = upload(g);
  indoorCol = its.filter(o => C.ITEMS[o.kind].layer !== 'rug' && C.ITEMS[o.kind].layer !== 'wall').map(o => [cellX(o.x), cellZ(o.y), 0.5]);
}
function enterHome() {
  indoor = true; me3.x = 0; me3.z = 4.6; me3.yaw = 0; me3.face = 0; me3.pitch = -0.25; me3.sit = null; auto = false; fishing = null; dlg = null;
  roomKey = ''; buildRoom(); flash(); chime(4);
  say('🏠 집에 들어왔어요 · B 꾸미기 · 문 앞에서 E 나가기');
}
function exitHome() { indoor = false; closePanel(); me3.x = 0; me3.z = 54.4; me3.yaw = 0; me3.face = 0; flash(); say('🌳 밖으로 나왔어요'); }
function flash() { const f = document.getElementById('walkFlash'); if (f) { f.classList.add('on'); setTimeout(() => f.classList.remove('on'), 60); } }
function decoCell() {
  const r = room3(), a = cam3 ? me3.face : me3.yaw, gx = Math.max(r.x0, Math.min(r.x1, Math.round((me3.x - Math.sin(a) * 1.5) / CELL) + 6)), gy = Math.max(r.y0, Math.min(8, Math.round((me3.z - Math.cos(a) * 1.5) / CELL) + 5));
  return { gx, gy, items: homeItems().filter(o => o.x === gx && (o.y === gy || (gy === r.y0 && C.ITEMS[o.kind].layer === 'wall'))) };
}
function nearHomeDoor() { return PL === 'valley' && !indoor && !boat && Math.hypot(me3.x, me3.z - 55.6) < 1.9; }
function homeInteract() {
  if (me3.z > 4.3 && Math.abs(me3.x) < 1.3) { exitHome(); return true; }
  openPanel('deco'); return true;
}
function homeHint() { return me3.z > 4.3 && Math.abs(me3.x) < 1.3 ? '🚪 [E] 밖으로 나가기' : '🛋️ [E] 또는 B 꾸미기 · 앞 칸에 물건을 놓거나 치워요'; }
function homeDraw(drawMesh, PV, T) {
  buildRoom();
  const lt = mood === 'night' ? [2.1, 1.85, 1.45] : mood === 'sunset' ? [1.4, 1.25, 1.1] : [1.1, 1.08, 1.04];
  drawMesh(room, M.tr(0, 0, 0), lt);
  if (panel && panel.tab === 'deco') { const d = decoCell(), ck = d.gx + ',' + d.gy + roomKey; if (ck !== homeDraw.ck) { homeDraw.ck = ck; renderPanel(); } drawMesh(figs.soil, M.mul(M.tr(cellX(d.gx), 0.01, cellZ(d.gy)), M.sc(0.72, 0.2, 0.72)), [2.2, 1.9, 0.8]); }
  // 가구: 그림(이모지) 판
  if (!P_BB) { try { P_BB = compile(VS_BB, FS_BB); bbBuf = gl.createBuffer(); } catch (e) { console.error(e); return; } }
  const v = [], cy = Math.cos(me3.yaw), sy = Math.sin(me3.yaw);
  const quad = (e, x, y, z, s, rx, rz) => { const i = bbCell(e), u0 = (i % 16) / 16, v0 = Math.floor(i / 16) / 16, u1 = u0 + 1 / 16, v1 = v0 + 1 / 16, h = s / 2;
    const A = [x - rx * h, y - h, z - rz * h], B = [x + rx * h, y - h, z + rz * h], Cc = [x + rx * h, y + h, z + rz * h], D = [x - rx * h, y + h, z - rz * h];
    v.push(...A, u0, v1, ...B, u1, v1, ...Cc, u1, v0, ...A, u0, v1, ...Cc, u1, v0, ...D, u0, v0); };
  const flt = lt.map(v => Math.min(1.05, 0.45 + v * 0.35));
  for (const o of homeItems()) {
    const it = C.ITEMS[o.kind]; if (!it || it.layer === 'rug') continue;
    if (it.layer === 'wall') drawFurn(drawMesh, o.kind, cellX(o.x), 2.1, wallZ(), 0, flt);
    else drawFurn(drawMesh, o.kind, cellX(o.x), 0, cellZ(o.y), (o.r || 0) * Math.PI / 2, flt);
  }
  if (!v.length) return;
  if (!bbTex) { bbTex = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, bbTex); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, bbCanvas); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE); }
  gl.useProgram(P_BB.p); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, bbTex);
  gl.uniformMatrix4fv(P_BB.u.uPV, false, PV); gl.uniform1i(P_BB.u.uTex, 0); gl.uniform3fv(P_BB.u.uTint, [1, 1, 1]);
  gl.bindBuffer(gl.ARRAY_BUFFER, bbBuf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(v), gl.DYNAMIC_DRAW);
  gl.enableVertexAttribArray(P_BB.a.aP); gl.vertexAttribPointer(P_BB.a.aP, 3, gl.FLOAT, false, 20, 0);
  gl.enableVertexAttribArray(P_BB.a.aT); gl.vertexAttribPointer(P_BB.a.aT, 2, gl.FLOAT, false, 20, 12);
  gl.drawArrays(gl.TRIANGLES, 0, v.length / 5);
  gl.disableVertexAttribArray(P_BB.a.aP); gl.disableVertexAttribArray(P_BB.a.aT);
  gl.useProgram(P_LIT.p);
}
function expandBody() {
  const S = OH().S() || {}, lv = (S.room3 && S.room3.lv) || 0, nx = C.ROOM3[lv + 1], m = myMat();
  if (!nx) return `<h4>🏡 집 넓히기</h4><p class="wp-tip">가장 큰 집이에요! '${C.ROOM3[lv].name}'</p>`;
  const ok = (S.coins || 0) >= nx.coins && Object.entries(nx.need).every(([k, n]) => (m[k] || 0) >= n);
  return `<h4>🏡 집 넓히기 <span>지금: ${C.ROOM3[lv].name}</span></h4><div class="wp-it craft${ok ? ' ok' : ''}" style="flex-direction:column"><b>다음: ${nx.name}</b><span class="need"><span class="${(S.coins || 0) >= nx.coins ? '' : 'lack'}">🪙${nx.coins}</span> ${Object.entries(nx.need).map(([k, n]) => `<span class="${(m[k] || 0) >= n ? '' : 'lack'}">${C.MATS[k].icon}${m[k] || 0}/${n}</span>`).join(' ')}</span><button data-expand="1"${ok ? '' : ' disabled'}>넓히기</button></div><p class="wp-tip">재료는 밖에서 G로 나무·돌을 캐서 모아요 · 넓힌 칸은 3D 집에서만 보여요</p>`;
}
function decoPanelBody() {
  const S = OH().S() || {}, d = decoCell(), inv = S.inventory || {};
  const here = d.items.map(o => `<div class="wp-it"><span class="ic">${C.ITEMS[o.kind].icon || `<i style="display:inline-block;width:20px;height:20px;border-radius:5px;background:${C.ITEMS[o.kind].color || '#ccc'}"></i>`}</span><b>${C.ITEMS[o.kind].name}</b><button data-pick="${o.id}">치우기</button></div>`).join('');
  const own = Object.keys(inv).filter(k => inv[k] > 0 && C.ITEMS[k] && C.ITEMS[k].layer);
  return `<p class="wp-tip">🛋️ 앞에 노란 칸(${d.gx}, ${d.gy})에 놓아요 · 걸어 다니며 칸을 골라요 · 벽장식은 뒷벽에 걸려요</p>`
    + (here ? `<h4>앞 칸에 있는 것</h4><div class="wp-grid">${here}</div>` : '')
    + `<h4>가방 속 가구 <span>${own.length}가지</span></h4>` + (own.length ? `<div class="wp-grid">${own.map(k => `<div class="wp-it"><span class="ic">${C.ITEMS[k].icon || `<i style="display:inline-block;width:20px;height:20px;border-radius:5px;background:${C.ITEMS[k].color || '#ccc'}"></i>`}</span><b>${C.ITEMS[k].name}</b><span>×${inv[k]}</span><button data-place="${k}">놓기</button></div>`).join('')}</div>` : '<p class="wp-tip">가구가 없어요 · 오른쪽 🛒 상점 탭이나 떠돌이 상인에게서 사요</p>')
    + expandBody()
    + `<h4>벽지</h4><div class="wp-sw">${C.WALL_COLORS.map((c, i) => `<button data-paint="wall:${i}" style="background:${c}" class="${(S.wall || 0) === i ? 'on' : ''}"></button>`).join('')}</div>`
    + `<h4>바닥</h4><div class="wp-sw">${C.FLOOR_COLORS.map((c, i) => `<button data-paint="floor:${i}" style="background:${c}" class="${(S.floor || 0) === i ? 'on' : ''}"></button>`).join('')}</div>`;
}
async function decoClick(t) {
  const o = OH();
  if (t.dataset.place) {
    const d = decoCell(), k = t.dataset.place, it = C.ITEMS[k], wall = it.layer === 'wall';
    const r = (wall ? d.gx >= 2 && d.gx <= 10 : C.isInside(d.gx, d.gy)) ? await o.act('place', { kind: k, x: d.gx, y: wall ? C.HOUSE.y0 : d.gy }) : await o.act('walk', { kind: 'place3', item: k, x: d.gx, y: wall ? -99 : d.gy });
    if (r) chime(3); return true;
  }
  if (t.dataset.pick) { const id = +t.dataset.pick, r3 = homeItems().find(o => o.id === id && o.r3); const r = r3 ? await o.act('walk', { kind: 'pick3', id }) : await o.act('pickup', { id }); if (r) chime(1); return true; }
  if (t.dataset.expand) { const r = await o.act('walk', { kind: 'expand' }); if (r) { fanfare(); roomKey = ''; banner = { icon: '🏡', title: '집이 넓어졌어요!', sub: room3().name, at: performance.now() }; } return true; }
  if (t.dataset.paint) { const [w, i] = t.dataset.paint.split(':'); const r = await o.act('paint', { what: w, idx: +i }); if (r) chime(5); return true; }
  return false;
}
function openPanel(tab) {
  if (document.pointerLockElement === cv) document.exitPointerLock();
  panel = { tab: tab || 'bag', shop: tab === 'shop', merchant: tab === 'merchant', deco: tab === 'deco', mail: tab === 'mail', furn: tab === 'furn', muse: tab === 'muse', yard: tab === 'yard' };
  renderPanel();
}
function closePanel() { panel = null; const el = document.getElementById('walkPanel'); if (el) el.classList.add('hide'); }
function renderPanel() {
  const el = document.getElementById('walkPanel'); if (!el || !panel) return;
  el.classList.remove('hide');
  const L = LIFE(), w = wst(), bag = w.bag || {}, dex = w.dex || {}, fr = w.friend || {};
  const tabs = (indoor ? [['deco', '🛋️ 꾸미기'], ['cook', '🍳 요리']] : []).concat(panel.mail ? [['mail', '💌 편지']] : []).concat(panel.furn ? [['furn', '🛒 가구점']] : []).concat(panel.muse ? [['muse', '🏛️ 전시관']] : []).concat(panel.yard ? [['yard', '🏡 마당']] : []).concat([['travel', '🧳 여행'], ['bag', '🎒 가방'], ['craft', '🔨 만들기'], ['look', '👗 옷장'], ['dex', '📖 도감'], ['friends', '🐾 주민']]).concat(panel.merchant ? [['merchant', '🛍️ 방울']] : panel.shop ? [['shop', '🪙 팔기']] : []);
  let body = '';
  const items = Object.keys(L).filter(k => bag[k] > 0);
  if (panel.tab === 'bag' || panel.tab === 'shop') {
    const total = items.reduce((a, k) => a + L[k].sell * bag[k], 0);
    body = items.length ? `<div class="wp-grid">${items.map(k => `<div class="wp-it" title="${L[k].name}"><span class="ic">${L[k].icon}</span><b>${L[k].name}</b><span>×${bag[k]} · 🪙${L[k].sell}</span>${panel.tab === 'shop' ? `<button data-sell="${k}">1개</button><button data-sellall="${k}">모두</button>` : ''}</div>`).join('')}</div>`
      + (panel.tab === 'shop' ? `<button class="wp-big" data-sellevery="1">🪙 전부 팔기 (+${total}코인)</button>` : `<p class="wp-tip">팔려면 상점 주인(🐿️ 도토리 · 🐦 갈매)에게 말을 걸어요 · 전부 팔면 +${total}코인</p>`)
      : `<p class="wp-tip">가방이 비었어요.<br>🎣 물가에서 낚시 · 🦋 살금살금 곤충 잡기 · 🌳 나무 흔들기 · ✕ 자리 파기</p>`;
    const mk = Object.keys(C.MATS).filter(k => myMat()[k] > 0);
    if (mk.length) body += `<h4>🪵 재료 <span>C 키로 만들기</span></h4><div class="wp-grid">${mk.map(k => `<div class="wp-it"><span class="ic">${C.MATS[k].icon}</span><b>${C.MATS[k].name}</b><span>×${myMat()[k]} · 🪙${C.MATS[k].sell}</span>${panel.tab === 'shop' ? `<button data-sellmat="${k}">1개</button><button data-sellmatall="${k}">모두</button>` : ''}</div>`).join('')}</div>`;
  } else if (panel.tab === 'deco') {
    body = decoPanelBody();
  } else if (panel.tab === 'craft') {
    body = craftPanelBody();
  } else if (panel.tab === 'yard') {
    body = yardBody();
  } else if (panel.tab === 'muse') {
    body = museBody();
  } else if (panel.tab === 'look') {
    body = lookBody();
  } else if (panel.tab === 'cook') {
    body = cookBody();
  } else if (panel.tab === 'mail') {
    body = mailBody();
  } else if (panel.tab === 'furn') {
    body = furnBody();
  } else if (panel.tab === 'merchant') {
    const mt = C.merchantToday(OH().today());
    body = `<p class="wp-tip">🛍️ 떠돌이 상인 방울의 오늘 물건 · 내일은 다른 곳에 나타나요</p><div class="wp-grid">${mt.items.map(x => { const it = C.ITEMS[x.k]; return `<div class="wp-it"><span class="ic">${it.icon}</span><b>${it.name}</b><span>🪙 ${x.price}</span><button data-buy="${x.k}">사기</button></div>`; }).join('')}</div><p class="wp-tip">산 가구는 우리집 꾸미기 탭에 들어가요</p>`;
  } else if (panel.tab === 'travel') {
    const o = OH(), where = {};
    for (const p of o.others()) if (p.name !== o.me().name && p.walk && o.now() - p.walk.at < 8000) (where[p.walk.pl || 'valley'] = where[p.walk.pl || 'valley'] || []).push(p.name);
    const DESC = { valley: '호수 · 벚꽃 언덕 · 소나무 숲 · 우리집', beach: '파도 · 등대 · 잔교 낚시 · 바닷가 마을', field: '풍차 · 해바라기 밭 · 연못 · 빨간 헛간', snow: '늘 눈 오는 마을 · 오두막 · 얼음 호수 · 연어', mount: '단풍 숲 · 광석 바위 · 옛 광산 · 온천 · 계곡 다리' };
    body = PLACE_KEYS.map(k => `<button class="wp-place${k === PL ? ' on' : ''}" data-go="${k}"><b>${PLACES[k].name}</b><span>${DESC[k]}</span>${where[k] ? `<em>👫 ${where[k].join(', ')}님이 여기 있어요</em>` : ''}${k === PL ? '<em class="here">📍 지금 여기</em>' : ''}</button>`).join('') + `<p class="wp-tip">🛍️ 오늘 떠돌이 상인 방울은 <b>${PLACES[C.merchantToday(OH().today()).pl].name}</b>에 있어요<br>M 키로 열고 닫아요 · 같은 곳에 있어야 서로 보이고 손잡을 수 있어요</p>`;
  } else if (panel.tab === 'dex') {
    const keys = Object.keys(L), got = keys.filter(k => dex[k]).length;
    body = `<p class="wp-tip">📖 ${got}/${keys.length}종 · 처음 잡으면 보너스 코인, 한 종류를 다 모으면 +300코인 💗+10</p>` + Object.entries(C.LIFE_CAT).map(([cat, name]) => {
      const ks = keys.filter(k => L[k].cat === cat);
      return `<h4>${name} <span>${ks.filter(k => dex[k]).length}/${ks.length}</span></h4><div class="wp-grid dex">${ks.map(k => { const it = L[k], d = dex[k]; const where = (it.pl || []).map(p => ({ valley: '골짜기', beach: '바닷가', field: '들판', snow: '눈마을', mount: '산골' })[p]).filter(Boolean).join('·'); const when = it.when === 'night' ? '밤' : it.when === 'day' ? '낮' : ''; return d ? `<div class="wp-it"><span class="ic">${it.icon}</span><b>${it.name}</b><span>${d.n}번${d.best ? ` · 최고 ${d.best}cm` : ''}</span></div>` : `<div class="wp-it unk"><span class="ic">❓</span><b>???</b><span>${[where, when].filter(Boolean).join(' ') || '어딘가에'}</span></div>`; }).join('')}</div>`;
    }).join('');
  } else {
    const req = todayList('req');
    body = (C.VILLAGERS || []).map(v => { const f = fr[v.id] || 0, want = C.lifeRequest(v.id, OH().today()), it = want && L[want]; const lv = Math.floor(f / (C.FRIEND_STEP || 10)); return `<div class="wp-fr"><b>${v.name}</b> <span class="muted">${v.hi} · ${({ valley: '🌳 골짜기', beach: '🌊 바닷가', field: '🌻 들판', snow: '❄️ 눈마을', mount: '⛰️ 산골' })[v.pl] || ''}</span><div>💗 친해짐 ${f} <span class="hearts">${'♥'.repeat(Math.min(10, lv))}</span></div>${it ? `<div class="req">${req.includes(v.id) ? '✅ 오늘 부탁 들어줌' : `📦 오늘 부탁: ${it.icon} ${it.name} (가져다주면 코인 + 친해짐)`}</div>` : '<div class="req">🪙 가방 속 물건을 사 줘요</div>'}</div>`; }).join('') + `<p class="wp-tip">하루 한 번 말 걸면 친해짐 +1 · 부탁 들어주면 +3 · ${C.FRIEND_STEP || 10}마다 선물을 줘요</p>`;
  }
  el.innerHTML = `<div class="wp-head">${tabs.map(([k, n]) => `<button class="${panel.tab === k ? 'on' : ''}" data-tab="${k}">${n}</button>`).join('')}<button class="x" data-close="1">✕</button></div><div class="wp-body">${body}</div><div class="wp-foot">I 키로 열고 닫아요 · 🪙 ${(OH().S() || {}).coins || 0}코인</div>`;
  el.onclick = async e => {
    const t = e.target.closest('button'); if (!t) return;
    if (t.dataset.close) return closePanel();
    if (t.dataset.tab) { panel.tab = t.dataset.tab; return renderPanel(); }
    if (t.dataset.go) { closePanel(); if (t.dataset.go !== PL) { setPlace(t.dataset.go); const f = document.getElementById('walkFlash'); if (f) { f.classList.add('on'); setTimeout(() => f.classList.remove('on'), 60); } } return; }
    if (await decoClick(t)) { setTimeout(renderPanel, 200); return; }
    let r = null;
    if (t.dataset.sell) r = await OH().act('walk', { kind: 'sell', key: t.dataset.sell });
    if (t.dataset.sellall) r = await OH().act('walk', { kind: 'sell', key: t.dataset.sellall, many: 1 });
    if (t.dataset.sellevery) r = await OH().act('walk', { kind: 'sell', all: 1 });
    if (t.dataset.buy) r = await OH().act('walk', { kind: 'buy', item: t.dataset.buy });
    if (t.dataset.look) { const [i, v] = t.dataset.look.split(':').map(Number); setLook(i, v); chime(i + v); if (!cam3) { cam3 = true; localStorage.setItem('ourhome.cam3', '1'); } return renderPanel(); }
    if (t.dataset.yplace) { const [x, z] = yardCursor(); r = await OH().act('walk', { kind: 'yard', item: t.dataset.yplace, x, z, r: yardRot }); if (r) doAct('plant', 0.7, null, [x, z]); }
    if (t.dataset.ypick) r = await OH().act('walk', { kind: 'yardpick', id: +t.dataset.ypick });
    if (t.dataset.yturn) r = await OH().act('walk', { kind: 'yardturn', id: +t.dataset.yturn });
    if (t.dataset.vget) { r = await OH().act('walk', { kind: 'vmailget', id: +t.dataset.vget }); if (r) { fanfare(); doAct('hold', 1.6, '🎁'); } }
    if (t.dataset.vrep) r = await OH().act('walk', { kind: 'vreply', id: +t.dataset.vrep });
    if (t.dataset.donate) { r = await OH().act('walk', { kind: 'donate', key: t.dataset.donate }); if (r) fanfare(); }
    if (t.dataset.donateall) { const mu = wst().museum || {}, bag = wst().bag || {}; for (const k of Object.keys(LIFE()).filter(k => !mu[k] && bag[k] > 0)) r = await OH().act('walk', { kind: 'donate', key: k }); if (r) fanfare(); }
    if (t.dataset.cook) r = await OH().act('cook', { recipe: t.dataset.cook });
    if (t.dataset.eatdish) { r = await OH().act('walk', { kind: 'eatdish', key: t.dataset.eatdish }); if (r && r.data) { surv.h = Math.min(100, surv.h + r.data.food); surv.e = Math.min(100, surv.e + 20); } }
    if (t.dataset.buyf) r = await OH().act('buy', { kind: t.dataset.buyf });
    if (t.dataset.letter) { const ta = document.getElementById('wpLetter'), tx = ta && ta.value.trim(); if (!tx) { OH().toast('편지 내용을 적어 주세요', true); return; } r = await OH().act('letter', { text: tx }); if (r) { fanfare(); banner = { icon: '💌', title: '편지를 보냈어요!', sub: '우체통에 쏙', at: performance.now() }; } }
    if (t.dataset.sellmat) r = await OH().act('walk', { kind: 'sellmat', key: t.dataset.sellmat });
    if (t.dataset.sellmatall) r = await OH().act('walk', { kind: 'sellmat', key: t.dataset.sellmatall, many: 1 });
    if (t.dataset.craft) { r = await OH().act('walk', { kind: 'craft', rec: t.dataset.craft }); if (r) { fanfare(); const rc = C.CRAFT[t.dataset.craft], it = rc.item ? C.ITEMS[rc.item] : rc; banner = { icon: it.icon, title: `${jo(it.name, '을', '를')} 만들었어요!`, sub: rc.tool ? rc.desc : '우리집 꾸미기 가방에 넣었어요', at: performance.now() }; } }
    if (r) { chime(5); setTimeout(renderPanel, 150); }
  };
}
// ---- 그리기 ----
function lifeDraw(drawMesh, T) {
  if (!life) return;
  for (const n of life.npcs) {
    if (Math.hypot(n.x - me3.x, n.z - me3.z) > 90) continue;
    const hop = n.mv ? Math.abs(Math.sin(n.ph)) * 0.1 : Math.sin(T * 2 + n.ph) * 0.02 + (n.joy ? Math.abs(Math.sin(T * 8 + n.ph)) * 0.3 : 0);
    const br = n.mv ? 1 + Math.abs(Math.sin(n.ph)) * 0.06 : 1 + Math.sin(T * 2.3 + n.ph) * 0.03;   // 숨쉬기·통통 걷기
    { const talk = !!(dlg && dlg.n === n); drawVillager(drawMesh, n, T, n.x, groundY(n.x, n.z) + (n.joy ? Math.abs(Math.sin(T * 8 + n.ph)) * 0.3 : 0), n.z, n.ry + (talk ? 0 : Math.sin(T * 0.6 + n.ph) * 0.06) + (n.joy ? Math.sin(T * 5) * 0.5 : 0), talk); }
    if (n.stall) drawMesh(n.stall, M.tr(0, 0, 0));
  }
  const fruitGot = todayList('fruit');
  for (const ft of life.ftrees) {
    if (fruitGot.includes(PL + ':' + ft.i) || ft.shook === OH().today()) continue;
    if (Math.abs(ft.x - me3.x) > 70 || Math.abs(ft.z - me3.z) > 70) continue;
    const c = LIFE()[ft.key].c;
    for (const p of ft.pos) drawMesh(figs.fruit, M.mul(M.tr(p[0], p[1] + (shake && nearTree() && Math.hypot(ft.x - me3.x, ft.z - me3.z) < 3 ? Math.sin(T * 40) * 0.05 : 0), p[2]), M.sc(1.2, 1.2, 1.2)), c);
  }
  for (const p of life.falling) drawMesh(figs.fruit, M.mul(M.tr(p.x, p.y, p.z), M.sc(1.2, 1.2, 1.2)), p.c);
  for (const b of life.bugs) {
    const c = b.it.c || [1, 1, 1];
    if (b.it.m === 'fly') {
      const flap = Math.sin(T * (b.key === 'b_bee' ? 40 : 14) + b.ph) * 0.9, base = M.mul(M.tr(b.x, b.y, b.z), M.rotY(b.dir));
      drawMesh(figs.wing, M.mul(base, M.rotZ(flap)), c); drawMesh(figs.wing, M.mul(M.mul(base, M.sc(-1, 1, 1)), M.rotZ(flap)), c);
      drawMesh(figs.bug, M.mul(base, M.sc(0.5, 0.5, 0.9)), [0.25, 0.2, 0.18]);
    } else {
      const s = b.key === 'b_crab' || b.key === 'b_hermit' ? 2.2 : b.key === 'b_beetle' || b.key === 'b_stag' ? 1.8 : 1.2;
      drawMesh(figs.bug, M.mul(M.mul(M.tr(b.x, b.y + Math.abs(Math.sin(T * 9 + b.ph)) * 0.02, b.z), M.rotY(b.dir)), M.sc(s, s, s)), c);
    }
  }
  farmDraw(drawMesh, T);
  for (const q of pets3) { if (q.hop > 0) q.hop -= 1 / 60; const hp = q.hop > 0 ? Math.abs(Math.sin(q.hop * 9)) * 0.3 : 0; drawPet(drawMesh, q, T, q.x, (onDeck(q.x, q.z) ? 0.42 : groundY(q.x, q.z)) + hp, q.z, q.ry, q.hop > 0 ? Math.sin(q.hop * 14) * 0.15 : 0); }
  const digGot = todayList('dig');
  for (const s of life.digs) {
    const y = groundY(s.x, s.z);
    drawMesh(digGot.includes(PL + ':' + s.i) ? figs.hole : figs.x, M.tr(s.x, y, s.z));
  }
  for (const f of life.fish) {
    const wob = Math.sin(T * 5 + f.ph) * 0.08;
    drawMesh(figs.shadow, M.mul(M.mul(M.tr(f.x, -0.42, f.z), M.rotY(f.dir + wob)), M.sc(f.len * 0.32, 1, f.len * 0.5)));
  }
  if (fishing) { const F = fishing, bob = Math.sin(T * 3) * 0.03 - F.dip * 0.22; drawMesh(figs.bob, M.tr(F.x, 0.08 + bob, F.z)); }
  const bt = boat || dockFor(); drawMesh(figs.boat, M.mul(M.tr(bt.x, 0.02 + Math.sin(T * 1.3) * 0.04, bt.z), M.mul(M.rotY(bt.yaw), M.rotZ(Math.sin(T * 1.1) * 0.03))));
}
function lifePts(pts, T) {
  if (!life) return;
  for (const b of life.bugs) { if (b.key === 'b_firefly') pts.push(b.x, b.y, b.z, 0.85, 1, 0.45, 0.7 + 0.3 * Math.sin(T * 4 + b.ph), 1.4); if (b.it.sell >= 200 && !b.flee) pts.push(b.x + Math.sin(T * 3 + b.ph) * 0.3, b.y + 0.35 + Math.sin(T * 5) * 0.1, b.z, 1, 0.95, 0.6, 0.5 + 0.5 * Math.sin(T * 7 + b.ph), 0.7); }
  for (const f of life.fish) if (f.it.sell >= 250 && !f.flee) pts.push(f.x, -0.1, f.z, 1, 0.95, 0.7, 0.3 + 0.3 * Math.sin(T * 4 + f.ph), 1.1);
  for (const s of life.digs) if (!todayList('dig').includes(PL + ':' + s.i)) pts.push(s.x, groundY(s.x, s.z) + 0.25, s.z, 1, 0.9, 0.6, 0.25 + 0.25 * Math.sin(T * 3 + s.i), 0.9);
  // 🎣 낚싯줄 (낚싯대 끝 → 찌)
  if (fishing && cam3) { const f = me3.face, tx = me3.x - Math.sin(f) * 1.45, tz = me3.z - Math.cos(f) * 1.45, ty = groundY(me3.x, me3.z) + 1.95 + (boat ? 0.25 : 0);
    for (let i = 0; i <= 24; i++) { const u = i / 24, yy = lerp(ty, 0.1, u) - Math.sin(u * Math.PI) * (fishing.phase === 'bite' ? 0.05 : 0.35); pts.push(lerp(tx, fishing.x, u), yy, lerp(tz, fishing.z, u), 0.95, 0.95, 0.95, 0.75, 0.16); } }
  // 🚿 물뿌리개 물줄기
  if (act3 && act3.k === 'water' && act3.t > 0.3) { const f = me3.face; for (let i = 0; i < 14; i++) { const u = ((T * 2.2 + i / 14) % 1); pts.push(me3.x - Math.sin(f) * (0.95 + u * 0.4), groundY(me3.x, me3.z) + 0.75 - u * u * 0.75, me3.z - Math.cos(f) * (0.95 + u * 0.4), 0.55, 0.8, 1, 0.8, 0.35); } }
  specialPts(pts, T);
  extraPts(pts, T);
  if (digAnim > 0) for (let i = 0; i < 8; i++) { const f = fwd(), a = i * 0.8 + T * 3; pts.push(me3.x + f[0] * 1.2 + Math.cos(a) * 0.4, groundY(me3.x, me3.z) + 0.2 + (0.7 - digAnim) * 1.5 - (i % 3) * 0.1, me3.z + f[2] * 1.2 + Math.sin(a) * 0.4, 0.6, 0.45, 0.3, 0.8, 0.5); }
}
function lifeHud(c, W, H, k, font, T) {
  // 주민 이름표
  if (life) for (const n of life.npcs) {
    const d = Math.hypot(n.x - me3.x, n.z - me3.z); if (d > 18) continue;
    const p = project(n.x, groundY(n.x, n.z) + (n.v.kind === 'rabbit' ? 2.5 : 2.05), n.z); if (!p) continue;
    c.font = font(12, true); const label = `${n.v.merchant ? '🛍️ ' : n.v.shop ? '🪙 ' : ''}${n.v.name}`, tw = c.measureText(label).width + 14 * k;
    c.globalAlpha = Math.min(1, (18 - d) / 6); c.fillStyle = 'rgba(255,250,240,.9)'; c.fillRect(p[0] - tw / 2, p[1] - 10 * k, tw, 20 * k); c.fillStyle = '#5a4036'; c.fillText(label, p[0], p[1]);
    const fr = (wst().friend || {})[n.v.id] || 0, want = !n.v.shop && C.lifeRequest && C.lifeRequest(n.v.id, OH().today()), reqDone = todayList('req').includes(n.v.id);
    const em = dlg && dlg.n === n ? '' : want && !reqDone && (wst().bag || {})[want] > 0 ? '❗' : tod() === 'night' && !n.v.shop && !n.mv ? (Math.sin(T * 1.5 + n.ph) > 0 ? '💤' : '') : (Math.sin(T * 0.7 + n.ph) > 0.6 ? (fr >= 20 ? '💕' : '♪') : '');
    if (em) { c.font = `${Math.round(18 * k)}px 'Segoe UI Emoji',sans-serif`; c.fillText(em, p[0] + tw / 2 + 4 * k, p[1] - 12 * k + Math.sin(T * 3) * 2 * k); }
    c.globalAlpha = 1;
  }
  // 우체통 · 가구점 이름표
  if (!indoor) for (const [x, y, z, t] of PL === 'muse' ? MUSE_LABELS : PL !== 'valley' ? [] : [[MAIL3.x, 2.1, MAIL3.z, `📮 우체통${vmailNew() ? ` · 🎁 새 편지 ${vmailNew()}` : ''}`], [SHOP3.x, 4.4, SHOP3.z + 2.8, '🛒 동네 가구점'], [MUSE3.x, 6.6, MUSE3.z + 3.9, `🏛️ 작은 전시관 ${Object.keys(wst().museum || {}).length}종`]]) {
    const d = Math.hypot(x - me3.x, z - me3.z); if (d > 22) continue; const p = project(x, height(x, z) + y, z); if (!p) continue;
    c.font = font(12, true); const tw = c.measureText(t).width + 14 * k; c.globalAlpha = Math.min(1, (22 - d) / 6);
    c.fillStyle = 'rgba(255,250,240,.9)'; c.fillRect(p[0] - tw / 2, p[1] - 10 * k, tw, 20 * k); c.fillStyle = '#5a4036'; c.fillText(t, p[0], p[1]); c.globalAlpha = 1;
  }
  // 별똥별 (올려다볼 때만 보여요)
  if (star && me3.pitch > 0.18) {
    const a = Math.min(1, (performance.now() / 1000 - star.t0) / 1.2), x0 = star.x * W, y0 = star.y * H, x1 = x0 + star.dx * W * a, y1 = y0 + star.dy * H * a;
    const g2 = c.createLinearGradient(x0, y0, x1, y1); g2.addColorStop(0, 'rgba(255,255,255,0)'); g2.addColorStop(1, 'rgba(255,250,220,.95)');
    c.strokeStyle = g2; c.lineWidth = 3 * k; c.beginPath(); c.moveTo(Math.max(x0, x1 - 160 * k), y0 + (y1 - y0) * Math.max(0, 1 - 160 * k / Math.max(1, x1 - x0))); c.lineTo(x1, y1); c.stroke();
    c.fillStyle = '#fffbe6'; c.beginPath(); c.arc(x1, y1, 3.5 * k, 0, 7); c.fill();
  } else if (star && !star.wished && tod() === 'night') { c.font = font(13, true); c.fillStyle = 'rgba(255,250,220,.9)'; c.fillText('✨ 하늘을 올려다봐요!', W / 2, 100 * k); }
  // 낚싯줄
  if (fishing) { const p = project(fishing.x, 0.1, fishing.z); if (p) { c.strokeStyle = 'rgba(255,255,255,.7)'; c.lineWidth = 1.2 * k; c.beginPath(); c.moveTo(W * 0.74, H); c.quadraticCurveTo(W * 0.7, H * 0.4, p[0], p[1]); c.stroke(); c.strokeStyle = '#6b4a32'; c.lineWidth = 7 * k; c.beginPath(); c.moveTo(W * 0.8, H * 1.02); c.lineTo(W * 0.72, H * 0.72); c.stroke(); }
    if (fishing.phase === 'bite') { const pp = project(fishing.x, 0.6, fishing.z); if (pp) { c.font = font(34, true); c.fillStyle = '#ff4d6d'; c.fillText('❗', pp[0], pp[1] - 20 * k); } } }
  // 잠자리채 휘두르기
  if (chop) { const a = Math.sin(Math.min(1, chop.t / 0.35) * Math.PI); c.save(); c.translate(W * 0.7, H * 1.02); c.rotate(-0.2 - a * 1.0); c.strokeStyle = '#8a6a4a'; c.lineWidth = 9 * k; c.beginPath(); c.moveTo(0, 0); c.lineTo(0, -H * 0.36); c.stroke(); c.fillStyle = chop.res === 'stone' ? '#9aa3ad' : '#b9c2cc'; c.beginPath(); if (chop.res === 'stone') { c.moveTo(-70 * k, -H * 0.36 + 10 * k); c.quadraticCurveTo(0, -H * 0.36 - 30 * k, 70 * k, -H * 0.36 + 10 * k); c.lineTo(0, -H * 0.36 - 6 * k); } else { c.moveTo(0, -H * 0.36 - 18 * k); c.lineTo(-50 * k, -H * 0.36 - 30 * k); c.lineTo(-56 * k, -H * 0.36 + 28 * k); c.lineTo(0, -H * 0.36 + 12 * k); } c.fill(); c.restore(); }
  for (const p of pops) { const pp = project(p.x, p.y, p.z); if (!pp) continue; c.globalAlpha = Math.max(0, 1 - p.t / 1.6); c.font = font(17, true); c.lineWidth = 4 * k; c.strokeStyle = 'rgba(60,40,30,.6)'; c.strokeText(p.txt, pp[0], pp[1]); c.fillStyle = '#fff8e6'; c.fillText(p.txt, pp[0], pp[1]); c.globalAlpha = 1; }
  if (net) { const a = net.t / 0.45; c.save(); c.translate(W * 0.62, H * 0.95); c.rotate(-1.1 + a * 1.6); c.strokeStyle = '#8a6a4a'; c.lineWidth = 6 * k; c.beginPath(); c.moveTo(0, 0); c.lineTo(0, -H * 0.45); c.stroke(); c.strokeStyle = 'rgba(255,255,255,.8)'; c.lineWidth = 2 * k; c.beginPath(); c.arc(0, -H * 0.45 - 40 * k, 40 * k, 0, 7); c.stroke(); c.restore(); }
  // 대화창
  if (dlg) {
    const d = dlg, txt = d.lines[d.i], shown = txt.slice(0, Math.floor((performance.now() - d.at) / 28) + 1);
    const bw = Math.min(W * 0.8, 640 * k), bh = 96 * k, bx = W / 2 - bw / 2, by = H - bh - 64 * k;
    c.fillStyle = 'rgba(255,250,240,.96)'; c.beginPath(); c.roundRect ? c.roundRect(bx, by, bw, bh, 18 * k) : c.rect(bx, by, bw, bh); c.fill();
    c.fillStyle = '#ffb3c1'; c.beginPath(); c.roundRect ? c.roundRect(bx + 18 * k, by - 16 * k, 120 * k, 30 * k, 15 * k) : c.rect(bx + 18 * k, by - 16 * k, 120 * k, 30 * k); c.fill();
    c.fillStyle = '#fff'; c.font = font(15, true); c.textAlign = 'center'; c.fillText(d.n.v.name, bx + 78 * k, by - 1 * k);
    c.fillStyle = '#5a4036'; c.font = font(16, false); c.textAlign = 'left'; c.fillText(shown, bx + 26 * k, by + bh / 2);
    if (shown.length === txt.length) { c.fillStyle = '#ff8fab'; c.textAlign = 'right'; c.fillText('▼', bx + bw - 20 * k, by + bh - 18 * k + Math.sin(T * 6) * 3 * k); }
    c.textAlign = 'center';
  }
  // 잡았다! 배너
  if (banner) {
    const age = (performance.now() - banner.at) / 1000;
    if (age > 3.4) banner = null;
    else {
      const a = Math.min(1, age * 5, (3.4 - age) * 3), sc = 0.8 + 0.2 * Math.min(1, age * 6);
      c.save(); c.globalAlpha = a; c.translate(W / 2, H * 0.32); c.scale(sc, sc);
      const bw = 420 * k, bh = 150 * k;
      c.fillStyle = banner.rare ? 'rgba(255,240,200,.97)' : 'rgba(255,255,255,.95)'; c.beginPath(); c.roundRect ? c.roundRect(-bw / 2, -bh / 2, bw, bh, 22 * k) : c.rect(-bw / 2, -bh / 2, bw, bh); c.fill();
      if (banner.rare) { c.strokeStyle = '#ffcf4d'; c.lineWidth = 4 * k; c.stroke(); }
      c.font = `${Math.round(54 * k)}px 'Segoe UI Emoji','Apple Color Emoji',sans-serif`; c.fillText(banner.icon, 0, -32 * k + Math.sin(age * 8) * 3 * k);
      c.fillStyle = '#4a3b36'; c.font = font(19, true); c.fillText(banner.title, 0, 22 * k);
      c.fillStyle = '#8a6f64'; c.font = font(13, false); c.fillText(banner.sub || '', 0, 46 * k);
      if (banner.extra) { c.fillStyle = '#e0607e'; c.font = font(13, true); c.fillText(banner.extra, 0, 66 * k); }
      c.restore();
    }
  }
}

// ---------- 그리기 ----------
// 👗 옷장: '머리.머리색.옷.바지색.모자' (예: '0.0.0.0.0')
const HAIR_C = ['#5c3d2e', '#2b2220', '#c98a4b', '#ecd27f', '#b5523b', '#8a6bb8', '#f2a7c3', '#e8e6e3'], PANTS_C = ['#4d5273', '#3a3a3a', '#8fb3d9', '#c9b28f', '#e98a8a', '#6f9a6a', '#f4f0e6'];
const LOOK_OPT = { bt: ['🙋‍♀️ 여자', '🙋‍♂️ 남자'], hs: ['단발', '긴 머리', '양갈래 똥머리', '짧은 머리', '포니테일', '삐죽 머리', '옆가르마', '반삭'], os: ['원피스', '셔츠', '멜빵바지', '후드티', '니트', '재킷'], hat: ['없음', '밀짚모자', '털모자', '야구모자', '꽃 화관', '리본', '왕관'] };
const lookCache = {};
function lookOf(s) {
  s = s || '0.0.0.0.0.0'; if (lookCache[s]) return lookCache[s];
  const a = s.split('.').map(n => parseInt(n, 10) || 0), cl = (v, n) => Math.max(0, Math.min(n - 1, v));
  return (lookCache[s] = { bt: cl(a[5], 2), hs: cl(a[0], 8), hc: hex(HAIR_C[cl(a[1], HAIR_C.length)]), hci: cl(a[1], HAIR_C.length), os: cl(a[2], 6), pc: hex(PANTS_C[cl(a[3], PANTS_C.length)]), pci: cl(a[3], PANTS_C.length), hat: cl(a[4], 7) });
}
let myLook = localStorage.getItem('ourhome.look') || '0.0.0.0.0';
function setLook(i, v) { const a = myLook.split('.').map(n => parseInt(n, 10) || 0); while (a.length < 6) a.push(0); if (i === 5 && a[5] !== v) { if (v === 1) { a[0] = 5; a[2] = 1; } else { a[0] = 0; a[2] = 0; } } a[i] = v; myLook = a.join('.'); localStorage.setItem('ourhome.look', myLook); liveAt = 0; }
function lookBody() {
  const L = lookOf(myLook), row = (i, cur, n, label) => `<div class="wp-look">${Array.from({ length: n }, (_, v) => `<button class="${cur === v ? 'on' : ''}" data-look="${i}:${v}">${label(v)}</button>`).join('')}</div>`;
  const sw = (i, cur, arr) => `<div class="wp-sw">${arr.map((c, v) => `<button data-look="${i}:${v}" style="background:${c}" class="${cur === v ? 'on' : ''}"></button>`).join('')}</div>`;
  return `<p class="wp-tip">👗 내 모습 꾸미기 · 상대 화면에도 똑같이 보여요 · 언제든 U 키나 오른쪽 위 👗<br>옷 색은 2D 캐릭터 색을 따라가요 (머리줄 🙂 버튼)</p>`
    + `<h4>체형</h4>` + row(5, L.bt, 2, v => LOOK_OPT.bt[v])
    + `<h4>머리 모양</h4>` + row(0, L.hs, 8, v => LOOK_OPT.hs[v]) + `<h4>머리색</h4>` + sw(1, L.hci, HAIR_C)
    + `<h4>옷</h4>` + row(2, L.os, 6, v => LOOK_OPT.os[v]) + `<h4>바지·멜빵 색</h4>` + sw(3, L.pci, PANTS_C)
    + `<h4>모자</h4>` + row(4, L.hat, 7, v => LOOK_OPT.hat[v]);
}
// 🧑 사람 그리기 (실사풍 관절 몸): 골반 → 허벅지 → 무릎 → 발 / 허리 → 가슴 → 어깨 → 팔꿈치 → 손 / 목 → 머리
// 걷기·뛰기 주기, 숨쉬기·무게중심 옮기기, 점프 웅크림·착지, 앉기, 무릎 꿇기, 행동 자세 — 자세는 부드럽게 이어져요
let nowT = 0;
const SKIN = [1, 0.83, 0.71];
function bodyParts() {
  if (figs.b2) return figs.b2;
  const W = [1, 1, 1], SK = SKIN;
  const limb = (r0, r1, L, col, seg = 10) => mk3(q => { q.cone(0, -L, 0, r1, L, seg, col, 0, r0); q.sphere(0, 0, 0, r0 * 1.03, col, 1, seg); q.sphere(0, -L, 0, r1, col, 1, seg); });
  const P = {
    thigh: limb(0.088, 0.062, 0.43, W), thighM: limb(0.095, 0.068, 0.43, W),
    shin: limb(0.06, 0.044, 0.42, W), shinSk: limb(0.056, 0.04, 0.42, SK),
    foot: mk3(q => { const c = [0.36, 0.26, 0.2]; q.box(0, -0.045, -0.05, 0.1, 0.08, 0.2, c); q.sphere(0, -0.05, -0.15, 0.055, c, 0.75, 10, 0.95); q.box(0, -0.088, -0.06, 0.11, 0.02, 0.27, [0.2, 0.15, 0.12]); q.sphere(0, -0.02, 0.02, 0.05, c, 1, 8); }),
    upper: limb(0.054, 0.044, 0.29, W), upperM: limb(0.062, 0.05, 0.29, W),
    fore: limb(0.044, 0.035, 0.25, W), foreSk: limb(0.042, 0.033, 0.25, SK),
    hand: mk3(q => { q.sphere(0, -0.045, 0, 0.04, SK, 1.3, 8, 0.7); q.sphere(0.018, -0.02, -0.025, 0.016, SK, 1.5, 6); for (let i = 0; i < 4; i++) q.sphere(-0.02 + i * 0.013, -0.09, 0, 0.011, SK, 1.6, 5); }),
    pelvis: mk3(q => { q.sphere(0, 0, 0, 0.155, W, 0.72, 14, 1.12); }),
    pelvisM: mk3(q => { q.sphere(0, 0, 0, 0.16, W, 0.7, 14, 1.06); }),
    // 몸통: 허리(0) → 어깨(0.44)
    torsoF: mk3(q => { q.sphere(0, 0.1, 0, 0.13, W, 1.25, 14, 1.02); q.sphere(0, 0.29, 0, 0.155, W, 1.0, 14, 1.12); for (const s of [-1, 1]) { q.sphere(s * 0.065, 0.29, -0.075, 0.075, W, 0.95, 10); q.sphere(s * 0.15, 0.4, 0, 0.068, W, 0.9, 10); } }),
    torsoM: mk3(q => { q.sphere(0, 0.1, 0, 0.15, W, 1.2, 14, 1.04); q.sphere(0, 0.3, -0.01, 0.18, W, 0.95, 14, 1.18); for (const s of [-1, 1]) q.sphere(s * 0.18, 0.4, 0, 0.08, W, 0.9, 10); }),
    neck: mk3(q => { q.cone(0, -0.02, 0, 0.05, 0.13, 10, SK, 0, 0.045); }),
    skirt: mk3(q => { q.cone(0, -0.48, 0, 0.29, 0.5, 16, W, 0, 0.165); for (let i = 0; i < 8; i++) { const a = i / 8 * 6.283; q.box(Math.cos(a) * 0.23, -0.27, Math.sin(a) * 0.23, 0.02, 0.4, 0.02, [0.9, 0.9, 0.9], -a); } }),
    collar: mk3(q => { for (const s of [-1, 1]) q.box(s * 0.05, 0.43, -0.09, 0.09, 0.04, 0.07, [0.97, 0.97, 0.97], s * 0.5); for (const y of [0.32, 0.22, 0.12]) q.sphere(0, y, -0.15, 0.012, [0.85, 0.85, 0.85], 1, 5); }),
    hood: mk3(q => { q.sphere(0, 0.42, 0.12, 0.12, W, 0.7, 10, 1.4); q.box(0, 0.12, -0.14, 0.2, 0.1, 0.03, [0.9, 0.9, 0.9]); for (const s of [-1, 1]) q.box(s * 0.03, 0.33, -0.15, 0.012, 0.12, 0.012, [0.97, 0.97, 0.97]); }),
    knit: mk3(q => { for (let i = 0; i < 6; i++) q.box(0, 0.06 + i * 0.065, -0.135 - (i > 2 ? 0.02 : 0), 0.26, 0.012, 0.02, [0.88, 0.88, 0.88]); q.cone(0, 0.42, 0, 0.09, 0.05, 12, [0.9, 0.9, 0.9], 0, 0.07); }),
    jacket: mk3(q => { q.box(0, 0.25, -0.15, 0.08, 0.36, 0.02, [1, 1, 1]); for (const s of [-1, 1]) q.box(s * 0.07, 0.36, -0.15, 0.06, 0.14, 0.03, [0.78, 0.78, 0.78], s * 0.35); q.box(0, 0.3, -0.16, 0.025, 0.2, 0.01, [0.75, 0.25, 0.3]); for (const s of [-1, 1]) q.box(s * 0.1, 0.12, -0.15, 0.08, 0.01, 0.02, [0.7, 0.7, 0.7]); }),
    bib: mk3(q => { q.box(0, 0.16, -0.14, 0.2, 0.2, 0.03, [1, 1, 1]); for (const s of [-1, 1]) { q.box(s * 0.08, 0.33, -0.12, 0.035, 0.2, 0.03, [1, 1, 1]); q.box(s * 0.08, 0.38, 0.1, 0.035, 0.12, 0.03, [1, 1, 1]); q.sphere(s * 0.08, 0.25, -0.155, 0.015, [1, 0.85, 0.3], 1, 5); } }),
    // 머리 (반지름 0.4 공간 · 머리카락·모자와 같은 크기) · 앞 = -z
    head: mk3(q => {
      q.sphere(0, 0.03, 0.03, 0.4, SK, 1.06, 18, 0.88);
      q.sphere(0, -0.15, -0.07, 0.3, SK, 0.9, 14, 0.84);
      q.sphere(0, -0.29, -0.17, 0.12, SK, 0.75, 10, 1.1);
      for (const s of [-1, 1]) { q.sphere(s * 0.16, -0.12, -0.25, 0.13, SK, 0.8, 10); q.sphere(s * 0.345, -0.03, 0.03, 0.085, SK.map(v => v * 0.97), 1.35, 8, 0.45); }
      q.sphere(0, -0.06, -0.34, 0.05, SK.map(v => v * 0.98), 1.6, 8, 0.8); q.sphere(0, -0.12, -0.37, 0.055, SK.map(v => v * 0.97), 0.9, 8);
      for (const s of [-1, 1]) q.sphere(s * 0.035, -0.13, -0.35, 0.022, [0.75, 0.55, 0.5], 0.7, 5);
      q.box(0, -0.225, -0.33, 0.12, 0.028, 0.03, [0.8, 0.45, 0.45]); q.box(0, -0.205, -0.335, 0.1, 0.02, 0.025, [0.72, 0.38, 0.4]);
    }),
    eyes: mk3(q => { for (const s of [-1, 1]) { q.sphere(s * 0.13, 0.0, -0.315, 0.062, [0.97, 0.96, 0.95], 0.72, 10, 1.25); q.sphere(s * 0.13, 0.0, -0.355, 0.036, [0.3, 0.2, 0.13], 1, 8); q.sphere(s * 0.13, 0.0, -0.375, 0.018, [0.05, 0.04, 0.04], 1, 6); q.sphere(s * 0.13 + 0.012, 0.014, -0.385, 0.008, [1, 1, 1], 1, 4); q.box(s * 0.13, 0.045, -0.35, 0.13, 0.018, 0.03, [0.3, 0.2, 0.15]); } }),
    lashes: mk3(q => { for (const s of [-1, 1]) q.box(s * 0.15, 0.045, -0.36, 0.12, 0.02, 0.03, [0.12, 0.08, 0.08], -s * 0.12); }),
    brows: mk3(q => { for (const s of [-1, 1]) q.box(s * 0.13, 0.115, -0.35, 0.13, 0.025, 0.03, [0.28, 0.2, 0.15], s * 0.1); }),
    browsM: mk3(q => { for (const s of [-1, 1]) q.box(s * 0.13, 0.11, -0.355, 0.15, 0.04, 0.035, [0.2, 0.15, 0.12], s * 0.06); }),
    blush: mk3(q => { for (const s of [-1, 1]) q.sphere(s * 0.19, -0.12, -0.3, 0.06, [1, 0.66, 0.66], 0.55, 8); }),
    // 😮 벌린 입 · 😊 웃는 입꼬리
    mouthO: mk3(q => { q.sphere(0, -0.222, -0.336, 0.05, [0.38, 0.12, 0.15], 0.8, 10, 1.25); q.sphere(0, -0.245, -0.34, 0.028, [0.92, 0.5, 0.55], 0.6, 8, 1.4); q.box(0, -0.196, -0.352, 0.07, 0.014, 0.02, [0.98, 0.97, 0.95]); }),
    smile: mk3(q => { for (const s of [-1, 1]) { q.sphere(s * 0.068, -0.212, -0.333, 0.016, [0.72, 0.38, 0.4], 1, 6); q.sphere(s * 0.045, -0.222, -0.338, 0.014, [0.72, 0.38, 0.4], 1, 6); } q.box(0, -0.229, -0.338, 0.07, 0.016, 0.02, [0.72, 0.38, 0.4]); }),
  };
  return (figs.b2 = P);
}
const poseMem = {};
const POSE_N = 22;
function drawPerson(drawMesh, x, y, z, ry, color, ph, mv, sit, holdSide, air, ex = {}) {
  const T = nowT, seed = ex.seed || 0, run = mv >= 2, LK = lookOf(ex.lk), man = LK.bt === 1, B = bodyParts();
  const ac = mv && !/^(fish|bite)$/.test(ex.ac || '') ? '' : (ex.ac || ''), at = ex.at || 0;
  const crouch = /^(pet|dig|plant|roast)$/.test(ac);
  const iu = !ac && !mv && !sit && !air && ex.idle > 7 ? (ex.idle - 7) % 10 : -1, stretch = iu >= 0 && iu < 2.2 ? Math.sin(iu / 2.2 * Math.PI) : 0, looka = iu > 5 && iu < 8 ? Math.sin((iu - 5) / 3 * Math.PI * 2) * 0.7 : 0;
  // 기억해 둔 자세 (부드럽게 바뀌게)
  const mem = poseMem[seed] || (poseMem[seed] = { t: T, p: new Float32Array(POSE_N), air: false, land: 0, init: false });
  const dt = Math.max(0, Math.min(0.1, T - mem.t)); mem.t = T;
  if (mem.air && !air && !ex.bike) mem.land = 0.32; mem.air = air; mem.land = Math.max(0, mem.land - dt);
  const lk = mem.land / 0.32;
  // 목표 자세: [0 골반높이, 1 앞숙임, 2 옆기울기, 3 비틀기, 4~6 왼다리(엉덩·무릎·발목), 7~9 오른다리, 10~12 왼팔(앞·옆·팔꿈치), 13~15 오른팔, 16 끄덕, 17 갸웃, 18 두리번, 19 다리벌림, 20 왼다리 옆, 21 오른다리 옆]
  const g = new Float32Array(POSE_N);
  const legs = (i, h, k, a) => { g[i] = h; g[i + 1] = k; g[i + 2] = a; };
  const arm = (i, ax, az, el) => { g[i] = ax; g[i + 1] = az; g[i + 2] = el; };
  const A = run ? 0.82 : 0.48;
  const breath = Math.sin(T * 1.9 + seed);
  if (ex.bike) {
    g[0] = -0.48; g[1] = 0.38;
    for (const sd of [-1, 1]) { const p = T * (mv ? 10 : 0) + (sd > 0 ? 0 : Math.PI); legs(sd > 0 ? 7 : 4, 1.05 + Math.sin(p) * 0.38, -1.35 + Math.cos(p) * 0.4, 0.3); }
  } else if (sit) { g[0] = -0.62; g[1] = -0.05; legs(4, 1.5, -1.45, 0); legs(7, 1.5, -1.45, 0); g[20] = -0.06; g[21] = 0.06; }
  else if (air) { g[0] = 0.02; legs(4, 0.55, -0.95, 0.3); legs(7, 0.2, -0.45, 0.2); g[1] = 0.05; }
  else if (crouch) { g[0] = -0.42; g[1] = ac === 'plant' ? 0.45 : 0.32; legs(7, 1.45, -1.7, 0.25); legs(4, 0.15, -1.65, 0.4); }
  else if (mv) {
    for (const sd of [-1, 1]) { const p = ph + (sd > 0 ? 0 : Math.PI); legs(sd > 0 ? 7 : 4, Math.sin(p) * A + (run ? 0.12 : 0.03), -(0.1 + Math.max(0, Math.cos(p)) * (run ? 1.5 : 0.9) + (run ? 0.25 : 0)), -0.15 + Math.max(0, -Math.sin(p)) * 0.35 * A); }
    g[0] = -0.025 + Math.abs(Math.cos(ph)) * (run ? 0.06 : 0.035) - (run ? 0.05 : 0); g[1] = run ? 0.2 : 0.06; g[2] = Math.sin(ph) * 0.035; g[3] = Math.sin(ph) * (run ? 0.16 : 0.11);
  } else {
    // 서 있기: 무게중심을 천천히 옮기고 한쪽 무릎을 살짝
    const ws = Math.sin(T * 0.45 + seed * 3);
    g[2] = ws * 0.03; legs(4, 0.02, -0.05 - Math.max(0, ws) * 0.12, 0.05); legs(7, 0.02, -0.05 - Math.max(0, -ws) * 0.12, 0.05); g[0] = -0.01 - Math.abs(ws) * 0.01; g[1] = -stretch * 0.12;
    if (ac === 'dance') { const d = Math.sin(at * 7); g[0] = -0.06 - Math.abs(d) * 0.06; legs(4, Math.max(0, d) * 0.7, -Math.max(0, d) * 1.1, 0.2); legs(7, Math.max(0, -d) * 0.7, -Math.max(0, -d) * 1.1, 0.2); g[2] = d * 0.12; g[3] = Math.sin(at * 3.5) * 0.3; }
    if (ac === 'laugh') { g[1] = -0.14 + Math.sin(at * 20) * 0.05; g[2] = Math.sin(at * 20) * 0.04; }
    if (ac === 'bite') g[1] = -0.18 + Math.sin(at * 30) * 0.05;
    if (ac === 'water') g[1] = 0.12;
    if (ac === 'shake') g[2] = Math.sin(at * 26) * 0.06;
    if (ac === 'hold' || ac === 'clap' || ac === 'heart') g[0] += Math.abs(Math.sin(at * (ac === 'hold' ? 7 : 9))) * (ac === 'hold' ? 0.1 * Math.max(0, 1 - at) : 0.03);
  }
  if (lk > 0) { g[0] -= 0.12 * Math.sin(lk * Math.PI); g[4] += 0.45 * lk; g[5] -= 0.8 * lk; g[7] += 0.45 * lk; g[8] -= 0.8 * lk; }
  // 팔
  for (const sd of [-1, 1]) {
    const R = sd === 1, i = R ? 13 : 10, waving = ex.wave && R, swinging = ex.swing != null && R, holding = holdSide && sd === holdSide;
    if (swinging) arm(i, 2.8 - 1.9 * Math.sin(Math.min(1, ex.swing * 1.4) * Math.PI / 2), 0, 0.15);
    else if (ex.bike) arm(i, 1.0, -sd * 0.12, 0.45);
    else if (ac === 'pet') R ? arm(i, 1.05, 0.15 + Math.sin(at * 7) * 0.3, 0.35) : arm(i, 0.45, -0.2, 0.7);
    else if (ac === 'shake') arm(i, 1.5 + Math.sin(at * 26) * 0.12, -sd * 0.25, 0.35);
    else if (ac === 'dig') arm(i, 0.75 + Math.sin(at * 9) * 0.45, -sd * 0.3, 0.55);
    else if (ac === 'plant') arm(i, 0.95 + Math.sin(at * 11 + sd) * 0.18, -sd * 0.22, 0.5);
    else if (ac === 'water') R ? arm(i, 1.1, 0.1, 0.25) : arm(i, 0.2, -0.15, 0.4);
    else if (ac === 'eat') R ? arm(i, 0.9, -0.35, 2.0 + Math.sin(at * 11) * 0.25) : arm(i, 0.75, 0.4, 1.3);
    else if (ac === 'hold') arm(i, 0.2, sd * (2.7 + Math.sin(at * 5) * 0.08), 0.3);
    else if (ac === 'roast') arm(i, 1.1 + Math.sin(at * 3) * 0.05, -sd * 0.2, 0.35);
    else if (ac === 'fish' || ac === 'bite') { const j = ac === 'bite' ? Math.sin(at * 32) * 0.25 + 0.3 : Math.sin(T * 1.5) * 0.04; R ? arm(i, 0.85 + j, -0.25, 0.55) : arm(i, 0.8 + j, 0.45, 0.8); }
    else if (ac === 'dance') arm(i, Math.sin(at * 3.5) * 0.3, sd * (1.7 + Math.sin(at * 7 + (R ? 0 : Math.PI)) * 0.7), 0.6 + Math.sin(at * 7) * 0.4);
    else if (ac === 'heart') arm(i, -0.25, sd * 2.6, 1.25);
    else if (ac === 'laugh') arm(i, 0.45 + Math.sin(at * 20) * 0.08, -sd * 0.35, 1.35);
    else if (ac === 'clap') arm(i, 1.2, -sd * (0.15 + Math.abs(Math.sin(at * 9)) * 0.35), 0.6);
    else if (waving) arm(i, 0.1, 2.35, 0.55 + Math.sin(T * 12) * 0.45);
    else if (holding) arm(i, 0.15, 0.55 * sd, 0.15);
    else if (air) arm(i, -0.35, sd * 0.85, 0.5);
    else if (sit) arm(i, 0.55, -sd * 0.12, 0.95);
    else if (stretch) arm(i, 0, sd * (0.12 + stretch * 2.75), 0.1);
    else if (mv) { const p = ph + (sd > 0 ? 0 : Math.PI); arm(i, -Math.sin(p) * (run ? 0.85 : 0.42), sd * 0.09, run ? 1.35 + Math.sin(p) * 0.15 : 0.22 + Math.max(0, -Math.sin(p)) * 0.35); }
    else arm(i, 0.03 + breath * 0.02, sd * 0.09, 0.14 + breath * 0.02);
  }
  g[16] = ac === 'laugh' ? -0.25 + Math.sin(at * 20) * 0.1 : ac === 'dance' ? Math.sin(at * 7) * 0.12 : ac === 'eat' ? Math.sin(at * 11) * 0.08 : ac === 'hold' ? -0.35 : crouch ? 0.3 : -stretch * 0.4 - (ex.look || 0);
  g[17] = mv ? 0 : ac === 'pet' ? 0.18 : ac === 'dance' ? Math.sin(at * 3.5) * 0.2 : Math.sin(T * 0.7 + seed * 2) * 0.05;
  g[18] = looka;
  // 부드럽게: 처음엔 바로, 그다음엔 빠르게 따라가기 (도구 휘두르기는 즉시)
  const P = mem.p, k = mem.init ? 1 - Math.exp(-dt * (mv ? 16 : 11)) : 1; mem.init = true;
  for (let i = 0; i < POSE_N; i++) P[i] += (g[i] - P[i]) * k;
  if (ex.swing != null) { P[13] = g[13]; P[14] = g[14]; P[15] = g[15]; }
  if (mv && !ex.bike && !air) for (const i of [4, 5, 6, 7, 8, 9]) P[i] = g[i];
  // ---- 그리기 ----
  const col = hex(color), pc = LK.pc, os = LK.os, gS = man ? 1.0 : 0.95;
  if (ex.bike) { drawMesh(bikeMesh(), M.mul(M.tr(x, y, z), M.rotY(ry))); y += 0.42; }
  const root = M.mul(M.mul(M.tr(x, y, z), M.rotY(ry + (ac === 'dance' ? Math.sin(at * 2.2) * 1.2 : 0))), M.sc(gS, gS, gS));
  const pelvis = M.mul(M.mul(M.mul(root, M.tr(0, 0.97 + P[0], 0)), M.rotY(P[3])), M.rotZ(P[2] * 0.6));
  const legC = os === 0 ? col : pc;
  drawMesh(man ? B.pelvisM : B.pelvis, pelvis, os === 0 ? col : pc);
  for (const sd of [-1, 1]) {
    const i = sd > 0 ? 7 : 4;
    const th = M.mul(M.mul(M.mul(pelvis, M.tr(sd * (man ? 0.1 : 0.092), -0.03, 0)), M.rotZ(P[sd > 0 ? 21 : 20] + sd * 0.02)), M.rotX(P[i]));
    drawMesh(man ? B.thighM : B.thigh, th, os === 0 ? SKIN : legC);
    const kn = M.mul(M.mul(th, M.tr(0, -0.43, 0)), M.rotX(P[i + 1]));
    drawMesh(os === 0 ? B.shinSk : B.shin, kn, os === 0 ? undefined : legC);
    const ft = M.mul(M.mul(kn, M.tr(0, -0.42, 0)), M.rotX(-(P[i] + P[i + 1]) * 0.85 + P[i + 2]));
    drawMesh(B.foot, ft, os === 0 ? [1.4, 0.75, 0.7] : undefined);
  }
  // 치마는 걸음·춤에 따라 살랑
  if (os === 0) { const sw = mv ? Math.sin(ph) * (run ? 0.09 : 0.05) : ac === 'dance' ? Math.sin(at * 7) * 0.1 : Math.sin(T * 1.3 + seed) * 0.012, fl = ac === 'dance' ? 1 + Math.abs(Math.sin(at * 3.5)) * 0.12 : run ? 1.04 : 1;
    drawMesh(B.skirt, M.mul(M.mul(M.mul(M.mul(pelvis, M.tr(0, 0.08, 0)), M.rotZ(sw)), M.rotX(run ? -0.08 : mv ? -0.03 : 0)), M.sc(fl, 1, fl)), col); }
  const breathe = 1 + breath * 0.015;
  const chest = M.mul(M.mul(M.mul(M.mul(pelvis, M.tr(0, 0.05, 0)), M.rotY(-P[3] * 1.5)), M.rotX(-P[1])), M.rotZ(P[2]));
  drawMesh(man ? B.torsoM : B.torsoF, M.mul(chest, M.sc(1, breathe, 1)), col);
  if (os === 1 || os === 5) drawMesh(B.collar, chest);
  if (os === 2) drawMesh(B.bib, chest, pc);
  if (os === 3) drawMesh(B.hood, chest, col);
  if (os === 4) drawMesh(B.knit, chest, col);
  if (os === 5) drawMesh(B.jacket, chest, col);
  // 팔
  const shortSleeve = os === 0 || os === 2;
  if (!ex.noArms) for (const sd of [-1, 1]) {
    const R = sd === 1, i = R ? 13 : 10, swinging = ex.swing != null && R;
    const sh = M.mul(M.mul(M.mul(chest, M.tr(sd * (man ? 0.2 : 0.175), 0.4 * breathe, 0)), M.rotX(P[i])), M.rotZ(P[i + 1]));
    drawMesh(man ? B.upperM : B.upper, sh, col);
    const el = M.mul(M.mul(sh, M.tr(0, -0.29, 0)), M.rotX(P[i + 2]));
    drawMesh(shortSleeve ? B.foreSk : B.fore, el, shortSleeve ? undefined : col);
    const hd = M.mul(el, M.tr(0, -0.25, 0));
    drawMesh(B.hand, hd);
    let tool = null, trel = null;
    if (swinging) tool = ex.tool || 'axe';
    else if (R && ac === 'dig') { tool = 'shovel'; trel = M.rotX(-0.5); }
    else if (R && ac === 'water') { tool = 'can'; trel = M.rotX(-0.7 + Math.sin(at * 4) * 0.15); }
    else if (R && ac === 'roast') { tool = 'stick'; trel = M.rotX(0.3); }
    else if (R && (ac === 'fish' || ac === 'bite')) { tool = 'rod'; trel = M.rotX(1.4); }
    if (tool && figs.tools[tool]) drawMesh(figs.tools[tool], M.mul(M.mul(M.mul(hd, M.tr(0, 0.04, 0)), M.sc(0.8, 0.8, 0.8)), trel || M.tr(0, 0, 0)));
  }
  // 목 · 머리
  if (ex.noHead) return;
  const nk = M.mul(M.mul(chest, M.tr(0, 0.45, 0)), M.rotX(P[1] * 0.4 + P[16] * 0.4));
  drawMesh(B.neck, nk);
  const hs = man ? 0.32 : 0.31;
  const head = M.mul(M.mul(M.mul(M.mul(M.mul(nk, M.tr(0, 0.21, -0.01)), M.rotY(P[18])), M.rotZ(P[17])), M.rotX(P[16] * 0.6)), M.sc(hs, hs, hs));
  drawMesh(B.head, head);
  // 머리카락은 걸음·바람에 살짝 늦게 따라와요 (머리 위를 축으로)
  mem.hv = mem.hv || 0; mem.hx = mem.hx || 0; const htg = (mv ? (run ? 0.16 : 0.07) + Math.sin(ph * 2) * 0.03 : 0) + Math.sin(T * 1.7 + seed) * 0.018 - (air ? 0.12 : 0) + (ac === 'dance' ? Math.sin(at * 7) * 0.1 : 0);
  mem.hv += ((htg - mem.hx) * 60 - mem.hv * 9) * dt; mem.hx += mem.hv * dt;
  drawMesh(figs.hair[LK.hs] || figs.hair[0], M.mul(M.mul(M.mul(head, M.tr(0, 0.42, 0)), M.mul(M.rotX(-mem.hx), M.rotZ(Math.sin(T * 1.3 + seed) * 0.015 + P[2] * 0.3))), M.tr(0, -0.42, 0)), LK.hc);
  if (!man) { drawMesh(B.blush, head); drawMesh(B.lashes, head); }
  drawMesh(man ? B.browsM : B.brows, head, LK.hc.map(v => Math.min(1, v * 0.8 + 0.1)));
  if (LK.hat && figs.hats[LK.hat]) drawMesh(figs.hats[LK.hat], head);
  const bl = (T + seed * 1.7) % 3.6, blink = ac === 'eat' || ac === 'pet' || ac === 'laugh' || ac === 'heart' || ac === 'clap' || stretch > 0.5 ? 0.2 : bl < 0.12 ? 0.15 : 1;
  drawMesh(B.eyes, M.mul(M.mul(head, M.tr(0, 0, 0)), M.sc(1, blink, 1)));
  // 입: 말할 때 벙긋벙긋, 웃을 때·춤출 때 벌리고, 기쁠 때 입꼬리 올리기
  const talkO = ex.talk ? Math.max(0, Math.sin(T * 13 + seed)) * (0.5 + 0.5 * Math.sin(T * 5.3)) : 0, open = ac === 'laugh' ? 0.8 + Math.sin(at * 20) * 0.2 : ac === 'eat' ? Math.max(0, Math.sin(at * 11)) * 0.7 : ac === 'dance' || ac === 'hold' ? 0.55 : ac === 'heart' ? 0.35 : air ? 0.4 : talkO;
  if (open > 0.08) drawMesh(B.mouthO, M.mul(head, M.mul(M.tr(0, -0.222, 0), M.mul(M.sc(1, Math.min(1.3, open + 0.2), 1), M.tr(0, 0.222, 0)))));
  else if (ac === 'clap' || ac === 'pet' || ex.wave || ex.happy || stretch > 0.3) drawMesh(B.smile, head);
}
let lastPV = null;
// 💡 가까운 등불 8개 (집 안이면 빛나는 가구)
const lampBuf = new Float32Array(32);
function setLights(L) {
  lampBuf.fill(0); let src = [], k = 0;
  if (indoor) { src = homeItems().filter(o => C.ITEMS[o.kind].light).map(o => C.ITEMS[o.kind].layer === 'wall' ? [cellX(o.x), 2.1, wallZ() + 0.4, C.ITEMS[o.kind].light] : [cellX(o.x), 1.1, cellZ(o.y), C.ITEMS[o.kind].light]).concat(roomLights).map(l => [...l, (l[0] - me3.x) ** 2 + (l[2] - me3.z) ** 2]).sort((a, b) => a[4] - b[4]); k = 0.35 + cur.emit * 0.65; }
  else { src = lamps.concat(PL === 'valley' ? yardLamps : [], PL === 'cave' || PL === 'dgn' ? [[me3.x, groundY(me3.x, me3.z) + 2.6, me3.z, 0.4]] : []).map(l => [l[0], l[1], l[2], l[3] || 1, (l[0] - me3.x) ** 2 + (l[2] - me3.z) ** 2]).sort((a, b) => a[4] - b[4]).slice(0, 8); k = Math.max(0, cur.emit - 0.08); }
  src.slice(0, 8).forEach((l, i) => lampBuf.set([l[0], l[1], l[2], l[3]], i * 4));
  if (L.uLamp) gl.uniform4fv(L.uLamp, lampBuf); if (L.uLampK) gl.uniform1f(L.uLampK, k);
}
const myMv = () => { const s = Math.hypot(me3.vx, me3.vz); return s > 0.4 && !me3.jy ? (s > 5.2 ? 2 : 1) : 0; };
const myEx = () => ({ lk: myLook, wave: !!(myEm && performance.now() - myEm.at < 1800 && (myEm.e === '👋' || myEm.e === '❤️')), swing: chop ? chop.t / 0.35 : net ? net.t / 0.45 : null, tool: chop ? (chop.res === 'stone' ? 'pick' : chop.res === 'sword' ? 'sword' : 'axe') : net ? 'net' : null, look: fishing ? 0.25 : 0, ac: act3 ? act3.k : fishing ? (fishing.phase === 'bite' ? 'bite' : 'fish') : '', at: act3 ? act3.t : nowT, idle: idleT, bike, talk: myTalk(), happy: hand });
function myTalk() { const o = OH(), me = o.others().find(p => p.name === o.me().name); return !!(me && me.say && o.now() - (me.sayAt || 0) < 2200); }
// 🎥 카메라 느낌: 부드럽게 돌기 · 걸음 흔들림 · 옆걸음 기울기 · 착지 · 달릴 때 시야 넓게
const camFx = { yaw: null, pitch: 0, fov: 1.15, roll: 0, land: 0 };
function camFxTick(dt) {
  if (camFx.yaw == null || Math.abs(Math.atan2(Math.sin(me3.yaw - camFx.yaw), Math.cos(me3.yaw - camFx.yaw))) > 1.2) { camFx.yaw = me3.yaw; camFx.pitch = me3.pitch; }
  const k = Math.min(1, dt * 22);
  camFx.yaw += Math.atan2(Math.sin(me3.yaw - camFx.yaw), Math.cos(me3.yaw - camFx.yaw)) * k; camFx.pitch += (me3.pitch - camFx.pitch) * k;
  const spd = Math.hypot(me3.vx || 0, me3.vz || 0), rt = [Math.cos(me3.yaw), -Math.sin(me3.yaw)], lat = ((me3.vx || 0) * rt[0] + (me3.vz || 0) * rt[1]) / 7.5;
  const runK = !bike && !boat && spd > 5 ? 1 : 0;
  camFx.fov += ((1.15 + runK * 0.08 + (bike ? 0.05 : 0)) - camFx.fov) * Math.min(1, dt * 4);
  const want = (cam3 ? 0.35 : 1) * (Math.sin(me3.bob * 0.5) * 0.012 * Math.min(1, spd / 3) - lat * 0.035) + (boat ? Math.sin(performance.now() / 900) * 0.025 : 0);
  camFx.roll += (want - camFx.roll) * Math.min(1, dt * 8);
  camFx.land = Math.max(0, camFx.land - dt);
}
// 1인칭: 내 손이 화면 아래에 보여요
function drawFPHands(drawMesh, T) {
  if (cam3 || boat || bike || !figs.b2 && !bodyParts()) return;
  const B = bodyParts(), LK = lookOf(myLook), col = hex(OH().me().color), short = LK.os === 0 || LK.os === 2;
  const spd = Math.hypot(me3.vx || 0, me3.vz || 0), mvK = Math.min(1, spd / 3.6), run = spd > 5;
  const C = M.mul(M.mul(M.tr(camP[0], camP[1], camP[2]), M.rotY(camFx.yaw)), M.rotX(camFx.pitch));
  const sw = act3 && act3.k ? Math.sin(Math.min(1, (act3.t || 0) * 2.2) * Math.PI) : 0, swing = me3.swingT > 0 ? Math.sin(me3.swingT / 0.35 * Math.PI) : 0;
  for (const sd of [-1, 1]) {
    const ph = me3.bob * 0.5 + (sd > 0 ? 0 : Math.PI), by = Math.sin(ph) * 0.025 * mvK * (run ? 1.8 : 1) + Math.sin(T * 1.6) * 0.004, bz = Math.cos(ph) * 0.04 * mvK * (run ? 1.6 : 1);
    const act = sd > 0 ? Math.max(sw, swing) : sw * 0.5;
    const base = M.mul(C, M.tr(sd * 0.22, -0.11 + by + act * 0.08, -0.22 + bz - act * 0.12));
    const fm = M.mul(M.mul(M.mul(base, M.rotX(1.38 + act * 0.5 - mvK * 0.08)), M.rotZ(-sd * 0.22)), M.rotY(sd * 0.25));
    drawMesh(short ? B.foreSk : B.fore, fm, short ? undefined : col);
    if (!short) drawMesh(B.upper, M.mul(M.mul(fm, M.tr(0, 0.29, 0)), M.sc(0.95, 0.4, 0.95)), col);
    drawMesh(B.hand, M.mul(M.mul(fm, M.tr(0, -0.25, 0)), M.rotY(sd * 0.4)));
  }
}
// 🔊 입체 소리: 물소리·바람·새·풀벌레·모닥불이 방향과 거리에 따라 들려요 · 발소리는 바닥에 따라
const SND = { on: false, t: 0, birdT: 2, crT: 0, fireT: 0 };
window.__snd = () => ({ prints: prints.length, on: SND.on, st: SND.a && SND.a.state, surf: surfaceAt(me3.x, me3.z), water: SND.on ? +SND.water.g.gain.value.toFixed(3) : 0, wind: SND.on ? +SND.wind.g.gain.value.toFixed(3) : 0 });
function sndNoise(a) {
  if (SND.noise) return SND.noise;
  const n = a.sampleRate * 2, b = a.createBuffer(1, n, a.sampleRate), d = b.getChannelData(0); let p = 0;
  for (let i = 0; i < n; i++) { const w = Math.random() * 2 - 1; p = 0.97 * p + 0.03 * w; d[i] = w * 0.5 + p * 2.2; }
  return (SND.noise = b);
}
function sndPanner(a, ref = 3, max = 60) { const p = a.createPanner(); p.panningModel = 'HRTF'; p.distanceModel = 'inverse'; p.refDistance = ref; p.maxDistance = max; p.rolloffFactor = 1.2; return p; }
function sndSetPos(p, x, y, z, a) { if (p.positionX) { p.positionX.setTargetAtTime(x, a.currentTime, 0.1); p.positionY.setTargetAtTime(y, a.currentTime, 0.1); p.positionZ.setTargetAtTime(z, a.currentTime, 0.1); } else p.setPosition(x, y, z); }
function sndLoop(a, type, f, q, panned) {
  const s = a.createBufferSource(); s.buffer = sndNoise(a); s.loop = true; s.loopStart = Math.random();
  const fl = a.createBiquadFilter(); fl.type = type; fl.frequency.value = f; fl.Q.value = q;
  const g = a.createGain(); g.gain.value = 0; s.connect(fl); fl.connect(g);
  let pn = null; if (panned) { pn = sndPanner(a, 4, 80); g.connect(pn); pn.connect(SND.out); } else g.connect(SND.out);
  s.start(); return { s, fl, g, pn };
}
function sndStart() {
  const o = OH(); let a; try { a = o.audio(); } catch (e) { return false; }
  if (a.state === 'suspended') return false;
  SND.a = a; SND.out = a.createGain(); SND.out.gain.value = 0; SND.out.connect(a.destination);
  SND.water = sndLoop(a, 'bandpass', 900, 0.7, true);
  SND.water2 = sndLoop(a, 'highpass', 2200, 0.5, true);
  SND.wind = sndLoop(a, 'lowpass', 380, 0.9, false);
  SND.on = true; return true;
}
// 가장 가까운 물 위치
function sndWaterPt() {
  if (indoor || SPECIAL3()) return null;
  let best = null; const me = [me3.x, me3.z];
  const take = (x, z, k) => { const d = Math.hypot(x - me[0], z - me[1]) / k; if (!best || d < best.d) best = { x, z, d, k }; };
  if (PL === 'beach') take(me3.x, Math.min(me3.z, 2), 2.2);
  else { const dx = me3.x - LAKE.x, dz = me3.z - LAKE.z, l = Math.hypot(dx / 1.2, dz) || 1, r = 15 * LAKE.r; take(LAKE.x + dx / l * r * 1.2 / 1.2, LAKE.z + dz / l * r, 0.8); }
  if (PL === 'valley' && me3.x < -50) {
    let m = null; for (let i = 0; i + 1 < STREAM3.length; i++) { const [ax, az] = STREAM3[i], [bx, bz] = STREAM3[i + 1], dx = bx - ax, dz = bz - az, t = Math.max(0, Math.min(1, ((me[0] - ax) * dx + (me[1] - az) * dz) / (dx * dx + dz * dz))), x = ax + dx * t, z = az + dz * t, d = Math.hypot(x - me[0], z - me[1]); if (!m || d < m.d) m = { x, z, d }; }
    if (m) take(m.x, m.z, 1.6);
  }
  return best;
}
function sndTick(dt, T) {
  const o = OH();
  if (!SND.on) { if (o.sound() && open) sndStart(); if (!SND.on) return; }
  const a = SND.a, now = a.currentTime, want = o.sound() && open ? 1 : 0;
  SND.out.gain.setTargetAtTime(want * 0.9, now, 0.4);
  if (!want) return;
  // 듣는 사람 (카메라 방향)
  const L = a.listener, yaw = camFx.yaw == null ? me3.yaw : camFx.yaw, fx = -Math.sin(yaw), fz = -Math.cos(yaw);
  if (L.positionX) { L.positionX.value = camP[0]; L.positionY.value = camP[1]; L.positionZ.value = camP[2]; L.forwardX.value = fx; L.forwardY.value = 0; L.forwardZ.value = fz; L.upX.value = 0; L.upY.value = 1; L.upZ.value = 0; }
  else { L.setPosition(camP[0], camP[1], camP[2]); L.setOrientation(fx, 0, fz, 0, 1, 0); }
  // 물
  const wp = sndWaterPt(), night = cur.stars || 0;
  if (wp) {
    const sea = PL === 'beach', st = wp.k === 1.6, wave = sea ? 0.55 + 0.45 * Math.sin(T * 0.55) : st ? 0.8 + 0.2 * Math.sin(T * 7.3) * Math.sin(T * 3.1) : 0.6;
    sndSetPos(SND.water.pn, wp.x, groundY(wp.x, wp.z) + 0.2, wp.z, a); sndSetPos(SND.water2.pn, wp.x, groundY(wp.x, wp.z) + 0.2, wp.z, a);
    SND.water.fl.frequency.setTargetAtTime(sea ? 520 + wave * 380 : st ? 1100 + Math.sin(T * 5.7) * 300 : 700, now, 0.1);
    SND.water.g.gain.setTargetAtTime((sea ? 0.5 : st ? 0.32 : 0.12) * wave, now, 0.2);
    SND.water2.g.gain.setTargetAtTime((sea ? 0.06 * wave * wave : st ? 0.07 : 0.015), now, 0.2);
  } else { SND.water.g.gain.setTargetAtTime(0, now, 0.3); SND.water2.g.gain.setTargetAtTime(0, now, 0.3); }
  // 바람: 높은 곳·눈마을·산은 더 세게
  const hi = indoor ? 0 : Math.max(0, groundY(me3.x, me3.z) - 2) * 0.06, gust = 0.5 + 0.5 * Math.sin(T * 0.23) * Math.sin(T * 0.61 + 1);
  const wv = indoor ? 0.015 : (0.05 + hi + (PL === 'snow' || PL === 'mount' ? 0.06 : 0) + (cur.rain ? 0.05 : 0)) * (0.4 + gust);
  SND.wind.g.gain.setTargetAtTime(Math.min(0.35, wv), now, 0.5); SND.wind.fl.frequency.setTargetAtTime(260 + gust * 420 + hi * 900, now, 0.5);
  if (indoor || SPECIAL3()) return;
  // 새 (낮) · 풀벌레 (밤)
  SND.birdT -= dt;
  if (SND.birdT < 0 && night < 0.5 && PL !== 'snow') {
    SND.birdT = 1.5 + Math.random() * 4.5;
    const an = Math.random() * 6.283, r = 6 + Math.random() * 18; sndBird(a, me3.x + Math.cos(an) * r, groundY(me3.x, me3.z) + 4 + Math.random() * 4, me3.z + Math.sin(an) * r, PL === 'beach');
  }
  SND.crT -= dt;
  if (SND.crT < 0 && night > 0.5 && SEA !== 'winter' && PL !== 'snow') { SND.crT = 0.6 + Math.random() * 1.6; const an = Math.random() * 6.283, r = 3 + Math.random() * 10; sndCricket(a, me3.x + Math.cos(an) * r, groundY(me3.x, me3.z) + 0.2, me3.z + Math.sin(an) * r); }
  // 모닥불 타닥
  if (camp && Math.hypot(camp[0] - me3.x, camp[2] - me3.z) < 18) { SND.fireT -= dt; if (SND.fireT < 0) { SND.fireT = 0.05 + Math.random() * 0.3; sndClick(a, camp[0], camp[1] + 0.4, camp[2], 0.05 + Math.random() * 0.12, 2400 + Math.random() * 2500); } }
}
function sndAt(a, x, y, z, ref = 3) { const p = sndPanner(a, ref, 70); sndSetPos(p, x, y, z, a); p.connect(SND.out); return p; }
function sndBird(a, x, y, z, gull) {
  const p = sndAt(a, x, y, z, 5), t0 = a.currentTime, n = gull ? 2 : 2 + Math.floor(Math.random() * 5), base = gull ? 900 : 2600 + Math.random() * 1800;
  for (let i = 0; i < n; i++) {
    const o = a.createOscillator(), g = a.createGain(), t = t0 + i * (gull ? 0.32 : 0.11 + Math.random() * 0.06), len = gull ? 0.28 : 0.07 + Math.random() * 0.06;
    o.type = gull ? 'sawtooth' : 'sine'; o.frequency.setValueAtTime(base * (gull ? 1 : 1 + Math.random() * 0.3), t); o.frequency.exponentialRampToValueAtTime(base * (gull ? 0.7 : 1.35 + Math.random() * 0.4), t + len);
    g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(gull ? 0.035 : 0.06, t + 0.01); g.gain.exponentialRampToValueAtTime(0.0005, t + len);
    if (gull) { const f = a.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = 1800; o.connect(f); f.connect(g); } else o.connect(g);
    g.connect(p); o.start(t); o.stop(t + len + 0.02);
  }
}
function sndCricket(a, x, y, z) {
  const p = sndAt(a, x, y, z, 2), t0 = a.currentTime, f = 4200 + Math.random() * 600;
  for (let i = 0; i < 3; i++) { const o = a.createOscillator(), g = a.createGain(), t = t0 + i * 0.07; o.frequency.value = f; g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(0.025, t + 0.005); g.gain.exponentialRampToValueAtTime(0.0003, t + 0.045); o.connect(g); g.connect(p); o.start(t); o.stop(t + 0.06); }
}
function sndClick(a, x, y, z, vol, f) {
  const p = sndAt(a, x, y, z, 2), s = a.createBufferSource(); s.buffer = sndNoise(a); const fl = a.createBiquadFilter(); fl.type = 'bandpass'; fl.frequency.value = f; fl.Q.value = 1.2;
  const g = a.createGain(), t = a.currentTime; g.gain.setValueAtTime(vol, t); g.gain.exponentialRampToValueAtTime(0.0005, t + 0.04);
  s.connect(fl); fl.connect(g); g.connect(p); s.start(t, Math.random()); s.stop(t + 0.05);
}
// 바닥 종류
function surfaceAt(x, z) {
  if (indoor) return 'wood';
  if (onBridge(x, z) != null || onDeck(x, z)) return 'wood';
  if (PL === 'muse') return 'stone'; if (PL === 'cave' || PL === 'dgn') return 'stone';
  const h = height(x, z);
  if (h < 0.25) return 'water';
  if (PL === 'beach' && z < 30) return 'sand';
  if (PL === 'snow' || (SEA === 'winter' && PL !== 'beach' && pathDist(x, z) > 1.6)) return 'snow';
  if (pathDist(x, z) < 1.8 || trailD(x, z) < 1.4) return 'dirt';
  return 'grass';
}
function footstepSnd(kind, vol = 1) {
  const o = OH(); if (!o.sound()) return; let a; try { a = o.audio(); } catch (e) { return; }
  const P = { grass: [1400, 0.6, 0.09, 0.07, 'bandpass'], dirt: [600, 0.8, 0.07, 0.09, 'lowpass'], snow: [2600, 0.5, 0.16, 0.06, 'bandpass'], sand: [3200, 0.4, 0.13, 0.05, 'highpass'], wood: [350, 1.5, 0.07, 0.14, 'bandpass'], stone: [900, 1.2, 0.05, 0.12, 'bandpass'], water: [1500, 0.7, 0.22, 0.09, 'bandpass'] }[kind] || [800, 1, 0.08, 0.08, 'lowpass'];
  const t = a.currentTime, s = a.createBufferSource(); s.buffer = sndNoise(a); s.playbackRate.value = 0.8 + Math.random() * 0.4;
  const fl = a.createBiquadFilter(); fl.type = P[4]; fl.frequency.value = P[0] * (0.85 + Math.random() * 0.3); fl.Q.value = P[1];
  const g = a.createGain(); g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(P[3] * vol, t + (kind === 'snow' ? 0.03 : 0.008)); g.gain.exponentialRampToValueAtTime(0.0005, t + P[2]);
  s.connect(fl); fl.connect(g); g.connect(a.destination); s.start(t, Math.random() * 1.5); s.stop(t + P[2] + 0.05);
  if (kind === 'wood') { const oc = a.createOscillator(), g2 = a.createGain(); oc.frequency.value = 140 + Math.random() * 30; g2.gain.setValueAtTime(0.05 * vol, t); g2.gain.exponentialRampToValueAtTime(0.0005, t + 0.09); oc.connect(g2); g2.connect(a.destination); oc.start(t); oc.stop(t + 0.1); }
  if (kind === 'water') { for (let i = 0; i < 2; i++) { const oc = a.createOscillator(), g2 = a.createGain(), tt = t + 0.02 + i * 0.05; oc.frequency.setValueAtTime(500 + Math.random() * 400, tt); oc.frequency.exponentialRampToValueAtTime(1200, tt + 0.06); g2.gain.setValueAtTime(0.02 * vol, tt); g2.gain.exponentialRampToValueAtTime(0.0003, tt + 0.07); oc.connect(g2); g2.connect(a.destination); oc.start(tt); oc.stop(tt + 0.08); } }
}
// 🕊️ 살아있는 세상: 하늘을 도는 새 떼 · 눈/모래 위 발자국 · 물보라
let prints = [], splash = [], flocks = null, flockPl = '';
function addPrint(x, z, face, side) { prints.push({ x: x + Math.cos(face) * side * 0.13, z: z - Math.sin(face) * side * 0.13, f: face, t: nowT, pl: PL }); if (prints.length > 160) prints.shift(); }
function addSplash(x, y, z, n = 14, pow = 1) { for (let i = 0; i < n; i++) { const a = Math.random() * 6.283, s = (0.6 + Math.random() * 1.6) * pow; splash.push({ x, y, z, vx: Math.cos(a) * s, vz: Math.sin(a) * s, vy: (2 + Math.random() * 2.5) * pow, t: 0 }); } if (splash.length > 300) splash.splice(0, splash.length - 300); }
function birdMeshes() {
  if (figs.bird3) return figs.bird3;
  const body = mk3(q => { q.sphere(0, 0, 0, 0.09, [1, 1, 1], 0.8, 8, 0.8); q.sphere(0, 0.03, -0.1, 0.055, [1, 1, 1], 1, 8); q.box(0, 0.02, -0.17, 0.025, 0.02, 0.05, [1, 0.75, 0.3]); q.box(0, 0, 0.13, 0.08, 0.01, 0.1, [0.85, 0.85, 0.85]); });
  const wing = mk3(q => { q.tri([0, 0, -0.05], [0.32, 0.02, 0.02], [0, 0, 0.07], [1, 1, 1]); q.tri([0, 0, -0.05], [0, 0, 0.07], [0.32, 0.02, 0.02], [0.9, 0.9, 0.9]); });
  return (figs.bird3 = { body, wing });
}
function flocksInit() {
  flockPl = PL; flocks = [];
  if (SPECIAL3() || indoor) return;
  const n = PL === 'snow' ? 1 : 3;
  for (let f = 0; f < n; f++) {
    const cx = (Math.random() - 0.5) * 80, cz = (Math.random() - 0.5) * 80, r = 18 + Math.random() * 25, h = 14 + Math.random() * 10, sp = (0.08 + Math.random() * 0.06) * (Math.random() < 0.5 ? 1 : -1), birds = [];
    const k = 5 + Math.floor(Math.random() * 6);
    for (let i = 0; i < k; i++) birds.push({ o: i * 0.035 + Math.random() * 0.02, dy: (Math.random() - 0.5) * 2, dr: (Math.random() - 0.5) * 3, ph: Math.random() * 9 });
    flocks.push({ cx, cz, r, h, sp, a: Math.random() * 6.283, birds, col: PL === 'beach' ? [0.97, 0.97, 0.97] : PL === 'mount' ? [0.35, 0.3, 0.28] : [0.4, 0.36, 0.33] });
  }
}
function aliveDraw(drawMesh, T, dt) {
  if (indoor) return;
  // 새 떼 (낮에만 · 밤엔 둥지로)
  if (flockPl !== PL || !flocks) flocksInit();
  const day = 1 - (cur.stars || 0);
  if (day > 0.3 && gfxHi !== null) {
    const BM = birdMeshes();
    for (const F of flocks) {
      F.a += F.sp * dt; const wob = Math.sin(T * 0.13 + F.cx) * 0.4;
      for (const b of F.birds) {
        const a = F.a - b.o * Math.sign(F.sp), r = F.r + b.dr + Math.sin(T * 0.3 + b.ph) * 2, x = F.cx + Math.cos(a) * r, z = F.cz + Math.sin(a) * r, y = F.h + b.dy + Math.sin(T * 0.5 + b.ph) * 1.2 + wob * 3;
        const ry = Math.atan2(-(-Math.sin(a) * Math.sign(F.sp)), -(Math.cos(a) * Math.sign(F.sp))), flap = Math.sin(T * 11 + b.ph * 3) * (Math.sin(T * 0.7 + b.ph) > -0.3 ? 0.7 : 0.08);
        const base = M.mul(M.mul(M.tr(x, y, z), M.rotY(ry)), M.rotZ(-Math.sign(F.sp) * 0.25));
        drawMesh(BM.body, M.mul(base, M.sc(1.4, 1.4, 1.4)), F.col);
        for (const sd of [-1, 1]) drawMesh(BM.wing, M.mul(M.mul(M.mul(base, M.sc(sd * 1.4, 1.4, 1.4)), M.rotZ(flap)), M.tr(0.02, 0, 0)), F.col.map(v => v * 0.92));
      }
    }
  }
  // 발자국 (눈·모래 · 1분 동안 남아요)
  const L = P_LIT.u; if (!L.uAlpha) return;
  const rec0 = shRec; shRec = false;
  gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
  for (const p of prints) {
    if (p.pl !== PL) continue; const age = nowT - p.t; if (age > 60 || age < 0) continue;
    const y = height(p.x, p.z) + 0.1;
    gl.uniform1f(L.uAlpha, 0.6 * (1 - age / 60));
    drawMesh(figs.shadow, M.mul(M.mul(M.tr(p.x, y, p.z), M.rotY(p.f)), M.sc(0.09, 1, 0.16)), PL === 'beach' ? [0.42, 0.33, 0.22] : [0.38, 0.45, 0.62]);
  }
  gl.enable(gl.DEPTH_TEST);
  gl.uniform1f(L.uAlpha, 1); gl.depthMask(true); gl.disable(gl.BLEND); shRec = rec0;
}
function alivePts(pts, dt) {
  for (const s of splash) { s.t += dt; s.vy -= 9.8 * dt; s.x += s.vx * dt; s.y += s.vy * dt; s.z += s.vz * dt; if (s.t < 1.2 && s.y > -0.5) pts.push(s.x, s.y, s.z, 0.85, 0.93, 1, 0.75 * (1 - s.t / 1.2), 0.12); }
  splash = splash.filter(s => s.t < 1.2 && s.y > -0.5);
}
// 🥽 VR 헤드셋으로 들어가기 (브라우저가 WebXR을 지원할 때만 버튼이 보여요)
let xrS = null, xrRef = null, xrView = null, xrCam3 = true, xrTurn = 0;
async function xrSetup() {
  const b = document.getElementById('walkVR'); if (!b) return;
  b.style.display = 'none';
  try { if (navigator.xr && await navigator.xr.isSessionSupported('immersive-vr')) { b.style.display = ''; b.onclick = xrEnter; } } catch (e) { }
}
async function xrEnter() {
  if (xrS) { xrS.end(); return; }
  try {
    const s = await navigator.xr.requestSession('immersive-vr', { optionalFeatures: ['local-floor'] });
    await gl.makeXRCompatible();
    s.updateRenderState({ baseLayer: new XRWebGLLayer(s, gl), depthNear: 0.1, depthFar: 400 });
    try { xrRef = await s.requestReferenceSpace('local-floor'); xrRef.floor = true; } catch (e) { xrRef = await s.requestReferenceSpace('local'); }
    xrS = s; xrCam3 = cam3; cam3 = false; cancelAnimationFrame(raf);
    s.addEventListener('end', () => { xrS = null; xrView = null; cam3 = xrCam3; for (const k of ['w', 'a', 's', 'd', 'shift']) keys.delete(k); gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.disable(gl.SCISSOR_TEST); if (open) { cancelAnimationFrame(raf); raf = requestAnimationFrame(frame); } say('👓 VR에서 나왔어요'); });
    s.requestAnimationFrame(xrFrame);
    say('🥽 VR로 들어왔어요 · 왼쪽 스틱 걷기, 오른쪽 스틱 돌기, 트리거 행동');
  } catch (e) { say('🥽 VR을 시작하지 못했어요'); console.warn(e); }
}
function xrPads(s, dt) {
  let mx = 0, my = 0, tx = 0, run = false, trig = false;
  for (const src of s.inputSources) { const g = src.gamepad; if (!g) continue; const ax = g.axes, x = ax.length >= 4 ? ax[2] : ax[0] || 0, y = ax.length >= 4 ? ax[3] : ax[1] || 0;
    if (src.handedness === 'right') { tx = x; trig = trig || (g.buttons[0] && g.buttons[0].pressed); run = run || (g.buttons[1] && g.buttons[1].pressed); } else { mx = x; my = y; run = run || (g.buttons[3] && g.buttons[3].pressed); } }
  const set = (k, on) => on ? keys.add(k) : keys.delete(k);
  set('w', my < -0.35); set('s', my > 0.35); set('a', mx < -0.35); set('d', mx > 0.35); set('shift', run);
  if (Math.abs(tx) > 0.5) { if (xrTurn <= 0) { me3.yaw -= Math.sign(tx) * Math.PI / 6; xrTurn = 0.35; } } xrTurn -= dt;
  if (trig && !xrPads.t) { try { interact(); } catch (e) { } } xrPads.t = trig;
}
function xrFrame(t, fr) {
  const s = fr.session; if (!xrS) return;
  s.requestAnimationFrame(xrFrame);
  const pose = fr.getViewerPose(xrRef); if (!pose || !open) return;
  xrPads(s, 1 / 72);
  const layer = s.renderState.baseLayer;
  gl.bindFramebuffer(gl.FRAMEBUFFER, layer.framebuffer); gl.enable(gl.SCISSOR_TEST);
  pose.views.forEach((v, i) => {
    const vp = layer.getViewport(v);
    xrView = { first: i === 0, proj: new Float32Array(v.projectionMatrix), inv: new Float32Array(v.transform.inverse.matrix), head: v.transform.position, vp: [vp.x, vp.y, vp.width, vp.height], fb: layer.framebuffer, floor: !!xrRef.floor };
    gl.scissor(vp.x, vp.y, vp.width, vp.height);
    frame(t);
  });
  gl.disable(gl.SCISSOR_TEST); xrView = null;
}
function frame(tMs) {
  if (!open) return;
  if (xrS && !xrView) return;
  nowT = (tMs - t0) / 1000;
  const dt = Math.min(0.05, (tMs - lastT) / 1000); lastT = tMs;
  const T = (tMs - t0) / 1000;
  if (!xrView || xrView.first) { update(dt); camFxTick(dt); try { sndTick(dt, T); } catch (e) { } }
  for (const s of mates3()) { s.x = lerp(s.x, s.tx, Math.min(1, dt * 6)); s.z = lerp(s.z, s.tz, Math.min(1, dt * 6)); s.ry = s.try; s.ph += dt * (s.mv ? (s.mv >= 2 ? 13 : 9) : 0); }
  const W = xrView ? xrView.vp[2] : cv.width, H = xrView ? xrView.vp[3] : cv.height;
  ppTarget = null; ppVP = [0, 0, W, H]; gl.bindFramebuffer(gl.FRAMEBUFFER, xrView ? xrView.fb : ppBegin(W, H));
  if (xrView) gl.viewport(...xrView.vp); else gl.viewport(0, 0, W, H);
  gl.clearColor(...cur.fog, 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
  const fov = camFx.fov, asp = W / H;
  let proj = M.persp(fov, asp, 0.1, 400);
  { // 패널이 열려 있으면 화면 중심을 왼쪽 빈 곳으로 옮겨 내 모습이 가려지지 않게
    const pe = document.getElementById('walkPanel'), want = pe && !pe.classList.contains('hide') && cv.clientWidth ? Math.min(0.6, (pe.offsetWidth + 12) / cv.clientWidth) : 0;
    frame.shift = (frame.shift || 0) + (want - (frame.shift || 0)) * Math.min(1, dt * 6); if (Math.abs(frame.shift) > 0.002) { proj = proj.slice ? proj.slice() : proj; proj[8] += frame.shift; } }
  const shk = shake > 0 ? Math.sin(T * 55) * shake * 0.03 : 0, dip = digAnim > 0 ? Math.sin(digAnim / 0.7 * Math.PI) * 0.25 : 0;
  camP = [me3.x, me3.y, me3.z];
  if (cam3) {
    const cp = Math.cos(camFx.pitch), d = [-Math.sin(camFx.yaw) * cp, Math.sin(camFx.pitch), -Math.cos(camFx.yaw) * cp], dist = boat ? 5 : bike ? 4 : indoor ? 3.4 : 3.5;
    let dd = dist;
    if (!indoor) { const near = treeList.filter(t => Math.abs(t.x - me3.x) < dist + 3 && Math.abs(t.z - me3.z) < dist + 3);
      for (let i = 1; i <= 10 && near.length; i++) { const k = dist * i / 10, x = me3.x - d[0] * k, y = me3.y + 0.25 - d[1] * k, z = me3.z - d[2] * k;
        if (near.some(t => { const h = Math.hypot(x - t.x, z - t.z); return h < 0.6 * t.s || (h < (t.kind === 'pine' || t.kind === 'snowpine' ? 1.6 : 2.3) * t.s && y > t.y + 1.3 * t.s && y < t.y + 6 * t.s); })) { dd = Math.max(0.9, dist * (i - 1) / 10); break; } } }
    camFx.dist = camFx.dist == null ? dd : camFx.dist + (dd - camFx.dist) * (dd < camFx.dist ? 0.5 : 0.06);
    let cx = me3.x - d[0] * camFx.dist, cy = me3.y + 0.25 - d[1] * camFx.dist, cz = me3.z - d[2] * camFx.dist;
    const gy = indoor ? 0.45 : Math.max(height(cx, cz), onDeck(cx, cz) ? 0.42 : -9, 0) + 0.45; if (cy < gy) cy = gy;
    if (indoor) { const B = roomB(); cx = Math.max(B.X0 + 0.4, Math.min(B.X1 - 0.4, cx)); cz = Math.max(B.Z0 + 0.4, Math.min(5.35, cz)); cy = Math.min(3.1, cy); }
    else if (PL === 'muse') { cx = Math.max(-17.1, Math.min(17.1, cx)); cz = Math.max(-25.1, Math.min(11.0, cz)); cy = Math.min(4.6, cy); } // 전시관 벽 밖으로 카메라가 나가지 않게
    camP = [cx, cy, cz];
  }
  const landDip = camFx.land > 0 ? -Math.sin(camFx.land / 0.28 * Math.PI) * 0.09 : 0;
  if (landDip) camP = [camP[0], camP[1] + landDip, camP[2]];
  let view = M.mul(M.mul(M.mul(M.rotZ(camFx.roll), M.rotX(-camFx.pitch + dip)), M.rotY(-camFx.yaw + shk)), M.tr(-camP[0], -camP[1], -camP[2]));
  let skyYaw = camFx.yaw, skyPitch = camFx.pitch, skyTan = Math.tan(fov / 2), skyAsp = asp;
  if (xrView) { const base = [me3.x, groundY(me3.x, me3.z) + (xrView.floor ? 0 : 1.6), me3.z], W2 = M.mul(M.tr(base[0], base[1], base[2]), M.rotY(me3.yaw)), h = M.apply(W2, xrView.head.x, xrView.head.y, xrView.head.z); camP = [h[0], h[1], h[2]];
    view = M.mul(xrView.inv, M.mul(M.rotY(-me3.yaw), M.tr(-base[0], -base[1], -base[2]))); proj = xrView.proj;
    const fx = -view[2], fy = -view[6], fz = -view[10]; skyYaw = Math.atan2(-fx, -fz); skyPitch = Math.asin(Math.max(-1, Math.min(1, fy))); skyTan = 1 / proj[5]; skyAsp = proj[5] / proj[0]; }
  const PV = M.mul(proj, view); lastPV = PV;
  const sun = (() => { const l = Math.hypot(...cur.sun); return cur.sun.map(v => v / l); })();
  { const sp = M.apply(PV, camP[0] + sun[0] * 150, camP[1] + sun[1] * 150, camP[2] + sun[2] * 150); if (sp[3] > 0 && !indoor && sun[1] > -0.02) { const sx = sp[0] / sp[3] * 0.5 + 0.5, sy = sp[1] / sp[3] * 0.5 + 0.5, on = 1 - sstep(0.1, 0.55, Math.max(Math.abs(sx - 0.5), Math.abs(sy - 0.5)) - 0.5); ppSun = [sx, sy, on * (1 - cur.stars) * (0.45 + 0.75 * (1 - sstep(0.15, 0.7, sun[1])))]; } else ppSun = [0, 0, 0]; }
  // 하늘
  gl.disable(gl.DEPTH_TEST);
  gl.useProgram(P_SKY.p);
  gl.bindBuffer(gl.ARRAY_BUFFER, skyBuf); gl.enableVertexAttribArray(P_SKY.a.aP); gl.vertexAttribPointer(P_SKY.a.aP, 2, gl.FLOAT, false, 0, 0);
  const U = P_SKY.u;
  bowK += ((rainGap() && !indoor && cur.stars < 0.3 ? 1 : 0) - bowK) * 0.02;
  gl.uniform1f(U.uYaw, skyYaw); gl.uniform1f(U.uPitch, skyPitch); gl.uniform1f(U.uTan, skyTan); gl.uniform1f(U.uAsp, skyAsp); if (U.uShift) gl.uniform1f(U.uShift, xrView ? 0 : (frame.shift || 0)); gl.uniform1f(U.uT, T);
  gl.uniform3fv(U.uTop, cur.top); gl.uniform3fv(U.uHor, cur.hor); gl.uniform3fv(U.uSun, sun); gl.uniform3fv(U.uDisc, cur.disc); gl.uniform1f(U.uStars, cur.stars); gl.uniform3fv(U.uFog, cur.fog); if (U.uBow) gl.uniform1f(U.uBow, bowK); gl.uniform3fv(U.uGndM, cur.sky.map((v, i) => v * [0.55, 0.75, 0.6][i]));
  gl.drawArrays(gl.TRIANGLES, 0, 3);
  gl.disableVertexAttribArray(P_SKY.a.aP);
  // 땅 · 나무
  gl.enable(gl.DEPTH_TEST); gl.enable(gl.CULL_FACE); gl.cullFace(gl.BACK); gl.frontFace(gl.CCW);
  gl.disable(gl.CULL_FACE);   // 손으로 만든 모양들이 방향이 섞여 있어서 양면으로
  shadowPass(sun, T, dt);
  gl.useProgram(P_LIT.p);
  const L = P_LIT.u;
  gl.uniformMatrix4fv(L.uPV, false, PV); gl.uniform1f(L.uT, T);
  if (L.uShOn) { gl.uniform1f(L.uShOn, shLV ? shK : 0); if (shLV) { gl.uniformMatrix4fv(L.uLV, false, shLV); gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, SHD.tex); gl.uniform1i(L.uShadow, 1); gl.activeTexture(gl.TEXTURE0); gl.uniform1f(L.uShTx, 1 / SH_N); } }
  gl.uniform3fv(L.uSun, sun); gl.uniform3fv(L.uSunC, cur.sunC); gl.uniform3fv(L.uSky, cur.sky); gl.uniform3fv(L.uGnd, cur.gnd);
  gl.uniform3fv(L.uFog, cur.fog); gl.uniform3fv(L.uCam, camP); gl.uniform1f(L.uFogD, cur.fogD); gl.uniform1f(L.uEmit, cur.emit);
  setLights(L); if (L.uAlpha) gl.uniform1f(L.uAlpha, 1);
  const drawMesh = (m, model, tint = [1, 1, 1]) => {
    gl.uniformMatrix4fv(L.uM, false, model); gl.uniform3fv(L.uTint, tint);
    for (const [k, n] of [['p', 'aP'], ['n', 'aN'], ['c', 'aC'], ['e', 'aE']]) { gl.bindBuffer(gl.ARRAY_BUFFER, m[k]); gl.enableVertexAttribArray(P_LIT.a[n]); gl.vertexAttribPointer(P_LIT.a[n], k === 'e' ? 2 : 3, gl.FLOAT, false, 0, 0); }
    gl.drawArrays(gl.TRIANGLES, 0, m.count);
    if (shRec && m !== figs.shadow) shNext.push(m, model);
  };
  if (indoor) {
    if (cam3) drawPerson(drawMesh, me3.x, (me3.sit ? 0.3 : 0) + me3.jy, me3.z, me3.face, OH().me().color, me3.ph, myMv(), me3.sit, 0, me3.jy > 0, myEx());
    homeDraw(drawMesh, PV, T);
    ppEnd(T);
    if (!xrView) { drawHud(T); raf = requestAnimationFrame(frame); } return;
  }
  drawMesh(world, M.tr(0, 0, 0));
  if (PL === 'field' && me3.mill && figs.blades) drawMesh(figs.blades, M.mul(M.tr(...me3.mill), M.rotZ(T * 0.45)));
  // 상대
  for (const s of mates3()) {
    const onW = height(s.x, s.z) < -0.45 && !onDeck(s.x, s.z);
    if (onW && figs.boat) drawMesh(figs.boat, M.mul(M.tr(s.x, 0.05, s.z), M.rotY(s.ry)));
    drawPerson(drawMesh, s.x, onW ? 0.25 : groundY(s.x, s.z) + (s.sit ? 0.3 : 0) + (s.j || 0), s.z, s.ry, s.color, s.ph, s.mv, s.sit, hand ? 1 : 0, (s.j || 0) > 0.05, { seed: 3.3, wave: s.em === '👋' || s.em === '❤️', lk: s.lk, bike: s.ac === 'bike', ac: /^chop|^net|^bike/.test(s.ac || '') ? '' : s.ac, swing: /^chop|^net/.test(s.ac || '') ? (nowT * 2.5) % 1 : null, tool: s.ac === 'chops' ? 'pick' : s.ac === 'chopw' ? 'axe' : s.ac === 'net' ? 'net' : null, at: nowT, idle: s.mv ? 0 : 3, talk: s.talk, happy: hand || Math.hypot(s.x - me3.x, s.z - me3.z) < 2.5 });
  }
  if (cam3) {
    const onW = boat, by = onW ? 0.25 : groundY(me3.x, me3.z) + (me3.sit ? 0.3 : 0) + me3.jy;
    drawPerson(drawMesh, me3.x, by, me3.z, me3.face, OH().me().color, me3.ph, myMv(), me3.sit, hand ? -1 : 0, me3.jy > 0, myEx());
  } else if (!boat) {
    const f = me3.sit ? me3.yaw : camFx.yaw, by = groundY(me3.x, me3.z) + (me3.sit ? 0.3 : 0) + me3.jy;
    drawPerson(drawMesh, me3.x + Math.sin(f) * 0.22, by, me3.z + Math.cos(f) * 0.22, f, OH().me().color, me3.ph, myMv(), me3.sit, 0, me3.jy > 0, { ...myEx(), noHead: true, noArms: true });
  }
  lifeDraw(drawMesh, T);
  aliveDraw(drawMesh, T, dt); try { critterDraw(drawMesh, T); } catch (e) { }
  extraDraw(drawMesh);
  specialDraw(drawMesh, PV, T);
  // 물
  gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
  gl.useProgram(P_WATER.p);
  const Wu = P_WATER.u;
  gl.uniformMatrix4fv(Wu.uPV, false, PV); gl.uniform1f(Wu.uT, T); gl.uniform3fv(Wu.uCam, camP); gl.uniform3fv(Wu.uSun, sun); gl.uniform3fv(Wu.uDisc, cur.disc);
  gl.uniform3fv(Wu.uTop, cur.top); gl.uniform3fv(Wu.uHor, cur.hor); gl.uniform3fv(Wu.uFog, cur.fog); gl.uniform1f(Wu.uFogD, cur.fogD); gl.uniform1f(Wu.uEmit, cur.emit);
  gl.uniform4fv(Wu.uRip, new Float32Array(ripples.flat()));
  gl.bindBuffer(gl.ARRAY_BUFFER, water.b); gl.enableVertexAttribArray(P_WATER.a.aP); gl.vertexAttribPointer(P_WATER.a.aP, 2, gl.FLOAT, false, 0, 0);
  gl.drawArrays(gl.TRIANGLES, 0, water.count);
  gl.disableVertexAttribArray(P_WATER.a.aP);
  // 점들: 등불빛 · 반딧불 · 꽃잎 · 클로버 · 전망 반짝이
  const pts = [];
  const night = cur.stars;
  for (const l of lamps) pts.push(l[0], l[1], l[2], 1, 0.8, 0.45, 0.35 * cur.emit, 6);
  for (const f of flies) { const tw = 0.5 + 0.5 * Math.sin(T * 3 + f.ph * 5); pts.push(f.x, f.y, f.z, 0.85, 1, 0.45, night * (0.35 + 0.65 * tw), 0.9 + tw * 0.6); }
  if (night < 0.5) for (let i = 0; i < 40; i++) { const f = flies[i]; pts.push(f.x, f.y + Math.sin(T * 6 + i) * 0.15, f.z, ...[[1, 0.8, 0.3], [0.7, 0.8, 1], [1, 0.6, 0.8]][i % 3], (1 - night * 2) * 0.9, 0.45); }   // 낮엔 나비처럼
  if (PL === 'beach') {
    for (let i = 0; i < 160; i++) { const x = -110 + i * 1.4, w = Math.sin(T * 0.8 + i * 0.35); pts.push(x, 0.12, -4.2 - (1 + w) * 1.6, 1, 1, 1, 0.35 + 0.3 * Math.max(0, w), 0.9); }
    if (me3.light) { const a = T * 0.9; pts.push(me3.light[0] + Math.cos(a) * 1.2, me3.light[1], me3.light[2] + Math.sin(a) * 1.2, 1, 0.95, 0.7, 0.4 + cur.emit * 0.6, 9); }
  }
  { const pc = SEA === 'autumn' ? [1, 0.55, 0.2] : [1, 0.78, 0.86]; for (const p of petals) if (p.y > -50) pts.push(p.x, p.y, p.z, ...pc, 0.9, SEA === 'autumn' ? 0.5 : 0.35); }
  const wth = SPECIAL3() ? '' : PL === 'snow' ? 'snow' : C.weather ? (SEA === 'winter' && C.weather(OH().today()) !== 'rain' && (C.weather(OH().today()) === 'snow' || new Date().getHours() % 3 === 0) ? 'snow' : C.weather(OH().today())) : '';
  if (wth === 'snow' || wth === 'rain' && !rainGap()) {
    const rain = wth === 'rain', dt2 = 1 / 60;
    for (const q of wx) {
      q.y -= (rain ? 16 : 1.4 + q.s) * dt2; q.x += (rain ? 0.6 : Math.sin(T + q.s * 9) * 0.5) * dt2;
      if (q.y < -1) { q.y = 13 + Math.random() * 2; q.x = Math.random() * 40 - 20; q.z = Math.random() * 40 - 20; }
      if (Math.hypot(q.x, q.z) < 3) continue;   // 눈앞에 너무 큰 눈송이는 빼기
      const X = me3.x + q.x, Z = me3.z + q.z, Y = groundY(me3.x, me3.z) + q.y - 1;
      if (rain) { pts.push(X, Y, Z, 0.7, 0.8, 1, 0.55, 0.22); pts.push(X, Y + 0.25, Z, 0.7, 0.8, 1, 0.35, 0.18); }
      else pts.push(X, Y, Z, 1, 1, 1, 0.9, 0.2 + q.s * 0.12);
    }
  }
  const got = gotClovers();
  for (const c of clovers) if (!got.has(c.id)) { pts.push(c.x, c.y + Math.sin(T * 2 + c.id) * 0.15, c.z, ...({ beach: [1, 0.75, 0.85], field: [1, 0.9, 0.35], snow: [0.7, 0.85, 1], mount: [1, 0.5, 0.25] }[PL] || [0.55, 1, 0.55]), 0.9, 1.4); pts.push(c.x, c.y + Math.sin(T * 2 + c.id) * 0.15, c.z, 1, 1, 1, 0.9, 0.5); }
  for (const v of VIEWS) pts.push(v.x, groundY(v.x, v.z) + 2.3 + Math.sin(T * 1.5 + v.id) * 0.2, v.z, 1, 0.9, 0.55, 0.8, 1.2);
  if (hand) { const m = mateNear(); if (m) for (let i = 0; i < 6; i++) { const k = ((T * 0.5 + i / 6) % 1); pts.push(lerp(me3.x, m.x, 0.5) + Math.sin(i * 2 + T) * 0.3, groundY(m.x, m.z) + 1.4 + k * 1.6, lerp(me3.z, m.z, 0.5) + Math.cos(i * 2 + T) * 0.3, 1, 0.5, 0.65, 1 - k, 0.7); } }
  lifePts(pts, T);
  alivePts(pts, dt); try { xmasPts(pts, T); critterPts(pts, T); } catch (e) { }
  if (camp && !indoor) for (let i = 0; i < 16; i++) { const k = (T * 0.9 + i / 16) % 1, a = i * 2.39 + T; pts.push(camp[0] + Math.cos(a) * 0.25 * (1 - k), camp[1] + 0.3 + k * 1.6, camp[2] + Math.sin(a) * 0.25 * (1 - k), 1, 0.55 + 0.4 * (1 - k), 0.15, 0.9 * (1 - k), 2.6 * (1 - k) + 0.6); }
  if (PL === 'mount' && me3.springs) for (const sp of me3.springs) for (let i = 0; i < 14; i++) { const k = (T * 0.18 + i / 14) % 1, a = i * 2.4; pts.push(sp[0] + Math.cos(a) * (1.8 - k) + Math.sin(T + i) * 0.3 * k, sp[1] + k * 3.2, sp[2] + Math.sin(a) * (1.8 - k), 0.95, 0.95, 0.97, 0.3 * (1 - k), 2.2 + k * 3); }
  if (PL === 'snow' && me3.chims) for (const ch of me3.chims) for (let i = 0; i < 6; i++) { const k = (T * 0.25 + i / 6) % 1; pts.push(ch[0] + Math.sin(T + i) * 0.3 * k, ch[1] + k * 4, ch[2] + k * 1.2, 0.9, 0.9, 0.95, 0.35 * (1 - k), 1.2 + k * 2); }
  const arr = new Float32Array(pts);
  gl.useProgram(P_PT.p);
  gl.uniformMatrix4fv(P_PT.u.uPV, false, PV); gl.uniform1f(P_PT.u.uScale, H * 0.9);
  gl.bindBuffer(gl.ARRAY_BUFFER, ptBuf); gl.bufferData(gl.ARRAY_BUFFER, arr, gl.DYNAMIC_DRAW);
  const st = 8 * 4;
  gl.enableVertexAttribArray(P_PT.a.aP); gl.vertexAttribPointer(P_PT.a.aP, 3, gl.FLOAT, false, st, 0);
  gl.enableVertexAttribArray(P_PT.a.aC); gl.vertexAttribPointer(P_PT.a.aC, 4, gl.FLOAT, false, st, 12);
  gl.enableVertexAttribArray(P_PT.a.aS); gl.vertexAttribPointer(P_PT.a.aS, 1, gl.FLOAT, false, st, 28);
  gl.depthMask(false); gl.blendFunc(gl.SRC_ALPHA, gl.ONE);
  gl.drawArrays(gl.POINTS, 0, arr.length / 8);
  gl.depthMask(true); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.disable(gl.BLEND);
  for (const n of ['aP', 'aC', 'aS']) gl.disableVertexAttribArray(P_PT.a[n]);
  if (!cam3 && !indoor && !xrView) { gl.clear(gl.DEPTH_BUFFER_BIT); gl.useProgram(P_LIT.p); const r0 = shRec; shRec = false; drawFPHands(drawMesh, T); shRec = r0; }
  ppEnd(T);
  if (shotPending) { const v = shotPending; shotPending = null; takePhoto(v); }
  if (xrView) return;
  drawHud(T);
  raf = requestAnimationFrame(frame);
}
function project(x, y, z) { if (indoor) return null; const p = M.apply(lastPV, x, y, z); if (p[3] <= 0.1) return null; return [(p[0] / p[3] * 0.5 + 0.5) * hud.width, (1 - (p[1] / p[3] * 0.5 + 0.5)) * hud.height]; }
// 💬 3D에서도 말풍선 (6초)
function hudBubble(c, x, y, t, k, font) {
  c.save(); c.font = font(13, false); let s = String(t); while (s.length > 4 && c.measureText(s).width > 260 * k) s = s.slice(0, -2); if (s !== String(t)) s += '…';
  const w = c.measureText(s).width + 20 * k, h = 26 * k; c.fillStyle = 'rgba(255,255,255,.95)'; c.beginPath(); c.roundRect ? c.roundRect(x - w / 2, y - h, w, h, 12 * k) : c.rect(x - w / 2, y - h, w, h); c.fill();
  c.beginPath(); c.moveTo(x - 6 * k, y - 1); c.lineTo(x + 6 * k, y - 1); c.lineTo(x, y + 7 * k); c.fill(); c.fillStyle = '#4a3b36'; c.textAlign = 'center'; c.fillText(s, x, y - h / 2); c.restore();
}
function drawHud(T) {
  const c = hc, W = hud.width, H = hud.height, k = W / 880;
  c.clearRect(0, 0, W, H);
  if (!drawHud.vg || drawHud.vgW !== W || drawHud.vgH !== H) { drawHud.vgW = W; drawHud.vgH = H; const g = c.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.42, W / 2, H / 2, Math.hypot(W, H) * 0.56); g.addColorStop(0, 'rgba(20,15,30,0)'); g.addColorStop(1, 'rgba(20,15,30,.28)'); drawHud.vg = g; }
  c.fillStyle = drawHud.vg; c.fillRect(0, 0, W, H);
  const dpx = W / Math.max(1, hud.clientWidth || W), font = (s, b) => `${b ? 'bold ' : ''}${Math.round(Math.max(s * k, s * 0.8 * dpx))}px 'Pretendard','Malgun Gothic',sans-serif`; // 작은 창에서도 글씨가 너무 작지 않게
  c.textAlign = 'center'; c.textBaseline = 'middle';
  // 가운데 점
  if (!cam3 && document.pointerLockElement === cv) { c.fillStyle = 'rgba(255,255,255,.75)'; c.beginPath(); c.arc(W / 2, H / 2, 2.5 * k, 0, 7); c.fill(); }
  if (cam3 && OH().me().acc && !boat && !lookOf(myLook).hat) { const ap = project(me3.x, me3.y - 0.05, me3.z); if (ap) { c.font = `${Math.round(18 * k)}px 'Segoe UI Emoji',sans-serif`; c.fillText(OH().me().acc, ap[0], ap[1]); } }
  // 상대 이름표
  for (const s of mates3()) {
    const p = project(s.x, groundY(s.x, s.z) + 2.25, s.z); if (!p) continue;
    const d = Math.hypot(s.x - me3.x, s.z - me3.z); if (d > 60) continue;
    c.font = font(13, true); const tw = c.measureText(s.name).width + 16 * k;
    c.fillStyle = 'rgba(255,255,255,.85)'; c.beginPath(); c.roundRect ? c.roundRect(p[0] - tw / 2, p[1] - 11 * k, tw, 22 * k, 11 * k) : c.rect(p[0] - tw / 2, p[1] - 11 * k, tw, 22 * k); c.fill();
    c.fillStyle = '#4a3b36'; c.fillText(s.name, p[0], p[1]);
    if (s.say) hudBubble(c, p[0], p[1] - 22 * k, s.say, k, font);
    if (s.ac === 'hold' || s.ac === 'eat') { const ap = project(s.x, groundY(s.x, s.z) + (s.ac === 'hold' ? 2.35 : 1.5), s.z); if (ap) { c.font = `${Math.round(24 * k)}px 'Segoe UI Emoji',sans-serif`; c.fillText(s.ac === 'hold' ? '✨' : '😋', ap[0], ap[1]); } }
    if (s.acc && !lookOf(s.lk).hat) { const ap = project(s.x, groundY(s.x, s.z) + 1.95 + (s.j || 0), s.z); if (ap) { c.font = `${Math.round(18 * k)}px 'Segoe UI Emoji',sans-serif`; c.fillText(s.acc, ap[0], ap[1]); } }
    if (s.em) { c.font = `${Math.round(30 * k)}px 'Segoe UI Emoji',sans-serif`; c.fillText(s.em, p[0], p[1] - 30 * k + Math.sin(T * 5) * 3 * k); }
  }
  if (myEm && performance.now() - myEm.at < 3000) { c.font = `${Math.round(40 * k)}px 'Segoe UI Emoji',sans-serif`; c.globalAlpha = 1 - Math.max(0, (performance.now() - myEm.at - 2200) / 800); c.fillText(myEm.e, W / 2, H - 100 * k - (performance.now() - myEm.at) / 60 * k); c.globalAlpha = 1; }
  if (cam3 && !indoor) { const o = OH(), mp = o.others().find(q => q.name === o.me().name); if (mp && mp.say && o.now() - (mp.sayAt || 0) < 6000) { const bp = project(me3.x, groundY(me3.x, me3.z) + 2.3 + me3.jy, me3.z); if (bp) hudBubble(c, bp[0], bp[1], mp.say, k, font); } }
  // 🎬 내가 든 것 (잡은 것은 머리 위로 · 먹는 건 입가에)
  if (cam3 && act3 && act3.icon && /^(hold|eat|roast)$/.test(act3.k)) { const f = me3.face, hy = act3.k === 'hold' ? 2.45 + Math.sin(act3.t * 5) * 0.05 : act3.k === 'eat' ? 1.45 : 1.0, d0 = act3.k === 'hold' ? 0 : act3.k === 'eat' ? 0.35 : 1.35;
    const ap = project(me3.x - Math.sin(f) * d0, groundY(me3.x, me3.z) + hy, me3.z - Math.cos(f) * d0);
    if (ap) { const sc = act3.k === 'eat' ? Math.max(0.3, 1 - act3.t / act3.dur * 0.7) : 1; c.font = `${Math.round(30 * k * sc)}px 'Segoe UI Emoji',sans-serif`; c.fillText(act3.icon, ap[0], ap[1]); if (act3.k === 'hold') { c.font = `${Math.round(14 * k)}px 'Segoe UI Emoji',sans-serif`; for (let i = 0; i < 3; i++) { const a = act3.t * 3 + i * 2.1; c.fillText('✨', ap[0] + Math.cos(a) * 28 * k, ap[1] + Math.sin(a) * 14 * k - 8 * k); } } } }
  for (const q of pets3) { const d = Math.hypot(q.x - me3.x, q.z - me3.z); if (d > 9) continue; const p = project(q.x, groundY(q.x, q.z) + 1.15, q.z); if (!p) continue; c.font = font(11, true); c.fillStyle = 'rgba(255,255,255,.8)'; c.fillText(q.p.name, p[0], p[1]); }
  // 왼쪽 위: 시간대 · 클로버
  const gs = gotClovers(), n = clovers.length, got = clovers.filter(c => gs.has(c.id)).length;
  c.textAlign = 'left'; c.font = font(14, true);
  c.fillStyle = 'rgba(0,0,0,.28)'; c.fillRect(0, 0, W, 34 * k);
  c.fillStyle = '#fff';
  const bagN = Object.values(wst().bag || {}).reduce((a, b) => a + b, 0), dexN = Object.keys(wst().dex || {}).length;
  const topL = `${PLACES[PL].name} ${({ spring: '🌸', summer: '🌿', autumn: '🍁', winter: '⛄' })[SEA] || ''} (M) · ${moodManual ? MOODS[mood].name : '🕰️ ' + new Date().toTimeString().slice(0, 5)} (T)   ${CLOVER_IC[PL]} ${got}/${n}   🎒 ${bagN} · 📖 ${dexN}/${Object.keys(LIFE()).length} (I)${matLine() ? '   ' + matLine() + ' (C)' : ''}`;
  const m = mateNear();
  c.textAlign = 'right';
  const away = !m && OH().others().find(p => p.name !== OH().me().name && p.walk && OH().now() - p.walk.at < 8000 && (p.walk.pl || 'valley') !== PL);
  let topR = hand ? `🤝 ${m.name}님과 손잡고 걷는 중 💕` : m ? `👫 ${m.name}님 ${Math.round(m.d)}m` : away ? `👫 ${away.name}님은 ${PLACES[away.walk.pl || 'valley'].name}에 있어요 · M 여행` : '혼자 산책 중 · 둘이 들어오면 손잡고 걸을 수 있어요';
  { // 위 줄: 오른쪽 단추(2D·옷장·VR)를 피하고, 좁으면 글씨를 줄이고 오른쪽 말을 짧게
    const px = W / Math.max(1, hud.clientWidth || W), btn = [...document.querySelectorAll('#walkExit,#walkLook,#walkVR')].filter(b => b.offsetParent && b.style.display !== 'none').map(b => b.getBoundingClientRect().left).filter(x => x > 0), hr = hud.getBoundingClientRect();
    const rEdge = btn.length ? (Math.min(...btn) - hr.left - 8) * px : W - 58 * k; let fs = 14;
    const fit = () => { c.font = font(fs, true); return c.measureText(topL).width + (topR ? c.measureText(topR).width + 24 * k : 0) <= rEdge - 14 * k; };
    if (!fit() && !hand && !m && !away) topR = '혼자 산책 중';
    while (!fit() && fs > 10.5) fs -= 0.5;
    if (!fit()) topR = '';
    let tl = topL; c.font = font(fs, true); while (tl.length > 4 && c.measureText(tl).width > rEdge - 14 * k) tl = tl.slice(0, -2);
    c.textAlign = 'left'; c.fillText(tl === topL ? tl : tl + '…', 14 * k, 17 * k);
    if (topR) { c.textAlign = 'right'; c.fillText(topR, rEdge, 17 * k); }
  }
  // 작은 지도
  const R = 58 * k, cx = indoor ? -9999 : W - R - 14 * k, cy = 34 * k + R + 12 * k, sc = R / (PL === 'valley' ? 122 : 92);
  c.fillStyle = 'rgba(255,255,255,.55)'; c.beginPath(); c.arc(cx, cy, R, 0, 7); c.fill();
  c.save(); c.beginPath(); c.arc(cx, cy, R, 0, 7); c.clip();
  c.fillStyle = 'rgba(80,150,200,.7)';
  if (PL === 'beach') c.fillRect(cx - R, cy - R, R * 2, R + (-4) * sc); else { c.beginPath(); c.ellipse(cx + LAKE.x * sc, cy + LAKE.z * sc, 18 * 1.2 * LAKE.r * sc, 18 * LAKE.r * sc, 0, 0, 7); c.fill(); }
  c.restore();
  c.strokeStyle = 'rgba(150,110,80,.8)'; c.lineWidth = 2 * k; c.beginPath(); PATH.forEach((p, i) => i ? c.lineTo(cx + p[0] * sc, cy + p[1] * sc) : c.moveTo(cx + p[0] * sc, cy + p[1] * sc)); c.closePath(); c.stroke();
  for (const v of VIEWS) { c.fillStyle = '#ffc94d'; c.beginPath(); c.arc(cx + v.x * sc, cy + v.z * sc, 2.6 * k, 0, 7); c.fill(); }
  if (PL === 'valley') { c.fillStyle = '#e8a0a0'; c.fillRect(cx - 3 * k, cy + 60 * sc - 3 * k, 6 * k, 6 * k);
    const ln = (P, st, w) => { c.strokeStyle = st; c.lineWidth = w * k; c.beginPath(); P.forEach((p, i) => i ? c.lineTo(cx + p[0] * sc, cy + p[1] * sc) : c.moveTo(cx + p[0] * sc, cy + p[1] * sc)); c.stroke(); };
    ln(STREAM3, 'rgba(80,150,200,.8)', 2.4); ln(TRAIL3, 'rgba(150,110,80,.8)', 1.6); c.fillStyle = 'rgba(80,150,200,.8)'; c.beginPath(); c.arc(cx + POND3.x * sc, cy + POND3.z * sc, 4 * k, 0, 7); c.fill();
    c.fillStyle = '#7a9a5a'; c.beginPath(); c.arc(cx + LOOK3.x * sc, cy + LOOK3.z * sc, 3.4 * k, 0, 7); c.fill(); }
  if (life) { for (const n of life.npcs) { c.fillStyle = n.v.shop ? '#f0a030' : '#a0704a'; c.beginPath(); c.arc(cx + n.x * sc, cy + n.z * sc, 2.8 * k, 0, 7); c.fill(); } const dg = todayList('dig'); c.strokeStyle = '#7a4a2a'; c.lineWidth = 1.5 * k; for (const s of life.digs) if (!dg.includes(PL + ':' + s.i)) { const x = cx + s.x * sc, y = cy + s.z * sc, e = 2.5 * k; c.beginPath(); c.moveTo(x - e, y - e); c.lineTo(x + e, y + e); c.moveTo(x + e, y - e); c.lineTo(x - e, y + e); c.stroke(); } }
  extraMap(c, cx, cy, sc, k);
  for (const s of mates3()) { c.fillStyle = s.color || '#ff8fab'; c.beginPath(); c.arc(cx + s.x * sc, cy + s.z * sc, 4 * k, 0, 7); c.fill(); }
  c.save(); c.translate(cx + me3.x * sc, cy + me3.z * sc); c.rotate(-me3.yaw); c.fillStyle = '#ff5c8a'; c.beginPath(); c.moveTo(0, -6 * k); c.lineTo(4 * k, 4 * k); c.lineTo(-4 * k, 4 * k); c.closePath(); c.fill(); c.restore();
  // 아래: 할 수 있는 것 (패널이 열려 있으면 왼쪽 빈 곳 가운데에)
  c.textAlign = 'center';
  const pe = document.getElementById('walkPanel'), CX = pe && !pe.classList.contains('hide') ? (W - (pe.offsetWidth + 12) * W / Math.max(1, hud.clientWidth || W)) / 2 : W / 2, FW = CX * 2;
  let hint = '';
  const v = VIEWS.find(v => Math.hypot(v.x - me3.x, v.z - me3.z) < 3.2);
  const b = benches.find(b => Math.hypot(b.x - me3.x, b.z - me3.z) < 2.6);
  const lh = lifeHint();
  if (me3.sit) hint = '🪑 쉬는 중 · E 또는 움직이면 일어나요';
  else if (lh) hint = lh;
  else if (v) hint = `📸 [E] '${v.name}' 풍경 사진 찍기 (앨범에 저장)`;
  else if (b) hint = '🪑 [E] 벤치에 앉아 쉬기';
  else if (waterNear(me3.x, me3.z) || onDeck(me3.x, me3.z)) hint = '🎣 [E] 낚시하기 (물 쪽을 바라보고)';
  else if (auto) hint = '🚶 자동 산책 중 · 마우스로 둘러보세요 · R 멈춤';
  else if (document.pointerLockElement !== cv && !panel) hint = '클릭하면 마우스로 둘러봐요 · WASD 걷기 · E 하기 · Space 점프 · V 시점 · F 먹기 · G 나무·돌 캐기 · C 만들기 · U 옷장 · B 꾸미기 · 1~5 표정 · P 사진 · I 가방·도감 · M 여행 · R 자동 산책 · T 시간대 · Esc 나가기';
  if (hint) { // 넓이에 맞게 ' · ' 마디로 줄을 나눠요
    c.font = font(14, true); const maxW = FW - 40 * k, lines = []; let ln = '';
    for (const part of hint.split(' · ')) { const t = ln ? ln + ' · ' + part : part; if (ln && c.measureText(t).width > maxW) { lines.push(ln); ln = part; } else ln = t; }
    if (ln) lines.push(ln);
    const lh = 24 * k, tw = Math.min(FW - 16 * k, Math.max(...lines.map(l => c.measureText(l).width)) + 30 * k), top = H - 20 * k - lines.length * lh - 6 * k;
    c.fillStyle = 'rgba(0,0,0,.4)'; c.fillRect(CX - tw / 2, top, tw, lines.length * lh + 6 * k); c.fillStyle = '#fff';
    lines.forEach((l, i) => c.fillText(l, CX, top + 3 * k + lh * (i + 0.5)));
    drawHud.hintTop = top; } else drawHud.hintTop = H - 50 * k;
  if (msg) {
    const a = 1 - Math.max(0, (performance.now() - msg.at - 2600) / 900);
    if (a <= 0) msg = null;
    else { c.globalAlpha = a; let mf = 16; c.font = font(mf, true); const MW = indoor || CX !== W / 2 ? FW - 16 * k : W - 2 * (146 * k); while (mf > 10 && c.measureText(msg.t).width + 30 * k > MW) { mf -= 0.5; c.font = font(mf, true); } c.fillStyle = 'rgba(255,255,255,.9)'; const tw = c.measureText(msg.t).width + 30 * k; c.fillRect(CX - tw / 2, 54 * k, tw, 34 * k); c.fillStyle = '#4a3b36'; c.fillText(msg.t, CX, 71 * k); c.globalAlpha = 1; }
  }
  lifeHud(c, W, H, k, font, T);
  // 배부름 · 기운 막대
  const bx = 14 * k, by = Math.min(H - 96 * k, (drawHud.hintTop || H) - 44 * k), bw = 120 * k, bh = 10 * k;
  if (!dlg) [['🍎', surv.h, surv.h < 15 ? '#ff6b6b' : '#ffb347'], ['⚡', surv.e, surv.e < 10 ? '#ff6b6b' : '#7bd389']].forEach(([ic, v, col], i) => {
    const y = by + i * 18 * k;
    c.globalAlpha = 1; c.textAlign = 'left'; c.font = `${Math.round(12 * k)}px 'Segoe UI Emoji',sans-serif`; c.fillStyle = '#fff'; c.fillText(ic, bx, y + bh / 2);
    c.fillStyle = 'rgba(0,0,0,.35)'; c.fillRect(bx + 18 * k, y, bw, bh); c.fillStyle = col; c.fillRect(bx + 18 * k, y, bw * v / 100, bh);
  });
  c.textAlign = 'center';
}
async function takePhoto(v) {
  const o = OH();
  const pc = document.createElement('canvas');
  const w = 880, h = Math.round(880 * cv.height / cv.width);
  pc.width = w; pc.height = h + 44;
  const c = pc.getContext('2d');
  c.fillStyle = '#fffaf5'; c.fillRect(0, 0, pc.width, pc.height);
  c.drawImage(cv, 0, 0, w, h);
  c.fillStyle = '#7a5a50'; c.font = "bold 18px 'Pretendard','Malgun Gothic',sans-serif"; c.textBaseline = 'middle';
  const names = [o.me().name, ...mates3().map(s => s.name)].join(' ♥ ');
  const d = new Date();
  c.textAlign = 'left'; c.fillText(`${PLACES[PL].ic} ${v.name} · ${names}`, 16, h + 22);
  c.textAlign = 'right'; c.fillText(`${d.getFullYear()}.${d.getMonth() + 1}.${d.getDate()}`, w - 16, h + 22);
  const fl = document.getElementById('walkFlash'); fl.classList.add('on'); setTimeout(() => fl.classList.remove('on'), 120);
  try { const a = o.audio(); o.tone(1800, a.currentTime, 0.05, 0.05, 'square'); o.tone(900, a.currentTime + 0.06, 0.08, 0.04, 'square'); } catch (e) { }
  try {
    const r = await fetch('/photo', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ pid: o.pid(), data: pc.toDataURL('image/jpeg', 0.88) }) });
    const j = await r.json();
    if (!j.ok) { o.toast(j.error, true); return; }
  } catch (e) { o.toast('사진을 저장하지 못했어요', true); return; }
  if (v.id == null) { let extra = ''; if (v.duo) { duoT.fx = nowT; o.act('walk', { kind: 'duo', op: 'photo' }); extra = ' · 💞'; } say(`📸 ${v.name}을 앨범에 넣었어요${extra}`); return; }
  const r2 = await o.act('walk', { kind: 'view', id: v.id });
  say(`📸 '${v.name}' 사진을 앨범에 넣었어요${r2 && r2.data && r2.data.first ? ' · 처음 온 곳!' : ''}`);
}
})();
