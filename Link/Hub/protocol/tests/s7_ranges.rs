//! Spike S7 of Link Phase 4 (Docs/Link/Done/Phase4-MappingGraphs.md §5.13), kept as a record: a
//! description of protocol 0.3 carries a block of ranges after its fields (a count, then for
//! each range a field's index and two floats). A reader of 0.2 must read the same description
//! and ignore the block (Protocol §5). The block is appended by hand to the bytes of the 0.2
//! fixture `feeds/declare-channel`, so the test holds for any later reader too: the fields,
//! the access and the schema it reads must not change.

use link_protocol::*;
use std::path::Path;

fn read_hex(text: &str) -> Vec<u8> {
    let mut digits = String::new();
    for line in text.lines() {
        digits.extend(line.split('#').next().unwrap().chars().filter(|c| !c.is_whitespace()));
    }
    (0..digits.len()).step_by(2).map(|i| u8::from_str_radix(&digits[i..i + 2], 16).unwrap()).collect()
}

fn channel_of(f: &Frame) -> channel::ChannelDescription {
    match &f.body {
        Body::Declare(d) => d.channel.clone().expect("a channel feed"),
        other => panic!("not a declare: {other:?}"),
    }
}

#[test]
fn s7_a_description_with_ranges_reads_as_the_same_description() {
    let path = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Specs/Fixtures/feeds/declare-channel.hex");
    let plain = read_hex(&std::fs::read_to_string(path).unwrap());
    let mut ranged = plain.clone();
    // Two ranges: field 1 ("level") 0..1, field 2 ("tint") 0..0.5.
    ranged.push(2);
    for (index, lo, hi) in [(1u8, 0.0f32, 1.0f32), (2, 0.0, 0.5)] {
        ranged.push(index);
        ranged.extend_from_slice(&lo.to_le_bytes());
        ranged.extend_from_slice(&hi.to_le_bytes());
    }
    let a = Frame::decode(&plain).unwrap();
    let b = Frame::decode(&ranged).expect("a reader ignores bytes after the fields it knows");
    let (da, db) = (channel_of(&a), channel_of(&b));
    assert_eq!(da.access, db.access);
    assert_eq!(da.streams, db.streams);
    assert_eq!(da.schema, db.schema);
    assert_eq!(da.fields, db.fields);
}
