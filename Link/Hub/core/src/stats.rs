//! Samples of a delay, and their median, 99th percentile and worst (plan rule 8).

use link_protocol::Measure;
use serde::Serialize;

/// The last samples of a measure, in a ring made once.
#[derive(Clone)]
pub struct SampleRing {
    samples: Vec<i64>,
    next: usize,
    filled: usize,
    /// Every sample ever added.
    pub total: u64,
}

impl SampleRing {
    pub fn new(capacity: usize) -> Self {
        SampleRing { samples: vec![0; capacity.max(1)], next: 0, filled: 0, total: 0 }
    }

    pub fn add(&mut self, v: i64) {
        self.samples[self.next] = v;
        self.next = (self.next + 1) % self.samples.len();
        self.filled = (self.filled + 1).min(self.samples.len());
        self.total += 1;
    }

    pub fn clear(&mut self) {
        self.next = 0;
        self.filled = 0;
    }

    pub fn len(&self) -> usize {
        self.filled
    }

    pub fn is_empty(&self) -> bool {
        self.filled == 0
    }

    /// The summary of the samples held. Allocates (a sorted copy): not for the message path.
    pub fn summary(&self) -> Summary {
        summarise(&self.samples[..self.filled])
    }
}

/// Median, 99th percentile and worst of samples in microseconds.
#[derive(Copy, Clone, Debug, Default, Serialize, PartialEq)]
pub struct Summary {
    pub count: u64,
    pub median: i64,
    pub p99: i64,
    pub worst: i64,
}

impl From<Measure> for Summary {
    fn from(m: Measure) -> Self {
        Summary { count: m.count as u64, median: m.median as i64, p99: m.p99 as i64, worst: m.worst as i64 }
    }
}

impl Summary {
    pub fn to_measure(&self) -> Measure {
        let c = |v: i64| v.clamp(i32::MIN as i64, i32::MAX as i64) as i32;
        Measure { count: self.count.min(u32::MAX as u64) as u32, median: c(self.median), p99: c(self.p99), worst: c(self.worst) }
    }
}

/// The nearest-rank percentiles of a set of samples.
pub fn summarise(samples: &[i64]) -> Summary {
    if samples.is_empty() {
        return Summary::default();
    }
    let mut s = samples.to_vec();
    s.sort_unstable();
    let rank = |p: f64| s[(((p * s.len() as f64).ceil() as usize).max(1) - 1).min(s.len() - 1)];
    Summary { count: s.len() as u64, median: rank(0.5), p99: rank(0.99), worst: *s.last().unwrap() }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn percentiles_by_nearest_rank() {
        let v: Vec<i64> = (1..=100).collect();
        let s = summarise(&v);
        assert_eq!((s.median, s.p99, s.worst, s.count), (50, 99, 100, 100));
        let mut r = SampleRing::new(3);
        for x in [5, 1, 9, 7] {
            r.add(x);
        }
        assert_eq!(r.summary().worst, 9);
        assert_eq!(r.len(), 3);
    }
}
