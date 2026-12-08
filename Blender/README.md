# Blender tooling

Blender-side tooling for the model importer. The design is in
[Docs/ModelImporter/Overview.md](../Docs/ModelImporter/Overview.md). No
tooling exists yet; this file records how the machine is set up.

## What is installed (2026-12-08)

| Item | Version | Where |
| --- | --- | --- |
| Blender | 5.2.5 LTS (bundled glTF exporter 5.2.42) | `%LOCALAPPDATA%\Programs\Blender\blender-5.2.5-windows-x64` |
| MCP add-on (`mcp`, Blender Lab) | 1.0.3 | Blender user extensions, enabled |
| MCP server (`blender-mcp`) | 1.0.3 | Not installed globally: `uvx` runs it from the official repository's `v1.0.3` tag, as configured in `.mcp.json` at the repository root |

Blender was unpacked from the official zip
(`download.blender.org/release/Blender5.2/`) after checking its SHA-256.
There is no installer entry, so removing it means deleting the folder.

Also set: the user environment variable `BLENDER_PATH`, pointing at
`blender.exe`. The MCP server's background tools (`*_for_cli`) use it to
start a headless Blender.

## Using it

Interactive session, for the tools that act on a running Blender:

1. Start Blender from the Start Menu shortcut **Blender 5.2 LTS (MCP)**. It
   passes `--online-mode`, which the add-on requires before it opens its
   local socket. The add-on starts its bridge automatically on
   `localhost:9876`.
2. Start, or restart, Claude Code in this repository and approve the
   `blender` server from `.mcp.json`.

If the bridge reports that online access must be enabled, the shortcut's
flag did not reach Blender: turn on *Preferences > System > Network > Allow
Online Access* instead.

Headless bridge, no window:

```bash
"$BLENDER_PATH" --background --online-mode --command blender_mcp
```

Add `--port N` to use another port, and set `BLENDER_MCP_PORT=N` for the
server.

## Reinstalling the add-on

```bash
git clone --branch v1.0.3 https://projects.blender.org/lab/blender_mcp.git
"$BLENDER_PATH" --command extension build --source-dir blender_mcp/addon/blender_mcp_addon --output-dir .
"$BLENDER_PATH" --command extension install-file -r user_default --enable mcp-1.0.3.zip
```

## Caution

The MCP server runs model-written Python inside Blender with your user
privileges. The add-on's own guard is described by its authors as a weak
sandbox. Keep logic in reviewed files under this folder and keep MCP calls
short.
