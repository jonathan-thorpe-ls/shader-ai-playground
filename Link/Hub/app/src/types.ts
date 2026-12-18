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
