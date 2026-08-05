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

The server binds to localhost by default. Authentication and remote-network hardening are still required before exposing it beyond the local machine.
