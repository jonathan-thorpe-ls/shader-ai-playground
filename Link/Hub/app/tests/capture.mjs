// The window's capture harness (plan §5.7, D27): serves the window with Vite, opens it in a
// headless Chromium on summaries recorded from the real hub (`?harness=channels-1,channels-2`,
// played in turn ten times a second, as the core sends them), drives its controls, checks the
// commands it sent (`window.__linkCommands`), and writes a capture of each step to captures/,
// which Git ignores. Every capture is to be looked at (rule 13).
//
//   npm run capture            all steps
//   npm run capture -- editor  the steps whose name contains "editor"
//
// It exits with 1 when a check fails or the page logs an error.

import { mkdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";
import { createServer } from "vite";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const out = join(root, "captures");
mkdirSync(out, { recursive: true });
const only = process.argv[2] ?? "";

const server = await createServer({ root, configFile: join(root, "vite.config.ts"), server: { port: 1430, strictPort: false }, logLevel: "error" });
await server.listen();
const base = server.resolvedUrls.local[0].replace(/\/$/, "");

const browser = await chromium.launch();
const failures = [];
const check = (step, ok, what) => {
  console.log(`${ok ? "  ok  " : "  FAIL"} ${step}: ${what}`);
  if (!ok) failures.push(`${step}: ${what}`);
};

async function page(step, query, scheme = "light") {
  const p = await browser.newPage({ viewport: { width: 1400, height: 900 }, colorScheme: scheme });
  p.on("pageerror", (e) => check(step, false, `page error ${e.message}`));
  p.on("console", (m) => {
    if (m.type() === "error") check(step, false, `console error ${m.text()}`);
  });
  await p.goto(query.includes("harness=") ? `${base}/?${query}` : `${base}/?harness=channels-1,channels-2&${query}`);
  await p.waitForSelector("#app > *");
  await p.waitForTimeout(400);
  return p;
}

const commands = (p) => p.evaluate(() => window.__linkCommands.filter((c) => c.command !== "summary" && c.command !== "settings"));
const shot = (p, name) => p.screenshot({ path: join(out, `${name}.png`), fullPage: true });

const steps = {
  async "hub tab"(step) {
    const p = await page(step, "tab=hub");
    check(step, (await p.locator(".chip.kind-engine").count()) === 1, "the engine peer is marked as such");
    await p.locator("button.link").first().dispatchEvent("pointerdown");
    await p.waitForTimeout(600);
    check(step, (await p.locator("table.about").count()) === 1, "the description stays open across six summaries");
    check(step, (await p.locator("table.about").innerText()).includes("2 Shared Channels"), "the description names the peer's scene");
    await shot(p, "1 hub tab");
    await p.close();
  },

  async "channels tab"(step) {
    for (const scheme of ["light", "dark"]) {
      const p = await page(step, "tab=channels", scheme);
      check(step, (await p.locator("tr[data-channel]").count()) === 5, `${scheme}: five channels`);
      check(step, (await p.locator("tr.watched").getAttribute("data-channel")) === "4", `${scheme}: pad is watched`);
      check(step, (await p.locator(".bar").count()) === 12, `${scheme}: twelve bars, six components of two streams`);
      await shot(p, `2 channels tab (${scheme})`);
      await p.close();
    }
  },

  async "channels controls"(step) {
    const p = await page(step, "tab=channels");
    const macros = p.locator('tr[data-channel="7"]');
    await macros.locator("button.switch", { hasText: "Watch" }).dispatchEvent("pointerdown");
    await macros.locator("button.switch", { hasText: /^O(n|ff)$/ }).dispatchEvent("pointerdown");
    await macros.locator("select").selectOption("30");
    await p.locator('tr[data-channel="4"]').locator("button.switch", { hasText: "Watched" }).dispatchEvent("pointerdown");
    await p.waitForTimeout(200);
    const sent = await commands(p);
    const has = (command, args) => sent.some((c) => c.command === command && JSON.stringify(c.args) === JSON.stringify(args));
    check(step, has("watch_channel", { id: 7 }), "Watch on macros sends watch_channel 7");
    check(step, has("switch_feed", { id: 7, on: false }), "its switch sends switch_feed 7 off");
    check(step, has("set_channel_rate", { id: 7, rate: 30 }), "its rate sends set_channel_rate 7 at 30");
    check(step, has("watch_channel", { id: null }), "Watched on pad stops watching");
    await p.close();
  },

  async "session bar"(step) {
    const p = await page(step, "tab=channels");
    check(step, (await p.locator("button.errors").innerText()) === "1 error", "one error is counted");
    await p.locator("button.errors").click();
    check(step, (await p.locator(".error-list").innerText()).includes("missing-client"), "its list names the error");
    await shot(p, "3 session bar");
    await p.getByRole("button", { name: "Save as…" }).click();
    await p.getByRole("button", { name: "Open…" }).click();
    await p.locator(".session-name").fill("Evening");
    await p.locator(".session-name").press("Enter");
    await p.waitForTimeout(300);
    check(step, (await p.locator(".session-name").inputValue()) === "Window", "the name shown is the hub's again once sent (the stand-in keeps its own)");
    const sent = await commands(p);
    check(step, sent.some((c) => c.command === "save_hub_session_dialog"), "Save as asks the hub for its save dialog");
    check(step, sent.some((c) => c.command === "open_hub_session_dialog"), "Open asks the hub for its open dialog");
    check(step, sent.some((c) => c.command === "set_hub_session_name" && c.args.name === "Evening"), "the name sends set_hub_session_name");
    await p.close();
  },

  // The graph view (Phase 4, M5 and M6) on summaries and graphs recorded from the hub.
  async "graph view"(step) {
    for (const scheme of ["light", "dark"]) {
      const p = await page(step, "harness=graph-1,graph-2&graphs=graph-routes&tab=routes&route=pad%20to%20lights", scheme);
      check(step, (await p.locator(".gnode").count()) === 7, `${scheme}: seven nodes`);
      check(step, (await p.locator("path.wire").count()) === 8, `${scheme}: eight wires`);
      check(step, (await p.locator('[data-node="curve"] .live-value').count()) === 1, `${scheme}: the curve shows its value from the probe`);
      check(step, (await p.locator('[data-node="glow"] .swatch').count()) === 1, `${scheme}: the gradient shows its colour`);
      check(step, (await p.locator('[data-node="calm"]').getAttribute("class")).includes("idle"), `${scheme}: a node that reaches nothing is drawn idle`);
      const sent = await commands(p);
      check(step, sent.some((c) => c.command === "watch_graph" && c.args.route === "pad to lights"), `${scheme}: opening the graph probes it`);
      await shot(p, `4 graph view (${scheme})`);
      await p.close();
    }
  },

  async "graph edits"(step) {
    const p = await page(step, "harness=graph-1,graph-2&graphs=graph-routes&tab=routes&route=pad%20to%20lights");
    const routes = async () => (await commands(p)).filter((c) => c.command === "set_route").map((c) => c.args.route);
    const centre = async (selector) => {
      const b = await p.locator(selector).first().boundingBox();
      return [b.x + b.width / 2, b.y + b.height / 2];
    };
    const drag = async (from, to, steps = 8) => {
      await p.mouse.move(from[0], from[1]);
      await p.mouse.down();
      for (let i = 1; i <= steps; i++) {
        await p.mouse.move(from[0] + ((to[0] - from[0]) * i) / steps, from[1] + ((to[1] - from[1]) * i) / steps);
        await p.waitForTimeout(30);
      }
      await p.mouse.up();
      await p.waitForTimeout(150);
    };
    // A node dragged by its title: one route sent, when it is let go.
    const head = await centre('[data-node="calm"] .gnode-head');
    const before = (await routes()).length;
    await drag(head, [head[0] + 300, head[1] + 110]);
    let sent = await routes();
    const calm = sent.at(-1)?.graph?.nodes.find((n) => n.id === "calm");
    check(step, sent.length === before + 1 && calm && calm.at[0] > 300, `a node dragged sends one route with its place (${JSON.stringify(calm?.at)})`);
    // A wire dragged onto an input that has one replaces it.
    await drag(await centre('[data-port="source.speed"][data-input="0"]'), await centre('[data-port="destination.level"][data-input="1"]'));
    sent = await routes();
    let wires = sent.at(-1)?.graph?.wires ?? [];
    check(step, wires.some((w) => w.from === "source.speed" && w.to === "destination.level") && !wires.some((w) => w.from === "curve.value" && w.to === "destination.level"), "a wire dropped on an input replaces its wire");
    await p.getByRole("button", { name: "Undo" }).click();
    sent = await routes();
    wires = sent.at(-1)?.graph?.wires ?? [];
    check(step, wires.some((w) => w.from === "curve.value" && w.to === "destination.level"), "undo puts the wire back");
    // A wire of another type is refused.
    await drag(await centre('[data-port="glow.value"][data-input="0"]'), await centre('[data-port="destination.fade"][data-input="1"]'));
    check(step, (await routes()).length === sent.length, "a colour wire is not joined to a float port");
    check(step, (await p.locator(".graph-view").innerText()).includes("joins only a colour port"), "and the view says why");
    // The menu, from a right click: searched, Enter picks.
    const empty = await centre('[data-node="stream"]');
    await p.mouse.click(empty[0], empty[1] + 140, { button: "right" });
    check(step, (await p.locator(".gmenu").count()) === 1, "a right click opens the menu of nodes");
    await shot(p, "5 graph menu");
    await p.locator(".gmenu-search").fill("track");
    await p.locator(".gmenu-search").press("Enter");
    sent = await routes();
    check(step, sent.at(-1)?.graph?.nodes.some((n) => n.type === "trackedEnvelope"), "Enter adds the first node found");
    // A wire dropped on nothing: the menu offers the nodes that take it, and joins the one picked.
    const out = await centre('[data-port="env.value"][data-input="0"]');
    await drag(out, [out[0] + 40, out[1] + 60]);
    check(step, (await p.locator(".gmenu-search").getAttribute("placeholder")).includes("takes float"), "a wire dropped on nothing opens the menu for its type");
    await p.locator('.gmenu-node[data-node-type="smooth"]').click();
    sent = await routes();
    const g = sent.at(-1)?.graph;
    check(step, g?.wires.some((w) => w.from === "env.value" && w.to === "smooth.value"), "and the node picked is joined to it");
    // The draft holds over ten summaries that do not have it.
    await p.waitForTimeout(1000);
    check(step, (await p.locator(".gnode").count()) === 9, "the draft holds while summaries arrive");
    // A curve's keys, dragged in the panel.
    await p.locator('[data-node="curve"] .gnode-head').click();
    check(step, (await p.locator(".graph-panel svg.keys circle.handle").count()) === 3, "the curve's three keys in the panel");
    const k = await centre(".graph-panel svg.keys circle.handle >> nth=1");
    const n0 = (await routes()).length;
    await drag(k, [k[0] - 20, k[1] + 30]);
    sent = await routes();
    const keys = sent.at(-1)?.graph?.nodes.find((n) => n.id === "curve")?.options?.keys;
    check(step, sent.length === n0 + 1 && keys && keys[1].v < 0.8, `a key dragged sends one route (${JSON.stringify(keys?.[1])})`);
    await shot(p, "6 graph curve keys");
    // An envelope's shape in the panel; then the node removed with its wires.
    await p.locator('[data-node="env"] .gnode-head').click();
    check(step, (await p.locator(".graph-panel svg.envelope").count()) === 1, "an envelope's shape is drawn");
    await shot(p, "7 graph envelope");
    await p.locator(".graph-canvas").focus();
    await p.keyboard.press("Backspace");
    sent = await routes();
    check(step, !sent.at(-1)?.graph?.nodes.some((n) => n.id === "env") && !sent.at(-1)?.graph?.wires.some((w) => w.to.startsWith("env.")), "⌫ removes the node and its wires");
    // The route's tick, from the panel with no node selected.
    await p.keyboard.press("Escape");
    await p.locator("input.route-tick").fill("50");
    await p.locator("input.route-tick").press("Tab");
    sent = await routes();
    check(step, sent.at(-1)?.tick === 50 && sent.at(-1)?.graph?.nodes.length === 8, "the tick is sent with the draft graph");
    await p.close();
  },

  async "graph files"(step) {
    const p = await page(step, "harness=graph-1,graph-2&graphs=graph-routes&templates=graph-templates&tab=routes&route=pad%20to%20lights");
    const routes = async () => (await commands(p)).filter((c) => c.command === "set_route").map((c) => c.args.route);
    const options = await p.locator("select.templates option").allInnerTexts();
    check(step, options.length === 2 && options[1] === "pad glow", `the templates that fit are offered (${options.join(", ")})`);
    await p.locator('[data-node="calm"] .gnode-head').click();
    await p.keyboard.press("Backspace");
    await p.locator("select.templates").selectOption("pad glow");
    let sent = await routes();
    check(step, sent.at(-1)?.graph?.nodes.some((n) => n.id === "calm") && !("format" in sent.at(-1).graph), "a template replaces the graph, sent without its file's members");
    check(step, (await p.locator(".graph-note").innerText()).includes("From the template 'pad glow'"), "and says so");
    await p.getByRole("button", { name: "Export…" }).click();
    await p.waitForTimeout(150);
    check(step, (await commands(p)).some((c) => c.command === "export_graph_dialog" && c.args.route === "pad to lights"), "Export… asks the hub for its dialog");
    check(step, (await p.locator(".graph-note").innerText()).includes("Written to"), "and says where it wrote");
    await p.getByRole("button", { name: "Import…" }).click();
    await p.waitForTimeout(150);
    check(step, (await commands(p)).some((c) => c.command === "import_graph_dialog"), "Import… asks the hub for its dialog");
    await p.getByRole("button", { name: "Undo" }).click();
    await p.getByRole("button", { name: "Undo" }).click();
    sent = await routes();
    check(step, !sent.at(-1)?.graph?.nodes.some((n) => n.id === "calm"), "Undo takes a template back");
    await p.locator("input.new-from").fill("Left/pad");
    await p.locator("input.new-to").fill("Right/lights");
    const made = await p.locator("select.new-template option").allInnerTexts();
    check(step, made.join(",") === "a new graph,pad glow", `a new route offers the templates that fit its channels (${made.join(", ")})`);
    await p.locator("select.new-template").selectOption("pad glow");
    await shot(p, "9 graph templates");
    await p.getByRole("button", { name: "Make" }).click();
    await p.waitForTimeout(200);
    sent = await routes();
    check(step, sent.at(-1)?.name === "pad to lights 2" && sent.at(-1)?.graph?.nodes.length === 7, "and is made from the one chosen");
    await p.close();
  },

  async "graph earlier form"(step) {
    const p = await page(step, "harness=graph-1,graph-2&graphs=graph-routes&tab=routes&route=pad%20to%20the%20studio");
    check(step, (await p.locator(".graph-view").innerText()).includes("is edited once both are known"), "a route of the earlier form not yet known is shown, not edited");
    check(step, await p.locator("button.add-node").isDisabled(), "its graph takes no node");
    await shot(p, "8 graph earlier form");
    await p.close();
  },

  async "routes make, switch, remove"(step) {
    const p = await page(step, "tab=routes&watch=none");
    await p.locator('tr[data-route="pad to the studio"] button.switch').dispatchEvent("pointerdown");
    let sent = await commands(p);
    check(step, sent.some((c) => c.command === "set_route" && c.args.route.name === "pad to the studio" && c.args.route.on === false), "a route switched off");
    await p.locator("input.new-from").fill("Left/echo");
    await p.locator("input.new-to").fill("Right/lights");
    await p.getByRole("button", { name: "Make" }).click();
    await p.waitForTimeout(200);
    sent = await commands(p);
    const made = sent.find((c) => c.command === "set_route" && c.args.route.name === "echo to lights");
    check(step, !!made && made.args.route.from.owner === "Left" && made.args.route.graph?.wires.length === 4 && !made.args.route.mapping, "a route made, named after its channels, with a new graph");
    await p.locator("input.new-from").fill("echo");
    await p.getByRole("button", { name: "Make" }).click();
    check(step, (await p.locator(".new-route .problem").innerText()).includes("owner/channel"), "an end that is not owner/channel is refused");
    await p.locator('tr[data-route="pad to lights"]').click();
    await p.waitForTimeout(300);
    sent = await commands(p);
    check(step, sent.some((c) => c.command === "watch_channel" && c.args.id === 4), "opening the editor watches its source");
    await p.getByRole("button", { name: "Remove", exact: true }).click();
    check(step, (await p.getByRole("button", { name: "Remove it?" }).count()) === 1, "Remove asks first");
    await p.getByRole("button", { name: "Remove it?" }).click();
    await p.waitForTimeout(300);
    sent = await commands(p);
    check(step, sent.some((c) => c.command === "remove_route" && c.args.name === "pad to lights"), "then removes");
    const after = sent.slice(sent.findIndex((c) => c.command === "remove_route"));
    check(step, after.some((c) => c.command === "watch_channel" && c.args.id === null), "and closing the editor stops the watch it started");
    check(step, after.some((c) => c.command === "watch_graph" && c.args.route === null), "and its probe");
    await p.close();
  },

  async "notes tab"(step) {
    for (const scheme of ["light", "dark"]) {
      const p = await page(step, "harness=notes-1,notes-2&tab=notes", scheme);
      check(step, (await p.locator("section.note-output").count()) === 2, `two outputs shown (${scheme})`);
      check(step, (await p.locator('[data-output="bars"] .key.sounding').count()) === 2, "the two notes sound on the bars' strip");
      check(step, (await p.locator('[data-output="a synth"]').innerText()).includes("missing-port"), "the missing port is said");
      check(step, (await p.locator("tr[data-hub-channel=notes]").innerText()).includes("made"), "the hub channel is made");
      await shot(p, `notes tab ${scheme}`);
      await p.close();
    }
  },

  async "notes act"(step) {
    const p = await page(step, "harness=notes-1,notes-2&tab=notes");
    await p.waitForTimeout(300);
    let sent = await commands(p);
    check(step, sent.some((c) => c.command === "note_ports"), "the tab asks for the ports");
    const bars = p.locator('[data-output="bars"]');
    await bars.locator("button.switch").dispatchEvent("pointerdown");
    await bars.locator("button.panic").dispatchEvent("pointerdown");
    await bars.locator("button.test-note").dispatchEvent("pointerdown");
    sent = await commands(p);
    check(step, sent.some((c) => c.command === "set_note_output" && c.args.output.name === "bars" && c.args.output.on === false), "the switch sends the output off");
    check(step, sent.some((c) => c.command === "note_panic" && c.args.name === "bars"), "Panic");
    check(step, sent.some((c) => c.command === "note_test" && c.args.name === "bars"), "Test note");
    check(step, await p.locator('[data-output="a synth"] button.test-note').isDisabled(), "no test note without a port");
    check(step, await bars.locator("button.apply").isDisabled(), "the switch leaves nothing to apply");
    const synth = p.locator('[data-output="a synth"]');
    check(step, await synth.locator("button.apply").isDisabled(), "Apply waits for a change");
    const choices = await synth.locator("select.output-port option").allInnerTexts();
    check(step, ["IAC Driver Bus 1", "Link Hub", "Prophet Rev2", "New port…"].every((c) => choices.includes(c)), "the port is chosen from the machine's ports, or New port…");
    await synth.locator("select.output-port").selectOption("Link Hub");
    await synth.locator("input.output-midi-channel").fill("5");
    await synth.locator("input.output-midi-channel").dispatchEvent("change");
    await p.waitForTimeout(400);
    check(step, (await synth.locator("select.output-port").inputValue()) === "Link Hub", "the draft survives the summaries");
    await shot(p, "notes edited");
    await synth.locator("button.apply").click();
    sent = await commands(p);
    const applied = sent.find((c) => c.command === "set_note_output" && c.args.output.name === "a synth");
    check(step, !!applied && applied.args.output.port === "Link Hub" && applied.args.output.midiChannel === 5, "Apply sends the whole output");
    await synth.locator("select.output-mode").selectOption("mpe");
    check(step, (await synth.locator("input.output-members").count()) === 1, "MPE shows its members");
    await p.locator("input.new-output-name").fill("pads");
    check(step, await p.locator(".new-output button[type=submit]").isDisabled(), "a new output waits for a port");
    await p.locator("select.new-output-port").selectOption("\u0000new");
    await p.locator("input.new-output-port").fill("Sonosthesia Notes");
    await p.locator(".new-output button[type=submit]").click();
    await p.locator("input.hub-channel-name").fill("touches");
    await p.locator("select.hub-channel-schema").selectOption("pitchedTouch");
    await p.locator(".new-hub-channel button[type=submit]").click();
    await p.locator("select.note-route-from").selectOption("Strikes To Notes/keys");
    await p.locator(".note-route button[type=submit]").click();
    await p.waitForTimeout(200);
    sent = await commands(p);
    const made = sent.find((c) => c.command === "set_note_output" && c.args.output.name === "pads");
    check(step, !!made && made.args.output.port === "Sonosthesia Notes" && made.args.output.channel === "notes" && made.args.output.mode === "mpe", "a new output");
    check(step, sent.some((c) => c.command === "set_hub_channel" && c.args.hubChannel.channel === "touches" && c.args.hubChannel.schema === "pitchedTouch"), "a new hub channel");
    check(step, sent.some((c) => c.command === "make_note_route" && c.args.fromOwner === "Strikes To Notes" && c.args.fromChannel === "keys" && c.args.toChannel === "notes" && c.args.name === "keys to notes"), "a route to notes");
    await p.locator('[data-output="bars"]').getByRole("button", { name: "Remove", exact: true }).click();
    await p.locator('[data-output="bars"]').getByRole("button", { name: "Remove it?" }).click();
    sent = await commands(p);
    check(step, sent.some((c) => c.command === "remove_note_output" && c.args.name === "bars"), "Remove asks, then removes");
    await p.close();
  },
};

for (const [name, run] of Object.entries(steps)) {
  if (only && !name.includes(only)) continue;
  console.log(name);
  try {
    await run(name);
  } catch (e) {
    check(name, false, `threw ${e.message}`);
  }
}

await browser.close();
await server.close();
console.log(failures.length === 0 ? `All checks passed; captures in ${out}` : `${failures.length} failed`);
process.exit(failures.length === 0 ? 0 : 1);
