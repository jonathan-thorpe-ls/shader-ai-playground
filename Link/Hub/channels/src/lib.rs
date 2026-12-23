//! The hub's engine of control channels (`Link/Specs/Channels.md`): schemas, the streams in
//! flight of a feed, mappings, routes and hub sessions with their binding. No input, no output,
//! no thread: the hub core drives it, and its tests read the fixtures of
//! `Link/Specs/Fixtures/mapping`, `Link/Specs/Fixtures/hubsession` and `Link/Specs/Fixtures/notes`.

pub mod catalogue;
pub mod convert;
pub mod defaults;
pub mod fixture;
pub mod graph;
pub mod mapping;
pub mod notes;
pub mod route;
pub mod schema;
pub mod session;
pub mod table;
pub mod templates;

pub use notes::{HubChannelJson, MidiOut, NoteCounters, NoteEncoder, NoteFields, NoteOutputJson, NoteValues, SoundingNote};
pub use graph::{CompiledGraph, GraphError, GraphFile, GraphJson, NodeJson, WireJson};
pub use mapping::{AssignmentError, CompiledMapping, FieldSet, MappingJson};
pub use route::{EndJson, OutFrame, RouteCounters, RouteJson, RouteRun};
pub use schema::{Field, Schema, SchemaJson};
pub use session::{bind, Binding, RouteError, SessionJson, SharedChannel};
pub use table::StreamTable;
