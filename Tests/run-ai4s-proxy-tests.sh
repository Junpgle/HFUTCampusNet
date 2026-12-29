#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
bin="$(mktemp /tmp/hfut-proxy.XXXXXX)"
trap 'rm -f "$bin"' EXIT
swiftc -module-cache-path .swift_cache HFUTCampusNet/{AI4SModels,WebVPN,WebVPNQuery,AI4SLocalProxy}.swift Tests/AI4SProxyTests.swift -o "$bin"
"$bin"
