//! The Link hub with its window (Docs/Link/Design.md §3.2). The core runs as in the headless
//! hub; the window gets a summary at a fixed rate (event `summary`, 10 a second by default) and
//! sends its switches as commands. The window never speaks the Link protocol, and nothing on
//! the message path waits for it (plan rule 9): the summary is taken on a thread of its own.
//!
//! Options, for runs by hand: `--local-only`, `--port <n>`, `--name <name>`, `--test-pattern`,
//! `--accept-graphs`,
//! `--clock-port <port>` (`"Link Test Pattern"` follows the test pattern's clock),
//! `--hub-session <path or name>` (a name is looked for in the sessions folder,
//! `HubSettings::sessions_dir`, where the window's Open and Save as dialogs start too),
//! `--no-session` (neither read nor keep the present session), `--help`.
//! It prints the address it listens on, as the headless hub does: a program that starts it
//! (Unity's Link window) needs it, for a free port is taken when the one asked for is in use.
//! They apply to this run and are not saved; the window's settings are saved for the next.

#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use link_hub_core::settings::HubSettings;
use link_hub_core::{Hub, HubSummary};
use std::sync::atomic::{AtomicBool, AtomicU32, Ordering};
use std::sync::{Arc, Mutex};
use std::time::Duration;
use tauri::{Emitter, Manager, RunEvent, State};

struct HubState {
    hub: Mutex<Option<Hub>>,
    rate: AtomicU32,
    running: AtomicBool,
}

impl HubState {
    fn with<T>(&self, f: impl FnOnce(&Hub) -> T) -> Result<T, String> {
        self.hub.lock().unwrap().as_ref().map(f).ok_or_else(|| "the hub is not running".to_string())
    }
}

#[tauri::command]
fn summary(state: State<Arc<HubState>>) -> Result<HubSummary, String> {
    state.with(|h| h.summary())
}

#[tauri::command]
fn switch_feed(state: State<Arc<HubState>>, id: u16, on: bool) -> Result<bool, String> {
    state.with(|h| h.switch_feed(id, on))
}

#[tauri::command]
fn switch_commands(state: State<Arc<HubState>>, id: u16, on: bool) -> Result<bool, String> {
    state.with(|h| h.switch_commands(id, on))
}

#[tauri::command]
fn set_port(state: State<Arc<HubState>>, port: String, input: bool, open: bool) -> Result<(), String> {
    state.with(|h| match (input, open) {
        (true, true) => h.open_input(&port),
        (true, false) => Ok(h.close_input(&port)),
        (false, true) => h.open_output(&port),
        (false, false) => Ok(h.close_output(&port)),
    })?
}

#[tauri::command]
fn set_test_pattern(state: State<Arc<HubState>>, on: bool) -> Result<(), String> {
    state.with(|h| h.set_test_pattern(on))
}

/// Takes graphs that tools send, or refuses them: at once, and remembered for the next start.
#[tauri::command]
fn set_accept_graphs(state: State<Arc<HubState>>, on: bool) -> Result<(), String> {
    state.with(|h| h.set_accept_graphs(on))?;
    let mut settings = HubSettings::load_or_create();
    settings.accept_graphs = on;
    settings.save();
    Ok(())
}

#[tauri::command]
fn set_clock_port(state: State<Arc<HubState>>, port: Option<String>) -> Result<(), String> {
    state.with(|h| h.set_clock_port(port))
}

#[tauri::command]
fn set_rate(state: State<Arc<HubState>>, hz: u32) {
    state.rate.store(hz.clamp(1, 60), Ordering::Relaxed);
}

#[tauri::command]
fn set_channel_rate(state: State<Arc<HubState>>, id: u16, rate: u8) -> Result<(), String> {
    state.with(|h| h.set_channel_rate(id, rate))
}

#[tauri::command]
fn watch_channel(state: State<Arc<HubState>>, id: Option<u16>) -> Result<(), String> {
    state.with(|h| h.watch_channel(id))
}

#[tauri::command]
fn route_graph(state: State<Arc<HubState>>, name: String) -> Result<Option<link_hub_core::channels::RouteGraph>, String> {
    state.with(|h| h.route_graph(&name))
}

#[tauri::command]
fn watch_graph(state: State<Arc<HubState>>, route: Option<String>, stream: Option<u32>) -> Result<(), String> {
    state.with(|h| h.watch_graph(route, stream))
}

#[tauri::command]
fn set_route(state: State<Arc<HubState>>, route: link_hub_core::link_channels::RouteJson) -> Result<(), String> {
    state.with(|h| h.set_route(route))?
}

#[tauri::command]
fn remove_route(state: State<Arc<HubState>>, name: String) -> Result<bool, String> {
    state.with(|h| h.remove_route(&name))
}

#[tauri::command]
fn rename_route(state: State<Arc<HubState>>, from: String, to: String) -> Result<(), String> {
    state.with(|h| h.rename_route(&from, &to))?
}

#[tauri::command]
fn hub_session(state: State<Arc<HubState>>) -> Result<link_hub_core::link_channels::SessionJson, String> {
    state.with(|h| h.hub_session())
}

#[tauri::command]
fn new_hub_session(state: State<Arc<HubState>>) -> Result<(), String> {
    state.with(|h| h.new_hub_session())
}

#[tauri::command]
fn open_hub_session(state: State<Arc<HubState>>, path: String) -> Result<(), String> {
    state.with(|h| h.open_hub_session(std::path::Path::new(&path)))?
}

#[tauri::command]
fn save_hub_session(state: State<Arc<HubState>>, path: Option<String>) -> Result<String, String> {
    state.with(|h| h.save_hub_session(path.as_deref().map(std::path::Path::new)).map(|p| p.display().to_string()))?
}

/// The sessions folder, made if it is missing, for a dialog to start in.
fn sessions_folder() -> Option<std::path::PathBuf> {
    let d = HubSettings::sessions_dir()?;
    std::fs::create_dir_all(&d).ok()?;
    Some(d)
}

/// Asks for a hub session file with the system's dialog, in the sessions folder, and loads it.
/// None when the dialog is cancelled. Async, so that the dialog does not wait on the main thread.
#[tauri::command]
async fn open_hub_session_dialog(app: tauri::AppHandle, state: State<'_, Arc<HubState>>) -> Result<Option<String>, String> {
    use tauri_plugin_dialog::DialogExt;
    let mut d = app.dialog().file().set_title("Open a hub session").add_filter("Hub session", &["json"]);
    if let Some(dir) = sessions_folder() {
        d = d.set_directory(dir);
    }
    let Some(picked) = d.blocking_pick_file() else { return Ok(None) };
    let path = picked.into_path().map_err(|e| e.to_string())?;
    state.with(|h| h.open_hub_session(&path))??;
    Ok(Some(path.display().to_string()))
}

/// Asks where to save the hub session with the system's dialog, in the sessions folder, named
/// after the session; the name ends `.hubsession.json` whatever was typed. None when cancelled.
#[tauri::command]
async fn save_hub_session_dialog(app: tauri::AppHandle, state: State<'_, Arc<HubState>>) -> Result<Option<String>, String> {
    use tauri_plugin_dialog::DialogExt;
    let name = state.with(|h| h.hub_session().name)?;
    let name = if name.trim().is_empty() { "Untitled".to_string() } else { name };
    let mut d = app.dialog().file().set_title("Save the hub session").add_filter("Hub session", &["json"]).set_file_name(format!("{name}.hubsession.json"));
    if let Some(dir) = sessions_folder() {
        d = d.set_directory(dir);
    }
    let Some(picked) = d.blocking_save_file() else { return Ok(None) };
    let mut path = picked.into_path().map_err(|e| e.to_string())?;
    let file = path.file_name().map(|f| f.to_string_lossy().to_string()).unwrap_or_default();
    if !file.ends_with(".hubsession.json") {
        path.set_file_name(format!("{}.hubsession.json", file.trim_end_matches(".json")));
    }
    let saved = state.with(|h| h.save_hub_session(Some(&path)))??;
    Ok(Some(saved.display().to_string()))
}

/// The templates a route can start from: the six of notes and the files in the graphs
/// folder's `Templates` (Graphs.md §10).
#[tauri::command]
fn graph_templates() -> Vec<link_hub_core::link_channels::GraphFile> {
    Hub::graph_templates(HubSettings::graphs_dir().map(|d| d.join("Templates")).as_deref())
}

/// The graphs folder, made if it is missing, for a dialog to start in.
fn graphs_folder() -> Option<std::path::PathBuf> {
    let d = HubSettings::graphs_dir()?;
    std::fs::create_dir_all(&d).ok()?;
    Some(d)
}

/// Asks for a graph file with the system's dialog, in the graphs folder, and gives it to the
/// window, which puts its graph in the route it shows. None when the dialog is cancelled.
#[tauri::command]
async fn import_graph_dialog(app: tauri::AppHandle) -> Result<Option<link_hub_core::link_channels::GraphFile>, String> {
    use tauri_plugin_dialog::DialogExt;
    let mut d = app.dialog().file().set_title("Import a graph").add_filter("Graph", &["json"]);
    if let Some(dir) = graphs_folder() {
        d = d.set_directory(dir);
    }
    let Some(picked) = d.blocking_pick_file() else { return Ok(None) };
    let path = picked.into_path().map_err(|e| e.to_string())?;
    let text = std::fs::read_to_string(&path).map_err(|e| format!("{}: {e}", path.display()))?;
    link_hub_core::link_channels::GraphFile::parse(&text).map(Some).map_err(|e| format!("{}: {e}", path.display()))
}

/// The graph files offered to routes (Graphs.md §2): asked for once a second by the Routes tab.
#[tauri::command]
fn graph_offers(state: State<Arc<HubState>>) -> Result<Vec<link_hub_core::hub::GraphOffer>, String> {
    let Some(dir) = HubSettings::graphs_dir() else { return Ok(Vec::new()) };
    state.with(|h| h.graph_offers(&dir))
}

/// The graph file of a route's name, which the window puts in the route.
#[tauri::command]
fn take_graph_offer(route: String) -> Result<link_hub_core::link_channels::GraphFile, String> {
    let dir = HubSettings::graphs_dir().ok_or("there is no folder of graphs")?;
    Hub::read_offer(&dir, &route)
}

/// Asks where to write a route's graph with the system's dialog, in the graphs folder, named
/// after the route; the name ends `.linkgraph.json` whatever was typed. None when cancelled.
#[tauri::command]
async fn export_graph_dialog(app: tauri::AppHandle, state: State<'_, Arc<HubState>>, route: String) -> Result<Option<String>, String> {
    use tauri_plugin_dialog::DialogExt;
    let file = state.with(|h| h.graph_file(&route))?.ok_or_else(|| format!("no route '{route}'"))?;
    let mut d = app.dialog().file().set_title("Export the graph").add_filter("Graph", &["json"]).set_file_name(link_hub_core::link_channels::templates::route_file_name(&route));
    if let Some(dir) = graphs_folder() {
        d = d.set_directory(dir);
    }
    let Some(picked) = d.blocking_save_file() else { return Ok(None) };
    let mut path = picked.into_path().map_err(|e| e.to_string())?;
    let name = path.file_name().map(|f| f.to_string_lossy().to_string()).unwrap_or_default();
    if !name.ends_with(".linkgraph.json") {
        path.set_file_name(format!("{}.linkgraph.json", name.trim_end_matches(".json")));
    }
    std::fs::write(&path, file.to_text()).map_err(|e| format!("{}: {e}", path.display()))?;
    Ok(Some(path.display().to_string()))
}

#[tauri::command]
fn set_hub_session_name(state: State<Arc<HubState>>, name: String) -> Result<(), String> {
    state.with(|h| h.set_hub_session_name(&name))
}

#[tauri::command]
fn set_hub_channel(state: State<Arc<HubState>>, hub_channel: link_hub_core::link_channels::HubChannelJson) -> Result<(), String> {
    state.with(|h| h.set_hub_channel(hub_channel))?
}

#[tauri::command]
fn remove_hub_channel(state: State<Arc<HubState>>, channel: String) -> Result<bool, String> {
    state.with(|h| h.remove_hub_channel(&channel))
}

#[tauri::command]
fn set_note_output(state: State<Arc<HubState>>, output: link_hub_core::link_channels::NoteOutputJson) -> Result<(), String> {
    state.with(|h| h.set_note_output(output))?
}

#[tauri::command]
fn remove_note_output(state: State<Arc<HubState>>, name: String) -> Result<bool, String> {
    state.with(|h| h.remove_note_output(&name))
}

#[tauri::command]
fn note_panic(state: State<Arc<HubState>>, name: Option<String>) -> Result<(), String> {
    state.with(|h| h.note_panic(name.as_deref()))
}

#[tauri::command]
fn note_test(state: State<Arc<HubState>>, name: String) -> Result<(), String> {
    state.with(|h| h.note_test(&name))?
}

#[tauri::command]
fn make_note_route(state: State<Arc<HubState>>, name: String, from_owner: String, from_channel: String, to_channel: String) -> Result<link_hub_core::link_channels::RouteJson, String> {
    state.with(|h| h.make_note_route(&name, &from_owner, &from_channel, &to_channel))?
}

#[derive(serde::Serialize)]
struct NotePorts {
    ports: Vec<String>,
    #[serde(rename = "canMake")]
    can_make: bool,
}

#[tauri::command]
fn note_ports(state: State<Arc<HubState>>) -> Result<NotePorts, String> {
    state.with(|h| {
        let (ports, can_make) = h.note_ports();
        NotePorts { ports, can_make }
    })
}

#[tauri::command]
fn settings() -> HubSettings {
    HubSettings::load_or_create()
}

#[tauri::command]
fn save_settings(mut settings: HubSettings) {
    // The form was read when the tab opened; this one has a switch that saves it at once.
    settings.accept_graphs = HubSettings::load_or_create().accept_graphs;
    settings.save();
}

/// This run's options, over the saved settings.
fn options(mut settings: HubSettings) -> HubSettings {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let mut i = 0;
    while i < args.len() {
        match args[i].as_str() {
            "--local-only" => settings.local_only = true,
            "--test-pattern" => settings.test_pattern = true,
            "--accept-graphs" => settings.accept_graphs = true,
            "--port" if i + 1 < args.len() => {
                settings.port = args[i + 1].parse().unwrap_or(settings.port);
                i += 1;
            }
            "--name" if i + 1 < args.len() => {
                settings.name = args[i + 1].clone();
                i += 1;
            }
            "--clock-port" if i + 1 < args.len() => {
                settings.clock_port = Some(args[i + 1].clone());
                i += 1;
            }
            _ => {}
        }
        i += 1;
    }
    settings
}

const HELP: &str = "The Sonosthesia Link hub, with its window

Options, for this run only:
      --port <n>                    The WebSocket port; a free one is taken if it is in use
      --name <name>                 The hub's name, as clients see it
      --local-only                  Listen on this machine only (no discovery then)
      --clock-port <port>           Follow the MIDI clock of this input port
      --test-pattern                Play the hub's test pattern
      --accept-graphs               Accept graphs from tools, such as the Unity Editor: they replace the graph of a route
      --hub-session <path or name>  Load this hub session in place of the present one: a path, or the name of a session in Link/Sessions
      --no-session                  Neither read nor keep the present hub session
  -h, --help                        Print this";

/// A line on standard output. Nobody may be reading it, which stops nothing.
fn say(line: &str) {
    use std::io::Write;
    let mut out = std::io::stdout();
    let _ = writeln!(out, "{line}").and_then(|_| out.flush());
}

/// `--hub-session <path or name>`: the session to load in place of the present one.
fn session_option() -> Option<std::path::PathBuf> {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let i = args.iter().position(|a| a == "--hub-session")?;
    args.get(i + 1).map(|a| HubSettings::resolve_session(a))
}

fn main() {
    if std::env::args().skip(1).any(|a| a == "--help" || a == "-h") {
        say(HELP);
        return;
    }
    let this_run = options(HubSettings::load_or_create());
    let mut config = this_run.config();
    config.hub_session = session_option();
    if std::env::args().skip(1).any(|a| a == "--no-session") {
        config.session_dir = None;
    }
    let name = config.name.clone();
    if let Some(p) = &config.hub_session {
        if !p.is_file() {
            eprintln!("link-hub-app: no hub session at {}", p.display());
            config.hub_session = None;
        }
    }
    let hub = Hub::start(config, Arc::new(this_run.backend()));
    if let Ok(h) = &hub {
        say(&format!("link-hub-app: {name} listening on {} as ws://{}{}", h.address(), h.address(), link_hub_core::link_protocol::WEBSOCKET_PATH));
    }
    let problem = hub.as_ref().err().map(|e| format!("the hub could not start: {e}"));
    let state = Arc::new(HubState { hub: Mutex::new(hub.ok()), rate: AtomicU32::new(10), running: AtomicBool::new(true) });

    let app = tauri::Builder::default()
        .plugin(tauri_plugin_dialog::init())
        .manage(state.clone())
        .invoke_handler(tauri::generate_handler![
            summary,
            switch_feed,
            switch_commands,
            set_port,
            set_test_pattern,
            set_accept_graphs,
            set_clock_port,
            set_rate,
            settings,
            save_settings,
            set_channel_rate,
            watch_channel,
            route_graph,
            graph_templates,
            import_graph_dialog,
            export_graph_dialog,
            graph_offers,
            take_graph_offer,
            watch_graph,
            set_route,
            remove_route,
            rename_route,
            hub_session,
            new_hub_session,
            open_hub_session,
            save_hub_session,
            open_hub_session_dialog,
            save_hub_session_dialog,
            set_hub_session_name,
            set_hub_channel,
            remove_hub_channel,
            set_note_output,
            remove_note_output,
            note_panic,
            note_test,
            make_note_route,
            note_ports
        ])
        .setup(move |app| {
            if let Some(p) = &problem {
                eprintln!("link-hub-app: {p}");
                if let Some(w) = app.get_webview_window("main") {
                    let _ = w.set_title(&format!("Link Hub: {p}"));
                }
            }
            // Summaries at a fixed rate, on a thread of their own.
            let handle = app.handle().clone();
            let state = state.clone();
            std::thread::Builder::new().name("link-hub-summaries".into()).spawn(move || {
                while state.running.load(Ordering::Relaxed) {
                    let hz = state.rate.load(Ordering::Relaxed).max(1);
                    std::thread::sleep(Duration::from_micros(1_000_000 / hz as u64));
                    let s = state.hub.lock().unwrap().as_ref().map(|h| h.summary());
                    if let Some(s) = s {
                        let _ = handle.emit("summary", s);
                    }
                }
            })?;
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("the window could not be made");

    app.run(move |handle, event| {
        if let RunEvent::Exit = event {
            // Stop the hub with a goodbye to every peer.
            let state = handle.state::<Arc<HubState>>();
            state.running.store(false, Ordering::Relaxed);
            let hub = state.hub.lock().unwrap().take();
            if let Some(hub) = hub {
                hub.stop();
            }
        }
    });
}
