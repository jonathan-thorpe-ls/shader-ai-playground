//! MIDI 1.0 bytes and Universal MIDI Packet words (Protocol §9). The hub converts at its
//! ports: bytes from a port into UMP, UMP to bytes for a port, never with running status.

/// The number of 32-bit words of a UMP message, from its first word's message type.
pub fn word_count(word0: u32) -> usize {
    match word0 >> 28 {
        0 | 1 | 2 | 6 | 7 => 1,
        3 | 4 | 8 | 9 | 10 => 2,
        11 | 12 => 3,
        _ => 4,
    }
}

/// A MIDI 1.0 channel voice message (type 2) in one word, group 0.
pub fn channel_voice(status: u8, data1: u8, data2: u8) -> u32 {
    (2u32 << 28) | ((status as u32) << 16) | (((data1 & 0x7F) as u32) << 8) | (data2 & 0x7F) as u32
}

/// A system common or real-time message (type 1) in one word, group 0.
pub fn system(status: u8, data1: u8, data2: u8) -> u32 {
    (1u32 << 28) | ((status as u32) << 16) | (((data1 & 0x7F) as u32) << 8) | (data2 & 0x7F) as u32
}

pub fn note_on(channel: u8, key: u8, velocity: u8) -> u32 {
    channel_voice(0x90 | (channel & 0xF), key, velocity)
}

pub fn note_off(channel: u8, key: u8, velocity: u8) -> u32 {
    channel_voice(0x80 | (channel & 0xF), key, velocity)
}

/// The status byte of a message of type 1 or 2.
pub fn status_byte(word0: u32) -> u8 {
    ((word0 >> 16) & 0xFF) as u8
}

/// The number of data bytes after a MIDI 1.0 status byte (channel voice and system common).
fn data_length(status: u8) -> usize {
    match status & 0xF0 {
        0x80 | 0x90 | 0xA0 | 0xB0 | 0xE0 => 2,
        0xC0 | 0xD0 => 1,
        _ => match status {
            0xF1 | 0xF3 => 1,
            0xF2 => 2,
            _ => 0,
        },
    }
}

/// Reads a MIDI 1.0 byte stream into UMP messages: running status, real-time bytes between
/// the bytes of another message, system exclusive cut into packets of six. What it cannot
/// read it counts. Allocates nothing.
#[derive(Default)]
pub struct ByteParser {
    running: u8,
    data: [u8; 2],
    have: usize,
    sysex: [u8; 6],
    sysex_len: usize,
    in_sysex: bool,
    sysex_started: bool,
    pub dropped: u64,
}

impl ByteParser {
    pub fn new() -> Self {
        Self::default()
    }

    /// Parses bytes, calling `emit` with each message's words (1 or 2).
    pub fn parse(&mut self, bytes: &[u8], mut emit: impl FnMut(&[u32])) {
        for &b in bytes {
            self.byte(b, &mut emit);
        }
    }

    fn flush_sysex(&mut self, last: bool, emit: &mut impl FnMut(&[u32])) {
        let part: u32 = match (self.sysex_started, last) {
            (false, true) => 0,
            (false, false) => 1,
            (true, false) => 2,
            (true, true) => 3,
        };
        let b = &self.sysex;
        let n = self.sysex_len as u32;
        let w0 = (3u32 << 28) | (part << 20) | (n << 16) | ((b[0] as u32) << 8) | b[1] as u32;
        let w1 = ((b[2] as u32) << 24) | ((b[3] as u32) << 16) | ((b[4] as u32) << 8) | b[5] as u32;
        emit(&[w0, w1]);
        self.sysex = [0; 6];
        self.sysex_len = 0;
        self.sysex_started = !last;
    }

    fn byte(&mut self, b: u8, emit: &mut impl FnMut(&[u32])) {
        if b >= 0xF8 {
            // Real time: passes through anything, even system exclusive.
            emit(&[system(b, 0, 0)]);
            return;
        }
        if self.in_sysex {
            if b < 0x80 {
                if self.sysex_len == 6 {
                    self.flush_sysex(false, emit);
                }
                self.sysex[self.sysex_len] = b;
                self.sysex_len += 1;
                return;
            }
            // F7 ends it; any other status ends it too and is then read.
            self.flush_sysex(true, emit);
            self.in_sysex = false;
            self.sysex_started = false;
            if b == 0xF7 {
                return;
            }
        }
        if b == 0xF0 {
            self.in_sysex = true;
            self.sysex_started = false;
            self.sysex_len = 0;
            self.running = 0;
            return;
        }
        if b >= 0x80 {
            self.have = 0;
            if b >= 0xF0 {
                // System common clears running status.
                self.running = 0;
                if data_length(b) == 0 {
                    if b == 0xF7 {
                        self.dropped += 1;
                    } else {
                        emit(&[system(b, 0, 0)]);
                    }
                    return;
                }
            }
            self.running = b;
            return;
        }
        if self.running == 0 {
            self.dropped += 1;
            return;
        }
        self.data[self.have] = b;
        self.have += 1;
        if self.have == data_length(self.running) {
            let (d1, d2) = (self.data[0], if self.have > 1 { self.data[1] } else { 0 });
            if self.running >= 0xF0 {
                emit(&[system(self.running, d1, d2)]);
                self.running = 0;
            } else {
                emit(&[channel_voice(self.running, d1, d2)]);
            }
            self.have = 0;
        }
    }
}

/// Writes a UMP message as MIDI 1.0 bytes into `out`, with its status byte every time. Returns
/// the number of bytes; 0 for a message that has no MIDI 1.0 form (types 0, 4 and above),
/// which a port cannot take. A system exclusive packet gives its part: F0 at its start, F7 at
/// its end.
pub fn to_bytes(words: &[u32], out: &mut [u8; 8]) -> usize {
    let w0 = words[0];
    match w0 >> 28 {
        1 | 2 => {
            let status = status_byte(w0);
            out[0] = status;
            let n = data_length(status);
            if n >= 1 {
                out[1] = ((w0 >> 8) & 0x7F) as u8;
            }
            if n >= 2 {
                out[2] = (w0 & 0x7F) as u8;
            }
            1 + n
        }
        3 if words.len() >= 2 => {
            let part = (w0 >> 20) & 0xF;
            let count = ((w0 >> 16) & 0xF).min(6) as usize;
            let w1 = words[1];
            let data = [
                ((w0 >> 8) & 0x7F) as u8,
                (w0 & 0x7F) as u8,
                ((w1 >> 24) & 0x7F) as u8,
                ((w1 >> 16) & 0x7F) as u8,
                ((w1 >> 8) & 0x7F) as u8,
                (w1 & 0x7F) as u8,
            ];
            let mut n = 0;
            if part == 0 || part == 1 {
                out[n] = 0xF0;
                n += 1;
            }
            out[n..n + count].copy_from_slice(&data[..count]);
            n += count;
            if part == 0 || part == 3 {
                out[n] = 0xF7;
                n += 1;
            }
            n
        }
        _ => 0,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn parse(bytes: &[u8]) -> Vec<Vec<u32>> {
        let mut p = ByteParser::new();
        let mut out = Vec::new();
        p.parse(bytes, |w| out.push(w.to_vec()));
        out
    }

    #[test]
    fn running_status_and_real_time_between_bytes() {
        let got = parse(&[0x90, 60, 0xF8, 100, 62, 90]);
        assert_eq!(got, vec![vec![system(0xF8, 0, 0)], vec![note_on(0, 60, 100)], vec![note_on(0, 62, 90)]]);
    }

    #[test]
    fn sysex_in_packets_of_six() {
        let got = parse(&[0xF0, 1, 2, 3, 4, 5, 6, 7, 0xF7]);
        assert_eq!(got.len(), 2);
        assert_eq!(got[0][0] >> 28, 3);
        assert_eq!((got[0][0] >> 20) & 0xF, 1); // start
        assert_eq!((got[1][0] >> 20) & 0xF, 3); // end
        assert_eq!((got[1][0] >> 16) & 0xF, 1); // one byte
    }

    #[test]
    fn round_trip_to_bytes() {
        let mut out = [0u8; 8];
        let n = to_bytes(&[note_on(2, 64, 33)], &mut out);
        assert_eq!(&out[..n], &[0x92, 64, 33]);
        let n = to_bytes(&[channel_voice(0xC5, 7, 0)], &mut out);
        assert_eq!(&out[..n], &[0xC5, 7]);
        let sx = parse(&[0xF0, 0x7E, 0x7F, 0x09, 0xF7]);
        let n = to_bytes(&sx[0], &mut out);
        assert_eq!(&out[..n], &[0xF0, 0x7E, 0x7F, 0x09, 0xF7]);
    }

    #[test]
    fn song_position_clears_running_status() {
        let got = parse(&[0x90, 60, 100, 0xF2, 0x10, 0x01, 61]);
        assert_eq!(got.len(), 2);
        assert_eq!(got[1], vec![system(0xF2, 0x10, 0x01)]);
    }
}
