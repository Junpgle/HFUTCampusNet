#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
TEST_BIN="$(mktemp /tmp/oneform-rank-tests.XXXXXX)"
TEST_CACHE="$(mktemp -d /tmp/oneform-rank-swift-cache.XXXXXX)"
trap 'rm -f "$TEST_BIN"; rm -rf "$TEST_CACHE"' EXIT

SOURCES=()
while IFS= read -r file; do
    SOURCES+=("$file")
done < <(find "$ROOT/HFUTCampusNet" -maxdepth 1 -name '*.swift' ! -name 'main.swift' | sort)

swiftc \
    -target arm64-apple-macosx12.0 \
    -module-cache-path "$TEST_CACHE" \
    -parse-as-library \
    "${SOURCES[@]}" \
    "$ROOT/Tests/AcademicOneFormRankTests.swift" \
    -o "$TEST_BIN"
"$TEST_BIN"
