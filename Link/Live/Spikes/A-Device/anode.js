// Candidate A (plan §5.3): the Node side of the device. A TCP server on 127.0.0.1:9881, JSON
// lines both ways; each request goes to the js object, which answers. Node 16.6.0 as Max brings
// it; no package but max-api.
const maxApi = require("max-api");
const net = require("net");
const { performance } = require("perf_hooks");

const now = () => performance.now() / 1000;
let client = null;

const server = net.createServer((socket) => {
    socket.setNoDelay(true);
    if (client) client.destroy();
    client = socket;
    maxApi.outlet("req", "node", JSON.stringify({ id: 0, op: "forget" }));
    let buf = "";
    socket.on("data", (d) => {
        buf += d.toString();
        let i;
        while ((i = buf.indexOf("\n")) >= 0) {
            const line = buf.slice(0, i);
            buf = buf.slice(i + 1);
            if (line.length) maxApi.outlet("req", "node", line);
        }
    });
    socket.on("close", () => {
        if (client === socket) {
            client = null;
            maxApi.outlet("req", "node", JSON.stringify({ id: 0, op: "forget" }));
        }
    });
    socket.on("error", () => {});
});
server.listen(9881, "127.0.0.1");

function write(obj) {
    if (client) client.write(JSON.stringify(obj) + "\n");
}

maxApi.addHandler("rep", (text) => {
    const r = JSON.parse(text);
    if (r.id === 0) return;
    r.start = now();
    write(r);
});
maxApi.addHandler("ev", (text) => {
    const e = JSON.parse(text);
    e.t = now();
    write(e);
});
