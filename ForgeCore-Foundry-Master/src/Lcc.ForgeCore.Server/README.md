# ForgeCore Server

ForgeCore Server is the stable local control-plane endpoint for ForgeCore Foundry. It runs independently of any inference provider and forwards OpenAI-compatible requests to the selected local backend.

## Run from source

```powershell
dotnet run --project src/Lcc.ForgeCore.Server/Lcc.ForgeCore.Server.csproj
```

Open `http://127.0.0.1:5271` for the provider table. Point OpenAI-compatible clients to `http://127.0.0.1:5271/v1`.

## Configure inference

The default provider is llama.cpp. ForgeCore does not redistribute provider binaries or model weights. In the provider table:

1. Set `Executable path` to `llama-server.exe` or another headless server.
2. Set arguments including the model path and provider port.
3. Save, start, and select the runtime.
4. Verify the status changes to `Ready`.

The configuration is stored in `forgecore.json`. `FORGECORE_CONFIG` can point to another configuration file and `FORGECORE_URLS` can override the listen URL.

## API surface

- `GET /health`
- `GET /api/runtimes`
- `PUT /api/runtimes/{id}`
- `POST /api/runtimes/{id}/select`
- `POST /api/runtimes/{id}/start`
- `POST /api/runtimes/{id}/stop`
- `GET /v1/models`
- `POST /v1/chat/completions`
- `POST /v1/completions`
- `POST /v1/embeddings`

## Security

The control-plane API can launch local processes, so it is protected as follows.

- The server binds to loopback by default. A loopback listener only answers requests whose `Host` header is a loopback name, which blocks DNS-rebinding attacks from a browser.
- Binding to a non-loopback address (for example `FORGECORE_URLS=http://0.0.0.0:5271`) requires `FORGECORE_API_KEY`; the server refuses to start otherwise.
- When `FORGECORE_API_KEY` is set, `/api/*` and `/v1/*` require `X-ForgeCore-Key: <key>` or `Authorization: Bearer <key>`. `/health` and the console stay open. The web console prompts for the key and stores it in `localStorage`.
- State-changing `/api/*` requests carrying a cross-origin `Origin` header are rejected.
- A ForgeCore bearer key is never forwarded to the inference backend; any other `Authorization` header still is.
- Request bodies are capped at 32 MB, overridable with `FORGECORE_MAX_REQUEST_BYTES`.

Runtime definitions are validated on write: the id must match the route and `[A-Za-z0-9._-]{1,64}`, the base URL must be `http`/`https` without embedded credentials, and the health path must stay relative to the base URL.
