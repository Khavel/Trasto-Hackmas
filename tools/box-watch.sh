#!/bin/sh
# One private, pre-provisioned Sprite. By default stdout feeds deliver-box-guard only.
set -eu
umask 077
cd /home/sprite/trasto-watch
[ "$#" -eq 2 ] || exit 2
for hash in "$@"; do
    [ "${#hash}" -eq 64 ] || exit 2
    case "$hash" in *[!0-9a-fA-F]*) exit 2 ;; esac
done
# Windows Get-FileHash emits uppercase hex and sha256sum emits lowercase.
set -- "$(printf '%s' "$1" | tr 'A-F' 'a-f')" "$(printf '%s' "$2" | tr 'A-F' 'a-f')"
[ "$(sha256sum agent | cut -d' ' -f1)" = "$1" ] || exit 1
gateway=$(sprite-env connectors find box 2>/dev/null | jq -er 'select(.match == "connected") | .connector.gateway_base_url | strings | select(length > 0)') || exit 1
gateway=${gateway%/}
[ "$(printf '%s' "$gateway" | sha256sum | cut -d' ' -f1)" = "$2" ] || exit 1
export TRASTO_BOX_GATEWAY="$gateway"
export DOTNET_EnableDiagnostics=0
if [ "${TRASTO_BOX_MODE:-}" = overnight ]; then
    [ "${TRASTO_BOX_STATUS:-}" = 1 ] || exit 1
    set -- overnight
else
    set -- box shelf.json guard
fi
if ! receipt=$(./agent "$@" 2>/dev/null); then
    # The original one-shot pipe accepts only verified receipts. Desktop watch
    # opts in to a distinct control line. Never expose diagnostics or raw JSON.
    [ "${TRASTO_BOX_STATUS:-}" = 1 ] || exit 1
    why=$(printf '%s\n' "$receipt" | jq -er 'select(.schema == 1 and .source == "box" and .event == "guard" and .state == "unknown" and .delivery == "none") | .reason | strings') || exit 1
    case "$why" in
        interrupted|transport-error|http-408|http-500|http-502|http-503|http-504|access-denied|missing-report|retry-later|upload-rejected|invalid-response|invalid-config|conflicting-night|inconclusive-recheck|invalid-memory)
            printf 'trasto-box/v1 %s\n' "$why"
            exit 0 ;;
        *) exit 1 ;;
    esac
fi
if [ "$1" = overnight ] && [ "$receipt" = '{"state":"baseline"}' ]; then
    printf 'trasto-box/v1 baseline\n'
    exit 0
fi
printf '%s\n' "$receipt" | jq -ce 'select(.source == "box" and .event == "guard" and (.state == "alert" or .state == "quiet"))'
