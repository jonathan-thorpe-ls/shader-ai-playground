# Fixtures of the Link protocol

Each fixture is one frame: `<name>.hex` holds its bytes and
`<name>.json` what they decode to ([Protocol](../Protocol.md) §14).
Every fixture here was written by hand from the specification, byte by
byte, before any implementation read it. Comments in the `.hex` files
say which field each line is.

Both implementations test every fixture twice: decode the bytes and
compare with the description, encode the description and compare with
the bytes. The Rust tests are in `Link/Hub/protocol/tests`; the Unity
tests in `Unity/Packages/com.sonosthesia.link/Tests/EditMode`, which
read this folder by a path relative to the Unity project.

## The description

```json
{ "kind": "hello", "flags": 0, "feed": 0, "sequence": 0, "body": { } }
```

`kind` is the kind's name in lower case with `-` between words. The
fields of `body`, by kind:

| Kind | Body fields |
| --- | --- |
| `hello` | `major`, `minor`, `role` (the bits as a number), `name`, `application`, and since 0.2 `peerKind`, absent when the hello ends before it |
| `describe` (0.2) | `pairs`: each `[key, value]` |
| `welcome` | `major`, `minor`, `hubId` (16 hexadecimal digits, as text, because a JSON number cannot hold every `u64`), `peerId`, `hubTime`, `hubName` |
| `refuse`, `goodbye` | `reason`, `text` |
| `ping` | `peerTime` |
| `pong` | `peerTime`, `hubTime` |
| `client-statistics` | `offset`, `gaps`, and `roundTrip`, `arrival`, `application`, each `{ "count", "median", "p99", "worst" }` |
| `feed-list` | `mode`, `entries`: each `{ "id", "kind", "flags", "publisher", "name" }` |
| `declare` | `kind`, `flags`, `name`, and for a channel feed (0.2) `channel`: `{ "access", "streams", "schema", "fields" }`, each field `{ "name", "type", "mode" }` as their numbers; since 0.3 `ranges` when the declaration has them, each `{ "index", "least", "most" }` |
| `withdraw` (0.2) | nothing |
| `subscribe` | `pattern`, `paths` (an array of text) |
| `unsubscribe` | `pattern` |
| `feed-switched` | `flags` |
| `events` | `baseTime`, `records`: each `{ "offset", "words" }`, the words as 8 hexadecimal digits each |
| `time` | `segments`: each `{ "time", "beat", "tempo", "barOrigin", "numerator", "denominator", "flags" }` |
| `snapshot`, `changes` | `revision`, `records`: each has `record` (`declare`, `set`, `remove`, `actions`) and `id`, then `parent` and `name` (declare), `value` (set), `actions` (actions) |
| `snapshot-request` | nothing |
| `command` | `number`, `node`, `op` (`set` or `call`), then `value` (set), or `action` and `arguments` (call) |
| `command-result` | `number`, `status`, `reason`, `text`, and since 0.4 `value` when the result has one |
| `demand` (0.2) | `wanted`, `rate`, `mask` (the bytes as numbers) |
| `streams` (0.2) | `baseTime`, `records`: each `{ "record" (`begin`, `set`, `end`), "stream", "offset", "reason" (an end only), "fields" }`, each field `{ "index", "values" }` |

A value is `{ "type": ..., "value": ... }` with `type` one of
`nothing` (no `value`), `bool`, `int`, `float`, `text`, `colour` (four
numbers 0 to 255) and `floats` (an array). Floats in the fixtures are
numbers that both formats hold exactly.

## The list

| Folder | Fixtures |
| --- | --- |
| `connection` | `hello`, `welcome`, `refuse`, `goodbye` |
| `clock` | `ping`, `pong`, `client-statistics` |
| `feeds` | `feed-list`, `feed-list-changes`, `declare`, `subscribe`, `unsubscribe`, `feed-switched` |
| `events` | `note-on-off`; `mixed-and-skipped` (a real-time message, a four-word message of type 5 that a MIDI reader skips, and a system exclusive packet of two words) |
| `time` | `two-segments` (a tempo change announced eight seconds ahead, with a change of signature) |
| `state` | `snapshot` (every value type and every record), `changes`, `snapshot-request` |
| `commands` | `command-set`, `command-call`, `command-result` |
| `connection` (0.2) | `hello-kind` (a hello of 0.2 with its kind), `describe` |
| `feeds` (0.2) | `declare-channel` (a channel readable and writable, with a field of each mode), `feed-list-channel` (a channel feed and `hub/state`), `withdraw` |
| `feeds` (0.3) | `declare-channel-ranges`: `declare-channel` with the ranges of two of its fields |
| `commands` (0.4) | `command-result-value`: a result that gives a text |
| `graph` (0.3, warnings since 0.4) | Not frames: mapping graphs with the records that go in, those that must come out, their errors and warnings and the values at some ports ([Graphs.md](../Graphs.md) §10) |
| `channels` (0.2) | `demand`; `streams-begin`, `streams-sets` (two streams), `streams-end` (with a final field), `streams-all` (a begin, a set and an end with no field, in one frame) |
| `mapping` (0.2) | Not frames: mappings with the records that go in and those that must come out ([Channels.md](../Channels.md) §9) |
| `hubsession` (0.2) | Not frames: hub session files, the peers present, and what must be bound and what must show an error ([Channels.md](../Channels.md) §9) |
| `notes` (0.2) | Not frames: a note output, the records of a `note` channel that go in, and the MIDI messages that must come out ([Channels.md](../Channels.md) §8.3, §9). Read by the hub's encoder and by the MIDI section's, through the Unity client's tests |
| `hubstate` (0.4) | Not frames: a rig (a peer, its channels, a route, a note output) and every leaf `hub/state` must have for it ([Channels.md](../Channels.md) §4). Read by the hub (`Hub/core/tests/hub_state_fixture.rs`) and by the Unity client's scripted hub (`HubStateFixtureTests`). `hubOnly` holds the leaves the scripted hub does not write; `actions` the actions each node takes |
| `session` | Not frames: the session fixtures of [LiveSession](../LiveSession.md) §8, `<name>.session.json` and `<name>.tree.json` for `empty`, `small` and `group`. Read by `Link/Live/Mock/tests/session_fixtures.rs` |
