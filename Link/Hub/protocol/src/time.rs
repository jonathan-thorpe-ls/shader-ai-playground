//! Musical time from segments (Protocol §10).

use crate::frame::{segment_flags, Segment};

impl Segment {
    pub fn playing(&self) -> bool {
        self.flags & segment_flags::PLAYING != 0
    }

    /// The beat at hub time `t` (microseconds), within this segment.
    pub fn beat_at(&self, t: i64) -> f64 {
        if self.playing() {
            self.beat + (t - self.time) as f64 * self.tempo / 60_000_000.0
        } else {
            self.beat
        }
    }

    /// The hub time at which this segment reaches `beat`, if it is playing.
    pub fn time_of(&self, beat: f64) -> Option<i64> {
        if !self.playing() || self.tempo <= 0.0 {
            return None;
        }
        Some(self.time + ((beat - self.beat) * 60_000_000.0 / self.tempo).round() as i64)
    }

    /// A bar's length in quarter notes.
    pub fn bar_length(&self) -> f64 {
        if self.denominator == 0 {
            4.0
        } else {
            self.numerator as f64 * 4.0 / self.denominator as f64
        }
    }

    /// The bar (from 0) and the position in it, in quarter notes, at a beat.
    pub fn bar_of(&self, beat: f64) -> (i64, f64) {
        let len = self.bar_length();
        let x = (beat - self.bar_origin) / len;
        let bar = x.floor();
        (bar as i64, (x - bar) * len)
    }
}

/// The segment that holds at time `t`: the last whose effective time is not after `t`, or the
/// first when `t` is before them all.
pub fn segment_at(segments: &[Segment], t: i64) -> Option<&Segment> {
    segments.iter().rev().find(|s| s.time <= t).or(segments.first())
}

/// Merges a time frame into what is known (Protocol §10): every segment whose effective time
/// is not before the first new one is replaced.
pub fn merge(known: &mut Vec<Segment>, new: &[Segment]) {
    if let Some(first) = new.first() {
        known.retain(|s| s.time < first.time);
        known.extend_from_slice(new);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn seg(time: i64, beat: f64, tempo: f64, origin: f64, num: u8) -> Segment {
        Segment { time, beat, tempo, bar_origin: origin, numerator: num, denominator: 4, flags: segment_flags::PLAYING }
    }

    #[test]
    fn beats_and_bars() {
        let s = seg(1_000_000, 16.0, 120.0, 0.0, 4);
        assert_eq!(s.beat_at(9_000_000), 32.0);
        assert_eq!(s.bar_of(17.5), (4, 1.5));
        assert_eq!(s.time_of(32.0), Some(9_000_000));
    }

    #[test]
    fn merging_replaces_from_the_first_new_segment() {
        let mut known = vec![seg(0, 0.0, 120.0, 0.0, 4), seg(5, 0.0, 120.0, 0.0, 4), seg(9, 0.0, 90.0, 0.0, 3)];
        merge(&mut known, &[seg(5, 1.0, 100.0, 0.0, 4)]);
        assert_eq!(known.len(), 2);
        assert_eq!(known[1].tempo, 100.0);
        assert_eq!(segment_at(&known, 7).unwrap().tempo, 100.0);
    }
}
