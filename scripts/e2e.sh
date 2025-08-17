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

# Round-robin distribution check
mkfifo /tmp/f1 /tmp/f2
set +e
nc 127.0.0.1 18080 < /tmp/f1 > /dev/null & C1=$!
sleep 0.2
set -e

# After first connection, expect first backend to have 1 active, second 0
J=$(curl -fsS -H 'X-Api-Key: secret' http://127.0.0.1:18081/backends)
A0=$(echo "$J" | jq '.[0].activeConnections')
A1=$(echo "$J" | jq '.[1].activeConnections')
if [[ "$A0" != "1" || "$A1" != "0" ]]; then
  echo "Round-robin check1 failed: active=$A0,$A1" >&2
  kill $C1 || true
  exit 1
fi

set +e
nc 127.0.0.1 18080 < /tmp/f2 > /dev/null & C2=$!
sleep 0.2
set -e

# After second connection, expect both to be 1
J=$(curl -fsS -H 'X-Api-Key: secret' http://127.0.0.1:18081/backends)
A0=$(echo "$J" | jq '.[0].activeConnections')
A1=$(echo "$J" | jq '.[1].activeConnections')
if [[ "$A0" != "1" || "$A1" != "1" ]]; then
  echo "Round-robin check2 failed: active=$A0,$A1" >&2
  kill $C1 $C2 || true
  exit 1
fi

kill $C1 $C2 || true
rm -f /tmp/f1 /tmp/f2

echo "Round-robin distribution OK"

# Remove then add back a backend (smoke)
ADDR=$(echo "$J" | jq -r '.[0].address')
curl -fsS -H 'X-Api-Key: secret' -X POST http://127.0.0.1:18081/backends/${ADDR}/remove >/dev/null
sleep 0.5
curl -fsS -H 'X-Api-Key: secret' -X POST http://127.0.0.1:18081/backends/${ADDR}/add >/dev/null

echo "Admin remove/add OK"

exit 0
