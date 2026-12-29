import Foundation
import AppKit
import UniformTypeIdentifiers

/// 通用数据导出工具：支持 CSV（流量 / 电费 / 成绩）、iCalendar .ics（课表 / 排考）与 JSON（综合画像）。
public enum CampusDataExporter {
    private static let filenameDateFormatter: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = CourseCalendarHelper.beijingCalendar.timeZone
        f.dateFormat = "yyyyMMdd"
        return f
    }()

    // MARK: - Formatting Helpers

    /// 转义 CSV 单元格内容。
    public static func csvEscape(_ value: String) -> String {
        if value.contains(",") || value.contains("\"") || value.contains("\n") || value.contains("\r") {
            let escaped = value.replacingOccurrences(of: "\"", with: "\"\"")
            return "\"\(escaped)\""
        }
        return value
    }

    /// 转义 iCalendar (RFC 5545) 文本字段。
    public static func icsEscape(_ value: String) -> String {
        return value
            .replacingOccurrences(of: "\\", with: "\\\\")
            .replacingOccurrences(of: ";", with: "\\;")
            .replacingOccurrences(of: ",", with: "\\,")
            .replacingOccurrences(of: "\r\n", with: "\\n")
            .replacingOccurrences(of: "\n", with: "\\n")
            .replacingOccurrences(of: "\r", with: "\\n")
    }

    private static func makeCSVData(header: String, rows: [String]) -> Data {
        var lines: [String] = [header]
        lines.append(contentsOf: rows)
        let content = "\u{FEFF}" + lines.joined(separator: "\r\n") + "\r\n"
        return Data(content.utf8)
    }

    private static func sanitizedFilename(_ name: String) -> String {
        let invalid = CharacterSet(charactersIn: "/\\:?%*|\"<>").union(.controlCharacters)
        let mapped = String(name.unicodeScalars.map { invalid.contains($0) ? "_" : Character($0) })
            .trimmingCharacters(in: .whitespacesAndNewlines)
        return mapped.isEmpty ? "export" : mapped
    }

    private static func formatICSDateTime(dateString: String, hour: Int, minute: Int) -> String? {
        let cleaned = dateString.replacingOccurrences(of: "-", with: "").trimmingCharacters(in: .whitespacesAndNewlines)
        guard cleaned.count == 8,
              cleaned.unicodeScalars.allSatisfy({ (0x30...0x39).contains($0.value) }),
              (0...23).contains(hour),
              (0...59).contains(minute) else { return nil }
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.timeZone = CourseCalendarHelper.beijingCalendar.timeZone
        df.calendar = CourseCalendarHelper.beijingCalendar
        df.dateFormat = "yyyyMMdd"
        guard let parsed = df.date(from: cleaned), df.string(from: parsed) == cleaned else { return nil }
        return String(format: "%@T%02d%02d00", cleaned, hour, minute)
    }

    /// RFC 5545 §3.1: fold lines longer than 75 UTF-8 octets on scalar boundaries.
    private static func foldICSLine(_ line: String) -> String {
        let utf8Count = line.utf8.count
        guard utf8Count > 75 else { return line }
        var segments: [String] = []
        var current = ""
        var currentBytes = 0
        var maxBytes = 75
        for ch in line {
            let chBytes = String(ch).utf8.count
            if currentBytes + chBytes > maxBytes && !current.isEmpty {
                segments.append(current)
                current = ""
                currentBytes = 0
                maxBytes = 74
            }
            current.append(ch)
            currentBytes += chBytes
        }
        if !current.isEmpty {
            segments.append(current)
        }
        return segments.joined(separator: "\r\n ")
    }

    private static func formatICSDateTime(dateString: String, timeString: String) -> String? {
        let parts = timeString.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: ":")
        guard parts.count >= 2, let h = Int(parts[0]), let m = Int(parts[1]) else { return nil }
        return formatICSDateTime(dateString: dateString, hour: h, minute: m)
    }

    private static func formatICSUTCStamp(_ date: Date = Date()) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(secondsFromGMT: 0)
        f.dateFormat = "yyyyMMdd'T'HHmmss'Z'"
        return f.string(from: date)
    }

    private static func icsCalendarHeader(calName: String) -> [String] {
        return [
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//HFUTCampusNet//Campus Data Exporter//CN",
            "CALSCALE:GREGORIAN",
            "METHOD:PUBLISH",
            "X-WR-CALNAME:\(icsEscape(calName))",
            "X-WR-TIMEZONE:Asia/Shanghai",
            "BEGIN:VTIMEZONE",
            "TZID:Asia/Shanghai",
            "BEGIN:STANDARD",
            "DTSTART:19700101T000000",
            "TZOFFSETFROM:+0800",
            "TZOFFSETTO:+0800",
            "TZNAME:CST",
            "END:STANDARD",
            "END:VTIMEZONE"
        ]
    }

    private static func exportError(_ message: String) -> NSError {
        return NSError(domain: "CampusDataExporter", code: 1, userInfo: [NSLocalizedDescriptionKey: message])
    }

    // MARK: - Save Panel

    @MainActor
    private static func saveWithPanel(
        data: Data,
        title: String,
        defaultFilename: String,
        contentType: UTType,
        successMessage: String,
        window: NSWindow?
    ) -> Result<String, Error>? {
        let panel = NSSavePanel()
        panel.title = title
        panel.nameFieldStringValue = defaultFilename
        panel.canCreateDirectories = true
        panel.allowedContentTypes = [contentType]

        // Ignore optional parent window sheet handling to keep synchronous toast flow simple.
        _ = window
        guard panel.runModal() == .OK, let targetURL = panel.url else {
            return nil
        }

        do {
            try data.write(to: targetURL, options: .atomic)
            return .success(successMessage)
        } catch {
            return .failure(error)
        }
    }

    // MARK: - Exporters

    @MainActor
    public static func exportFlowHistoryCSV(records: [DailyFlowRecord], window: NSWindow?) -> Result<String, Error>? {
        guard !records.isEmpty else {
            return .failure(exportError("暂无可导出的校园网流量记录"))
        }
        let sorted = records.sorted { $0.dateString < $1.dateString }
        let rows = sorted.map { rec in
            [
                csvEscape(rec.dateString),
                String(format: "%.2f", rec.dailyDeltaMB),
                String(format: "%.2f", rec.totalUsedMB),
                rec.balanceRMB.map { String(format: "%.2f", $0) } ?? "",
                String(format: "%.2f", rec.peakSpeedMBs)
            ].joined(separator: ",")
        }
        let data = makeCSVData(header: "日期,当日用量(MB),本月累计(MB),账户余额(元),峰值网速(MB/s)", rows: rows)
        let filename = "HFUT校园网流量记录_\(filenameDateFormatter.string(from: Date())).csv"
        return saveWithPanel(
            data: data,
            title: "导出校园网流量记录",
            defaultFilename: filename,
            contentType: .commaSeparatedText,
            successMessage: "已导出 \(sorted.count) 条流量记录",
            window: window
        )
    }

    @MainActor
    public static func exportElectricityHistoryCSV(records: [DailyElectricityRecord], window: NSWindow?) -> Result<String, Error>? {
        guard !records.isEmpty else {
            return .failure(exportError("暂无可导出的宿舍用电记录"))
        }
        let sorted = records.sorted { $0.dateString < $1.dateString }
        let rows = sorted.map { rec in
            [
                csvEscape(rec.dateString),
                String(format: "%.2f", rec.dailyCostRMB),
                String(format: "%.2f", rec.dailyUsedKWh),
                String(format: "%.2f", rec.balanceRMB),
                rec.remainingKWh.map { String(format: "%.2f", $0) } ?? ""
            ].joined(separator: ",")
        }
        let data = makeCSVData(header: "日期,当日电费(元),当日用电(度),剩余电费(元),剩余电量(度)", rows: rows)
        let filename = "HFUT宿舍用电记录_\(filenameDateFormatter.string(from: Date())).csv"
        return saveWithPanel(
            data: data,
            title: "导出宿舍用电记录",
            defaultFilename: filename,
            contentType: .commaSeparatedText,
            successMessage: "已导出 \(sorted.count) 条用电记录",
            window: window
        )
    }

    @MainActor
    public static func exportCourseScheduleICS(schedule: CourseScheduleData, window: NSWindow?) -> Result<String, Error>? {
        guard !schedule.lessons.isEmpty else {
            return .failure(exportError("暂无可导出的课程记录"))
        }
        let calName = "HFUT课程表 - \(schedule.semesterName ?? schedule.semesterId)"
        var lines = icsCalendarHeader(calName: calName)
        let dtStamp = formatICSUTCStamp()

        var eventCount = 0
        for lesson in schedule.lessons {
            guard let dtStart = formatICSDateTime(dateString: lesson.dateString, hour: lesson.startTime / 100, minute: lesson.startTime % 100),
                  let dtEnd = formatICSDateTime(dateString: lesson.dateString, hour: lesson.endTime / 100, minute: lesson.endTime % 100),
                  dtEnd >= dtStart else {
                continue
            }
            let uid = "\(sanitizedFilename(lesson.id))@hfutcampusnet"
            var descParts: [String] = []
            if let teacher = lesson.teacher, !teacher.isEmpty { descParts.append("教师：\(teacher)") }
            if let code = lesson.courseCode, !code.isEmpty { descParts.append("课程代码：\(code)") }
            if let week = lesson.weekIndex { descParts.append("第 \(week) 周") }

            lines.append("BEGIN:VEVENT")
            lines.append("UID:\(icsEscape(uid))")
            lines.append("DTSTAMP:\(dtStamp)")
            lines.append("DTSTART;TZID=Asia/Shanghai:\(dtStart)")
            lines.append("DTEND;TZID=Asia/Shanghai:\(dtEnd)")
            lines.append("SUMMARY:\(icsEscape(lesson.courseName))")
            if let room = lesson.classroom, !room.isEmpty {
                lines.append("LOCATION:\(icsEscape(room))")
            }
            if !descParts.isEmpty {
                lines.append("DESCRIPTION:\(icsEscape(descParts.joined(separator: "\n")))")
            }
            lines.append("END:VEVENT")
            eventCount += 1
        }
        guard eventCount > 0 else {
            return .failure(exportError("课程日期格式无效，未能生成日历事件"))
        }
        lines.append("END:VCALENDAR")

        let data = Data((lines.map(foldICSLine).joined(separator: "\r\n") + "\r\n").utf8)
        let semPart = sanitizedFilename(schedule.semesterName ?? schedule.semesterId)
        let filename = "HFUT课程表_\(semPart).ics"
        let icsType = UTType(filenameExtension: "ics") ?? .calendarEvent
        return saveWithPanel(
            data: data,
            title: "导出课程表日历",
            defaultFilename: filename,
            contentType: icsType,
            successMessage: "已导出 \(eventCount) 节课程到日历文件",
            window: window
        )
    }

    @MainActor
    public static func exportGradesCSV(grades: [GradeItem], window: NSWindow?) -> Result<String, Error>? {
        guard !grades.isEmpty else {
            return .failure(exportError("暂无可导出的成绩记录"))
        }
        let rows = grades.map { item in
            [
                csvEscape(item.termName),
                csvEscape(item.courseName),
                csvEscape(item.courseCode),
                String(format: "%.1f", item.credits),
                csvEscape(item.scoreText),
                item.gpa.map { String(format: "%.2f", $0) } ?? "",
                item.majorRank.map { "\($0)" } ?? "",
                item.passed ? "是" : "否"
            ].joined(separator: ",")
        }
        let data = makeCSVData(header: "学期,课程名称,课程代码,学分,成绩,绩点,专业排名,通过", rows: rows)
        let filename = "HFUT成绩单_\(filenameDateFormatter.string(from: Date())).csv"
        return saveWithPanel(
            data: data,
            title: "导出成绩单",
            defaultFilename: filename,
            contentType: .commaSeparatedText,
            successMessage: "已导出 \(grades.count) 门课程成绩",
            window: window
        )
    }

    @MainActor
    public static func exportExamsICS(exams: [ExamItem], window: NSWindow?) -> Result<String, Error>? {
        guard !exams.isEmpty else {
            return .failure(exportError("暂无可导出的考试安排"))
        }
        var lines = icsCalendarHeader(calName: "HFUT考试安排")
        let dtStamp = formatICSUTCStamp()

        var eventCount = 0
        for exam in exams {
            guard let dtStart = formatICSDateTime(dateString: exam.dateString, timeString: exam.startTimeString),
                  let dtEnd = formatICSDateTime(dateString: exam.dateString, timeString: exam.endTimeString),
                  dtEnd >= dtStart else {
                continue
            }
            let uid = "exam-\(sanitizedFilename(exam.id))@hfutcampusnet"
            let trimmedType = exam.examType?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            let summary = (trimmedType.isEmpty ? "考试：" : "\(trimmedType)：") + exam.courseName
            let location = exam.displayLocation
            var descParts: [String] = []
            if let type = exam.examType, !type.isEmpty { descParts.append("类型：\(type)") }
            if let code = exam.courseCode, !code.isEmpty { descParts.append("课程代码：\(code)") }
            descParts.append("地点：\(location)")

            lines.append("BEGIN:VEVENT")
            lines.append("UID:\(icsEscape(uid))")
            lines.append("DTSTAMP:\(dtStamp)")
            lines.append("DTSTART;TZID=Asia/Shanghai:\(dtStart)")
            lines.append("DTEND;TZID=Asia/Shanghai:\(dtEnd)")
            lines.append("SUMMARY:\(icsEscape(summary))")
            lines.append("LOCATION:\(icsEscape(location))")
            lines.append("DESCRIPTION:\(icsEscape(descParts.joined(separator: "\n")))")
            lines.append("END:VEVENT")
            eventCount += 1
        }
        guard eventCount > 0 else {
            return .failure(exportError("考试日期格式无效，未能生成日历事件"))
        }
        lines.append("END:VCALENDAR")

        let data = Data((lines.map(foldICSLine).joined(separator: "\r\n") + "\r\n").utf8)
        let filename = "HFUT考试安排_\(filenameDateFormatter.string(from: Date())).ics"
        let icsType = UTType(filenameExtension: "ics") ?? .calendarEvent
        return saveWithPanel(
            data: data,
            title: "导出考试安排日历",
            defaultFilename: filename,
            contentType: icsType,
            successMessage: "已导出 \(eventCount) 场考试到日历文件",
            window: window
        )
    }

    @MainActor
    public static func exportStudentPortraitJSON(data portrait: StudentPortraitEatData, window: NSWindow?) -> Result<String, Error>? {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        encoder.dateEncodingStrategy = .iso8601
        do {
            let encoded = try encoder.encode(portrait)
            let filename = "HFUT综合画像_\(filenameDateFormatter.string(from: Date())).json"
            return saveWithPanel(
                data: encoded,
                title: "导出综合画像",
                defaultFilename: filename,
                contentType: .json,
                successMessage: "已导出综合画像数据 (JSON)",
                window: window
            )
        } catch {
            return .failure(error)
        }
    }
}
