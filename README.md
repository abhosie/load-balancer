# TCP Load Balancer (Layer 4)

A simple software TCP load balancer with round-robin distribution, health checks, and draining support.

## Features
- Accepts TCP connections and proxies to multiple backends (round-robin)
- Health checks mark Up on successful connect and Down on failure; Draining/Removed are not auto-promoted
- Draining: no new connections; when last connection closes it becomes Removed; Removed is sticky
- Optional Admin API: list backends; remove/add; header auth (X-Api-Key) and base path
- JSON config file; changes require restart to take effect

Assumptions/limits:

- TCP only (no UDP)
- No TLS/SSL termination

## Project structure
- `src/LoadBalancer.Core` – core library (backend pool, proxy, health checker, listener)
- `src/LoadBalancer.App` – console host application with optional Admin service
- `tests/LoadBalancer.Tests` – unit/integration tests
- `config.sample.json` – example config file

## Build and test

Run tests locally:

```bash
cd /c/Users/alasdairh/repos/load-balancer
dotnet test
```

## Configuration

Create a `config.json` using one of the examples below.

Minimal (no Admin API):

```json
{
  "ListenAddress": "127.0.0.1",
  "ListenPort": 8080,
  "HealthCheckSeconds": 3,
  "Backends": ["127.0.0.1:9001", "127.0.0.1:9002"]
}
```

With Admin API enabled:

```json
{
  "ListenAddress": "127.0.0.1",
  "ListenPort": 8080,
  "Backends": [
    "127.0.0.1:9001",
    "127.0.0.1:9002"
  ],
  "HealthCheckSeconds": 2,
  "AdminEnabled": true,
  "AdminListenAddress": "127.0.0.1",
  "AdminPort": 8081,
  "AdminApiKey": "secret",
  "AdminBasePath": "/admin"
}
```

## Run the load balancer

1) Start a couple of dummy backends for testing (in separate terminals):

```bash
# Terminal 1
nc -l 9001
# Terminal 2
nc -l 9002
```

2) Start the load balancer (choose one):

- Local:

  ```bash
  cd /c/Users/alasdairh/repos/load-balancer
  dotnet run --project src/LoadBalancer.App -- "$(pwd)/config.json"
  ```

- Docker:

  ```bash
  docker build -t lb:dev .
  docker run --rm \
    -p 8080:8080 -p 8081:8081 \
    -v "$(pwd)/config.json:/app/config.json:ro" \
    --name lb \
    lb:dev /app/config.json
  ```

Docker networking notes:
- Inside a container, binding to 127.0.0.1 makes ports unreachable from the host. Use 0.0.0.0 for ListenAddress and AdminListenAddress.
- If your backends run on the host (e.g., nc/socat on 9001/9002), 127.0.0.1 inside the container won’t reach them. Use host.docker.internal and add the host mapping on Linux.

Example Docker config (save as docker.config.json):

```json
{
  "ListenAddress": "0.0.0.0",
  "ListenPort": 8080,
  "Backends": [
    "host.docker.internal:9001",
    "host.docker.internal:9002"
  ],
  "HealthCheckSeconds": 2,
  "AdminEnabled": true,
  "AdminListenAddress": "0.0.0.0",
  "AdminPort": 8081,
  "AdminApiKey": "secret",
  "AdminBasePath": "/admin"
}
```

Run with host mapping on Linux:

```bash
docker run --rm \
  --add-host=host.docker.internal:host-gateway \
  -p 8080:8080 -p 8081:8081 \
  -v "$(pwd)/docker.config.json:/app/config.json:ro" \
  --name lb \
  lb:dev /app/config.json
```

Connect as a client:

```bash
nc 127.0.0.1 8080
```

## End-to-end demo with Admin API (remove/add and observe state)

Use the "With Admin API enabled" config from the Configuration section. Start the load balancer using either Local or Docker from the previous section. The Admin API lets you list backends, remove (drain) a backend from rotation at runtime, and add (re-add/undrain) it back.

1) Start two echo backends (socat echoes bytes both ways). If needed: `sudo apt-get update && sudo apt-get install -y socat`.

```bash
# Terminal A
socat -v tcp-l:9001,reuseaddr,fork exec:'/bin/cat'

# Terminal B
socat -v tcp-l:9002,reuseaddr,fork exec:'/bin/cat'
```

2) Inspect backends via Admin API (requires header X-Api-Key: secret):

```bash
curl -s -H 'X-Api-Key: secret' http://127.0.0.1:8081/admin/backends | jq
```

3) Send traffic through the balancer and observe ActiveConnections:

```bash
# Terminal C
nc 127.0.0.1 8080
# type something and press Enter; it will be echoed back

# In another terminal, check backend states and connection counts
curl -s -H 'X-Api-Key: secret' http://127.0.0.1:8081/admin/backends | jq
```

Open multiple `nc` sessions concurrently to see round-robin distribution and active connection counts across backends.

4) Remove a backend (no new connections will be sent to it; after last connection is closed it becomes Removed):

```bash
curl -X POST -H 'X-Api-Key: secret' \
  http://127.0.0.1:8081/admin/backends/127.0.0.1:9001/remove

# Verify state
curl -s -H 'X-Api-Key: secret' http://127.0.0.1:8081/admin/backends | jq
```

Existing connections continue until they close; new connections go to the other backend.

5) Add (re-add/undrain) the backend (health checks will mark it Up once reachable). If a backend was removed after draining, adding will bring it back:

```bash
curl -X POST -H 'X-Api-Key: secret' \
  http://127.0.0.1:8081/admin/backends/127.0.0.1:9001/add
```

 

## Future improvements
- Add least-connections policy
- Config reload (SIGHUP/FS watcher)
- Optional TLS termination
- Optional HTTPS for Admin API
- Optional role-based header check (X-Role)

## Config reference

Top-level JSON fields accepted by the app:

- ListenAddress: string IP address to accept client connections (e.g., "127.0.0.1").
- ListenPort: number port to accept client connections (e.g., 8080).
- Backends: array of "host:port" strings.
- HealthCheckSeconds: polling interval for health checks.

Admin API (optional):

- AdminEnabled: bool to enable admin HTTP server.
- AdminListenAddress: IP address for admin server (default 127.0.0.1).
- AdminPort: port for admin server (default 8081).
- AdminApiKey: optional API key; if set, require header X-Api-Key.
- AdminBasePath: base path under which routes are exposed (e.g., "/admin").
