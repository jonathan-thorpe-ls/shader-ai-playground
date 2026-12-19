//! The streams in flight of a channel as a receiver holds them (Protocol §16.3): for each
//! stream number, its begin time and the last value of each field. Slots and their rows are
//! kept and reused, so a table that has held as many streams allocates nothing more.

use std::collections::HashMap;

#[derive(Clone, Debug)]
pub struct Slot {
    pub stream: u32,
    pub begin: i64,
    /// The time of the last record applied.
    pub last: i64,
    pub values: Vec<f32>,
    pub live: bool,
}

#[derive(Clone, Debug)]
pub struct StreamTable {
    slots: Vec<Slot>,
    by_stream: HashMap<u32, usize>,
    free: Vec<usize>,
    width: usize,
    defaults: Vec<f32>,
}

impl StreamTable {
    /// A table for rows of `defaults.len()` floats, room made for `capacity` streams.
    pub fn new(defaults: Vec<f32>, capacity: usize) -> StreamTable {
        let width = defaults.len();
        let mut t = StreamTable { slots: Vec::with_capacity(capacity), by_stream: HashMap::with_capacity(capacity * 2), free: Vec::with_capacity(capacity), width, defaults };
        for _ in 0..capacity {
            t.slots.push(Slot { stream: 0, begin: 0, last: 0, values: t.defaults.clone(), live: false });
            t.free.push(t.slots.len() - 1);
        }
        t.free.reverse();
        t
    }

    pub fn width(&self) -> usize {
        self.width
    }

    pub fn len(&self) -> usize {
        self.by_stream.len()
    }

    pub fn is_empty(&self) -> bool {
        self.by_stream.is_empty()
    }

    /// Begins a stream: its row is the defaults. Returns the slot, and the slot of a stream of
    /// that number that was live (which the caller ends first, Protocol §16.3).
    pub fn begin(&mut self, stream: u32, time: i64) -> usize {
        let i = match self.free.pop() {
            Some(i) => i,
            None => {
                self.slots.push(Slot { stream: 0, begin: 0, last: 0, values: self.defaults.clone(), live: false });
                self.slots.len() - 1
            }
        };
        let s = &mut self.slots[i];
        s.stream = stream;
        s.begin = time;
        s.last = time;
        s.live = true;
        s.values.copy_from_slice(&self.defaults);
        self.by_stream.insert(stream, i);
        i
    }

    pub fn get(&self, stream: u32) -> Option<usize> {
        self.by_stream.get(&stream).copied()
    }

    pub fn slot(&self, i: usize) -> &Slot {
        &self.slots[i]
    }

    pub fn slot_mut(&mut self, i: usize) -> &mut Slot {
        &mut self.slots[i]
    }

    /// Ends a stream: its slot is free again. Its values stay readable until the slot is reused.
    pub fn end(&mut self, stream: u32) -> Option<usize> {
        let i = self.by_stream.remove(&stream)?;
        self.slots[i].live = false;
        self.free.push(i);
        Some(i)
    }

    /// The slots of the streams in flight, in no order.
    pub fn live(&self) -> impl Iterator<Item = usize> + '_ {
        self.by_stream.values().copied()
    }

    /// The stream numbers in flight, oldest begin first.
    pub fn streams_by_age(&self) -> Vec<u32> {
        let mut v: Vec<(i64, u32)> = self.by_stream.values().map(|&i| (self.slots[i].begin, self.slots[i].stream)).collect();
        v.sort();
        v.into_iter().map(|(_, s)| s).collect()
    }

    /// Forgets every stream.
    pub fn clear(&mut self) {
        let live: Vec<usize> = self.by_stream.drain().map(|(_, i)| i).collect();
        for i in live {
            self.slots[i].live = false;
            self.free.push(i);
        }
    }
}
