using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace HFUTCampusNet;

/// <summary>
/// 统一数据导出工具（1:1 复刻 macOS CampusDataExporter.swift）：
/// 支持 CSV（流量 / 电费 / 成绩）、iCalendar .ics（课表 / 排考）与 JSON（综合画像）。
/// </summary>
public static class CampusDataExporter
{
    public readonly record struct ExportResult(bool Cancelled, bool Success, string Message);

    private static string TodayStamp() =>
        CourseCalendarHelper.BeijingNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    public static string CsvEscape(string? value)
    {
        var s = value ?? string.Empty;
        if (s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r'))
        {
            return $"\"{s.Replace("\"", "\"\"")}\"";
        }
        return s;
    }

    public static string IcsEscape(string? value)
    {
        var s = value ?? string.Empty;
        return s
            .Replace("\\", "\\\\")
            .Replace(";", "\\;")
            .Replace(",", "\\,")
            .Replace("\r\n", "\\n")
            .Replace("\n", "\\n")
            .Replace("\r", "\\n");
    }

    private static byte[] MakeCsvBytes(string header, IEnumerable<string> rows)
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        sb.Append(header).Append("\r\n");
        foreach (var row in rows)
        {
            sb.Append(row).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string SanitizedFilename(string? name)
    {
        var raw = name ?? string.Empty;
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrEmpty(cleaned) ? "export" : cleaned;
    }

    /// <summary>RFC 5545 §3.1: fold lines longer than 75 UTF-8 octets on rune boundaries.</summary>
    private static string FoldIcsLine(string line)
    {
        if (Encoding.UTF8.GetByteCount(line) <= 75) return line;
        var segments = new List<string>();
        var current = new StringBuilder();
        int currentBytes = 0;
        int maxBytes = 75;
        foreach (var rune in line.EnumerateRunes())
        {
            var runeText = rune.ToString();
            int runeBytes = Encoding.UTF8.GetByteCount(runeText);
            if (currentBytes + runeBytes > maxBytes && current.Length > 0)
            {
                segments.Add(current.ToString());
                current.Clear();
                currentBytes = 0;
                maxBytes = 74;
            }
            current.Append(runeText);
            currentBytes += runeBytes;
        }
        if (current.Length > 0) segments.Add(current.ToString());
        return string.Join("\r\n ", segments);
    }

    private static string? FormatIcsDateTime(string? dateString, int hour, int minute)
    {
        var cleaned = (dateString ?? string.Empty).Replace("-", "").Trim();
        if (cleaned.Length != 8 || !cleaned.All(char.IsAsciiDigit)) return null;
        if (!DateTime.TryParseExact(cleaned, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return null;
        if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return null;
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0}T{1:D2}{2:D2}00",
            cleaned,
            hour,
            minute);
    }

    private static string? FormatIcsDateTime(string? dateString, string? timeString)
    {
        var parts = (timeString ?? string.Empty).Trim().Split(':');
        if (parts.Length < 2) return null;
        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h)) return null;
        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m)) return null;
        return FormatIcsDateTime(dateString, h, m);
    }

    private static string FormatIcsUtcStamp() =>
        DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static List<string> BuildIcsHeader(string calName) => new()
    {
        "BEGIN:VCALENDAR",
        "VERSION:2.0",
        "PRODID:-//HFUTCampusNet//Campus Data Exporter//CN",
        "CALSCALE:GREGORIAN",
        "METHOD:PUBLISH",
        $"X-WR-CALNAME:{IcsEscape(calName)}",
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
    };

    private static ExportResult SaveWithDialog(
        byte[] data,
        string title,
        string defaultFilename,
        string filter,
        string defaultExt,
        string successMessage,
        Window? owner)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = title,
            FileName = defaultFilename,
            Filter = filter,
            DefaultExt = defaultExt,
            AddExtension = true,
            OverwritePrompt = true
        };

        bool? result = owner != null && owner.IsVisible ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (result != true)
        {
            return new ExportResult(Cancelled: true, Success: false, Message: string.Empty);
        }

        try
        {
            File.WriteAllBytes(dialog.FileName, data);
            return new ExportResult(Cancelled: false, Success: true, Message: successMessage);
        }
        catch (Exception ex)
        {
            return new ExportResult(Cancelled: false, Success: false, Message: $"导出失败：{ex.Message}");
        }
    }

    public static ExportResult ExportFlowHistoryCsv(IReadOnlyList<FlowDailyRecord> records, Window? owner)
    {
        if (records.Count == 0)
            return new ExportResult(false, false, "暂无可导出的校园网流量记录");

        var sorted = records.OrderBy(r => r.DateString, StringComparer.Ordinal).ToList();
        var rows = sorted.Select(rec => string.Join(",",
            CsvEscape(rec.DateString),
            rec.DailyDeltaMB.ToString("F2", CultureInfo.InvariantCulture),
            rec.TotalUsedMB.ToString("F2", CultureInfo.InvariantCulture),
            rec.BalanceRMB.HasValue ? rec.BalanceRMB.Value.ToString("F2", CultureInfo.InvariantCulture) : "",
            rec.PeakSpeedMBs.ToString("F2", CultureInfo.InvariantCulture)));

        var bytes = MakeCsvBytes("日期,当日用量(MB),本月累计(MB),账户余额(元),峰值网速(MB/s)", rows);
        return SaveWithDialog(
            bytes,
            "导出校园网流量记录",
            $"HFUT校园网流量记录_{TodayStamp()}.csv",
            "CSV 文件 (*.csv)|*.csv",
            "csv",
            $"已导出 {sorted.Count} 条流量记录",
            owner);
    }

    public static ExportResult ExportElectricityHistoryCsv(IReadOnlyList<ElectricityDailyRecord> records, Window? owner)
    {
        if (records.Count == 0)
            return new ExportResult(false, false, "暂无可导出的宿舍用电记录");

        var sorted = records.OrderBy(r => r.DateString, StringComparer.Ordinal).ToList();
        var rows = sorted.Select(rec => string.Join(",",
            CsvEscape(rec.DateString),
            rec.DailyCostRMB.ToString("F2", CultureInfo.InvariantCulture),
            rec.DailyUsedKWh.ToString("F2", CultureInfo.InvariantCulture),
            rec.BalanceRMB.ToString("F2", CultureInfo.InvariantCulture),
            rec.RemainingKWh.HasValue ? rec.RemainingKWh.Value.ToString("F2", CultureInfo.InvariantCulture) : ""));

        var bytes = MakeCsvBytes("日期,当日电费(元),当日用电(度),剩余电费(元),剩余电量(度)", rows);
        return SaveWithDialog(
            bytes,
            "导出宿舍用电记录",
            $"HFUT宿舍用电记录_{TodayStamp()}.csv",
            "CSV 文件 (*.csv)|*.csv",
            "csv",
            $"已导出 {sorted.Count} 条用电记录",
            owner);
    }

    public static ExportResult ExportCourseScheduleIcs(CourseScheduleData schedule, Window? owner)
    {
        if (schedule.Lessons.Count == 0)
            return new ExportResult(false, false, "暂无可导出的课程记录");

        var calName = $"HFUT课程表 - {schedule.SemesterName ?? schedule.SemesterId}";
        var lines = BuildIcsHeader(calName);
        var dtStamp = FormatIcsUtcStamp();
        int eventCount = 0;

        foreach (var lesson in schedule.Lessons)
        {
            var dtStart = FormatIcsDateTime(lesson.DateString, lesson.StartTime / 100, lesson.StartTime % 100);
            var dtEnd = FormatIcsDateTime(lesson.DateString, lesson.EndTime / 100, lesson.EndTime % 100);
            if (dtStart == null || dtEnd == null || string.CompareOrdinal(dtEnd, dtStart) < 0) continue;

            var uid = $"{SanitizedFilename(lesson.Id)}@hfutcampusnet";
            var descParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(lesson.Teacher)) descParts.Add($"教师：{lesson.Teacher}");
            if (!string.IsNullOrWhiteSpace(lesson.CourseCode)) descParts.Add($"课程代码：{lesson.CourseCode}");
            if (lesson.WeekIndex.HasValue) descParts.Add($"第 {lesson.WeekIndex.Value} 周");

            lines.Add("BEGIN:VEVENT");
            lines.Add($"UID:{IcsEscape(uid)}");
            lines.Add($"DTSTAMP:{dtStamp}");
            lines.Add($"DTSTART;TZID=Asia/Shanghai:{dtStart}");
            lines.Add($"DTEND;TZID=Asia/Shanghai:{dtEnd}");
            lines.Add($"SUMMARY:{IcsEscape(lesson.CourseName)}");
            if (!string.IsNullOrWhiteSpace(lesson.Classroom))
                lines.Add($"LOCATION:{IcsEscape(lesson.Classroom)}");
            if (descParts.Count > 0)
                lines.Add($"DESCRIPTION:{IcsEscape(string.Join("\n", descParts))}");
            lines.Add("END:VEVENT");
            eventCount++;
        }

        if (eventCount == 0)
            return new ExportResult(false, false, "课程日期格式无效，未能生成日历事件");

        lines.Add("END:VCALENDAR");
        var bytes = Encoding.UTF8.GetBytes(string.Join("\r\n", lines.Select(FoldIcsLine)) + "\r\n");
        var semPart = SanitizedFilename(schedule.SemesterName ?? schedule.SemesterId);
        return SaveWithDialog(
            bytes,
            "导出课程表日历",
            $"HFUT课程表_{semPart}.ics",
            "iCalendar 日历 (*.ics)|*.ics",
            "ics",
            $"已导出 {eventCount} 节课程到日历文件",
            owner);
    }

    public static ExportResult ExportGradesCsv(IReadOnlyList<GradeItem> grades, Window? owner)
    {
        if (grades.Count == 0)
            return new ExportResult(false, false, "暂无可导出的成绩记录");

        var rows = grades.Select(item => string.Join(",",
            CsvEscape(item.TermName),
            CsvEscape(item.CourseName),
            CsvEscape(item.CourseCode),
            item.Credits.ToString("F1", CultureInfo.InvariantCulture),
            CsvEscape(item.ScoreText),
            item.Gpa.HasValue ? item.Gpa.Value.ToString("F2", CultureInfo.InvariantCulture) : "",
            CsvEscape(item.MajorRank),
            item.Passed ? "是" : "否"));

        var bytes = MakeCsvBytes("学期,课程名称,课程代码,学分,成绩,绩点,专业排名,通过", rows);
        return SaveWithDialog(
            bytes,
            "导出成绩单",
            $"HFUT成绩单_{TodayStamp()}.csv",
            "CSV 文件 (*.csv)|*.csv",
            "csv",
            $"已导出 {grades.Count} 门课程成绩",
            owner);
    }

    public static ExportResult ExportExamsIcs(IReadOnlyList<ExamItem> exams, Window? owner)
    {
        if (exams.Count == 0)
            return new ExportResult(false, false, "暂无可导出的考试安排");

        var lines = BuildIcsHeader("HFUT考试安排");
        var dtStamp = FormatIcsUtcStamp();
        int eventCount = 0;

        foreach (var exam in exams)
        {
            var dtStart = FormatIcsDateTime(exam.DateString, exam.StartTimeString);
            var dtEnd = FormatIcsDateTime(exam.DateString, exam.EndTimeString);
            if (dtStart == null || dtEnd == null || string.CompareOrdinal(dtEnd, dtStart) < 0) continue;

            var uid = $"exam-{SanitizedFilename(exam.Id)}@hfutcampusnet";
            var prefix = string.IsNullOrWhiteSpace(exam.ExamType) ? "考试：" : $"{exam.ExamType}：";
            var summary = prefix + exam.CourseName;
            var location = exam.DisplayLocation;

            var descParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(exam.ExamType)) descParts.Add($"类型：{exam.ExamType}");
            if (!string.IsNullOrWhiteSpace(exam.CourseCode)) descParts.Add($"课程代码：{exam.CourseCode}");
            descParts.Add($"地点：{location}");

            lines.Add("BEGIN:VEVENT");
            lines.Add($"UID:{IcsEscape(uid)}");
            lines.Add($"DTSTAMP:{dtStamp}");
            lines.Add($"DTSTART;TZID=Asia/Shanghai:{dtStart}");
            lines.Add($"DTEND;TZID=Asia/Shanghai:{dtEnd}");
            lines.Add($"SUMMARY:{IcsEscape(summary)}");
            lines.Add($"LOCATION:{IcsEscape(location)}");
            lines.Add($"DESCRIPTION:{IcsEscape(string.Join("\n", descParts))}");
            lines.Add("END:VEVENT");
            eventCount++;
        }

        if (eventCount == 0)
            return new ExportResult(false, false, "考试日期格式无效，未能生成日历事件");

        lines.Add("END:VCALENDAR");
        var bytes = Encoding.UTF8.GetBytes(string.Join("\r\n", lines.Select(FoldIcsLine)) + "\r\n");
        return SaveWithDialog(
            bytes,
            "导出考试安排日历",
            $"HFUT考试安排_{TodayStamp()}.ics",
            "iCalendar 日历 (*.ics)|*.ics",
            "ics",
            $"已导出 {eventCount} 场考试到日历文件",
            owner);
    }

    public static ExportResult ExportStudentPortraitJson(StudentPortraitEatData portrait, Window? owner)
    {
        try
        {
            var json = JsonSerializer.Serialize(portrait, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            var bytes = Encoding.UTF8.GetBytes(json);
            return SaveWithDialog(
                bytes,
                "导出综合画像",
                $"HFUT综合画像_{TodayStamp()}.json",
                "JSON 文件 (*.json)|*.json",
                "json",
                "已导出综合画像数据 (JSON)",
                owner);
        }
        catch (Exception ex)
        {
            return new ExportResult(false, false, $"导出失败：{ex.Message}");
        }
    }
}
