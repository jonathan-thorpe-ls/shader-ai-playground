//! The hub on the local network through DNS-SD (Protocol §13, Design §11), with `mdns-sd`,
//! which answers a query sent from a port other than 5353 by unicast to that port (RFC 6762
//! §6.7), so that a client can browse without holding port 5353.

use link_protocol::{MAJOR, MINOR, SERVICE_TYPE, WEBSOCKET_PATH};
use mdns_sd::{ServiceDaemon, ServiceInfo};
use std::collections::HashMap;

pub struct Discovery {
    daemon: ServiceDaemon,
    fullname: String,
}

/// The machine's name, for the host record.
pub fn host_name() -> String {
    std::env::var("COMPUTERNAME")
        .or_else(|_| std::env::var("HOSTNAME"))
        .unwrap_or_else(|_| "link-hub".into())
        .to_lowercase()
}

impl Discovery {
    /// Registers the service. Not done when the hub listens on its own machine only.
    pub fn register(name: &str, hub_id: u64, port: u16, local_only: bool) -> Result<Discovery, String> {
        if local_only {
            return Err("the hub listens on this machine only".into());
        }
        let daemon = ServiceDaemon::new().map_err(|e| e.to_string())?;
        let mut txt = HashMap::new();
        txt.insert("v".to_string(), format!("{MAJOR}.{MINOR}"));
        txt.insert("id".to_string(), format!("{hub_id:016x}"));
        txt.insert("path".to_string(), WEBSOCKET_PATH.to_string());
        let host = format!("{}.local.", host_name());
        let info = ServiceInfo::new(SERVICE_TYPE, name, &host, "", port, txt).map_err(|e| e.to_string())?.enable_addr_auto();
        let fullname = info.get_fullname().to_string();
        daemon.register(info).map_err(|e| e.to_string())?;
        Ok(Discovery { daemon, fullname })
    }

    pub fn unregister(self) {
        if let Ok(rx) = self.daemon.unregister(&self.fullname) {
            let _ = rx.recv_timeout(std::time::Duration::from_millis(500));
        }
        let _ = self.daemon.shutdown();
    }
}
