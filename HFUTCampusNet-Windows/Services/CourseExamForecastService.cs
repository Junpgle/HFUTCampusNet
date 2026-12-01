using System;
using System.Collections.Generic;
using System.Linq;

namespace HFUTCampusNet;

/// <summary>
/// 期末考试日期预测条目，与 macOS CourseExamForecast 等价。
/// </summary>
public sealed class CourseExamForecast
{
    public int LessonId { get; set; }
    public string CourseName { get; set; } = string.Empty;
    public string? CourseCode { get; set; }
    public string LastLessonDateString { get; set; } = string.Empty;
    public string PredictedDateString { get; set; } = string.Empty;

    public string Id => $"{LessonId}|{PredictedDateString}";
    public string PredictedDateDisplayText => $"{PredictedDateString}（预计）";
    public string BasisDisplayText => $"最后一次课 {LastLessonDateString} · 按所在周取次次周周一";
}

/// <summary>
/// 期末考试预测（与 macOS CourseExamForecastService 等价）：
/// 以每个教学班最后一次课所在周为准，推测考试日为「该周之后第二周的周一」。
/// 已发布非期中考试记录时以官方为准，不再给出预测。
/// </summary>
public static class CourseExamForecastService
{
    public static List<CourseExamForecast> Upcoming(
        CourseScheduleData? schedule,
        IEnumerable<ExamItem>? officialExams = null,
        DateTime? now = null)
    {
        if (schedule == null || schedule.Lessons.Count == 0)
            return new List<CourseExamForecast>();

        var exams = (officialExams ?? Enumerable.Empty<ExamItem>()).ToList();
        var todayString = CourseCalendarHelper.DateString(now ?? CourseCalendarHelper.BeijingNow);

        // 期中考试不抑制预测：只有正式期末（类型为空或非「期中」）才算已发布。
        var publishedFinals = exams.Where(exam =>
        {
            var type = exam.ExamType?.Trim();
            if (string.IsNullOrEmpty(type)) return true;
            return type.IndexOf("期中", StringComparison.OrdinalIgnoreCase) < 0;
        }).ToList();

        var result = new List<CourseExamForecast>();

        foreach (var group in schedule.Lessons.Where(l => l.LessonId > 0).GroupBy(l => l.LessonId))
        {
            var dated = group
                .Select(lesson =>
                {
                    var date = CourseCalendarHelper.ParseDate(lesson.DateString, "00:00");
                    return (Lesson: lesson, Date: date);
                })
                .Where(x => x.Date.HasValue)
                .Select(x => (x.Lesson, Date: x.Date!.Value))
                .ToList();

            if (dated.Count == 0) continue;

            var last = dated.OrderByDescending(x => x.Date).First();

            // 15 - ISO 周几（周一=1..周日=7）⇒ 落在「所在周之后第二周的周一」
            var daysUntilSecondNextMonday = 15 - CourseCalendarHelper.Weekday(last.Date);
            var predictedDate = last.Date.AddDays(daysUntilSecondNextMonday);
            if (predictedDate < DateTime.Today) continue;
            if (predictedDate < (now ?? CourseCalendarHelper.BeijingNow).Date) continue;

            var course = last.Lesson;
            var alreadyPublished = publishedFinals.Any(exam =>
                Matches(course.CourseName, course.CourseCode, exam.CourseName, exam.CourseCode));
            if (alreadyPublished) continue;

            result.Add(new CourseExamForecast
            {
                LessonId = group.Key,
                CourseName = course.CourseName,
                CourseCode = course.CourseCode,
                LastLessonDateString = CourseCalendarHelper.DateString(last.Date),
                PredictedDateString = CourseCalendarHelper.DateString(predictedDate)
            });
        }

        return result
            .OrderBy(f => f.PredictedDateString, StringComparer.Ordinal)
            .ThenBy(f => f.CourseName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool Matches(string courseName, string? courseCode, string examName, string? examCode)
    {
        var normalizedCourseCode = Normalize(courseCode);
        var normalizedExamCode = Normalize(examCode);
        if (normalizedCourseCode != null && normalizedExamCode != null &&
            normalizedCourseCode == normalizedExamCode)
        {
            return true;
        }

        var normalizedCourseName = Normalize(courseName);
        var normalizedExamName = Normalize(examName);
        if (normalizedCourseName == null || normalizedExamName == null) return false;
        return normalizedCourseName == normalizedExamName;
    }

    private static string? Normalize(string? value)
    {
        if (value == null) return null;
        var normalized = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        return normalized.Length == 0 ? null : normalized;
    }
}
