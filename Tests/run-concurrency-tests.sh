#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
work="$(mktemp -d /tmp/hfut-concurrency.XXXXXX)"
trap 'rm -rf "$work"' EXIT
# Never load, migrate or write the installed app's history in this test.
sources=()
for file in HFUTCampusNet/*.swift; do
    [[ "$file" == HFUTCampusNet/main.swift ]] && continue
    target="$work/${file##*/}"
    sed -E "s@(FileManager[.]default|fileManager)[.]urls[(]for: [.]applicationSupportDirectory, in: [.]userDomainMask[)][.]first!@URL(fileURLWithPath: \"$work\")@g" "$file" > "$target"
    sources+=("$target")
done
swiftc -j 4 -target "$(uname -m)-apple-macosx12.0" -parse-as-library \
    "${sources[@]}" Tests/ConcurrencyTests.swift -o "$work/check"
"$work/check"
