//! OSC 1.0 messages, as the Live bridge and the Max for Live device exchange them
//! (LiveSession.md §7.1): one message a datagram, no bundles. Max's `udpsend` writes `i`, `f`
//! and `s`; `d` and `h` are read too.

#[derive(Clone, Debug, PartialEq)]
pub enum Arg {
    Int(i32),
    Float(f32),
    Text(String),
    Double(f64),
    Long(i64),
    True,
    False,
    Nil,
}

impl Arg {
    /// The argument as an integer, whatever its numeric type.
    pub fn int(&self) -> Option<i64> {
        match self {
            Arg::Int(v) => Some(*v as i64),
            Arg::Long(v) => Some(*v),
            Arg::Float(v) => Some(*v as i64),
            Arg::Double(v) => Some(*v as i64),
            Arg::True => Some(1),
            Arg::False => Some(0),
            _ => None,
        }
    }

    /// The argument as a float, whatever its numeric type.
    pub fn float(&self) -> Option<f64> {
        match self {
            Arg::Int(v) => Some(*v as f64),
            Arg::Long(v) => Some(*v as f64),
            Arg::Float(v) => Some(*v as f64),
            Arg::Double(v) => Some(*v),
            _ => None,
        }
    }

    pub fn text(&self) -> Option<&str> {
        match self {
            Arg::Text(s) => Some(s),
            _ => None,
        }
    }
}

fn put_string(out: &mut Vec<u8>, s: &str) {
    out.extend_from_slice(s.as_bytes());
    out.push(0);
    while out.len() % 4 != 0 {
        out.push(0);
    }
}

/// Encodes one message.
pub fn encode(address: &str, args: &[Arg]) -> Vec<u8> {
    let mut out = Vec::with_capacity(64);
    put_string(&mut out, address);
    let mut tags = String::from(",");
    for a in args {
        tags.push(match a {
            Arg::Int(_) => 'i',
            Arg::Float(_) => 'f',
            Arg::Text(_) => 's',
            Arg::Double(_) => 'd',
            Arg::Long(_) => 'h',
            Arg::True => 'T',
            Arg::False => 'F',
            Arg::Nil => 'N',
        });
    }
    put_string(&mut out, &tags);
    for a in args {
        match a {
            Arg::Int(v) => out.extend_from_slice(&v.to_be_bytes()),
            Arg::Float(v) => out.extend_from_slice(&v.to_be_bytes()),
            Arg::Text(s) => put_string(&mut out, s),
            Arg::Double(v) => out.extend_from_slice(&v.to_be_bytes()),
            Arg::Long(v) => out.extend_from_slice(&v.to_be_bytes()),
            Arg::True | Arg::False | Arg::Nil => {}
        }
    }
    out
}

fn get_string(bytes: &[u8], at: &mut usize) -> Option<String> {
    let rest = bytes.get(*at..)?;
    let end = rest.iter().position(|b| *b == 0)?;
    let s = String::from_utf8_lossy(&rest[..end]).into_owned();
    *at += (end + 4) & !3;
    Some(s)
}

fn get<const N: usize>(bytes: &[u8], at: &mut usize) -> Option<[u8; N]> {
    let v = bytes.get(*at..*at + N)?.try_into().ok()?;
    *at += N;
    Some(v)
}

/// Decodes one message: its address and arguments. None when it is not a message this reads
/// (a bundle, an unknown type, a short datagram).
pub fn decode(bytes: &[u8]) -> Option<(String, Vec<Arg>)> {
    let mut at = 0;
    let address = get_string(bytes, &mut at)?;
    if !address.starts_with('/') {
        return None;
    }
    if at >= bytes.len() {
        return Some((address, Vec::new()));
    }
    let tags = get_string(bytes, &mut at)?;
    let tags = tags.strip_prefix(',')?;
    let mut args = Vec::with_capacity(tags.len());
    for t in tags.chars() {
        args.push(match t {
            'i' => Arg::Int(i32::from_be_bytes(get(bytes, &mut at)?)),
            'f' => Arg::Float(f32::from_be_bytes(get(bytes, &mut at)?)),
            's' | 'S' => Arg::Text(get_string(bytes, &mut at)?),
            'd' => Arg::Double(f64::from_be_bytes(get(bytes, &mut at)?)),
            'h' => Arg::Long(i64::from_be_bytes(get(bytes, &mut at)?)),
            'T' => Arg::True,
            'F' => Arg::False,
            'N' => Arg::Nil,
            _ => return None,
        });
    }
    Some((address, args))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_message_goes_and_comes_back() {
        let args = vec![Arg::Int(-3), Arg::Float(0.5), Arg::Text("tracks/0/name".into()), Arg::Text(String::new()), Arg::Double(1e10), Arg::Long(-1), Arg::True];
        let bytes = encode("/link/changes", &args);
        assert_eq!(bytes.len() % 4, 0);
        assert_eq!(decode(&bytes), Some(("/link/changes".to_string(), args)));
    }

    #[test]
    fn max_s_bytes_are_read() {
        // As Max's udpsend writes `/link/pong 7`.
        let bytes = b"/link/pong\0\0,i\0\0\0\0\0\x07";
        assert_eq!(decode(bytes), Some(("/link/pong".to_string(), vec![Arg::Int(7)])));
        assert_eq!(decode(b"#bundle\0"), None);
    }
}
