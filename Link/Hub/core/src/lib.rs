//! The Link hub without a window (Docs/Link/Design.md §3). The headless binary and the Tauri
//! application both run it; tests run it with scripted ports and scripted peers.

pub mod clock_follower;
pub mod discovery;
pub mod hub;
pub mod live;
pub mod osc;
pub mod peer;
pub mod ports;
pub mod settings;
pub mod state;
pub mod stats;
pub mod ws;

pub use hub::{Hub, HubConfig, HubSummary};
pub use ports::{MidirBackend, PortBackend, ScriptedBackend};
