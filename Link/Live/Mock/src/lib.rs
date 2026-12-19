//! A mock of Ableton Live for the Link hub (Docs/Link/Design.md §10): a session and its musical
//! time, published as a source, which carries out commands.

pub mod capture;
pub mod mock;
pub mod runner;
pub mod session;

pub use capture::{capture, Mirror};
pub use mock::{Mock, Output};
pub use runner::{run, RunOptions, STATE_FEED, TIME_FEED};
pub use session::{Script, Session};
