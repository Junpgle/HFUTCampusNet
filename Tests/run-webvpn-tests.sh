#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
bin="$(mktemp /tmp/hfut-vpn.XXXXXX)"
trap 'rm -f "$bin"' EXIT
swiftc -module-cache-path .swift_cache HFUTCampusNet/WebVPN.swift Tests/WebVPNTests.swift -o "$bin"
"$bin"
swiftc -module-cache-path .swift_cache HFUTCampusNet/{WebVPN,WebVPNQuery}.swift Tests/WebVPNQueryTests.swift -o "$bin"
"$bin"
