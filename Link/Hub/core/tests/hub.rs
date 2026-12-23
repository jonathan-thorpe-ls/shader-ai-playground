//! The hub with scripted ports and scripted peers (plan §5.7): no device, no network beyond
//! this machine.

use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::ump;
use link_protocol::*;
use std::io::Write;
use std::net::TcpStream;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);

fn start(backend: &ScriptedBackend, f: impl FnOnce(&mut HubConfig)) -> Hub {
    let mut c = HubConfig { name: "Test Hub".into(), hub_id: 0xABCD, port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(20), ..Default::default() };
    f(&mut c);
    Hub::start(c, Arc::new(backend.clone())).unwrap()
}

fn connect(hub: &Hub, role: u8, name: &str) -> Peer {
    Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), hello(role, name, "tests"), T).unwrap()
}

/// Waits for the feed list entry of a name that has all of `flags`.
fn wait_feed(peer: &Peer, name: &str, flags: u8) -> FeedEntry {
    peer.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & flags == flags).cloned(),
        _ => None,
    })
    .unwrap_or_else(|| panic!("no feed {name} with flags {flags:#x}"))
}

fn wait_events(peer: &Peer, feed: u16) -> (u32, Events) {
    peer.wait_for(T, |f| match &f.body {
        Body::Events(e) if f.feed == feed => Some((f.sequence, e.clone())),
        _ => None,
    })
    .expect("no events")
}

#[test]
fn hello_gives_welcome_and_feed_list_and_a_wrong_version_is_refused() {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    assert_eq!(p.welcome.hub_id, 0xABCD);
    assert_eq!(p.welcome.hub_name, "Test Hub");
    assert!(p.welcome.peer_id > 0);
    let list = p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) if l.mode == 0 => Some(l.clone()),
        _ => None,
    });
    assert!(list.unwrap().entries.iter().any(|e| e.name == "midi/in/Keys" && e.kind == FeedKind::Events as u8 && e.publisher == 0));

    let mut h = hello(role::CLIENT, "old", "tests");
    h.major = 9;
    let err = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), h, T).err().unwrap();
    assert!(err.to_string().contains("refused (1)"), "{err}");
}

#[test]
fn the_first_frame_must_be_hello() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    // Its receive buffer is made small before it connects, so that the
    // kernel cannot hold everything the hub sends: macOS lets a loopback
    // connection's buffers grow to 4 MB a side.
    let raw = socket2::Socket::new(socket2::Domain::IPV4, socket2::Type::STREAM, None).unwrap();
    raw.set_recv_buffer_size(4096).unwrap();
    raw.connect(&hub.address().into()).unwrap();
    let mut s: TcpStream = raw.into();
    link_hub_core::ws::connect(&mut s, "127.0.0.1", WEBSOCKET_PATH, SUBPROTOCOL).unwrap();
    let ping = Frame::connection(Body::Ping { peer_time: 1 }).to_bytes();
    s.write_all(&link_hub_core::ws::client_frame(2, &ping, [1, 2, 3, 4])).unwrap();
    let mut r = link_hub_core::ws::MessageReader::new();
    s.set_read_timeout(Some(T)).unwrap();
    assert!(matches!(r.read(&mut s).unwrap(), link_hub_core::ws::Incoming::Binary));
    match Frame::decode(&r.buffer).unwrap().body {
        Body::Refuse(reason) => assert_eq!(reason.reason, refuse_reason::NOT_HELLO),
        b => panic!("{b:?}"),
    }
}

#[test]
fn a_note_from_a_port_reaches_a_subscriber_with_its_time() {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    p.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    let feed = wait_feed(&p, "midi/in/Keys", feed_flags::SUBSCRIBED).id;
    let before = hub.now();
    assert!(ports.play("Keys", &[0x90, 60, 100]));
    assert!(ports.play("Keys", &[62, 90])); // running status
    let after = hub.now();
    let (s0, e0) = wait_events(&p, feed);
    let (s1, e1) = wait_events(&p, feed);
    assert_eq!(s1, s0.wrapping_add(1));
    assert_eq!(e0.records[0].words(), &[ump::note_on(0, 60, 100)]);
    assert_eq!(e1.records[0].words(), &[ump::note_on(0, 62, 90)]);
    assert!(e0.base_time >= before && e1.base_time <= after);
    // Clock is taken out of the events feed by default.
    ports.play("Keys", &[0xF8, 0x80, 60, 0]);
    let (_, e2) = wait_events(&p, feed);
    assert_eq!(e2.records.len(), 1);
    assert_eq!(e2.records[0].words(), &[ump::note_off(0, 60, 0)]);
    let s = hub.summary();
    assert!(s.peers[0].hub_delay.count >= 3);
}

#[test]
fn a_subscription_holds_before_its_feed_exists_and_feeds_come_and_go() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    p.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    std::thread::sleep(Duration::from_millis(50));
    ports.add_input("Late/Port");
    let feed = wait_feed(&p, "midi/in/Late-Port", feed_flags::SUBSCRIBED).id;
    ports.play("Late/Port", &[0x91, 40, 1]);
    assert_eq!(wait_events(&p, feed).1.records[0].words(), &[ump::note_on(1, 40, 1)]);
    ports.remove_input("Late/Port");
    wait_feed(&p, "midi/in/Late-Port", feed_flags::REMOVED);
    p.send_connection(Body::Unsubscribe { pattern: "midi/in/*".into() }).unwrap();
}

#[test]
fn events_sent_to_an_output_feed_leave_its_port_as_bytes() {
    let ports = ScriptedBackend::new();
    ports.add_output("Synth");
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    let feed = wait_feed(&p, "midi/out/Synth", feed_flags::WRITABLE).id;
    let records = vec![EventRecord::new(0, &[ump::note_on(2, 64, 33)]), EventRecord::new(10, &[ump::channel_voice(0xE2, 0, 64)])];
    p.send_on(feed, Body::Events(Events { base_time: p.hub_now(), records })).unwrap();
    let until = Instant::now() + T;
    while ports.sent("Synth").len() < 2 && Instant::now() < until {
        std::thread::sleep(Duration::from_millis(5));
    }
    assert_eq!(ports.sent("Synth"), vec![vec![0x92, 64, 33], vec![0xE2, 0, 64]]);
    // Switched off, the output ends what it has sounding and takes nothing; every peer is told,
    // though none subscribes to an output.
    hub.switch_feed(feed, false);
    let flags = p.wait_for(T, |f| match f.body {
        Body::FeedSwitched { flags } if f.feed == feed => Some(flags),
        _ => None,
    });
    assert_eq!(flags, Some(0), "a peer that may write to the output is told it is off");
    std::thread::sleep(Duration::from_millis(50));
    p.send_on(feed, Body::Events(Events { base_time: 0, records: vec![EventRecord::new(0, &[ump::note_on(0, 1, 1)])] })).unwrap();
    std::thread::sleep(Duration::from_millis(50));
    assert_eq!(ports.sent("Synth")[2], vec![0x82, 64, 0]);
    assert_eq!(ports.sent("Synth").len(), 3);
}

#[test]
fn a_feed_switched_off_carries_nothing_and_says_so() {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    p.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/Keys".into(), paths: vec![] })).unwrap();
    let feed = wait_feed(&p, "midi/in/Keys", feed_flags::SUBSCRIBED).id;
    hub.switch_feed(feed, false);
    let flags = p.wait_for(T, |f| match f.body {
        Body::FeedSwitched { flags } if f.feed == feed => Some(flags),
        _ => None,
    });
    assert_eq!(flags, Some(0));
    ports.play("Keys", &[0x90, 1, 1]);
    hub.switch_feed(feed, true);
    ports.play("Keys", &[0x90, 2, 2]);
    let (_, e) = wait_events(&p, feed);
    assert_eq!(e.records[0].words(), &[ump::note_on(0, 2, 2)]);
}

#[test]
fn a_slow_peer_loses_frames_and_they_are_counted() {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let hub = start(&ports, |c| c.queue_capacity = 256);
    // A peer that subscribes and then never reads.
    // Its receive buffer is made small before it connects, so that the
    // kernel cannot hold everything the hub sends: macOS lets a loopback
    // connection's buffers grow to 4 MB a side.
    let raw = socket2::Socket::new(socket2::Domain::IPV4, socket2::Type::STREAM, None).unwrap();
    raw.set_recv_buffer_size(4096).unwrap();
    raw.connect(&hub.address().into()).unwrap();
    let mut s: TcpStream = raw.into();
    link_hub_core::ws::connect(&mut s, "127.0.0.1", WEBSOCKET_PATH, SUBPROTOCOL).unwrap();
    for f in [Frame::connection(Body::Hello(hello(role::CLIENT, "slow", "tests"))), Frame::connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] }))] {
        s.write_all(&link_hub_core::ws::client_frame(2, &f.to_bytes(), [9, 9, 9, 9])).unwrap();
    }
    // And a peer that reads, which must lose nothing.
    let good = connect(&hub, role::CLIENT, "good");
    good.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    let feed = wait_feed(&good, "midi/in/Keys", feed_flags::SUBSCRIBED).id;
    std::thread::sleep(Duration::from_millis(50));
    // How many frames fill the kernel's buffers still depends on the system's
    // send buffer, so play until the hub reports a drop for the slow peer,
    // then tell the reader how many to expect.
    let target = Arc::new(std::sync::atomic::AtomicUsize::new(usize::MAX));
    let reader = {
        let target = target.clone();
        std::thread::spawn(move || {
            let mut got = 0;
            let mut gaps = 0;
            let mut last: Option<u32> = None;
            while got < target.load(std::sync::atomic::Ordering::SeqCst) {
                match good.recv(T) {
                    Some(Frame { body: Body::Events(_), feed: f, sequence, .. }) if f == feed => {
                        if let Some(l) = last {
                            if sequence != l.wrapping_add(1) {
                                gaps += 1;
                            }
                        }
                        last = Some(sequence);
                        got += 1;
                    }
                    Some(_) => {}
                    None => break,
                }
            }
            (got, gaps)
        })
    };
    let slow_dropped = |hub: &Hub| hub.summary().peers.iter().find(|p| p.name == "slow").map_or(0, |p| p.dropped);
    let deadline = Instant::now() + Duration::from_secs(30);
    let mut n = 0usize;
    while slow_dropped(&hub) == 0 && Instant::now() < deadline {
        for _ in 0..1000 {
            ports.play("Keys", &[0x90, (n % 128) as u8, 1]);
            n += 1;
            if n % 10 == 0 {
                std::thread::sleep(Duration::from_millis(1));
            }
        }
    }
    target.store(n, std::sync::atomic::Ordering::SeqCst);
    let (got, gaps) = reader.join().unwrap();
    assert_eq!((got, gaps), (n, 0), "the reading peer lost frames");
    let sum = hub.summary();
    let slow = sum.peers.iter().find(|p| p.name == "slow").unwrap();
    assert!(slow.dropped > 0, "nothing was dropped for the slow peer after {n} frames");
    assert!(sum.feeds.iter().find(|f| f.id == feed).unwrap().dropped > 0);
}

fn tree() -> Vec<Record> {
    vec![
        Record::Declare { id: 1, parent: 0, name: "tempo".into() },
        Record::Set { id: 1, value: Value::Float(120.0) },
        Record::Declare { id: 2, parent: 0, name: "tracks".into() },
        Record::Declare { id: 3, parent: 2, name: "0".into() },
        Record::Declare { id: 4, parent: 3, name: "name".into() },
        Record::Set { id: 4, value: Value::Text("Drums".into()) },
        Record::Declare { id: 5, parent: 3, name: "volume".into() },
        Record::Set { id: 5, value: Value::Float(0.5) },
        Record::Actions { id: 3, actions: vec!["stop".into()] },
    ]
}

/// A source that declares `live/state` with commands and publishes the tree; returns its feed.
fn source(hub: &Hub) -> (Peer, u16) {
    let src = connect(hub, role::SOURCE, "source");
    src.send_connection(Body::Declare(Declare::feed(FeedKind::State as u8, feed_flags::TAKES_COMMANDS, "live/state"))).unwrap();
    let feed = wait_feed(&src, "live/state", feed_flags::YOURS).id;
    src.send_on(feed, Body::Snapshot { revision: 1, records: tree() }).unwrap();
    (src, feed)
}

fn snapshot(p: &Peer, feed: u16) -> (u64, Vec<Record>) {
    p.wait_for(T, |f| match &f.body {
        Body::Snapshot { revision, records } if f.feed == feed => Some((*revision, records.clone())),
        _ => None,
    })
    .expect("no snapshot")
}

#[test]
fn a_state_feed_gives_each_client_its_part() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let (src, feed) = source(&hub);
    std::thread::sleep(Duration::from_millis(30));
    let all = connect(&hub, role::CLIENT, "all");
    all.send_connection(Body::Subscribe(Subscribe { pattern: "live/state".into(), paths: vec![] })).unwrap();
    let names = connect(&hub, role::CLIENT, "names");
    names.send_connection(Body::Subscribe(Subscribe { pattern: "live/*".into(), paths: vec!["tracks/*/name".into()] })).unwrap();
    let (rev, recs) = snapshot(&all, feed);
    assert_eq!(rev, 1);
    assert_eq!(recs.iter().filter(|r| matches!(r, Record::Declare { .. })).count(), 5);
    let (_, part) = snapshot(&names, feed);
    let ids: Vec<u32> = part.iter().filter(|r| matches!(r, Record::Declare { .. })).map(|r| r.id()).collect();
    assert_eq!(ids, vec![2, 3, 4]);
    // A change outside the part is not sent to it; one inside is.
    src.send_on(feed, Body::Changes { revision: 2, records: vec![Record::Set { id: 1, value: Value::Float(90.0) }] }).unwrap();
    src.send_on(feed, Body::Changes { revision: 3, records: vec![Record::Set { id: 4, value: Value::Text("Kick".into()) }] }).unwrap();
    let got = names
        .wait_for(T, |f| match &f.body {
            Body::Changes { revision, records } => Some((*revision, records.clone(), f.sequence)),
            _ => None,
        })
        .unwrap();
    assert_eq!(got.0, 3);
    assert_eq!(got.1, vec![Record::Set { id: 4, value: Value::Text("Kick".into()) }]);
    assert_eq!(got.2, 1, "the part's own sequence: snapshot 0, then this");
    // A snapshot on request.
    names.send_on(feed, Body::SnapshotRequest).unwrap();
    let (rev, part) = snapshot(&names, feed);
    assert_eq!(rev, 3);
    assert!(part.contains(&Record::Set { id: 4, value: Value::Text("Kick".into()) }));
    // The source leaves: the feed is removed.
    src.close();
    wait_feed(&all, "live/state", feed_flags::REMOVED);
}

fn result(p: &Peer, number: u32) -> CommandResult {
    p.wait_for(T, |f| match &f.body {
        Body::CommandResult(r) if r.number == number => Some(r.clone()),
        _ => None,
    })
    .unwrap_or_else(|| panic!("no result for {number}"))
}

#[test]
fn commands_go_to_the_source_and_results_come_back() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let (src, feed) = source(&hub);
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "live/state".into(), paths: vec!["tracks/**".into()] })).unwrap();
    snapshot(&c, feed);
    // A set: the source gets it under the hub's number and answers.
    c.send_on(feed, Body::Command(Command { number: 77, node: 5, op: CommandOp::Set(Value::Float(0.8)) })).unwrap();
    let fwd = src.wait_for(T, |f| match &f.body {
        Body::Command(cmd) => Some(cmd.clone()),
        _ => None,
    });
    let fwd = fwd.expect("the source got no command");
    assert_eq!(fwd.node, 5);
    src.send_on(feed, Body::CommandResult(CommandResult { number: fwd.number, status: command_status::DONE, reason: 0, text: String::new(), value: None })).unwrap();
    assert_eq!(result(&c, 77).status, command_status::DONE);
    // Not in the client's part.
    c.send_on(feed, Body::Command(Command { number: 78, node: 1, op: CommandOp::Set(Value::Float(1.0)) })).unwrap();
    assert_eq!(result(&c, 78).reason, command_reason::NOT_IN_PART);
    // No such node.
    c.send_on(feed, Body::Command(Command { number: 79, node: 99, op: CommandOp::Set(Value::Float(1.0)) })).unwrap();
    assert_eq!(result(&c, 79).reason, command_reason::NO_SUCH_NODE);
    // Commands off.
    hub.switch_commands(feed, false);
    c.send_on(feed, Body::Command(Command { number: 80, node: 3, op: CommandOp::Call { action: "stop".into(), arguments: vec![] } })).unwrap();
    assert_eq!(result(&c, 80).reason, command_reason::COMMANDS_OFF);
    hub.switch_commands(feed, true);
    // Sets that wait: while one is in flight, later ones replace each other.
    for n in 0..4u32 {
        c.send_on(feed, Body::Command(Command { number: 100 + n, node: 5, op: CommandOp::Set(Value::Float(n as f64)) })).unwrap();
    }
    let first = src.wait_for(T, |f| match &f.body {
        Body::Command(cmd) => Some(cmd.clone()),
        _ => None,
    });
    assert_eq!(first.as_ref().unwrap().op, CommandOp::Set(Value::Float(0.0)));
    assert_eq!(result(&c, 101).status, command_status::REPLACED);
    assert_eq!(result(&c, 102).status, command_status::REPLACED);
    src.send_on(feed, Body::CommandResult(CommandResult { number: first.unwrap().number, status: 0, reason: 0, text: String::new(), value: None })).unwrap();
    let last = src.wait_for(T, |f| match &f.body {
        Body::Command(cmd) => Some(cmd.clone()),
        _ => None,
    });
    assert_eq!(last.unwrap().op, CommandOp::Set(Value::Float(3.0)));
    assert_eq!(result(&c, 100).status, command_status::DONE);
    // The source leaves: commands are refused for want of a publisher.
    src.close();
    std::thread::sleep(Duration::from_millis(50));
    c.send_on(feed, Body::Command(Command { number: 200, node: 5, op: CommandOp::Set(Value::Float(0.1)) })).unwrap();
    let r = result(&c, 200);
    assert_eq!(r.status, command_status::REFUSED);
    let log = hub.summary().commands;
    assert!(log.iter().any(|l| l.result == "done" && l.delay.is_some()));
}

#[test]
fn a_time_feed_gives_a_late_subscriber_its_last_frame() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let src = connect(&hub, role::SOURCE, "source");
    src.send_connection(Body::Declare(Declare::feed(FeedKind::Time as u8, 0, "live/time"))).unwrap();
    let feed = wait_feed(&src, "live/time", feed_flags::YOURS).id;
    let segs = vec![
        Segment { time: 1_000_000, beat: 0.0, tempo: 120.0, bar_origin: 0.0, numerator: 4, denominator: 4, flags: segment_flags::PLAYING | segment_flags::JUMP },
        Segment { time: 9_000_000, beat: 16.0, tempo: 90.0, bar_origin: 16.0, numerator: 3, denominator: 4, flags: segment_flags::PLAYING },
    ];
    src.send_on(feed, Body::Time(segs.clone())).unwrap();
    std::thread::sleep(Duration::from_millis(50));
    let c = connect(&hub, role::CLIENT, "late");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "live/**".into(), paths: vec![] })).unwrap();
    let got = c.wait_for(T, |f| match &f.body {
        Body::Time(s) => Some(s.clone()),
        _ => None,
    });
    assert_eq!(got.unwrap(), segs);
}

#[test]
fn midi_clock_on_a_port_becomes_a_time_feed() {
    let ports = ScriptedBackend::new();
    ports.add_input("Clock");
    let hub = start(&ports, |c| c.clock_port = Some("Clock".into()));
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "time/**".into(), paths: vec![] })).unwrap();
    wait_feed(&c, "time/midi-clock/Clock", feed_flags::SUBSCRIBED);
    ports.play("Clock", &[0xFA]);
    // Ticks paced against absolute deadlines: a relative sleep overshoots by
    // about 3 ms on macOS, which reads as 87 bpm instead of 100.
    let period = Duration::from_micros(60_000_000 / (100 * 24));
    let start = Instant::now();
    for k in 0..(24 * 2 + 1) {
        let at = start + period * k;
        while Instant::now() < at {
            std::thread::sleep((at - Instant::now()).min(Duration::from_millis(1)));
        }
        ports.play("Clock", &[0xF8]);
    }
    let mut last = None;
    while let Some(f) = c.recv(Duration::from_millis(100)) {
        if let Body::Time(s) = f.body {
            last = Some(s[0]);
        }
    }
    let s = last.expect("no segment");
    assert!(s.playing());
    assert!((s.tempo - 100.0).abs() < 5.0, "tempo {}", s.tempo);
    assert_eq!(s.beat, 2.0);
}

#[test]
fn the_test_pattern_plays_while_it_is_on() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    hub.set_test_pattern(true);
    let feed = wait_feed(&c, "midi/in/Link Test Pattern", feed_flags::SUBSCRIBED).id;
    let (_, e) = wait_events(&c, feed);
    assert!(e.records.iter().any(|r| r.words[0] >> 28 == 2));
    hub.set_test_pattern(false);
    wait_feed(&c, "midi/in/Link Test Pattern", feed_flags::REMOVED);
}

#[test]
fn the_test_pattern_sends_clock_that_the_follower_turns_into_time() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |c| c.clock_port = Some("Link Test Pattern".into()));
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "time/**".into(), paths: vec![] })).unwrap();
    c.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    hub.set_test_pattern(true);
    // The two feeds' entries, in whichever order they come.
    let (mut time, mut notes) = (None, None);
    let until = Instant::now() + T;
    while (time.is_none() || notes.is_none()) && Instant::now() < until {
        if let Some(Frame { body: Body::FeedList(l), .. }) = c.recv(Duration::from_millis(100)) {
            for e in l.entries.iter().filter(|e| e.flags & feed_flags::SUBSCRIBED != 0) {
                match e.name.as_str() {
                    "time/midi-clock/Link Test Pattern" => time = Some(e.id),
                    "midi/in/Link Test Pattern" => notes = Some(e.id),
                    _ => {}
                }
            }
        }
    }
    let (time, notes) = (time.expect("no time feed"), notes.expect("no notes feed"));
    // Three seconds: six beats, twelve notes. Each note on falls on an eighth note of the time
    // that the follower publishes, and the clock itself is not in the events feed.
    let mut segments = Vec::new();
    let mut ons = Vec::new();
    let until = Instant::now() + Duration::from_secs(3);
    while Instant::now() < until {
        let Some(f) = c.recv(Duration::from_millis(100)) else { continue };
        match f.body {
            Body::Time(s) if f.feed == time => segments.extend(s),
            Body::Events(e) if f.feed == notes => {
                for r in &e.records {
                    assert_ne!(ump::status_byte(r.words[0]), 0xF8, "clock is not passed by default");
                    if r.words[0] >> 28 == 2 && (r.words[0] >> 20) & 0xF == 9 {
                        ons.push(e.base_time + r.offset as i64);
                    }
                }
            }
            _ => {}
        }
    }
    let last = *segments.last().expect("no segment");
    assert!(last.playing());
    assert!((last.tempo - 120.0).abs() < 1.0, "tempo {}", last.tempo);
    assert!(segments.len() >= 5, "a segment a beat: {}", segments.len());
    let later: Vec<_> = ons.iter().filter(|&&t| t > segments[2].time).collect();
    assert!(later.len() >= 6, "notes {}", later.len());
    for &&t in &later {
        let s = segments.iter().rev().find(|s| s.time <= t).unwrap();
        let beat = s.beat + (t - s.time) as f64 * s.tempo / 60_000_000.0;
        let off = (beat * 2.0 - (beat * 2.0).round()).abs() / 2.0;
        assert!(off < 0.02, "a note {off:.3} beats from its eighth note at beat {beat:.3}");
    }
    hub.set_test_pattern(false);
    wait_feed(&c, "time/midi-clock/Link Test Pattern", feed_flags::REMOVED);
}

#[test]
fn the_load_port_sends_its_rate_one_message_a_frame() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |c| c.load = 2000);
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/Link Load".into(), paths: vec![] })).unwrap();
    let feed = wait_feed(&c, "midi/in/Link Load", feed_flags::SUBSCRIBED).id;
    let (mut frames, mut messages, mut last) = (0u32, 0usize, None::<u32>);
    let until = Instant::now() + Duration::from_secs(1);
    while Instant::now() < until {
        let Some(f) = c.recv(Duration::from_millis(100)) else { continue };
        if let Body::Events(e) = f.body {
            if f.feed == feed {
                assert_eq!(e.records.len(), 1, "one message a frame");
                if let Some(l) = last {
                    assert_eq!(f.sequence, l.wrapping_add(1), "no gap");
                }
                last = Some(f.sequence);
                frames += 1;
                messages += e.records.len();
            }
        }
    }
    assert_eq!(frames as usize, messages);
    assert!((1500..=2500).contains(&messages), "about 2000 in a second: {messages}");
}

#[test]
fn a_declared_feed_is_refused_when_the_name_is_taken() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let (_a, _) = source(&hub);
    let b = connect(&hub, role::SOURCE, "b");
    b.send_connection(Body::Declare(Declare::feed(3, 0, "live/state"))).unwrap();
    let e = b.wait_for(T, |f| match &f.body {
        Body::FeedList(l) if l.mode == 1 => l.entries.iter().find(|e| e.name == "live/state").cloned(),
        _ => None,
    });
    assert_eq!(e.unwrap().flags & feed_flags::YOURS, 0);
}

#[test]
fn a_peer_declares_an_events_feed_and_its_subscribers_get_what_it_sends() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let src = connect(&hub, role::SOURCE, "source");
    src.send_connection(Body::Declare(Declare::feed(FeedKind::Events as u8, 0, "app/notes"))).unwrap();
    let feed = wait_feed(&src, "app/notes", feed_flags::YOURS).id;
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "app/*".into(), paths: vec![] })).unwrap();
    let entry = wait_feed(&c, "app/notes", feed_flags::SUBSCRIBED);
    assert_eq!(entry.publisher, src.welcome.peer_id);
    assert_eq!(entry.flags & feed_flags::YOURS, 0);
    // A name with an empty segment or a wildcard is not a feed.
    src.send_connection(Body::Declare(Declare::feed(FeedKind::Events as u8, 0, "app//x"))).unwrap();
    src.send_connection(Body::Declare(Declare::feed(FeedKind::Events as u8, 0, "app/*"))).unwrap();
    let records = vec![EventRecord::new(0, &[ump::note_on(3, 70, 80)]), EventRecord::new(250, &[ump::note_off(3, 70, 0)])];
    src.send_on(feed, Body::Events(Events { base_time: 5_000, records: records.clone() })).unwrap();
    let (s0, e) = wait_events(&c, feed);
    assert_eq!(e.base_time, 5_000);
    assert_eq!(e.records, records);
    src.send_on(feed, Body::Events(Events { base_time: 6_000, records: records[..1].to_vec() })).unwrap();
    assert_eq!(wait_events(&c, feed).0, s0.wrapping_add(1));
    // Another peer cannot publish on it.
    c.send_on(feed, Body::Events(Events { base_time: 7_000, records: records[..1].to_vec() })).unwrap();
    assert!(c.wait_for(Duration::from_millis(150), |f| matches!(f.body, Body::Events(_)).then_some(())).is_none());
    assert!(hub.summary().feeds.iter().filter(|f| f.name != "hub/state").all(|f| f.name == "app/notes"), "only the valid name became a feed");
    // The publisher leaves: the feed goes.
    src.close();
    wait_feed(&c, "app/notes", feed_flags::REMOVED);
}

#[test]
fn unsubscribing_stops_the_events() {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    p.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    let feed = wait_feed(&p, "midi/in/Keys", feed_flags::SUBSCRIBED).id;
    ports.play("Keys", &[0x90, 60, 100]);
    wait_events(&p, feed);
    p.send_connection(Body::Unsubscribe { pattern: "midi/in/*".into() }).unwrap();
    let entry = p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) if l.mode == 1 => l.entries.iter().find(|e| e.id == feed && e.flags & feed_flags::SUBSCRIBED == 0).cloned(),
        _ => None,
    });
    assert!(entry.is_some(), "the feed list says the feed is no longer subscribed");
    ports.play("Keys", &[0x80, 60, 0]);
    assert!(p.wait_for(Duration::from_millis(150), |f| matches!(f.body, Body::Events(_)).then_some(())).is_none());
    assert!(hub.summary().peers[0].subscriptions.is_empty());
}

#[test]
fn a_ping_gives_the_hub_clock_and_client_statistics_reach_the_summary() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let p = connect(&hub, role::CLIENT, "client");
    let before = hub.now();
    p.send_connection(Body::Ping { peer_time: 123_456 }).unwrap();
    let (peer_time, hub_time) = p
        .wait_for(T, |f| match f.body {
            Body::Pong { peer_time, hub_time } => Some((peer_time, hub_time)),
            _ => None,
        })
        .expect("no pong");
    assert_eq!(peer_time, 123_456, "the pong carries the ping's time back");
    assert!(hub_time >= before && hub_time <= hub.now());
    let m = |median| Measure { count: 10, median, p99: median * 2, worst: median * 3 };
    p.send_connection(Body::ClientStatistics(ClientStatistics { offset: -42, gaps: 1, round_trip: m(200), arrival: m(150), application: m(8_000) })).unwrap();
    let until = Instant::now() + T;
    let peer = loop {
        let s = hub.summary();
        if s.peers[0].round_trip.is_some() || Instant::now() > until {
            break s.peers[0].clone();
        }
        std::thread::sleep(Duration::from_millis(5));
    };
    assert_eq!(peer.offset, Some(-42));
    assert_eq!(peer.gaps, Some(1));
    let rt = peer.round_trip.expect("no round trip in the summary");
    assert_eq!((rt.count, rt.median, rt.p99, rt.worst), (10, 200, 400, 600));
    assert_eq!(peer.application_age.unwrap().median, 8_000);
}

#[test]
fn a_state_feed_switched_back_on_sends_each_subscriber_a_snapshot() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let (src, feed) = source(&hub);
    let c = connect(&hub, role::CLIENT, "client");
    c.send_connection(Body::Subscribe(Subscribe { pattern: "live/state".into(), paths: vec![] })).unwrap();
    snapshot(&c, feed);
    hub.switch_feed(feed, false);
    for p in [&c, &src] {
        let flags = p.wait_for(T, |f| match f.body {
            Body::FeedSwitched { flags } if f.feed == feed => Some(flags),
            _ => None,
        });
        assert_eq!(flags.map(|f| f & feed_flags::ON), Some(0), "subscriber and publisher are told");
    }
    // Changes while off reach the store and no subscriber.
    src.send_on(feed, Body::Changes { revision: 2, records: vec![Record::Set { id: 1, value: Value::Float(60.0) }] }).unwrap();
    assert!(c.wait_for(Duration::from_millis(150), |f| matches!(f.body, Body::Changes { .. }).then_some(())).is_none());
    hub.switch_feed(feed, true);
    let (rev, recs) = snapshot(&c, feed);
    assert_eq!(rev, 2);
    assert!(recs.contains(&Record::Set { id: 1, value: Value::Float(60.0) }));
}

#[test]
fn stopping_the_hub_says_goodbye() {
    let ports = ScriptedBackend::new();
    let hub = start(&ports, |_| {});
    let c = connect(&hub, role::CLIENT, "client");
    hub.stop();
    let bye = c.wait_for(T, |f| match &f.body {
        Body::Goodbye(r) => Some(r.reason),
        _ => None,
    });
    assert_eq!(bye, Some(goodbye_reason::HUB_STOPPING));
}
