//! The mock's engine with no network (plan §5.7): the same files give the same frames at the same
//! beats, the time is announced in advance, the script has its effects, and each command has its
//! effect or is refused with its reason.

use link_mock::{Mock, Output, Script, Session};
use link_protocol::*;

const T0: i64 = 1_000_000;
const SECOND: i64 = 1_000_000;

fn demo() -> Mock {
    let s = Session::demo();
    let script = Script::demo(&s);
    Mock::new(s, script)
}

fn no_script() -> Mock {
    Mock::new(Session::demo(), Script::default())
}

/// Runs a started mock to `until` in steps of `step` µs, returning everything published.
fn run(mock: &mut Mock, until: i64, step: i64) -> Vec<Output> {
    let mut out = mock.start(T0);
    let mut t = T0;
    while t < until {
        t = (t + step).min(until);
        out.extend(mock.advance(t));
    }
    out
}

fn time_frames(out: &[Output]) -> Vec<&Vec<Segment>> {
    out.iter().filter_map(|o| if let Output::Time(s) = o { Some(s) } else { None }).collect()
}

fn bool_at(mock: &Mock, path: &str) -> bool {
    match mock.value_at(path) {
        Some(Value::Bool(b)) => *b,
        v => panic!("{path} is {v:?}"),
    }
}

fn float_at(mock: &Mock, path: &str) -> f64 {
    match mock.value_at(path) {
        Some(Value::Float(f)) => *f,
        v => panic!("{path} is {v:?}"),
    }
}

fn set(mock: &mut Mock, t: i64, path: &str, value: Value) -> (CommandResult, Vec<Output>) {
    let node = mock.id_of(path).unwrap_or_else(|| panic!("no node {path}"));
    mock.command(t, &Command { number: 7, node, op: CommandOp::Set(value) })
}

fn call(mock: &mut Mock, t: i64, path: &str, action: &str) -> (CommandResult, Vec<Output>) {
    let node = mock.id_of(path).unwrap_or_else(|| panic!("no node {path}"));
    mock.command(t, &Command { number: 8, node, op: CommandOp::Call { action: action.into(), arguments: vec![] } })
}

#[test]
fn the_demo_session_is_a_tree_in_the_shape_of_lives_names() {
    let m = demo();
    let (revision, records) = m.snapshot();
    assert_eq!(revision, 1);
    // Parents are declared before children, and every set names a declared node.
    let mut declared = std::collections::HashSet::from([0u32]);
    for r in &records {
        match r {
            Record::Declare { id, parent, .. } => {
                assert!(declared.contains(parent), "node {id} before its parent {parent}");
                declared.insert(*id);
            }
            Record::Set { id, .. } | Record::Actions { id, .. } => assert!(declared.contains(id)),
            Record::Remove { .. } => panic!("a snapshot removes nothing"),
        }
    }
    for path in ["song/tempo", "song/playing", "tracks/0/name", "tracks/3/clips/1/playing", "tracks/1/devices/0/parameters/0/value", "tracks/0/playing_slot"] {
        assert!(m.id_of(path).is_some(), "no {path}");
    }
    assert_eq!(m.value_at("tracks/1/name"), Some(&Value::Text("Bass".into())));
    assert_eq!(m.value_at("tracks/0/clips/2/has_clip"), Some(&Value::Bool(false)));
    assert!(m.id_of("tracks/0/clips/2/name").is_none(), "an empty slot has no clip's nodes");
    assert_eq!(m.value_at("tracks/0/clips/0/length"), Some(&Value::Float(8.0)), "two bars of 4/4");
    let actions = |id: u32| records.iter().find_map(|r| if let Record::Actions { id: i, actions } = r { (*i == id).then(|| actions.clone()) } else { None });
    assert_eq!(actions(m.id_of("song").unwrap()).unwrap(), vec!["start", "stop", "continue"]);
    assert_eq!(actions(m.id_of("tracks/2").unwrap()).unwrap(), vec!["stop"]);
    assert_eq!(actions(m.slot_node(0, 0)).unwrap(), vec!["launch"]);
    assert!(actions(m.slot_node(0, 2)).is_none(), "an empty slot takes no launch");
}

#[test]
fn the_same_files_give_the_same_frames_whatever_the_steps() {
    // Forty seconds: past the loop's end (33.5 s), so the jump is in it.
    let a = run(&mut demo(), T0 + 40 * SECOND, 1_000);
    let b = run(&mut demo(), T0 + 40 * SECOND, 7_321);
    assert_eq!(a, b);
    assert!(a.len() > 50, "{} frames", a.len());
}

#[test]
fn time_is_announced_to_the_loops_end() {
    let mut m = demo();
    let out = m.start(T0);
    let first = time_frames(&out)[0].clone();
    // 8 bars of 4/4 at 120 (16 s), 4 at 96 (10 s), 4 of 3/4 at 96 (7.5 s), then bar 1 again.
    let expect = [(T0, 0.0, 120.0, 4, 0.0, true), (T0 + 16 * SECOND, 32.0, 96.0, 4, 0.0, false), (T0 + 26 * SECOND, 48.0, 96.0, 3, 12.0, false), (T0 + 33_500_000, 0.0, 120.0, 4, 0.0, true)];
    assert_eq!(first.len(), expect.len());
    for (s, (time, beat, tempo, num, origin, jump)) in first.iter().zip(expect) {
        assert_eq!(s.time, time);
        assert_eq!(s.beat, beat);
        assert_eq!(s.tempo, tempo);
        assert_eq!(s.numerator, num);
        assert_eq!(s.bar_origin, origin, "bars stay counted from the start");
        assert!(s.playing());
        assert_eq!(s.flags & segment_flags::JUMP != 0, jump);
    }
    // Bar 13 (index 12) starts at beat 48 in 3/4: (48 - 12) / 3 = 12.
    assert_eq!(((50.0 - first[2].bar_origin) / 3.0f64).floor(), 12.0);
    // At the loop's end it jumps and announces the next loop.
    let out = m.advance(T0 + 33_500_000);
    let after = time_frames(&out);
    assert_eq!(after.len(), 1);
    assert_eq!(after[0][0].time, T0 + 33_500_000);
    assert_eq!(after[0][0].beat, 0.0);
    assert!(after[0][0].flags & segment_flags::JUMP != 0);
    assert_eq!(after[0].last().unwrap().time, T0 + 67_000_000);
    assert_eq!(m.value_at("song/tempo"), Some(&Value::Float(120.0)));
}

#[test]
fn the_script_plays_its_clips_ramps_and_mutes() {
    let mut m = demo();
    m.start(T0);
    assert!(bool_at(&m, "tracks/0/clips/0/playing") && bool_at(&m, "tracks/1/clips/0/playing") && bool_at(&m, "tracks/2/clips/0/playing"));
    assert_eq!(m.value_at("tracks/0/playing_slot"), Some(&Value::Int(0)));
    assert_eq!(m.value_at("song/playing"), Some(&Value::Bool(true)));
    // Bar 5 (8 s): the drums move to slot 1, the pad starts; the cutoff ramps over 4 bars.
    m.advance(T0 + 8 * SECOND);
    assert!(!bool_at(&m, "tracks/0/clips/0/playing") && bool_at(&m, "tracks/0/clips/1/playing"));
    assert!(bool_at(&m, "tracks/3/clips/1/playing"));
    m.advance(T0 + 12 * SECOND); // halfway
    assert!((float_at(&m, "tracks/1/devices/0/parameters/0/value") - 0.6).abs() < 1e-9);
    // Bar 9: tempo 96 in the state too.
    m.advance(T0 + 16 * SECOND);
    assert_eq!(m.value_at("song/tempo"), Some(&Value::Float(96.0)));
    assert!((float_at(&m, "tracks/1/devices/0/parameters/0/value") - 0.9).abs() < 1e-9, "the ramp ended at its value");
    // Bar 11: drums muted; bar 13: unmuted, keys stopped, 3/4.
    m.advance(T0 + 21 * SECOND);
    assert!(bool_at(&m, "tracks/0/mute"));
    m.advance(T0 + 26 * SECOND);
    assert!(!bool_at(&m, "tracks/0/mute"));
    assert!(!bool_at(&m, "tracks/2/clips/2/playing"));
    assert_eq!(m.value_at("tracks/2/playing_slot"), Some(&Value::Int(-1)));
    assert_eq!(m.value_at("song/numerator"), Some(&Value::Int(3)));
}

#[test]
fn a_launch_plays_from_the_next_bar_and_ends_the_tracks_other_clip() {
    let mut m = no_script();
    m.start(T0);
    let (r, _) = call(&mut m, T0, "tracks/1/clips/0", "launch");
    assert_eq!(r.status, command_status::DONE);
    // At the start, the next bar is bar 2: triggered until then.
    let (r, out) = call(&mut m, T0 + 500_000, "tracks/1/clips/1", "launch");
    assert_eq!(r.status, command_status::DONE);
    assert!(out.iter().any(|o| matches!(o, Output::Changes(..))));
    assert!(bool_at(&m, "tracks/1/clips/1/triggered"));
    assert!(!bool_at(&m, "tracks/1/clips/1/playing"));
    assert!(!bool_at(&m, "tracks/1/clips/0/triggered"), "a later launch replaces the earlier");
    m.advance(T0 + 1_999_999);
    assert!(!bool_at(&m, "tracks/1/clips/1/playing"));
    m.advance(T0 + 2 * SECOND);
    assert!(bool_at(&m, "tracks/1/clips/1/playing"));
    assert!(!bool_at(&m, "tracks/1/clips/1/triggered"));
    assert_eq!(m.value_at("tracks/1/playing_slot"), Some(&Value::Int(1)));
    // Another launch on the track ends this clip at the bar.
    call(&mut m, T0 + 2_100_000, "tracks/1/clips/0", "launch");
    m.advance(T0 + 4 * SECOND);
    assert!(bool_at(&m, "tracks/1/clips/0/playing") && !bool_at(&m, "tracks/1/clips/1/playing"));
    // A track's stop, at the next bar too.
    call(&mut m, T0 + 4_500_000, "tracks/1", "stop");
    assert!(bool_at(&m, "tracks/1/clips/0/playing"));
    m.advance(T0 + 6 * SECOND);
    assert!(!bool_at(&m, "tracks/1/clips/0/playing"));
    assert_eq!(m.value_at("tracks/1/playing_slot"), Some(&Value::Int(-1)));
}

#[test]
fn the_transport_stops_continues_and_starts_again() {
    let mut m = no_script();
    m.start(T0);
    let (r, out) = call(&mut m, T0 + 3 * SECOND, "song", "stop");
    assert_eq!(r.status, command_status::DONE);
    let stopped = time_frames(&out)[0][0];
    assert!(!stopped.playing());
    assert!((stopped.beat - 6.0).abs() < 1e-6);
    assert!(!bool_at(&m, "song/playing"));
    assert!((m.beat_at(T0 + 10 * SECOND) - 6.0).abs() < 1e-6, "held while stopped");
    // A launch while stopped happens when it plays again.
    call(&mut m, T0 + 4 * SECOND, "tracks/0/clips/0", "launch");
    assert!(bool_at(&m, "tracks/0/clips/0/triggered"));
    let (_, out) = call(&mut m, T0 + 5 * SECOND, "song", "continue");
    let s = time_frames(&out)[0][0];
    assert!(s.playing() && s.flags & segment_flags::JUMP != 0);
    assert!((s.beat - 6.0).abs() < 1e-6 && s.time == T0 + 5 * SECOND);
    assert!(bool_at(&m, "tracks/0/clips/0/playing"));
    // Setting song/playing does the same as stop and continue.
    set(&mut m, T0 + 6 * SECOND, "song/playing", Value::Bool(false));
    assert!(!m.playing());
    set(&mut m, T0 + 7 * SECOND, "song/playing", Value::Bool(true));
    assert!(m.playing());
    // Start goes back to bar 1.
    let (_, out) = call(&mut m, T0 + 8 * SECOND, "song", "start");
    let s = time_frames(&out)[0][0];
    assert_eq!(s.beat, 0.0);
    assert!(s.flags & segment_flags::JUMP != 0);
}

#[test]
fn a_tempo_set_moves_the_time_from_now_without_a_jump() {
    let mut m = no_script();
    m.start(T0);
    let (r, out) = set(&mut m, T0 + 2 * SECOND, "song/tempo", Value::Float(150.0));
    assert_eq!(r.status, command_status::DONE);
    let frame = time_frames(&out)[0].clone();
    assert_eq!(frame[0].time, T0 + 2 * SECOND);
    assert!((frame[0].beat - 4.0).abs() < 1e-6);
    assert_eq!(frame[0].tempo, 150.0);
    assert!(frame[0].flags & segment_flags::JUMP == 0, "the same music: a correction");
    // Bar 9 still comes at its tempo of the map: 28 beats at 150 from beat 4 is 11.2 s.
    assert_eq!(frame[1].time, T0 + 2 * SECOND + 11_200_000);
    assert_eq!(frame[1].tempo, 96.0);
    assert_eq!(m.value_at("song/tempo"), Some(&Value::Float(150.0)));
    let (r, _) = set(&mut m, T0 + 3 * SECOND, "song/tempo", Value::Float(5.0));
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::BAD_VALUE));
}

#[test]
fn sets_change_their_node_or_are_refused_with_the_reason() {
    let mut m = no_script();
    m.start(T0);
    let (r, out) = set(&mut m, T0, "tracks/1/devices/0/parameters/0/value", Value::Float(0.75));
    assert_eq!(r.status, command_status::DONE);
    let id = m.id_of("tracks/1/devices/0/parameters/0/value").unwrap();
    assert!(out.iter().any(|o| matches!(o, Output::Changes(_, recs) if recs.contains(&Record::Set { id, value: Value::Float(0.75) }))));
    assert_eq!(set(&mut m, T0, "tracks/1/devices/0/parameters/0/value", Value::Int(1)).0.status, command_status::DONE, "an integer is a number");
    let (r, _) = set(&mut m, T0, "tracks/1/devices/0/parameters/0/value", Value::Float(1.5));
    assert_eq!(r.reason, command_reason::BAD_VALUE);
    let (r, _) = set(&mut m, T0, "tracks/1/devices/0/parameters/0/value", Value::Text("loud".into()));
    assert_eq!(r.reason, command_reason::BAD_VALUE);
    set(&mut m, T0, "tracks/2/mute", Value::Bool(true));
    assert!(bool_at(&m, "tracks/2/mute"));
    set(&mut m, T0, "tracks/2/volume", Value::Float(0.25));
    assert_eq!(float_at(&m, "tracks/2/volume"), 0.25);
    let (r, _) = set(&mut m, T0, "tracks/2/name", Value::Text("Organ".into()));
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::READ_ONLY));
    let (r, _) = call(&mut m, T0, "tracks/2", "launch");
    assert_eq!(r.reason, command_reason::NO_SUCH_ACTION);
    let (r, _) = m.command(T0, &Command { number: 9, node: 99_999, op: CommandOp::Set(Value::Bool(true)) });
    assert_eq!((r.number, r.reason), (9, command_reason::NO_SUCH_NODE));
}

#[test]
fn a_parameter_set_by_hand_takes_over_from_the_scripts_ramp() {
    let mut m = demo();
    m.start(T0);
    m.advance(T0 + 9 * SECOND); // within the ramp of bar 5
    set(&mut m, T0 + 9 * SECOND, "tracks/1/devices/0/parameters/0/value", Value::Float(0.1));
    m.advance(T0 + 15 * SECOND);
    assert_eq!(float_at(&m, "tracks/1/devices/0/parameters/0/value"), 0.1);
}
