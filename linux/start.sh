#!/bin/sh
# Start Spooner Systems on Linux (stands in for "Start Spooner Systems.cmd").
# The host needs the system PyGObject/WebKit2 (python3); the service needs
# the venv in linux/.venv (grpc, protobuf) - the host starts it for you.
cd "$(dirname "$0")/.." || exit 1
PY=$(command -v python3)
[ -n "$PY" ] || { echo "need python3 with gi/WebKit2"; exit 1; }
exec "$PY" linux/host/spooner_host.py