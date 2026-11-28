"use strict";

const { app, core } = require("photoshop");
const { entrypoints, storage } = require("uxp");
const fs = storage.localFileSystem;
// Same order as SyncBridge.Ports in the desktop app. The first two avoid the Windows dynamic port range,
// where Hyper-V, WSL or Docker can reserve 49231.
const ports = [38231, 42231, 49231];
// Photoshop's manifest check rejects numeric addresses with a port ("Manifest entry not found") but accepts
// localhost, so localhost comes first. 127.0.0.1 stays as a fallback for hosts that do accept it.
const endpoints = ports.flatMap(port => ["localhost", "127.0.0.1"].map(host => "http://" + host + ":" + port + "/v1/color"));
const codeKey = "ars-pairing-key";
const fileKey = "ars-local-color-file";
const pairingKey = "ars-pairing";
const pairingFileName = "pairing.json";
let code = "";
let fileToken = "";
let pairingRevision = 0;
let initialization = null;
let settingsWrite = Promise.resolve();
let lastApplied = null;
let generation = 0;
let pending = null;
let applying = false;
let panel = null;
let activeRequest = null;
let linkOpen = false;
let statusText = "Choose how to connect.";

function readSetting(key) {
  try { return localStorage.getItem(key) || ""; }
  catch (_) { return ""; }
}
function readPairing(text) {
  try {
    const value = JSON.parse(text);
    if (typeof value?.code === "string" && typeof value?.fileToken === "string" &&
        Number.isSafeInteger(value.revision)) return value;
  } catch (_) { /* A missing or incomplete file has no pairing. */ }
  return null;
}

function savePairing() {
  pairingRevision = Math.max(Date.now(), pairingRevision + 1);
  const snapshot = JSON.stringify({ code, fileToken, revision: pairingRevision });
  let savedLocally = false;
  try {
    localStorage.setItem(pairingKey, snapshot);
    savedLocally = true;
  } catch (_) { /* The plugin data folder also stores the pairing. */ }
  const write = settingsWrite.then(async () => {
    try {
      const folder = await fs.getDataFolder();
      const file = await folder.createFile(pairingFileName, { overwrite: true });
      await file.write(snapshot);
      return true;
    } catch (_) {
      return savedLocally;
    }
  });
  settingsWrite = write;
  return write;
}

function initialize() {
  if (!initialization) initialization = restorePairing(generation);
  return initialization;
}

async function restorePairing(version) {
  let saved = readPairing(readSetting(pairingKey));
  try {
    const folder = await fs.getDataFolder();
    const file = await folder.getEntry(pairingFileName);
    const value = readPairing(await file.read());
    if (value && (!saved || value.revision >= saved.revision)) saved = value;
  } catch (_) { /* Pairings from older versions are available in localStorage. */ }
  if (version !== generation) return;
  const savedCode = saved ? saved.code : readSetting(codeKey);
  code = /^[a-f0-9]{32}$/.test(savedCode) ? savedCode : "";
  fileToken = saved ? saved.fileToken : readSetting(fileKey);
  pairingRevision = saved?.revision ?? 0;
  if (panel && !linkOpen) panel.querySelector("#pair").value = code;
  if (!saved && (code || fileToken)) void savePairing();
  start();
}
function announce(text) {
  statusText = text;
  if (panel) panel.querySelector("#state").textContent = text;
}
function showLast() {
  if (!panel) return;
  panel.querySelector("#swatch").style.backgroundColor = lastApplied || "transparent";
  panel.querySelector("#hex").textContent = lastApplied || "—";
}

function bind(root) {
  if (!root || root === panel) return;
  const content = document.createElement("div");
  content.className = "panel";
  content.innerHTML =
    '<div class="panel-content">' +
    '<sp-button id="connect-file" class="file-link" variant="cta">Connect via File</sp-button>' +
    '<div class="feedback"><div id="swatch" class="color"></div><sp-body id="hex" size="S">—</sp-body></div>' +
    '<sp-body id="state" size="S" class="state"></sp-body>' +
    '<sp-textfield class="pairing" id="pair" placeholder="Pairing code">' +
    '<sp-label slot="label">Pairing Code</sp-label></sp-textfield>' +
    '<div class="controls"><sp-button id="connect" variant="secondary">Connect with Code</sp-button>' +
    '<sp-button id="disconnect" variant="secondary" quiet>Disconnect</sp-button></div></div>';
  root.innerHTML = "";
  root.appendChild(content);
  panel = root;
  const field = root.querySelector("#pair");
  field.value = code;
  async function connect() {
    const value = String(field.value || "").trim().toLowerCase();
    if (!/^[a-f0-9]{32}$/.test(value)) {
      announce("Paste the 32-character code from the desktop app.");
      return;
    }
    await initialize();
    stop();
    code = value;
    fileToken = "";
    start();
    const version = generation;
    if (!await savePairing() && version === generation)
      announce("Connected for this session only. The pairing couldn’t be saved.");
  }

  field.addEventListener("keydown", event => { if (event.key === "Enter") connect(); });
  root.querySelector("#connect").addEventListener("click", connect);
  root.querySelector("#connect-file").addEventListener("click", connectFile);
  root.querySelector("#disconnect").addEventListener("click", async () => {
    await initialize();
    stop();
    code = fileToken = "";
    field.value = "";
    announce("Disconnected.");
    const version = generation;
    if (!await savePairing() && version === generation)
      announce("Disconnected for this session only. The change couldn’t be saved.");
  });
  announce(statusText);
  showLast();
}

async function connectFile() {
  if (linkOpen) return;
  linkOpen = true;
  await initialize();
  const previous = statusText;
  announce("Select the Color.json file created by the desktop app.");
  try {
    const file = await fs.getFileForOpening({ types: ["json"] });
    if (!file) { announce(previous); return; }
    const value = await readFileFrame(file);
    let persistent = "";
    try { persistent = await fs.createPersistentToken(file); }
    catch (_) { /* File access remains valid for this session. */ }
    stop();
    fileToken = persistent;
    code = "";
    if (panel) panel.querySelector("#pair").value = "";
    const version = ++generation;
    const saved = await savePairing();
    if (version === generation) void listenFile(version, file, value, saved ? persistent : "");
  } catch (error) {
    announce("Couldn’t read the connection file. Open the Color.json created by the desktop app.");
    console.warn("[Artist Reference Studio] File link unavailable:", error.message);
  } finally { linkOpen = false; }
}

function stop() {
  ++generation;
  pending = null;
  if (activeRequest) activeRequest.abort();
  activeRequest = null;
}
function start() {
  const version = ++generation;
  if (fileToken) {
    announce("Opening the file connection…");
    void restoreFile(version, fileToken);
  } else if (code) {
    announce("Checking the local connection…");
    void listenNetwork(version, code);
  }
}
function delay(ms) { return new Promise(resolve => setTimeout(resolve, ms)); }

async function request(url) {
  const controller = typeof AbortController === "function" ? new AbortController() : null;
  if (controller) activeRequest = controller;
  const timeout = setTimeout(() => { if (controller) controller.abort(); }, 14000);
  try {
    const options = controller ? { signal: controller.signal } : {};
    const response = await fetch(url, options);
    return { status: Number(response.status), value: Number(response.status) === 200 ? await response.json() : null };
  } finally {
    clearTimeout(timeout);
    if (activeRequest === controller) activeRequest = null;
  }
}

function validFrame(value) {
  return value && typeof value.session === "string" && /^[a-f0-9]{16}$/.test(value.session) &&
    Number.isSafeInteger(value.seq) && value.seq >= 0;
}
function validLab(value) {
  return typeof value.hex === "string" && /^#[0-9a-f]{6}$/i.test(value.hex) &&
    Number.isFinite(value.l) && value.l >= 0 && value.l <= 100 &&
    Number.isFinite(value.a) && value.a >= -128 && value.a <= 127 &&
    Number.isFinite(value.b) && value.b >= -128 && value.b <= 127;
}
function queueColor(value, version) {
  if (!validLab(value)) return;
  pending = { value, version, expires: Date.now() + 3500 };
  void applyLatest();
}

async function listenNetwork(version, key) {
  let session = "", seq = 0, wait = 350, index = 0, misses = 0;
  while (version === generation) {
    const endpoint = endpoints[index];
    try {
      const reply = await request(endpoint + "?key=" + key + "&session=" + session + "&after=" + seq);
      if (version !== generation) return;
      if (reply.status === 403) {
        announce("Code rejected. Copy it again from the desktop app.");
        return;
      }
      if (reply.status === 200) {
        const value = reply.value;
        if (!validFrame(value)) throw new Error("Invalid pairing reply");
        if (value.session !== session) announce("Connected with code. Ready for a color.");
        else if (value.seq > seq) queueColor(value, version);
        session = value.session;
        seq = value.seq;
      } else if (reply.status !== 204) {
        throw new Error("HTTP status " + reply.status);
      }
      wait = 350;
      misses = 0;
    } catch (error) {
      if (version !== generation) return;
      session = "";
      // Try the next candidate port at once; back off only after a full round without an answer.
      index = (index + 1) % endpoints.length;
      if (++misses < endpoints.length) continue;
      misses = 0;
      const detail = String(error && (error.message || error.name) || "no reply").slice(0, 70);
      if (!linkOpen) announce("Can’t reach the app with the code (ports " + ports.join(", ") + "). " +
        "Turn on local communication in the app, or use Connect via File. Details: " + detail);
      if (wait === 350) console.warn("[Artist Reference Studio] Loopback unavailable:", detail);
      await delay(wait);
      wait = Math.min(4000, wait * 2);
    }
  }
}

async function readFileFrame(file) {
  const value = JSON.parse(await file.read());
  if (!validFrame(value) || typeof value.active !== "boolean") throw new Error("Invalid connection file");
  return value;
}

async function restoreFile(version, savedToken) {
  let wait = 250;
  while (version === generation) {
    try {
      const file = await fs.getEntryForPersistentToken(savedToken);
      if (version === generation) void listenFile(version, file, null, savedToken);
      return;
    } catch (_) {
      if (version !== generation) return;
      if (wait >= 1000 && !linkOpen)
        announce("Waiting for access to Color.json. If this persists, select the file again.");
      await delay(wait);
      wait = Math.min(4000, wait * 2);
    }
  }
}

async function listenFile(version, file, initial, savedToken) {
  let previous = initial;
  let errors = 0;
  const online = savedToken ? "Connected via file. Ready for a color." :
    "Connected for this session only. Photoshop didn’t save access to the file.";
  const offline = "Waiting for Artist Reference Studio…";
  if (initial) announce(initial.active ? online : offline);
  while (version === generation) {
    try {
      const value = await readFileFrame(file);
      if (version !== generation) return;
      if (!previous || value.active !== previous.active || value.session !== previous.session || errors >= 8)
        announce(value.active ? online : offline);
      if (value.active && previous && (value.session === previous.session ? value.seq > previous.seq : value.seq > 0))
        queueColor(value, version);
      previous = value;
      errors = 0;
    } catch (_) {
      if (version !== generation) return;
      if (++errors === 8) {
        announce("Color.json unavailable. Reconnecting…");
        if (savedToken) {
          void restoreFile(version, savedToken);
          return;
        }
      }
    }
    await delay(errors >= 8 ? 800 : 130);
  }
}

async function applyLatest() {
  if (applying) return;
  applying = true;
  try {
    while (pending) {
      const job = pending;
      pending = null;
      if (job.version !== generation || Date.now() > job.expires) continue;
      try {
        await core.executeAsModal(async context => {
          if (context.isCancelled || job.version !== generation || pending || Date.now() > job.expires) return;
          const color = new app.SolidColor();
          const lab = color.lab;
          lab.l = job.value.l;
          lab.a = job.value.a;
          lab.b = job.value.b;
          app.foregroundColor = color;
          lastApplied = job.value.hex;
          showLast();
          announce("Foreground color updated.");
        }, { commandName: "Artist Reference Studio" });
      } catch (error) {
        if (job.version !== generation || pending) continue;
        if (Number(error.number) === 9 && Date.now() < job.expires) {
          pending = job;
          await delay(100);
        } else {
          console.warn("[Artist Reference Studio] Photoshop foreground:", error.message);
          announce("Sample received, but Photoshop didn’t apply the color. Click into a document and try again.");
        }
      }
    }
  } finally { applying = false; }
}

entrypoints.setup({
  plugin: { create() { void initialize(); }, destroy() { stop(); panel = null; } },
  commands: { connectColorFile: connectFile },
  panels: { referenceSync: {
    create(root) { bind(root); },
    show(root) { bind(root); },
    destroy(root) { if (panel === root) panel = null; }
  } }
});
