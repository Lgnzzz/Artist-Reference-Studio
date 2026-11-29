"use strict";
const { spawn } = require("node:child_process");
const { once } = require("node:events");
const { mkdir, mkdtemp, readFile, rm, writeFile } = require("node:fs/promises");
const { readFileSync } = require("node:fs");
const { createInterface } = require("node:readline");
const { runInNewContext } = require("node:vm");
const os = require("node:os");
const assert = require("node:assert/strict");
const path = require("node:path");
const net = require("node:net");
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));

class Panel {
  nodes = new Map();
  listeners = new Map();
  style = {};
  value = "";
  html = "";
  set innerHTML(content) { this.html = content; this.nodes.clear(); }
  appendChild(child) { this.html += child.html; }
  querySelector(id) {
    if (!this.nodes.has(id)) this.nodes.set(id, new Panel());
    return this.nodes.get(id);
  }
  addEventListener(event, listener) { this.listeners.set(event, listener); }
  click() { return this.listeners.get("click")(); }
}

function mount(filePath, settings = new Map(), showPanel = true, options = {}) {
  const registered = {};
  const foreground = [];
  const root = new Panel();
  let modalCollisions = 1;
  let tokenFailures = options.tokenFailures || 0;
  const file = { read: () => readFile(filePath, "utf-8") };
  const fileSystem = {
    getFileForOpening: async () => file,
    createPersistentToken: async entry => {
      assert.equal(entry, file);
      return "persistent-token";
    },
    getEntryForPersistentToken: async token => {
      assert.equal(token, "persistent-token");
      if (tokenFailures-- > 0) throw new Error("Temporary token lookup failure");
      return file;
    },
    getDataFolder: async () => {
      if (!options.dataFolder) throw new Error("No mocked plugin data folder");
      await mkdir(options.dataFolder, { recursive: true });
      return {
        getEntry: async name => ({ read: () => readFile(path.join(options.dataFolder, name), "utf-8") }),
        createFile: async name => ({ write: value => writeFile(path.join(options.dataFolder, name), value) })
      };
    }
  };
  const app = {
    SolidColor: class { constructor() { this.lab = {}; } },
    set foregroundColor(color) { foreground.push(color.lab); }
  };
  const core = {
    async executeAsModal(action) {
      if (modalCollisions-- > 0) throw Object.assign(new Error("busy"), { number: 9 });
      await action({ isCancelled: false });
    }
  };

  // Like Photoshop: a numeric address with a port fails the manifest check, localhost passes.
  const uxpFetch = (url, init) => {
    const target = new URL(url);
    if (/^\d+\.\d+\.\d+\.\d+$/.test(target.hostname) && target.port)
      return Promise.reject(new TypeError("Permission denied to the url " + url + ". Manifest entry not found."));
    return fetch(url, init);
  };
  runInNewContext(readFileSync(path.join(__dirname, "../Plugin/panel.js"), "utf-8"), {
    fetch: uxpFetch, AbortController, setTimeout, clearTimeout, console,
    document: { createElement: () => new Panel() },
    localStorage: options.noLocalStorage ? undefined : {
      getItem: key => settings.get(key), setItem: (key, value) => settings.set(key, value)
    },
    require: name => name === "photoshop" ? { app, core } : {
      storage: { localFileSystem: fileSystem },
      entrypoints: { setup: definition => { Object.assign(registered, definition); } }
    }
  });
  registered.plugin.create();
  function open() {
    registered.panels.referenceSync.create(root);
    registered.panels.referenceSync.show(root);
  }
  if (showPanel) open();
  return {
    foreground, root, settings, open,
    connectFromMenu: registered.commands.connectColorFile,
    status: () => root.querySelector("#state").textContent,
    close: () => registered.plugin.destroy()
  };
}

async function until(check, label) {
  const expires = Date.now() + 3500;
  while (!check() && Date.now() < expires) await delay(20);
  assert.ok(check(), label);
}

function checkRed(lab) {
  assert.ok(Math.abs(lab.l - 54.29) < .03);
  assert.ok(Math.abs(lab.a - 80.81) < .03);
  assert.ok(Math.abs(lab.b - 69.89) < .03);
}

async function launch(mode, colorFile) {
  const bridge = spawn(process.argv[2] || "dotnet", [process.argv[3], mode, colorFile], { stdio: "pipe" });
  bridge.stderr.pipe(process.stderr);
  const lines = createInterface({ input: bridge.stdout });
  const ready = await Promise.race([
    once(lines, "line").then(([line]) => line),
    once(bridge, "exit").then(() => { throw new Error("Desktop bridge exited before startup"); })
  ]);
  assert.equal(ready, "READY");
  return bridge;
}

async function testNetwork(colorFile) {
  const bridge = await launch("--bridge", colorFile);
  const panel = mount(colorFile);
  const root = panel.root;
  try {
    await root.querySelector("#connect").click();
    assert.match(panel.status(), /32-character/);
    root.querySelector("#pair").value = "b".repeat(32);
    await root.querySelector("#connect").click();
    await until(() => panel.status().includes("Code rejected"), "bad code is visible");
    root.querySelector("#pair").value = "a".repeat(32);
    await root.querySelector("#connect").click();
    await until(() => panel.status().includes("Connected with code"), "click pairs with the desktop bridge");
    bridge.stdin.write("red\n");
    await until(() => panel.foreground.length === 1, "color applied after the simulated modal collision");
    checkRed(panel.foreground[0]);
    assert.match(panel.status(), /Foreground color updated/);
    assert.equal(root.querySelector("#hex").textContent, "#FF0000");
    await root.querySelector("#disconnect").click();
    bridge.stdin.write("blue\n");
    await delay(200);
    assert.equal(panel.foreground.length, 1);
    console.log("OK: panel click, validation, loopback rejection, foreground update and disconnect.");
  } finally {
    panel.close();
    bridge.stdin.end("quit\n");
    await once(bridge, "exit");
  }
}

// Ports 38231 and 42231 are held by something else that drops connections, as a reserved or busy port would.
async function testPortFallback(colorFile) {
  const blockers = [];
  for (const port of [38231, 42231]) {
    const server = net.createServer(socket => socket.destroy());
    await new Promise((resolve, reject) => { server.once("error", reject); server.listen(port, "127.0.0.1", resolve); });
    blockers.push(server);
  }
  let bridge;
  const panel = mount(colorFile);
  try {
    bridge = await launch("--bridge", colorFile);
    panel.root.querySelector("#pair").value = "a".repeat(32);
    await panel.root.querySelector("#connect").click();
    await until(() => panel.status().includes("Connected with code"), "plugin finds the app on the third port");
    bridge.stdin.write("red\n");
    await until(() => panel.foreground.length === 1, "color applied through the fallback port");
    checkRed(panel.foreground[0]);
    console.log("OK: app and plugin agree on the first free port when 38231 and 42231 are unavailable.");
  } finally {
    panel.close();
    if (bridge) { bridge.stdin.end("quit\n"); await once(bridge, "exit"); }
    for (const server of blockers) await new Promise(resolve => server.close(resolve));
  }
}

async function testUnreachable(colorFile) {
  const panel = mount(colorFile);
  try {
    panel.root.querySelector("#pair").value = "a".repeat(32);
    await panel.root.querySelector("#connect").click();
    await until(() => panel.status().includes("Can’t reach the app"), "missing app is reported after one round of ports");
    assert.match(panel.status(), /38231, 42231, 49231/);
    console.log("OK: an unreachable app is reported with the ports tried.");
  } finally { panel.close(); }
}

async function testFile(colorFile) {
  const bridge = await launch("--file-only", colorFile);
  const panel = mount(colorFile);
  let restored;
  let fromMenu;
  try {
    assert.ok(panel.root.html.indexOf('id="connect-file"') < panel.root.html.indexOf('id="state"'));
    await panel.root.querySelector("#connect-file").click();
    assert.match(panel.status(), /Connected via file/);
    bridge.stdin.write("red\n");
    await until(() => panel.foreground.length === 1, "file-only foreground update");
    checkRed(panel.foreground[0]);
    panel.close();
    restored = mount(colorFile, panel.settings);
    await until(() => restored.status().includes("Connected via file"), "persistent file pairing reloads");
    assert.equal(restored.foreground.length, 0, "previous sample is skipped on reload");
    bridge.stdin.write("blue\n");
    await until(() => restored.foreground.length === 1, "file foreground after plugin reload");
    assert.equal(restored.root.querySelector("#hex").textContent, "#0000FF");
    restored.close();
    fromMenu = mount(colorFile, new Map(), false);
    await fromMenu.connectFromMenu();
    bridge.stdin.write("red\n");
    await until(() => fromMenu.foreground.length === 1, "plugin menu links the file with the panel closed");
    fromMenu.open();
    assert.equal(fromMenu.root.querySelector("#hex").textContent, "#FF0000");
    bridge.stdin.end("quit\n");
    await once(bridge, "exit");
    await until(() => fromMenu.status().includes("Waiting for"), "plugin notices the desktop app closed");
    console.log("OK: file button first, Photoshop menu without panel, foreground updates and persistent pairing without HTTP.");
  } finally {
    if (fromMenu) fromMenu.close();
    else if (restored) restored.close();
    else panel.close();
    if (bridge.exitCode === null) {
      bridge.stdin.end("quit\n");
      await once(bridge, "exit");
    }
  }
}

async function testColdRestart(colorFile, dataFolder) {
  let bridge = await launch("--file-only", colorFile);
  const options = { dataFolder, noLocalStorage: true };
  const first = mount(colorFile, new Map(), true, options);
  let restored;
  try {
    await first.root.querySelector("#connect-file").click();
    assert.match(first.status(), /Connected via file/);
    first.close();
    bridge.stdin.end("quit\n");
    await once(bridge, "exit");
    restored = mount(colorFile, new Map(), false, { ...options, tokenFailures: 2 });
    bridge = await launch("--file-only", colorFile);
    // The panel is never opened during startup or before the first sample.
    await delay(1100);
    bridge.stdin.write("blue\n");
    await until(() => restored.foreground.length === 1, "cold restart with Photoshop starting first");
    restored.open();
    assert.equal(restored.root.querySelector("#hex").textContent, "#0000FF");
    console.log("OK: pairing survives both restarts without localStorage; startup recovers two temporary token failures with panel closed.");
  } finally {
    if (restored) restored.close();
    else first.close();
    if (bridge.exitCode === null) {
      bridge.stdin.end("quit\n");
      await once(bridge, "exit");
    }
  }
}

function testManifest() {
  const manifest = JSON.parse(readFileSync(path.join(__dirname, "../Plugin/manifest.json"), "utf-8"));
  const domains = manifest.requiredPermissions.network.domains;
  const allowed = [38231, 42231, 49231].flatMap(port => ["localhost", "127.0.0.1"].map(host => "http://" + host + ":" + port));
  assert.deepEqual([...domains].sort(), [...allowed].sort(), "the panel may reach only the app's three loopback ports");
  assert.equal(manifest.requiredPermissions.localFileSystem, "request", "file access stays limited to files the user picks");
  console.log("OK: manifest permissions are limited to the app's ports and user-picked files.");
}

async function main() {
  testManifest();
  const folder = await mkdtemp(path.join(os.tmpdir(), "ars-uxp-"));
  try {
    const file = path.join(folder, "Color.json");
    await testNetwork(file);
    await testPortFallback(file);
    await testUnreachable(file);
    await testFile(file);
    await testColdRestart(file, path.join(folder, "plugin-data"));
  } finally { await rm(folder, { recursive: true, force: true }); }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
