//! MIDI ports on the hub's machine (Docs/Link/Design.md §3.4): a backend lists and opens them.
//! `MidirBackend` is the real one; `ScriptedBackend` exists only in the process, for tests
//! (plan rule 6): no test needs a device.

use std::collections::BTreeMap;
use std::sync::{Arc, Mutex};

/// Called with the bytes of each message, on the thread that received it.
pub type InputCallback = Box<dyn FnMut(&[u8]) + Send>;

/// An input port that is open. Dropping it closes the port.
pub trait OpenInput: Send {}

/// An output port that is open. Dropping it closes the port.
pub trait OpenOutput: Send {
    fn send(&mut self, bytes: &[u8]) -> Result<(), String>;
}

pub trait PortBackend: Send + Sync {
    /// A name for the person: `midir (Windows MM)`, `scripted`.
    fn name(&self) -> String;
    fn inputs(&self) -> Vec<String>;
    fn outputs(&self) -> Vec<String>;
    fn open_input(&self, name: &str, callback: InputCallback) -> Result<Box<dyn OpenInput>, String>;
    fn open_output(&self, name: &str) -> Result<Box<dyn OpenOutput>, String>;
    /// Makes an output port of this name that other programs see as a source (Channels.md
    /// §8.2): a note output's own, where the system has virtual ports.
    fn open_virtual_output(&self, _name: &str) -> Result<Box<dyn OpenOutput>, String> {
        Err("this system has no virtual ports".into())
    }
}

// ---------------------------------------------------------------------------- midir

/// Ports through `midir`: the Windows multimedia interface on Windows, CoreMIDI on macOS,
/// ALSA on Linux.
///
/// Off Windows the hub can also make **virtual ports** of its own (Design §3.4): one input,
/// which other programs see as a destination and send to, and one output, which they see as a
/// source. Both carry `virtual_name`. They are listed among the ports and opened like any
/// other, so the hub's rules for opening ports apply to them, and closing them removes them
/// from the system. The hub's own virtual ports, seen from the other side, are left out of
/// the lists, or the hub would send to itself. Windows has no virtual ports, and there the
/// name is ignored.
#[derive(Clone, Debug, Default)]
pub struct MidirBackend {
    pub virtual_name: Option<String>,
}

impl MidirBackend {
    /// The ports of the system and, off Windows, virtual ports with this name.
    pub fn new(virtual_name: Option<String>) -> Self {
        MidirBackend { virtual_name: virtual_name.filter(|n| !n.is_empty() && VIRTUAL_PORTS) }
    }

    fn is_own(&self, name: &str) -> bool {
        self.virtual_name.as_deref() == Some(name)
    }
}

/// Whether this system has virtual ports.
pub const VIRTUAL_PORTS: bool = cfg!(unix);

struct MidirInput(#[allow(dead_code)] midir::MidiInputConnection<()>);
impl OpenInput for MidirInput {}

struct MidirOutput(midir::MidiOutputConnection);
impl OpenOutput for MidirOutput {
    fn send(&mut self, bytes: &[u8]) -> Result<(), String> {
        self.0.send(bytes).map_err(|e| e.to_string())
    }
}

impl PortBackend for MidirBackend {
    fn name(&self) -> String {
        let base = if cfg!(windows) {
            "midir (Windows multimedia)"
        } else if cfg!(target_os = "macos") {
            "midir (CoreMIDI)"
        } else {
            "midir"
        };
        match &self.virtual_name {
            Some(n) => format!("{base}, virtual ports {n:?}"),
            None => base.into(),
        }
    }

    fn inputs(&self) -> Vec<String> {
        let mut v: Vec<String> = match midir::MidiInput::new("Sonosthesia Link") {
            Ok(m) => m.ports().iter().filter_map(|p| m.port_name(p).ok()).filter(|n| !self.is_own(n)).collect(),
            Err(_) => Vec::new(),
        };
        v.extend(self.virtual_name.clone());
        v
    }

    fn outputs(&self) -> Vec<String> {
        let mut v: Vec<String> = match midir::MidiOutput::new("Sonosthesia Link") {
            Ok(m) => m.ports().iter().filter_map(|p| m.port_name(p).ok()).filter(|n| !self.is_own(n)).collect(),
            Err(_) => Vec::new(),
        };
        v.extend(self.virtual_name.clone());
        v
    }

    fn open_input(&self, name: &str, mut callback: InputCallback) -> Result<Box<dyn OpenInput>, String> {
        let mut m = midir::MidiInput::new("Sonosthesia Link").map_err(|e| e.to_string())?;
        // Every message, system exclusive and clock included: the hub decides what to pass.
        m.ignore(midir::Ignore::None);
        if self.is_own(name) {
            return open_virtual_input(m, name, callback);
        }
        let port = m.ports().into_iter().find(|p| m.port_name(p).ok().as_deref() == Some(name)).ok_or("no such input port")?;
        let c = m.connect(&port, "Sonosthesia Link", move |_stamp, bytes, _| callback(bytes), ()).map_err(|e| e.to_string())?;
        Ok(Box::new(MidirInput(c)))
    }

    fn open_output(&self, name: &str) -> Result<Box<dyn OpenOutput>, String> {
        let m = midir::MidiOutput::new("Sonosthesia Link").map_err(|e| e.to_string())?;
        if self.is_own(name) {
            return open_virtual_output(m, name);
        }
        let port = m.ports().into_iter().find(|p| m.port_name(p).ok().as_deref() == Some(name)).ok_or("no such output port")?;
        let c = m.connect(&port, "Sonosthesia Link").map_err(|e| e.to_string())?;
        Ok(Box::new(MidirOutput(c)))
    }

    fn open_virtual_output(&self, name: &str) -> Result<Box<dyn OpenOutput>, String> {
        let m = midir::MidiOutput::new("Sonosthesia Link").map_err(|e| e.to_string())?;
        open_virtual_output(m, name)
    }
}

#[cfg(unix)]
fn open_virtual_input(m: midir::MidiInput, name: &str, mut callback: InputCallback) -> Result<Box<dyn OpenInput>, String> {
    use midir::os::unix::VirtualInput;
    let c = m.create_virtual(name, move |_stamp, bytes, _| callback(bytes), ()).map_err(|e| e.to_string())?;
    Ok(Box::new(MidirInput(c)))
}

#[cfg(unix)]
fn open_virtual_output(m: midir::MidiOutput, name: &str) -> Result<Box<dyn OpenOutput>, String> {
    use midir::os::unix::VirtualOutput;
    let c = m.create_virtual(name).map_err(|e| e.to_string())?;
    Ok(Box::new(MidirOutput(c)))
}

#[cfg(not(unix))]
fn open_virtual_input(_: midir::MidiInput, _: &str, _: InputCallback) -> Result<Box<dyn OpenInput>, String> {
    Err("this system has no virtual ports".into())
}

#[cfg(not(unix))]
fn open_virtual_output(_: midir::MidiOutput, _: &str) -> Result<Box<dyn OpenOutput>, String> {
    Err("this system has no virtual ports".into())
}

// ---------------------------------------------------------------------------- scripted

#[derive(Default)]
struct ScriptedState {
    inputs: BTreeMap<String, Option<Arc<Mutex<InputCallback>>>>,
    outputs: BTreeMap<String, bool>,
    sent: BTreeMap<String, Vec<Vec<u8>>>,
    /// When each message of `sent` reached its port, for the measurements of M13.
    sent_at: BTreeMap<String, Vec<std::time::Instant>>,
    virtual_ports: bool,
}

/// Ports that exist only in the process. A test adds and removes them, plays bytes into an
/// input (on its own thread, as a driver would), and reads what was sent to an output. A port
/// opens once at a time, as on Windows.
#[derive(Clone, Default)]
pub struct ScriptedBackend {
    state: Arc<Mutex<ScriptedState>>,
}

struct ScriptedInput {
    state: Arc<Mutex<ScriptedState>>,
    name: String,
}
impl OpenInput for ScriptedInput {}
impl Drop for ScriptedInput {
    fn drop(&mut self) {
        if let Some(slot) = self.state.lock().unwrap().inputs.get_mut(&self.name) {
            *slot = None;
        }
    }
}

struct ScriptedOutput {
    state: Arc<Mutex<ScriptedState>>,
    name: String,
}
impl OpenOutput for ScriptedOutput {
    fn send(&mut self, bytes: &[u8]) -> Result<(), String> {
        let now = std::time::Instant::now();
        let mut s = self.state.lock().unwrap();
        s.sent.entry(self.name.clone()).or_default().push(bytes.to_vec());
        s.sent_at.entry(self.name.clone()).or_default().push(now);
        Ok(())
    }
}
impl Drop for ScriptedOutput {
    fn drop(&mut self) {
        if let Some(open) = self.state.lock().unwrap().outputs.get_mut(&self.name) {
            *open = false;
        }
    }
}

impl ScriptedBackend {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn add_input(&self, name: &str) {
        self.state.lock().unwrap().inputs.entry(name.into()).or_insert(None);
    }

    pub fn add_output(&self, name: &str) {
        self.state.lock().unwrap().outputs.entry(name.into()).or_insert(false);
    }

    pub fn remove_input(&self, name: &str) {
        self.state.lock().unwrap().inputs.remove(name);
    }

    pub fn remove_output(&self, name: &str) {
        self.state.lock().unwrap().outputs.remove(name);
    }

    /// Plays bytes into an input as its driver would. False when the input is not open.
    pub fn play(&self, name: &str, bytes: &[u8]) -> bool {
        let cb = self.state.lock().unwrap().inputs.get(name).cloned().flatten();
        match cb {
            Some(cb) => {
                (cb.lock().unwrap())(bytes);
                true
            }
            None => false,
        }
    }

    pub fn is_open(&self, name: &str) -> bool {
        let s = self.state.lock().unwrap();
        matches!(s.inputs.get(name), Some(Some(_))) || s.outputs.get(name).copied().unwrap_or(false)
    }

    /// Lets note outputs make ports by name, as macOS does.
    pub fn allow_virtual_ports(&self) {
        self.state.lock().unwrap().virtual_ports = true;
    }

    /// What was sent to an output, one entry per message.
    pub fn sent(&self, name: &str) -> Vec<Vec<u8>> {
        self.state.lock().unwrap().sent.get(name).cloned().unwrap_or_default()
    }

    /// What was sent to an output, each message with the time it reached the port.
    pub fn sent_times(&self, name: &str) -> Vec<(std::time::Instant, Vec<u8>)> {
        let s = self.state.lock().unwrap();
        let at = s.sent_at.get(name).cloned().unwrap_or_default();
        s.sent.get(name).cloned().unwrap_or_default().into_iter().zip(at).map(|(b, t)| (t, b)).collect()
    }
}

impl PortBackend for ScriptedBackend {
    fn name(&self) -> String {
        "scripted".into()
    }

    fn inputs(&self) -> Vec<String> {
        self.state.lock().unwrap().inputs.keys().cloned().collect()
    }

    fn outputs(&self) -> Vec<String> {
        self.state.lock().unwrap().outputs.keys().cloned().collect()
    }

    fn open_input(&self, name: &str, callback: InputCallback) -> Result<Box<dyn OpenInput>, String> {
        let mut s = self.state.lock().unwrap();
        match s.inputs.get_mut(name) {
            None => Err("no such input port".into()),
            Some(Some(_)) => Err("the port is already open".into()),
            Some(slot) => {
                *slot = Some(Arc::new(Mutex::new(callback)));
                Ok(Box::new(ScriptedInput { state: self.state.clone(), name: name.into() }))
            }
        }
    }

    fn open_virtual_output(&self, name: &str) -> Result<Box<dyn OpenOutput>, String> {
        {
            let mut s = self.state.lock().unwrap();
            if !s.virtual_ports {
                return Err("this system has no virtual ports".into());
            }
            s.outputs.entry(name.into()).or_insert(false);
        }
        self.open_output(name)
    }

    fn open_output(&self, name: &str) -> Result<Box<dyn OpenOutput>, String> {
        let mut s = self.state.lock().unwrap();
        match s.outputs.get_mut(name) {
            None => Err("no such output port".into()),
            Some(true) => Err("the port is already open".into()),
            Some(open) => {
                *open = true;
                Ok(Box::new(ScriptedOutput { state: self.state.clone(), name: name.into() }))
            }
        }
    }
}
