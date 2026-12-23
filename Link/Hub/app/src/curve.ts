// The shapes the graph view draws (Phase 4, plan §5.9): keys, eases, envelopes and gradients
// as Link/Specs/Graphs.md §7.7 and §8 define them. Pure functions, for drawing and for the
// marks of a watched stream; the hub's engine is what works a graph out, and the window's tests
// check these against the engine's fixtures.

export interface Key {
  t: number;
  v: number;
  in?: number;
  out?: number;
  to?: "smooth" | "linear" | "step" | string;
}

/** A curve of keys at `t` (Graphs.md §8.1): Hermite between smooth keys, as Unity's curves. */
export function keysAt(keys: Key[], t: number): number {
  if (keys.length === 0) return 0;
  if (t <= keys[0].t) return keys[0].v;
  const last = keys[keys.length - 1];
  if (t >= last.t) return last.v;
  for (let i = 0; i < keys.length - 1; i++) {
    const a = keys[i];
    const b = keys[i + 1];
    if (t >= a.t && t < b.t) {
      const h = b.t - a.t;
      const u = (t - a.t) / h;
      switch (a.to ?? "smooth") {
        case "linear":
          return a.v + u * (b.v - a.v);
        case "step":
          return a.v;
        default: {
          const u2 = u * u;
          const u3 = u2 * u;
          return (2 * u3 - 3 * u2 + 1) * a.v + (u3 - 2 * u2 + u) * h * (a.out ?? 0) + (-2 * u3 + 3 * u2) * b.v + (u3 - u2) * h * (b.in ?? 0);
        }
      }
    }
  }
  return last.v;
}

export const EASES = ["linear", "inQuad", "outQuad", "inOutQuad", "inCubic", "outCubic", "inOutCubic"] as const;

/** An ease at `u`, clamped to 0..1 (Graphs.md §8.2). */
export function ease(name: string, u: number): number {
  const x = Math.min(1, Math.max(0, u));
  switch (name) {
    case "inQuad":
      return x * x;
    case "outQuad":
      return 1 - (1 - x) * (1 - x);
    case "inOutQuad":
      return x < 0.5 ? 2 * x * x : 1 - (2 - 2 * x) ** 2 / 2;
    case "inCubic":
      return x * x * x;
    case "outCubic":
      return 1 - (1 - x) ** 3;
    case "inOutCubic":
      return x < 0.5 ? 4 * x * x * x : 1 - (2 - 2 * x) ** 3 / 2;
    default:
      return x;
  }
}

/** Stage times below this are no time (Graphs.md §7.7). */
const NO_TIME = 0.001;
const stage = (t: number) => (t < NO_TIME ? 0 : t);

export interface Stages {
  attack: number;
  attackEase: string;
  decay: number;
  decayEase: string;
  sustain: number;
  hold: number;
  release: number;
  releaseEase: string;
}

/** Attack, decay and sustain at an age. */
export function ads(s: Stages, age: number): number {
  const a = stage(s.attack);
  const d = stage(s.decay);
  if (age < a) return ease(s.attackEase, age / a);
  if (age < a + d) return 1 + (s.sustain - 1) * ease(s.decayEase, (age - a) / d);
  return s.sustain;
}

/** An Envelope's weight at an age (Graphs.md §7.7), and its whole length. */
export function pulseAt(s: Stages, age: number): number {
  const [a, d, h, r] = [stage(s.attack), stage(s.decay), stage(s.hold), stage(s.release)];
  if (age < a + d) return ads(s, age);
  if (age < a + d + h) return s.sustain;
  if (age < a + d + h + r) return s.sustain * (1 - ease(s.releaseEase, (age - a - d - h) / r));
  return 0;
}

export function pulseLength(s: Stages): number {
  return stage(s.attack) + stage(s.decay) + stage(s.hold) + stage(s.release);
}

/** A Tracked Envelope released at `endAge`: its weight `since` seconds after the release. */
export function trackedRelease(s: Stages, endAge: number, since: number): number {
  const level = ads(s, endAge);
  const r = stage(s.release);
  return since >= r ? 0 : level * (1 - ease(s.releaseEase, since / r));
}

/** A gradient's colour at `t` (Graphs.md §7.3): stops of [t, r, g, b, a] in rising `t`. */
export function gradientAt(stops: number[][], t: number): [number, number, number, number] {
  if (stops.length === 0) return [0, 0, 0, 1];
  const c = (s: number[]): [number, number, number, number] => [s[1], s[2], s[3], s[4]];
  if (t <= stops[0][0]) return c(stops[0]);
  const last = stops[stops.length - 1];
  if (t >= last[0]) return c(last);
  for (let i = 0; i < stops.length - 1; i++) {
    const a = stops[i];
    const b = stops[i + 1];
    if (t < b[0]) {
      const u = b[0] > a[0] ? (t - a[0]) / (b[0] - a[0]) : 1;
      return [a[1] + (b[1] - a[1]) * u, a[2] + (b[2] - a[2]) * u, a[3] + (b[3] - a[3]) * u, a[4] + (b[4] - a[4]) * u];
    }
  }
  return c(last);
}

/** A colour as CSS. */
export function css(c: number[]): string {
  const b = (x: number) => Math.round(Math.min(1, Math.max(0, x)) * 255);
  return `rgba(${b(c[0])}, ${b(c[1])}, ${b(c[2])}, ${Math.min(1, Math.max(0, c[3] ?? 1)).toFixed(2)})`;
}

/** An SVG path through `f` over 0..1, in a box, values from `lo` to `hi` upwards. */
export function plot(f: (t: number) => number, w: number, h: number, lo = 0, hi = 1, steps = 64): string {
  const span = hi - lo || 1;
  const pts: string[] = [];
  for (let i = 0; i <= steps; i++) {
    const t = i / steps;
    const v = f(t);
    pts.push(`${(t * w).toFixed(1)},${(h - ((v - lo) / span) * h).toFixed(1)}`);
  }
  return `M ${pts.join(" L ")}`;
}

/** The slope a smooth key is given when it is made between two others: the line through them. */
export function slopeBetween(a: Key, b: Key): number {
  return b.t > a.t ? (b.v - a.v) / (b.t - a.t) : 0;
}

/** A key added at `t`, on the curve, with the slope there; keys stay in rising time. */
export function addKey(keys: Key[], t: number): Key[] {
  const v = keysAt(keys, t);
  const e = 1e-3;
  const slope = (keysAt(keys, Math.min(1, t + e)) - keysAt(keys, Math.max(0, t - e))) / (Math.min(1, t + e) - Math.max(0, t - e));
  const k: Key = { t, v, in: slope, out: slope, to: "smooth" };
  return [...keys, k].sort((a, b) => a.t - b.t);
}

/** A key moved, kept between its neighbours. */
export function moveKey(keys: Key[], i: number, t: number, v: number): Key[] {
  const lo = i > 0 ? keys[i - 1].t : -Infinity;
  const hi = i < keys.length - 1 ? keys[i + 1].t : Infinity;
  return keys.map((k, j) => (j === i ? { ...k, t: Math.min(hi, Math.max(lo, t)), v } : k));
}
