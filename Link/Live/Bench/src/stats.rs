//! Median, 99th percentile and worst of a set of samples, in milliseconds.

pub struct Summary {
    pub count: usize,
    pub median: f64,
    pub p99: f64,
    pub worst: f64,
    pub best: f64,
}

pub fn summarise(ms: &[f64]) -> Summary {
    let mut v = ms.to_vec();
    v.sort_by(|a, b| a.partial_cmp(b).unwrap());
    let at = |q: f64| if v.is_empty() { f64::NAN } else { v[((v.len() - 1) as f64 * q).round() as usize] };
    Summary { count: v.len(), median: at(0.5), p99: at(0.99), worst: *v.last().unwrap_or(&f64::NAN), best: *v.first().unwrap_or(&f64::NAN) }
}

impl std::fmt::Display for Summary {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "median {:.2} ms, p99 {:.2} ms, worst {:.2} ms, best {:.2} ms over {}", self.median, self.p99, self.worst, self.best, self.count)
    }
}
