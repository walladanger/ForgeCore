const rows = document.querySelector("#runtime-rows");
const refreshButton = document.querySelector("#refresh-button");
const dialog = document.querySelector("#runtime-dialog");
const form = document.querySelector("#runtime-form");
const formMessage = document.querySelector("#form-message");
const cancelButton = document.querySelector("#cancel-button");
let runtimes = [];
let editingRuntime = null;

const API_KEY_STORAGE = "forgecore.apiKey";

function apiKeyHeaders() {
  const key = window.localStorage.getItem(API_KEY_STORAGE);
  return key ? { "X-ForgeCore-Key": key } : {};
}

async function send(url, options) {
  return fetch(url, {
    headers: { "Content-Type": "application/json", ...apiKeyHeaders(), ...(options.headers || {}) },
    ...options
  });
}

async function request(url, options = {}) {
  let response = await send(url, options);
  if (response.status === 401) {
    const key = window.prompt("ForgeCore API key");
    if (key) {
      window.localStorage.setItem(API_KEY_STORAGE, key);
      response = await send(url, options);
    }
  }
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    const error = body.error && typeof body.error === "object" ? body.error.message : body.error;
    throw new Error(error || body.message || `Request failed (${response.status})`);
  }
  return response.status === 204 ? null : response.json();
}

function actionButton(label, className, action, disabled = false) {
  const button = document.createElement("button");
  button.type = "button";
  button.className = `button ${className}`;
  button.textContent = label;
  button.disabled = disabled;
  button.addEventListener("click", action);
  return button;
}

function renderRuntime(status) {
  const runtime = status.runtime;
  const row = document.createElement("tr");

  const nameCell = document.createElement("td");
  nameCell.className = "runtime-name";
  const name = document.createElement("strong");
  name.textContent = runtime.displayName;
  if (status.isActive) {
    const active = document.createElement("span");
    active.className = "active-flag";
    active.textContent = "ACTIVE";
    name.append(active);
  }
  const type = document.createElement("small");
  type.textContent = runtime.type;
  nameCell.append(name, type);

  const endpointCell = document.createElement("td");
  endpointCell.className = "endpoint";
  const endpoint = document.createElement("code");
  endpoint.textContent = runtime.baseUrl;
  const health = document.createElement("small");
  health.textContent = `Health: ${runtime.healthPath}`;
  endpointCell.append(endpoint, health);

  const pathCell = document.createElement("td");
  pathCell.className = "path";
  pathCell.textContent = runtime.executablePath || "External / not configured";

  const stateCell = document.createElement("td");
  const badge = document.createElement("span");
  badge.className = `badge ${status.isReachable ? "ready" : status.isManagedProcessRunning ? "starting" : ""}`;
  badge.textContent = status.status;
  stateCell.append(badge);

  const actionsCell = document.createElement("td");
  const actionWrap = document.createElement("div");
  actionWrap.className = "actions";
  actionWrap.append(
    actionButton("Edit", "button-secondary", () => openEditor(runtime)),
    actionButton("Select", "button-primary", () => selectRuntime(runtime.id), status.isActive || !runtime.enabled),
    actionButton("Start", "button-secondary", () => runAction(runtime.id, "start"), status.isManagedProcessRunning || status.isReachable),
    actionButton("Stop", "button-danger", () => runAction(runtime.id, "stop"), !status.isManagedProcessRunning)
  );
  actionsCell.append(actionWrap);
  row.append(nameCell, endpointCell, pathCell, stateCell, actionsCell);
  return row;
}

async function load() {
  refreshButton.disabled = true;
  try {
    const [health, statuses] = await Promise.all([request("/health"), request("/api/runtimes")]);
    runtimes = statuses;
    rows.replaceChildren(...statuses.map(renderRuntime));
    document.querySelector("#server-status").textContent = health.status === "ready" ? "ForgeCore is ready" : "ForgeCore is running";
    document.querySelector("#server-dot").className = `status-dot ${health.status}`;
    document.querySelector("#active-runtime").textContent = statuses.find(item => item.isActive)?.runtime.displayName || health.activeRuntimeId;
    document.querySelector("#backend-state").textContent = health.backendReachable ? "Ready" : "Backend offline";
  } catch (error) {
    const openedFromDisk = window.location.protocol === "file:";
    const message = openedFromDisk
      ? "This file is the ForgeCore web console. Start ForgeCore, then open http://127.0.0.1:5271."
      : `ForgeCore Server is not responding: ${error.message}`;
    rows.replaceChildren();
    const row = document.createElement("tr");
    const cell = document.createElement("td");
    cell.colSpan = 5;
    cell.className = "loading";
    cell.textContent = message;
    row.append(cell);
    rows.append(row);
    document.querySelector("#server-status").textContent = openedFromDisk ? "Start ForgeCore first" : "Server unavailable";
    document.querySelector("#backend-state").textContent = "Unknown";
  } finally {
    refreshButton.disabled = false;
  }
}

function openEditor(runtime) {
  editingRuntime = structuredClone(runtime);
  document.querySelector("#dialog-title").textContent = runtime.displayName;
  for (const [key, value] of Object.entries(runtime)) {
    const field = form.elements.namedItem(key);
    if (!field) continue;
    if (field.type === "checkbox") field.checked = value;
    else field.value = value ?? "";
  }
  formMessage.textContent = "";
  dialog.showModal();
}

async function selectRuntime(runtimeId) {
  await runAction(runtimeId, "select");
}

async function runAction(runtimeId, action) {
  try {
    await request(`/api/runtimes/${encodeURIComponent(runtimeId)}/${action}`, { method: "POST" });
  } catch (error) {
    window.alert(error.message);
  }
  await load();
}

form.addEventListener("submit", async event => {
  event.preventDefault();
  if (!editingRuntime) return;
  const data = new FormData(form);
  const updated = {
    ...editingRuntime,
    displayName: data.get("displayName"),
    type: data.get("type"),
    baseUrl: data.get("baseUrl"),
    executablePath: data.get("executablePath"),
    arguments: data.get("arguments"),
    healthPath: data.get("healthPath"),
    workingDirectory: data.get("workingDirectory"),
    notes: data.get("notes"),
    enabled: data.get("enabled") === "on",
    autoStart: data.get("autoStart") === "on"
  };
  try {
    await request(`/api/runtimes/${encodeURIComponent(editingRuntime.id)}`, {
      method: "PUT",
      body: JSON.stringify(updated)
    });
    dialog.close();
    await load();
  } catch (error) {
    formMessage.textContent = error.message;
  }
});

cancelButton.addEventListener("click", () => dialog.close());
refreshButton.addEventListener("click", load);
load();
