// Spike S1: the js object of a generated device. SpiderMonkey 1.8.5 (Max 8.5.6): no let, no
// arrow functions. The Live API is used only after live.thisdevice says the device is ready.
autowatch = 1;
outlets = 1;

function bang() {
    var api = new LiveAPI("live_set");
    var tempo = parseFloat(api.get("tempo"));
    post("S1 js: tempo " + tempo + "\n");
    outlet(0, "tempo", tempo);
}

// Says that the file was (re)loaded: autowatch runs the file's code again when it is saved.
// The Live API cannot be used here; outlet can, from a task.
var VERSION = 2;
var boot = new Task(function () { outlet(0, "loaded", VERSION); });
boot.schedule(10);
