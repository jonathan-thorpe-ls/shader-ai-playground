//! Musical time from MIDI clock (Docs/Link/Design.md §8): 24 clocks a quarter note, with start,
//! stop, continue and song position. The follower estimates the tempo and gives segments. It
//! cannot look ahead and knows no signature: the user sets one.
//!
//! - **Tempo**: a least-squares line through the times of the last 48 clocks (two beats),
//!   which smooths the jitter of a driver's time stamps. When the last eight clocks part from
//!   the window by more than 3 %, the tempo changed: the window starts again from the last
//!   four clocks, so the new tempo is followed within a beat.
//! - **Start** (`FA`): the position is 0 and playing; a segment with the flag jump.
//! - **Continue** (`FB`): playing from where it stopped; a jump.
//! - **Stop** (`FC`): not playing, at the position of the last clock.
//! - **Song position** (`F2`): the position moves (sixteenths); a jump.
//! - While playing, a correction (no jump) at each beat, and at once when the tempo moved by
//!   more than 0.5 %.

use link_protocol::{segment_flags, Segment};

const WINDOW: usize = 48;
const SHORT: usize = 8;
const RESTART: usize = 4;

pub struct MidiClockFollower {
    pub numerator: u8,
    pub denominator: u8,
    times: [i64; WINDOW],
    count: usize,
    next: usize,
    /// Clocks since the position was last set.
    ticks: i64,
    /// The position, in quarter notes, when it was last set.
    base_beat: f64,
    playing: bool,
    tempo: f64,
    published_tempo: f64,
    last_published_tick: i64,
}

impl MidiClockFollower {
    pub fn new(numerator: u8, denominator: u8) -> Self {
        MidiClockFollower {
            numerator,
            denominator,
            times: [0; WINDOW],
            count: 0,
            next: 0,
            ticks: 0,
            base_beat: 0.0,
            playing: false,
            tempo: 120.0,
            published_tempo: 0.0,
            last_published_tick: i64::MIN,
        }
    }

    pub fn tempo(&self) -> f64 {
        self.tempo
    }

    pub fn playing(&self) -> bool {
        self.playing
    }

    fn beat(&self) -> f64 {
        self.base_beat + self.ticks as f64 / 24.0
    }

    fn segment(&self, t: i64, jump: bool) -> Segment {
        let mut flags = 0;
        if self.playing {
            flags |= segment_flags::PLAYING;
        }
        if jump {
            flags |= segment_flags::JUMP;
        }
        Segment { time: t, beat: self.beat(), tempo: self.tempo, bar_origin: 0.0, numerator: self.numerator, denominator: self.denominator, flags }
    }

    /// The period of a clock, in microseconds, by least squares over the last `n` clocks.
    fn slope(&self, n: usize) -> f64 {
        let start = (self.next + WINDOW - n) % WINDOW;
        let t0 = self.times[start];
        let (mut sx, mut sy, mut sxx, mut sxy) = (0.0, 0.0, 0.0, 0.0);
        for i in 0..n {
            let x = i as f64;
            let y = (self.times[(start + i) % WINDOW] - t0) as f64;
            sx += x;
            sy += y;
            sxx += x * x;
            sxy += x * y;
        }
        let nf = n as f64;
        (nf * sxy - sx * sy) / (nf * sxx - sx * sx)
    }

    fn estimate(&mut self) {
        let n = self.count.min(WINDOW);
        if n < 6 {
            return;
        }
        let mut slope = self.slope(n);
        // A change of tempo: the last eight clocks part from the whole window by more than
        // 3 % (jitter of a millisecond moves them by well under 1 %). The window then starts
        // again from the last four clocks, so that the new tempo is followed within a beat.
        if n > SHORT {
            let short = self.slope(SHORT);
            if short > 0.0 && slope > 0.0 && ((short - slope) / slope).abs() > 0.03 {
                self.count = RESTART;
                slope = short;
            }
        }
        if slope > 0.0 {
            self.tempo = 60_000_000.0 / (slope * 24.0);
        }
    }

    fn reset_window(&mut self) {
        self.count = 0;
        self.next = 0;
    }

    /// Takes one system message (its status byte and data) at hub time `t`; returns a segment
    /// to publish, if any.
    pub fn on_message(&mut self, status: u8, data1: u8, data2: u8, t: i64) -> Option<Segment> {
        match status {
            0xF8 => {
                self.times[self.next] = t;
                self.next = (self.next + 1) % WINDOW;
                self.count += 1;
                if !self.playing {
                    return None;
                }
                // The first clock after start or continue is the position itself.
                if self.count > 1 {
                    self.ticks += 1;
                }
                self.estimate();
                let moved = self.published_tempo > 0.0 && ((self.tempo - self.published_tempo).abs() / self.published_tempo) > 0.005;
                let on_beat = self.ticks % 24 == 0 && self.ticks != self.last_published_tick;
                if (moved && self.ticks - self.last_published_tick >= 6) || on_beat {
                    self.published_tempo = self.tempo;
                    self.last_published_tick = self.ticks;
                    return Some(self.segment(t, false));
                }
                None
            }
            0xFA => {
                self.base_beat = 0.0;
                self.ticks = 0;
                self.playing = true;
                self.reset_window();
                self.published_tempo = self.tempo;
                self.last_published_tick = 0;
                Some(self.segment(t, true))
            }
            0xFB => {
                self.base_beat = self.beat();
                self.ticks = 0;
                self.playing = true;
                self.reset_window();
                self.published_tempo = self.tempo;
                self.last_published_tick = 0;
                Some(self.segment(t, true))
            }
            0xFC => {
                self.playing = false;
                Some(self.segment(t, false))
            }
            0xF2 => {
                let sixteenths = (data1 as i64) | ((data2 as i64) << 7);
                self.base_beat = sixteenths as f64 / 4.0;
                self.ticks = 0;
                self.reset_window();
                Some(self.segment(t, true))
            }
            _ => None,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Clocks at a tempo with a pseudo-random jitter of up to ±`jitter` µs.
    fn clocks(f: &mut MidiClockFollower, from: i64, tempo: f64, n: usize, jitter: i64, seed: &mut u64) -> (Vec<Segment>, i64) {
        let period = 60_000_000.0 / (tempo * 24.0);
        let mut out = Vec::new();
        let mut t = from;
        for i in 0..n {
            *seed = seed.wrapping_mul(6364136223846793005).wrapping_add(1442695040888963407);
            let j = ((*seed >> 33) % (2 * jitter as u64 + 1)) as i64 - jitter;
            t = from + (i as f64 * period) as i64;
            if let Some(s) = f.on_message(0xF8, 0, 0, t + j) {
                out.push(s);
            }
        }
        (out, t + period as i64)
    }

    #[test]
    fn follows_a_steady_tempo_through_jitter() {
        let mut f = MidiClockFollower::new(4, 4);
        let mut seed = 7;
        let start = f.on_message(0xFA, 0, 0, 1_000_000).unwrap();
        assert!(start.flags & segment_flags::JUMP != 0 && start.beat == 0.0);
        let (segs, _) = clocks(&mut f, 1_000_000, 128.0, 24 * 16 + 1, 1000, &mut seed);
        let last = segs.last().unwrap();
        assert!((last.tempo - 128.0).abs() / 128.0 < 0.005, "tempo {}", last.tempo);
        assert_eq!(last.beat, 16.0);
        assert!(segs.iter().all(|s| s.flags & segment_flags::JUMP == 0));
    }

    #[test]
    fn a_tempo_change_is_published_within_a_beat() {
        let mut f = MidiClockFollower::new(4, 4);
        let mut seed = 3;
        f.on_message(0xFA, 0, 0, 0);
        let (_, t) = clocks(&mut f, 0, 120.0, 24 * 4 + 1, 200, &mut seed);
        let (segs, _) = clocks(&mut f, t, 90.0, 24, 200, &mut seed);
        let last = segs.last().unwrap();
        assert!((last.tempo - 90.0).abs() < 3.0, "{segs:?}");
        assert_eq!(last.beat, 5.0);
    }

    #[test]
    fn stop_song_position_and_continue() {
        let mut f = MidiClockFollower::new(3, 4);
        let mut seed = 1;
        f.on_message(0xFA, 0, 0, 0);
        clocks(&mut f, 0, 120.0, 49, 0, &mut seed);
        let stop = f.on_message(0xFC, 0, 0, 1_100_000).unwrap();
        assert!(!stop.playing() && stop.beat == 2.0);
        let pos = f.on_message(0xF2, 32, 0, 1_200_000).unwrap();
        assert_eq!(pos.beat, 8.0);
        assert!(pos.flags & segment_flags::JUMP != 0 && !pos.playing());
        let cont = f.on_message(0xFB, 0, 0, 1_300_000).unwrap();
        assert!(cont.playing() && cont.beat == 8.0 && cont.numerator == 3);
    }
}
