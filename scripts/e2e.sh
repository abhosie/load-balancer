#!/usr/bin/env bash
set -euo pipefail

# Wait for admin to be ready
until curl -fsS -H 'X-Api-Key: secret' http://127.0.0.1:18081/backends >/dev/null; do
  echo "Waiting for admin API..."
  sleep 1
done

echo "Admin API is up"

# Basic round-trip through the proxy
MSG="hello"
RESP=$(printf "%s" "$MSG" | nc -w 2 127.0.0.1 18080)
if [[ "$RESP" != "$MSG" ]]; then
  echo "Proxy round-trip failed: expected '$MSG' got '$RESP'" >&2
  exit 1
fi

echo "Proxy echo OK"

trap 'kill ${C1:-} ${C2:-} >/dev/null 2>&1 || true' EXIT

# Round-robin distribution check
# Hold two connections open without sending data using netcat detached from stdin
set +e
trap 'kill ${C1:-} ${C2:-} >/dev/null 2>&1 || true' EXIT

# Round-robin distribution check using bash TCP sockets (keeps FDs open)
( exec 3<>/dev/tcp/127.0.0.1/18080; sleep 60 ) & C1=$!
sleep 0.4

# After first connection, expect total active == 1 (order-agnostic)
TRIES=20
OK=0
for i in $(seq 1 $TRIES); do
  J=$(curl -fsS -H 'X-Api-Key: secret' http://127.0.0.1:18081/backends)
  A0=$(echo "$J" | jq '.[0].activeConnections')
  A1=$(echo "$J" | jq '.[1].activeConnections')
  SUM=$((A0 + A1))
  if [[ "$SUM" == "1" ]]; then OK=1; break; fi
  sleep 0.1
done
if [[ "$OK" != "1" ]]; then
  echo "Round-robin check1 failed: active=$A0,$A1" >&2
  kill $C1 || true
  exit 1
fi

set +e
( exec 4<>/dev/tcp/127.0.0.1/18080; sleep 60 ) & C2=$!
sleep 0.4

# After second connection, expect both to be 1
TRIES=20
OK=0
for i in $(seq 1 $TRIES); do
  J=$(curl -fsS -H 'X-Api-Key: secret' http://127.0.0.1:18081/backends)
  A0=$(echo "$J" | jq '.[0].activeConnections')
  A1=$(echo "$J" | jq '.[1].activeConnections')
  if [[ "$A0" == "1" && "$A1" == "1" ]]; then OK=1; break; fi
  sleep 0.1
done
if [[ "$OK" != "1" ]]; then
  echo "Round-robin check2 failed: active=$A0,$A1" >&2
  kill $C1 $C2 || true
  exit 1
fi

kill $C1 $C2 || true

echo "Round-robin distribution OK"

# Remove then add back a backend (smoke)
ADDR=$(echo "$J" | jq -r '.[0].address')
curl -fsS -H 'X-Api-Key: secret' -X POST http://127.0.0.1:18081/backends/${ADDR}/remove >/dev/null
sleep 0.5
curl -fsS -H 'X-Api-Key: secret' -X POST http://127.0.0.1:18081/backends/${ADDR}/add >/dev/null

echo "Admin remove/add OK"

exit 0
