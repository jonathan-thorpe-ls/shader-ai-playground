// Curves and assignments as Channels.md §5 defines them, for the editor's drawing and its
// defaults. Pure functions; the hub's engine (link-channels) is what applies a mapping.

import type { Assignment, Curve } from "./types";

export const KINDS = ["copy", "constant", "remap", "curve", "modulation"] as const;
export const CURVE_TYPES = ["linear", "power", "smoothstep", "steps", "points"] as const;

/** A curve's value at `t` in 0..1 (Channels.md §5, *Curves*). */
export function curveAt(c: Curve | undefined, t: number): number {
  const x = Math.min(1, Math.max(0, t));
  switch (c?.type ?? "linear") {
    case "power":
      return Math.pow(x, c?.exponent && c.exponent > 0 ? c.exponent : 1);
    case "smoothstep":
      return x * x * (3 - 2 * x);
    case "steps": {
      const n = Math.max(1, Math.round(c?.count ?? 4));
      return x >= 1 ? 1 : Math.floor(x * n) / n;
    }
    case "points": {
      const p = c?.points ?? [];
      if (p.length === 0) return x;
      if (x <= p[0][0]) return p[0][1];
      for (let i = 1; i < p.length; i++) {
        if (x <= p[i][0]) {
          const [x0, y0] = p[i - 1];
          const [x1, y1] = p[i];
          return x1 === x0 ? y1 : y0 + ((x - x0) / (x1 - x0)) * (y1 - y0);
        }
      }
      return p[p.length - 1][1];
    }
    default:
      return x;
  }
}

/** A remap or a curve of one value; `evaluate` gives every kind. */
export function mapValue(a: Assignment, v: number): number {
  const [i0, i1] = a.in ?? [0, 1];
  const [o0, o1] = a.out ?? [0, 1];
  let t = i1 === i0 ? 0 : (v - i0) / (i1 - i0);
  if (a.clamp !== false) t = Math.min(1, Math.max(0, t));
  if (a.kind === "curve") t = curveAt(a.curve, t);
  return o0 + t * (o1 - o0);
}

/** The same assignment as another kind, keeping what the two have in common. */
export function changeKind(a: Assignment, kind: string): Assignment {
  const next: Assignment = { to: a.to, kind };
  if (a.when) next.when = a.when;
  switch (kind) {
    case "constant":
      next.value = typeof a.value === "number" || Array.isArray(a.value) ? a.value : 0;
      break;
    case "copy":
      next.from = a.from ?? "";
      break;
    case "remap":
    case "curve":
      next.from = a.from ?? "";
      next.in = a.in ?? [0, 1];
      next.out = a.out ?? [0, 1];
      if (a.clamp === false) next.clamp = false;
      if (kind === "curve") next.curve = a.curve ?? { type: "power", exponent: 2 };
      break;
    case "modulation":
      next.base = { from: a.from ?? "", in: a.in ?? [0, 1], out: a.out ?? [0, 1] };
      next.modulators = [];
      break;
  }
  return next;
}

/** A curve as another type, with that type's defaults. */
export function changeCurveType(c: Curve | undefined, type: string): Curve {
  switch (type) {
    case "power":
      return { type, exponent: c?.exponent ?? 2 };
    case "steps":
      return { type, count: c?.count ?? 4 };
    case "points":
      return { type, points: c?.points ?? [[0, 0], [0.5, 0.2], [1, 1]] };
    default:
      return { type };
  }
}

/** A point of a `points` curve moved, kept between its neighbours so that `x` rises. */
export function movePoint(c: Curve, index: number, x: number, y: number): Curve {
  const points = (c.points ?? []).map((p) => [p[0], p[1]] as [number, number]);
  const lo = index > 0 ? points[index - 1][0] : 0;
  const hi = index < points.length - 1 ? points[index + 1][0] : 1;
  points[index] = [Math.min(hi, Math.max(lo, x)), y];
  return { ...c, points };
}

export type Step = { size?: number; scale?: { root: number; degrees: number[] } };

/** A step (Channels.md §5, *Steps*): the nearest multiple of a size, or the nearest note of a scale, the lower of two at equal distance. */
export function applyStep(step: Step | undefined, v: number): number {
  if (!step) return v;
  if (step.size && step.size > 0) return Math.round(v / step.size) * step.size;
  const sc = step.scale;
  if (sc && sc.degrees.length > 0) {
    const octave = Math.floor((v - sc.root) / 12);
    let best = v;
    let distance = Infinity;
    for (let o = octave - 1; o <= octave + 1; o++)
      for (const d of [...sc.degrees].sort((a, b) => a - b)) {
        const note = sc.root + 12 * o + d;
        const away = Math.abs(note - v);
        if (away < distance - 1e-9 || (Math.abs(away - distance) <= 1e-9 && note < best)) {
          best = note;
          distance = away;
        }
      }
    return best;
  }
  return v;
}

export const SCALES: Record<string, number[]> = {
  major: [0, 2, 4, 5, 7, 9, 11],
  minor: [0, 2, 3, 5, 7, 8, 10],
  pentatonic: [0, 2, 4, 7, 9],
  chromatic: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11],
};

export const OPS = ["multiply", "add", "max", "min"] as const;

export interface Ranged {
  from?: string;
  in?: [number, number];
  out?: [number, number];
  curve?: Curve;
  amount?: number;
  op?: string;
}

/** A value read by its source's name: a field, a component (`position.y`) or `age`. */
export type Reader = (from: string) => number | undefined;

function ranged(r: Ranged, read: Reader, clamp = true): number | undefined {
  const v = r.from ? read(r.from) : undefined;
  if (v === undefined) return undefined;
  const [i0, i1] = r.in ?? [0, 1];
  const [o0, o1] = r.out ?? [0, 1];
  let t = i1 === i0 ? 0 : (v - i0) / (i1 - i0);
  if (clamp) t = Math.min(1, Math.max(0, t));
  if (r.curve) t = curveAt(r.curve, t);
  return o0 + t * (o1 - o0);
}

/** What an assignment gives for its first component, from the values `read` gives; undefined when a source has no value. */
export function evaluate(a: Assignment, read: Reader): number | undefined {
  let v: number | undefined;
  switch (a.kind) {
    case "constant":
      v = Array.isArray(a.value) ? a.value[0] : typeof a.value === "number" ? a.value : undefined;
      break;
    case "copy":
      v = a.from ? read(a.from) : undefined;
      break;
    case "remap":
      v = ranged({ from: a.from, in: a.in, out: a.out }, read, a.clamp !== false);
      break;
    case "curve":
      v = ranged({ from: a.from, in: a.in, out: a.out, curve: a.curve }, read, a.clamp !== false);
      break;
    case "modulation": {
      const base = a.base as Ranged | undefined;
      if (!base) return undefined;
      let r = ranged(base, read);
      if (r === undefined) return undefined;
      for (const m of (a.modulators as Ranged[] | undefined) ?? []) {
        const mv = ranged(m, read);
        if (mv === undefined) return undefined;
        const amount = m.amount ?? 1;
        switch (m.op ?? "multiply") {
          case "add":
            r = r + amount * mv;
            break;
          case "max":
            r = Math.max(r, amount * mv);
            break;
          case "min":
            r = Math.min(r, amount * mv);
            break;
          default:
            r = r * (1 - amount + amount * mv);
        }
      }
      r = applyStep(a.step as Step | undefined, r);
      if (a.clamp !== false) {
        const [o0, o1] = base.out ?? [0, 1];
        r = Math.min(Math.max(o0, o1), Math.max(Math.min(o0, o1), r));
      }
      return r;
    }
    default:
      return undefined;
  }
  return v === undefined ? undefined : applyStep(a.step as Step | undefined, v);
}

/** A reader over one stream's values (`[name, components]`) and its age. */
export function readerOf(values: [string, number[]][] | Record<string, number[]>, age?: number): Reader {
  const map: Record<string, number[]> = Array.isArray(values) ? Object.fromEntries(values) : values;
  const letters: Record<string, number> = { x: 0, y: 1, z: 2, w: 3, r: 0, g: 1, b: 2, a: 3 };
  return (from) => {
    if (from === "age") return age;
    const [name, part] = from.split(".");
    const v = map[name];
    if (!v) return undefined;
    return v[part !== undefined ? letters[part] ?? 0 : 0];
  };
}
