#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
bin="$(mktemp /tmp/hfut-refresh.XXXXXX)"
trap 'rm -f "$bin"' EXIT
swiftc -module-cache-path .swift_cache -parse-as-library HFUTCampusNet/{WebVPN,WebVPNQuery,Models,ElectricityModels,CourseModels,CampusCalendarService,CourseScheduleService,LibraryBorrowModels,EmptyClassroomModels,SettingsManager,PowerSaver}.swift Tests/RefreshIntervalsTests.swift -o "$bin"
"$bin"
