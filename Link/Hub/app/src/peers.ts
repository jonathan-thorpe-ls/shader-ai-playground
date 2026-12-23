// The peers of the Hub tab: what the window showed before Phase 3, each peer with its kind and,
// opened, its description (Protocol §2.4). A component, so that a description stays open while
// summaries arrive.

import { useState } from "preact/hooks";
import { html } from "./html";
import type { PeerSummary } from "./types";
import { count, delay, duration, isOlder, ms } from "./view";

const ROLES = ["", "client", "source"];

export function Peers(props: { peers: PeerSummary[]; version?: string }) {
  const [open, setOpen] = useState<Set<number>>(() => new Set());
  if (props.peers.length === 0) return html`<p class="dim">No peer connected.</p>`;
  const flip = (id: number) =>
    setOpen((was) => {
      const next = new Set(was);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  // Delays are HTML that `delay` escapes and builds; set as such.
  const d = (x: Parameters<typeof delay>[0]) => html`<td dangerouslySetInnerHTML=${{ __html: delay(x) }}></td>`;
  return html`<table><thead><tr><th>Peer</th><th>For</th><th>Frames in / out</th><th>Dropped</th><th>Queued</th>
<th>Hub delay</th><th>Round trip</th><th>Age at arrival</th><th>Age when read</th><th>Offset</th><th>Gaps</th><th>Subscriptions</th></tr></thead>
<tbody>${props.peers.map((p) => {
    const stale = p.statistics_age != null && p.statistics_age > 3 ? " (old)" : "";
    const about = p.about ?? [];
    const isOpen = open.has(p.id);
    return html`<tr key=${p.id}>
      <td>
        <b>${p.name}</b> ${p.kind ? html`<span class=${`chip kind-${p.kind}`}>${p.kind}</span>` : ""}
        ${p.version ? html` <span class=${`peer-version ${isOlder(p.version, props.version) ? "warning" : "dim"}`} title=${isOlder(p.version, props.version) ? `Older than this hub (${props.version}): it may leave out what later versions tell, ranges for one. Build it again.` : "The protocol version it speaks"}>${p.version}${isOlder(p.version, props.version) ? " △ older than the hub" : ""}</span>` : ""}
        <div class="dim">${p.application}, ${ROLES[p.role] ?? p.role}, ${p.address}</div>
        ${about.length > 0
          ? html`<button class="link" onPointerDown=${(e: PointerEvent) => { e.preventDefault(); flip(p.id); }}>${isOpen ? "Hide" : "Description"} (${about.length})</button>
            ${isOpen ? html`<table class="compact about"><tbody>${about.map(([k, v]) => html`<tr key=${k}><td class="dim">${k}</td><td>${v}</td></tr>`)}</tbody></table>` : ""}`
          : ""}
      </td>
      <td>${duration(p.connected_for)}</td><td class="num">${count(p.frames_in)} / ${count(p.frames_out)}</td>
      <td class=${`num ${p.dropped > 0 ? "problem" : ""}`}>${count(p.dropped)}</td><td class="num">${p.queued}</td>
      ${d(p.hub_delay)}${d(p.round_trip)}${d(p.arrival)}
      <td><span dangerouslySetInnerHTML=${{ __html: delay(p.application_age) }}></span>${stale}</td>
      <td class="num">${p.offset != null ? ms(p.offset) : "–"}</td><td class=${`num ${p.gaps ? "problem" : ""}`}>${p.gaps ?? "–"}</td>
      <td class="dim">${p.subscriptions.join(", ")}</td>
    </tr>`;
  })}</tbody></table>
<p class="dim">Delays: median / 99th percentile / worst (samples) over each peer's last second. The hub delay is the hub's own, from a message's stamp to its frame written to the peer; the others are measured by the client and sent once a second.</p>`;
}
