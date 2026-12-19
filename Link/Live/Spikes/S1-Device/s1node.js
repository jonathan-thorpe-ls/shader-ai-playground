// Spike S1: the Node script of a generated device, started by node.script @autostart 1. It says
// that it started, over UDP as an OSC message, with no package but what Node and Max bring.
const maxApi = require("max-api");
const dgram = require("dgram");

const socket = dgram.createSocket("udp4");

function pad(b) {
    const n = 4 - (b.length % 4);
    return Buffer.concat([b, Buffer.alloc(n)]);
}

function osc(address, text) {
    return Buffer.concat([pad(Buffer.from(address)), pad(Buffer.from(",s")), pad(Buffer.from(text))]);
}

function say(text) {
    socket.send(osc("/s1/node", text), 9990, "127.0.0.1");
}

say("started again " + process.version + " pid " + process.pid);
maxApi.post("S1 node: started");
maxApi.addHandler("say", (text) => say(String(text)));
