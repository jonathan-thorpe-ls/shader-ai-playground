//! The hub's virtual MIDI ports through the system (Design §3.4), off Windows. They need no
//! device and no network: another CoreMIDI client in this process plays into the hub's
//! virtual input and reads its virtual output, as Live would.
#![cfg(unix)]

use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, MidirBackend};
use link_protocol::ump;
use link_protocol::*;
use std::sync::mpsc;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(5);

fn wait_feed(peer: &Peer, name: &str, flags: u8) -> u16 {
    peer.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & flags == flags).map(|e| e.id),
        _ => None,
    })
    .unwrap_or_else(|| panic!("no feed {name} with flags {flags:#x}"))
}

/// Waits until the system lists a port of this name, as a destination or a source.
fn wait_port(name: &str, destination: bool) {
    let deadline = Instant::now() + T;
    while Instant::now() < deadline {
        let found = if destination {
            let m = midir::MidiOutput::new("link test").unwrap();
            m.ports().iter().any(|p| m.port_name(p).ok().as_deref() == Some(name))
        } else {
            let m = midir::MidiInput::new("link test").unwrap();
            m.ports().iter().any(|p| m.port_name(p).ok().as_deref() == Some(name))
        };
        if found {
            return;
        }
        std::thread::sleep(Duration::from_millis(20));
    }
    panic!("the system does not list {name}");
}

#[test]
fn the_hubs_virtual_ports_are_seen_by_other_programs_both_ways() {
    // A name of its own, so that a hub running on the machine is not disturbed.
    let name = format!("Link Test {}", std::process::id());
    let config = HubConfig {
        name: "Test Hub".into(),
        port: 0,
        discovery: false,
        local_only: true,
        port_scan: Duration::from_millis(20),
        open_inputs: vec![name.clone()],
        open_outputs: vec![name.clone()],
        ..Default::default()
    };
    let backend = MidirBackend::new(Some(name.clone()));
    let hub = Hub::start(config, Arc::new(backend.clone())).unwrap();
    let p = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), hello(role::CLIENT, "client", "tests"), T).unwrap();
    p.send_connection(Body::Subscribe(Subscribe { pattern: "midi/**".into(), paths: vec![] })).unwrap();
    let in_feed = wait_feed(&p, &format!("midi/in/{name}"), feed_flags::SUBSCRIBED);
    let out_feed = wait_feed(&p, &format!("midi/out/{name}"), feed_flags::WRITABLE);

    // The hub leaves its own ports out of what it lists from the system.
    use link_hub_core::PortBackend;
    assert_eq!(backend.inputs().iter().filter(|n| **n == name).count(), 1);
    assert_eq!(backend.outputs().iter().filter(|n| **n == name).count(), 1);

    // Into the hub: another program sends to the destination the hub made.
    wait_port(&name, true);
    let out = midir::MidiOutput::new("link test").unwrap();
    let port = out.ports().into_iter().find(|q| out.port_name(q).ok().as_deref() == Some(name.as_str())).unwrap();
    let mut conn = out.connect(&port, "link test").unwrap();
    conn.send(&[0x90, 60, 100]).unwrap();
    let got = p.wait_for(T, |f| match &f.body {
        Body::Events(e) if f.feed == in_feed => Some(e.records[0].words().to_vec()),
        _ => None,
    });
    assert_eq!(got, Some(vec![ump::note_on(0, 60, 100)]));

    // Out of the hub: another program listens to the source the hub made.
    wait_port(&name, false);
    let input = midir::MidiInput::new("link test").unwrap();
    let port = input.ports().into_iter().find(|q| input.port_name(q).ok().as_deref() == Some(name.as_str())).unwrap();
    let (tx, rx) = mpsc::channel();
    let _listen = input.connect(&port, "link test", move |_, bytes, _| { let _ = tx.send(bytes.to_vec()); }, ()).unwrap();
    std::thread::sleep(Duration::from_millis(50));
    let records = vec![EventRecord::new(0, &[ump::note_on(0, 64, 90)])];
    p.send_on(out_feed, Body::Events(Events { base_time: 0, records })).unwrap();
    assert_eq!(rx.recv_timeout(T).unwrap(), vec![0x90, 64, 90]);

    // Stopping the hub removes its ports from the system.
    drop(p);
    hub.stop();
    // CoreMIDI tells other programs of the removal a little later, more so while Live watches
    // the ports and other tests run: wait up to 5 s (2 s failed twice in full runs of the
    // workspace at Link Phase 3 M12 and M13, never alone).
    let m = midir::MidiInput::new("link test").unwrap();
    let gone = (0..100).any(|_| {
        std::thread::sleep(Duration::from_millis(50));
        !m.ports().iter().any(|q| m.port_name(q).ok().as_deref() == Some(name.as_str()))
    });
    assert!(gone, "the virtual output outlived the hub by 5 s");
}
