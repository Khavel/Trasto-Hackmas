#!/bin/sh
set -eu
umask 077
cd /home/sprite
[ "$#" -eq 3 ]
[ ! -e trasto-watch ]
mkdir -m 700 trasto-watch
install -m 700 Trasto.Agent trasto-watch/agent
install -m 700 box-watch.sh trasto-watch/box-watch.sh
cd trasto-watch
[ "$(sha256sum agent | cut -d' ' -f1)" = "$1" ]
[ "$(sha256sum box-watch.sh | cut -d' ' -f1)" = "$3" ]
gateway=$(sprite-env connectors find box 2>/dev/null | jq -er 'select(.match == "connected") | .connector.gateway_base_url | strings | select(length > 0)') || exit 1
gateway=${gateway%/}
[ "$(printf '%s' "$gateway" | sha256sum | cut -d' ' -f1)" = "$2" ]
printf 'READY\n'
