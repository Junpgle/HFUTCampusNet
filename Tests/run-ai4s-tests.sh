#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
TEST_BIN="$(mktemp /tmp/ai4s-models-tests.XXXXXX)"
TEST_CACHE="$(mktemp -d /tmp/ai4s-swift-cache.XXXXXX)"
trap 'rm -f "$TEST_BIN"; rm -rf "$TEST_CACHE"' EXIT

swiftc \
    -module-cache-path "$TEST_CACHE" \
    -parse-as-library \
    "$ROOT/HFUTCampusNet/AI4SModels.swift" \
    "$ROOT/Tests/AI4SModelsTests.swift" \
    -o "$TEST_BIN"
"$TEST_BIN"
