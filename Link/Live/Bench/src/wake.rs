//! The wake: a system exclusive message `F0 7D 4C 4B F7` sent through the hub to its virtual
//! output port, which Live receives as the input of LinkSpike's control-surface slot. Live
//! calls the script's `receive_midi` for it, and the script serves its queue at once instead of
//! at its next display tick.

use link_hub_core::peer::{hello, Peer};
use link_protocol::*;
use std::time::Duration;

/// The packet of the wake: one complete system exclusive packet of three bytes.
pub const WAKE: [u32; 2] = [(3 << 28) | (3 << 16) | (0x7D << 8) | 0x4C, 0x4B << 24];

pub struct Waker {
    peer: Peer,
    feed: u16,
}

impl Waker {
    pub fn connect(hub: &str, port: &str) -> Result<Waker, String> {
        let peer = Peer::connect(hub, hello(role::CLIENT, "link-bench", "link-bench"), Duration::from_secs(2)).map_err(|e| format!("no hub at {hub}: {e}"))?;
        let name = format!("midi/out/{port}");
        let feed = peer
            .wait_for(Duration::from_secs(2), |f| match &f.body {
                Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::WRITABLE != 0).map(|e| e.id),
                _ => None,
            })
            .ok_or_else(|| format!("the hub has no feed {name}"))?;
        Ok(Waker { peer, feed })
    }

    /// A system exclusive message of any length (its data, without F0 and F7) as UMP packets of
    /// six bytes: complete, or start, continue and end.
    pub fn sysex(&self, data: &[u8]) {
        let chunks: Vec<&[u8]> = data.chunks(6).collect();
        let mut records = Vec::new();
        for (i, c) in chunks.iter().enumerate() {
            let status: u32 = if chunks.len() == 1 { 0 } else if i == 0 { 1 } else if i + 1 == chunks.len() { 3 } else { 2 };
            let mut b = [0u32; 6];
            for (k, x) in c.iter().enumerate() {
                b[k] = *x as u32;
            }
            let w0 = (3 << 28) | (status << 20) | ((c.len() as u32) << 16) | (b[0] << 8) | b[1];
            let w1 = (b[2] << 24) | (b[3] << 16) | (b[4] << 8) | b[5];
            records.push(EventRecord::new(0, &[w0, w1]));
        }
        let _ = self.peer.send_on(self.feed, Body::Events(Events { base_time: 0, records }));
    }

    pub fn wake(&self) {
        let _ = self.peer.send_on(self.feed, Body::Events(Events { base_time: 0, records: vec![EventRecord::new(0, &WAKE)] }));
    }
}
