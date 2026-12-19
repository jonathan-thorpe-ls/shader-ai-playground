// Preact through htm's tagged templates (plan D26): components without a JSX step in the build.

import { h } from "preact";
import htm from "htm";

export const html = htm.bind(h);
