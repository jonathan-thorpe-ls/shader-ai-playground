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

  // S6: does an assignment editor keep what is being edited while summaries arrive?
  async "editor holds"(step) {
    const p = await page(step, "view=editor");
    await shot(p, "4 editor curve");
    await p.locator("select.kind").selectOption("remap");
    await p.waitForTimeout(1000);
    check(step, (await p.locator("select.kind").inputValue()) === "remap", "a kind changed holds over ten summaries that still say curve");
    check(step, (await p.locator("svg.curve").count()) === 0, "a remap has no curve");
    await p.locator("select.kind").selectOption("curve");
    await p.locator("select.curve-type").selectOption("points");
    await p.waitForTimeout(300);
    const handle = p.locator("svg.curve circle.handle").nth(1);
    const box = await handle.boundingBox();
    await p.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    await p.mouse.down();
    for (let i = 1; i <= 10; i++) {
      await p.mouse.move(box.x + box.width / 2 - 3 * i, box.y + box.height / 2 - 6 * i);
      await p.waitForTimeout(40);
    }
    const during = (await commands(p)).length;
    await p.mouse.up();
    await p.waitForTimeout(500);
    const sent = await commands(p);
    check(step, sent.length === during + 1, "a drag sends one route, when the point is let go");
    const last = sent.at(-1);
    const level = last?.command === "set_route" ? last.args.route.mapping.assignments.find((a) => a.to === "level") : null;
    const moved = level?.curve?.points?.[1];
    check(step, level?.kind === "curve" && level.curve.type === "points" && moved && moved[1] > 0.4, `the route sent carries the moved point (${JSON.stringify(moved)})`);
    check(step, last?.args.route.mapping.assignments.length === 4, "and the route's other assignments as they were");
    check(step, (await p.locator("select.curve-type").inputValue()) === "points", "the curve type holds");
    check(step, sent.filter((c) => c.command === "set_route").length === 4, "one route for each change: remap, curve, points, the drag");
    await shot(p, "5 editor points dragged");
    await p.close();
  },

  async "routes tab"(step) {
    const p = await page(step, "tab=routes&route=pad%20to%20lights");
    check(step, (await p.locator("tr[data-route]").count()) === 2, "two routes");
    check(step, (await p.locator(".route-editor .assignment").count()) === 4, "the editor shows four assignments");
    check(step, (await p.locator(".route-editor .source").innerText()).includes("0.30 0.55"), "the source's present values");
    await shot(p, "6 routes tab");
    await p.close();
    const q = await page(step, "tab=routes&route=pad%20to%20the%20studio");
    check(step, (await q.locator(".route-editor").innerText()).includes("Its client is not connected"), "an absent client is said");
    await q.locator(".free-to input").fill("level");
    await q.locator(".free-to button").click();
    await q.waitForTimeout(200);
    const last = (await commands(q)).filter((c) => c.command === "set_route").at(-1)?.args.route;
    check(step, last?.name === "pad to the studio" && last.mapping.assignments[0]?.to === "level", "a field named by hand is assigned while the destination is absent");
    check(step, (await q.locator(".route-editor .assignment").count()) === 1, "and its editor shows");
    await shot(q, "7 routes absent client");
    await q.close();
  },

  async "routes edits"(step) {
    const p = await page(step, "tab=routes&route=pad%20to%20lights");
    const routeSent = async () => (await commands(p)).filter((c) => c.command === "set_route").at(-1)?.args.route;
    const level = p.locator('.dest-field[data-field="level"] .assignment');
    await level.locator("select.kind").selectOption("remap");
    let r = await routeSent();
    check(step, r?.mapping.assignments.find((a) => a.to === "level")?.kind === "remap" && r.mapping.assignments.length === 4, "a kind changed sends the route with its four assignments");
    await level.locator("select.step-kind").selectOption("scale");
    r = await routeSent();
    check(step, r?.mapping.assignments.find((a) => a.to === "level")?.step?.scale?.root === 60, "a step to a scale");
    await p.locator('.dest-field[data-field="key"] .assignment select.kind').selectOption("modulation");
    await p.locator('.dest-field[data-field="key"] button.add-modulator').click();
    r = await routeSent();
    const key = r?.mapping.assignments.find((a) => a.to === "key");
    check(step, key?.kind === "modulation" && key.modulators.length === 1 && key.base, "a modulation with a modulator");
    await p.locator('.dest-field[data-field="fade"] button.remove-assignment').click();
    r = await routeSent();
    check(step, r?.mapping.assignments.length === 3 && !r.mapping.assignments.some((a) => a.to === "fade"), "an assignment removed");
    check(step, (await p.locator('.dest-field[data-field="fade"]').innerText()).includes("not written"), "its field then says it is not written");
    await p.locator('.dest-field[data-field="fade"] button.add-assignment').click();
    r = await routeSent();
    check(step, r?.mapping.assignments.some((a) => a.to === "fade" && a.kind === "copy"), "an assignment added");
    await p.locator("input.route-rate").fill("30");
    await p.locator("input.route-rate").press("Tab");
    await p.locator("select.admit-field").selectOption("pressure");
    r = await routeSent();
    check(step, r?.rate === 30 && r.admit?.field === "pressure", "the rate and the admission");
    await p.waitForTimeout(1000);
    check(step, (await level.locator("select.kind").inputValue()) === "remap" && (await p.locator("input.route-rate").inputValue()) === "30", "the edits hold over ten summaries that do not have them");
    await shot(p, "8 route edited");
    await p.getByRole("button", { name: "Copy" }).click();
    r = await routeSent();
    check(step, r?.name === "pad to lights copy" && r.mapping.assignments.length === 4, "Copy sends the route under a new name");
    await p.locator("input.route-name").fill("pads");
    await p.locator("input.route-name").press("Enter");
    await p.waitForTimeout(200);
    const sent = await commands(p);
    check(step, sent.some((c) => c.command === "rename_route" && c.args.from === "pad to lights" && c.args.to === "pads"), "a name changed sends rename_route");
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
    check(step, !!made && made.args.route.from.owner === "Left" && made.args.route.mapping.assignments.length === 0, "a route made, named after its channels");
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
    check(step, sent.at(-1)?.command === "watch_channel" && sent.at(-1).args.id === null, "and closing the editor stops the watch it started");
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
