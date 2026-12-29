#!/bin/sh
# One-shot rehearsal inside a fresh, private Fly Sprite. No access tokens or account data in output.
set -eu
umask 077
cd /home/sprite
fail() { printf 'STOP %s\n' "$1"; exit 1; }
[ "$#" -eq 2 ] || fail arguments
receipt_hash=$1
connector_hash=$2
[ ! -e trasto-proof ] || fail used-directory
mkdir -m 700 trasto-proof
install -m 700 Trasto.Agent trasto-proof/agent
install -m 600 box-shelf.json trasto-proof/current.json
install -m 600 box-shelf-next.json trasto-proof/later.json
cd trasto-proof
[ "$(sha256sum agent | cut -d' ' -f1)" = "$receipt_hash" ] || fail binary
printf 'CHECK binary\n'

read_value() {
    if command -v jq >/dev/null 2>&1; then
        case "$1" in
            gateway) jq -er 'select(.match == "connected") | .connector.gateway_base_url' ;;
            ticket) jq -er '.ticket' ;;
            *) return 2 ;;
        esac
    elif command -v python3 >/dev/null 2>&1; then
        python3 -c '
import sys, json
value=json.load(sys.stdin)
if sys.argv[1]=="gateway" and value.get("match")=="connected":
    print(value["connector"]["gateway_base_url"])
elif sys.argv[1]=="ticket" and value.get("ticket"):
    print(value["ticket"])
else:
    sys.exit(1)
' "$1"
    else
        return 2
    fi
}
gateway=$(sprite-env connectors find box 2>/dev/null | read_value gateway 2>/dev/null) || fail discovery
gateway=${gateway%/}
[ "$(printf '%s' "$gateway" | sha256sum | cut -d' ' -f1)" = "$connector_hash" ] || fail identity
export TRASTO_BOX_GATEWAY="$gateway"
export DOTNET_EnableDiagnostics=0
printf 'CHECK connection\n'
inspect() {
    profile=$1
    shift
    start=$(date +%s%3N)
    status=0
    observation=$(./agent box "$profile" "$@" 2>/dev/null) || status=$?
    end=$(date +%s%3N)
    printf 'RESULT %s %s\n' "$((end-start))" "$observation"
    [ "$status" -eq 0 ] || fail decision
}
inspect current.json browse
inspect current.json guard
ticket=$(printf '%s' "$observation" | read_value ticket 2>/dev/null) || fail ticket
inspect current.json guard
inspect current.json ack "$ticket"
inspect current.json guard
inspect current.json checkout coffee-es 500
inspect later.json guard
inspect later.json checkout coffee-es 500
printf 'CHECK complete\n'
