//! Names, paths and patterns (Protocol §8, §11): segments separated by `/`, `*` for one
//! segment, `**` for any number of segments, none included.

/// True when `name` matches `pattern`.
pub fn matches(pattern: &str, name: &str) -> bool {
    let p: Vec<&str> = pattern.split('/').collect();
    let n: Vec<&str> = if name.is_empty() { Vec::new() } else { name.split('/').collect() };
    match_segments(&p, &n)
}

/// True when some node under `name` could match `pattern`: `name` is a prefix of what the
/// pattern can match. Used to send the ancestors of matching nodes (Protocol §11).
pub fn matches_prefix(pattern: &str, name: &str) -> bool {
    let p: Vec<&str> = pattern.split('/').collect();
    let n: Vec<&str> = if name.is_empty() { Vec::new() } else { name.split('/').collect() };
    prefix_segments(&p, &n)
}

fn match_segments(p: &[&str], n: &[&str]) -> bool {
    match p.first() {
        None => n.is_empty(),
        Some(&"**") => (0..=n.len()).any(|k| match_segments(&p[1..], &n[k..])),
        Some(&seg) => !n.is_empty() && (seg == "*" || seg == n[0]) && match_segments(&p[1..], &n[1..]),
    }
}

fn prefix_segments(p: &[&str], n: &[&str]) -> bool {
    if n.is_empty() {
        return true;
    }
    match p.first() {
        None => false,
        Some(&"**") => true,
        Some(&seg) => (seg == "*" || seg == n[0]) && prefix_segments(&p[1..], &n[1..]),
    }
}

/// Makes a port's name one segment of a feed name (Protocol §8): each `/` becomes `-`.
pub fn segment(name: &str) -> String {
    name.replace('/', "-")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn patterns_of_the_specification() {
        assert!(matches("midi/in/*", "midi/in/Keystation"));
        assert!(!matches("midi/in/*", "midi/in"));
        assert!(matches("live/**", "live/time"));
        assert!(matches("live/**", "live/state"));
        assert!(matches("live/**", "live"));
        assert!(matches("tracks/*/name", "tracks/0/name"));
        assert!(!matches("tracks/*/name", "tracks/0/clips/1/name"));
        assert!(matches("tracks/**", "tracks/0/clips/1/name"));
        assert!(matches("**/name", "tracks/0/name"));
        assert!(matches("live/state", "live/state"));
        assert!(!matches("live/state", "live/time"));
    }

    #[test]
    fn prefixes_are_ancestors_of_what_may_match() {
        assert!(matches_prefix("tracks/*/name", "tracks"));
        assert!(matches_prefix("tracks/*/name", "tracks/3"));
        assert!(!matches_prefix("tracks/*/name", "scenes"));
        assert!(matches_prefix("tracks/*/name", ""));
        assert!(!matches_prefix("tracks/*/name", "tracks/3/name/x"));
    }
}
