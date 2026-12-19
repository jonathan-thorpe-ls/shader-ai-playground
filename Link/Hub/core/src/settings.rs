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
            load: 0,
            live_port: self.live_port,
            // The present hub session is kept beside this file (Channels.md §7).
            session_dir: Self::path().and_then(|p| p.parent().map(|d| d.to_path_buf())),
            hub_session: None,
        }
    }
}
