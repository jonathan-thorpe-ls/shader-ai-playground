//! The hub's settings, kept in a file between runs: `<config dir>/Sonosthesia/Link/hub.json`
//! (`%APPDATA%` on Windows, `~/Library/Application Support` on macOS). The hub's id is drawn
//! when the file is first made and keeps the same across restarts (Protocol §6).

use crate::hub::HubConfig;
use serde::{Deserialize, Serialize};
use std::path::PathBuf;
use std::time::Duration;

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(default)]
pub struct HubSettings {
    pub id: String,
    pub name: String,
    pub port: u16,
    pub local_only: bool,
    pub discovery: bool,
    pub open_inputs: Vec<String>,
    pub open_outputs: Vec<String>,
    pub clock_port: Option<String>,
    pub signature: (u8, u8),
    pub pass_clock: bool,
    pub test_pattern: bool,
    /// Take graphs that tools send to routes (Channels.md §4.1, `set-graph`).
    pub accept_graphs: bool,
    /// The name of the hub's virtual MIDI ports, off Windows (Design §3.4); none or empty
    /// for no virtual ports.
    pub virtual_port: Option<String>,
    /// The UDP port of the Live bridge (Link/Specs/LiveSession.md §7); none for no bridge.
    pub live_port: Option<u16>,
}

impl Default for HubSettings {
    fn default() -> Self {
        let c = HubConfig::default();
        HubSettings {
            id: String::new(),
            name: format!("Link Hub on {}", crate::discovery::host_name()),
            port: c.port,
            local_only: c.local_only,
            discovery: c.discovery,
            open_inputs: c.open_inputs,
            open_outputs: c.open_outputs,
            clock_port: None,
            signature: c.signature,
            pass_clock: false,
            test_pattern: false,
            accept_graphs: false,
            virtual_port: crate::ports::VIRTUAL_PORTS.then(|| "Link Hub".to_string()),
            live_port: Some(crate::live::LIVE_PORT),
        }
    }
}

pub fn random_id() -> u64 {
    let mut b = [0u8; 8];
    getrandom::fill(&mut b).expect("random bytes");
    u64::from_le_bytes(b)
}

impl HubSettings {
    pub fn path() -> Option<PathBuf> {
        dirs::config_dir().map(|d| d.join("Sonosthesia").join("Link").join("hub.json"))
    }

    /// The folder where hub sessions are kept and where the window's dialogs open
    /// (Docs/Link/Demos.md §2): `LINK_SESSIONS` if set, else the repository's `Link/Sessions`
    /// when the hub runs from the repository it was built in, else `Sessions` beside this
    /// file.
    pub fn sessions_dir() -> Option<PathBuf> {
        if let Some(d) = std::env::var_os("LINK_SESSIONS").filter(|d| !d.is_empty()) {
            return Some(PathBuf::from(d));
        }
        let repo = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Sessions");
        if repo.is_dir() {
            return Some(repo.canonicalize().unwrap_or(repo));
        }
        Self::path().and_then(|p| p.parent().map(|d| d.join("Sessions")))
    }

    /// The folder of graph files (Graphs.md §10), where the window's Import… and Export…
    /// open and its templates are looked for in `Templates`: `LINK_GRAPHS` if set, else the
    /// repository's `Link/Graphs` when the hub runs from the repository it was built in, else
    /// `Graphs` beside this file. Found as [`Self::sessions_dir`] is.
    pub fn graphs_dir() -> Option<PathBuf> {
        if let Some(d) = std::env::var_os("LINK_GRAPHS").filter(|d| !d.is_empty()) {
            return Some(PathBuf::from(d));
        }
        let repo = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("../../Graphs");
        if repo.is_dir() {
            return Some(repo.canonicalize().unwrap_or(repo));
        }
        Self::path().and_then(|p| p.parent().map(|d| d.join("Graphs")))
    }

    /// A hub session named on a command line: a path to a file as it is, or, when no such
    /// file exists, a name in [`Self::sessions_dir`], with `.hubsession.json` added if missing
    /// (`--hub-session "6 Strikes To Notes"`).
    pub fn resolve_session(arg: &str) -> PathBuf {
        let given = PathBuf::from(arg);
        if given.is_file() {
            return given;
        }
        let file = if arg.ends_with(".json") { arg.to_string() } else { format!("{arg}.hubsession.json") };
        match Self::sessions_dir() {
            Some(d) if d.join(&file).is_file() => d.join(file),
            _ => given,
        }
    }

    /// Reads the file, or makes it with a new id.
    pub fn load_or_create() -> HubSettings {
        let mut s = Self::path()
            .and_then(|p| std::fs::read_to_string(p).ok())
            .and_then(|t| serde_json::from_str::<HubSettings>(&t).ok())
            .unwrap_or_default();
        if u64::from_str_radix(&s.id, 16).is_err() {
            s.id = format!("{:016x}", random_id());
            s.save();
        }
        s
    }

    pub fn save(&self) {
        if let Some(p) = Self::path() {
            if let Some(dir) = p.parent() {
                let _ = std::fs::create_dir_all(dir);
            }
            let _ = std::fs::write(p, serde_json::to_string_pretty(self).unwrap());
        }
    }

    /// The port backend these settings ask for.
    pub fn backend(&self) -> crate::ports::MidirBackend {
        crate::ports::MidirBackend::new(self.virtual_port.clone())
    }

    pub fn config(&self) -> HubConfig {
        HubConfig {
            name: self.name.clone(),
            hub_id: u64::from_str_radix(&self.id, 16).unwrap_or(0),
            port: self.port,
            local_only: self.local_only,
            discovery: self.discovery,
            open_inputs: self.open_inputs.clone(),
            open_outputs: self.open_outputs.clone(),
            clock_port: self.clock_port.clone(),
            signature: self.signature,
            pass_clock: self.pass_clock,
            queue_capacity: 1024,
            port_scan: Duration::from_secs(1),
            test_pattern: self.test_pattern,
            accept_graphs: self.accept_graphs,
            load: 0,
            live_port: self.live_port,
            // The present hub session is kept beside this file (Channels.md §7).
            session_dir: Self::path().and_then(|p| p.parent().map(|d| d.to_path_buf())),
            hub_session: None,
        }
    }
}
