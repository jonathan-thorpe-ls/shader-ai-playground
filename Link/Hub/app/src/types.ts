// The hub's summary as the core serialises it (link-hub-core, hub.rs: HubSummary). Times are
// microseconds of the hub clock; delays are microseconds.

export interface Delay {
  count: number;
  median: number;
  p99: number;
  worst: number;
}

export interface PortSummary {
  name: string;
  input: boolean;
  open: boolean;
  feed: number | null;
  error: string | null;
  clock: boolean;
}

export interface FeedSummary {
  id: number;
  name: string;
  kind: string;
  publisher: number;
  on: boolean;
  takes_commands: boolean;
  commands_on: boolean;
  writable: boolean;
  subscribers: number[];
  frames: number;
  messages: number;
  dropped: number;
  commands: number;
  nodes: number;
  revision: number;
  tempo: number | null;
}

export interface PeerSummary {
  id: number;
  name: string;
  application: string;
  role: number;
  address: string;
  /** Its kind: other, engine, workstation, tool (Protocol 0.2). */
  kind?: string;
  /** Its description, in the order it gave (Protocol §2.4). */
  about?: [string, string][];
  connected_for: number;
  frames_in: number;
  frames_out: number;
  dropped: number;
  queued: number;
  subscriptions: string[];
  hub_delay: Delay;
  round_trip: Delay | null;
  arrival: Delay | null;
  application_age: Delay | null;
  offset: number | null;
  gaps: number | null;
  statistics_age: number | null;
}

export interface MonitorLine {
  time: number;
  feed: number;
  outgoing: boolean;
  text: string;
}

export interface CommandLine {
  time: number;
  peer: number;
  feed: number;
  node: string;
  what: string;
  result: string;
  delay: number | null;
}

export interface HubSummary {
  name: string;
  id: string;
  address: string;
  port: number;
  local_only: boolean;
  discovery: boolean;
  now: number;
  backend: string;
  test_pattern: boolean;
  ports: PortSummary[];
  feeds: FeedSummary[];
  peers: PeerSummary[];
  monitor: MonitorLine[];
  commands: CommandLine[];
  /** Channel feeds, routes, the watched channel and the hub session (Phase 3). */
  channels?: ChannelsSummary;
}

// ---------------------------------------------------------------- channels (Channels.md)

export interface FieldSummary {
  name: string;
  type: string;
  mode: string;
}

export interface ChannelCounters {
  framesIn: number;
  begun: number;
  ended: number;
  sets: number;
  unknown: number;
  gaps: number;
  notWanted: number;
  framesOut: number;
  dropped: number;
}

export interface ChannelSummary {
  id: number;
  owner: number;
  ownerName: string;
  channel: string;
  /** r, w or rw. */
  access: string;
  schema: string;
  fields: FieldSummary[];
  mostStreams: number;
  on: boolean;
  rate: number;
  wanted: boolean;
  demanded: string[];
  streams: number;
  counters: ChannelCounters;
  readBy: string[];
  writtenBy: string[];
}

export interface EndJson {
  owner: string;
  channel: string;
  schema: { name: string; fields: FieldSummary[] };
}

export interface Curve {
  type: string;
  exponent?: number;
  count?: number;
  points?: [number, number][];
}

export interface Assignment {
  to: string;
  kind: string;
  from?: string;
  in?: [number, number];
  out?: [number, number];
  clamp?: boolean;
  curve?: Curve;
  value?: number | number[];
  when?: string;
  [other: string]: unknown;
}

export interface RouteJson {
  name: string;
  on: boolean;
  from: EndJson;
  to: EndJson;
  mapping: { assignments: Assignment[] };
  admit?: { field: string; min?: number; max?: number };
  streams: number;
  whenFull: string;
  rate: number;
}

export interface RouteError {
  code: string;
  text: string;
}

export interface RouteSummary {
  route: RouteJson;
  bound: boolean;
  errors: RouteError[];
  pairs: [number, number][];
  streams: number;
  counters: { begun: number; ended: number; refused: number; stolen: number; notAdmitted: number; held: number; sets: number };
}

export interface WatchedStream {
  stream: number;
  age: number;
  values: [string, number[]][];
}

export interface ChannelsSummary {
  channels: ChannelSummary[];
  routes: RouteSummary[];
  watched: { feed: number; streams: WatchedStream[] } | null;
  session: { name: string; file: string | null; errors: number } | null;
  /** The session's hub channels (Channels.md §8.1). */
  hubChannels?: HubChannelSummary[];
  /** The session's note outputs (Channels.md §8.2). */
  noteOutputs?: NoteOutputSummary[];
}

/** A hub channel of the session: a schema's name, or a schema written out. */
export interface HubChannelJson {
  channel: string;
  schema: string | { name: string; fields: FieldSummary[] };
  streams: number;
}

export interface HubChannelSummary {
  hubChannel: HubChannelJson;
  feed: number | null;
  problem: string | null;
}

/** A note output (Channels.md §8.2), as the session file holds it. */
export interface NoteOutputJson {
  name: string;
  channel: string;
  port: string;
  on: boolean;
  mode: "mpe" | "plain" | string;
  zone: "lower" | "upper" | string;
  members: number;
  bendRange?: number;
  midiChannel: number;
  polyPressure: boolean;
  slideController: number;
  velocity: number;
  releaseVelocity: number;
  leastLength: number;
}

export interface SoundingNote {
  stream: number;
  /** 1 to 16. */
  channel: number;
  key: number;
  bend: number;
  pressure: number;
  slide: number;
  ending: boolean;
}

export interface NoteOutputSummary {
  output: NoteOutputJson;
  bound: boolean;
  portOpen: boolean;
  errors: RouteError[];
  notes: SoundingNote[];
  counters: { notes: number; shared: number; refused: number; messages: number; dropped: number };
  /** From a note-on's time (the contact's) to its bytes given to the port, the last 512, in µs. */
  delay?: { count: number; median: number; p99: number; worst: number };
  routes: string[];
}

/** The hub's settings file (link-hub-core, settings.rs), read at start. */
export interface HubSettings {
  id: string;
  name: string;
  port: number;
  local_only: boolean;
  discovery: boolean;
  open_inputs: string[];
  open_outputs: string[];
  clock_port: string | null;
  signature: [number, number];
  pass_clock: boolean;
  test_pattern: boolean;
}
