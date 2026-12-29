using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HFUTCampusNet;

/// <summary>
/// 已核验的合肥工业大学官方校历日期与重要日程事件服务
/// </summary>
public static class CampusCalendarService
{
    public static readonly string HefeiCalendarURL = "https://jwc.hfut.edu.cn/info2025.jsp?urltype=news.NewsContentUrl&wbnewsid=5664&wbtreeid=1293";
    public static readonly string XuanChengCalendarURL = "https://xcjwb.hfut.edu.cn/1180/list.htm";

    /// <summary>
    /// 以 yyyy-MM-dd（或含时分秒）的公历不变区域性解析官方校历日期，
    /// 与 macOS 端 CourseCalendarHelper 的 beijingCalendar + en_US_POSIX 格式器保持一致。
    /// </summary>
    public static DateTime? ParseInvariantDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact.Date;
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var loose))
            return loose.Date;
        return null;
    }

    private static readonly Dictionary<int, CampusCalendarTerm> VerifiedTerms = new()
    {
        [354] = new CampusCalendarTerm
        {
            SemesterId = 354,
            StartDate = "2026-09-07",
            EndDate = "2027-01-17",
            ExamStartDate = "2027-01-11",
            ExamEndDate = "2027-01-17"
        },
        [374] = new CampusCalendarTerm
        {
            SemesterId = 374,
            StartDate = "2027-02-22",
            EndDate = "2027-07-04",
            ExamStartDate = "2027-06-28",
            ExamEndDate = "2027-07-04"
        }
    };

    public static string SelectedCampusName(string? configuredCampus = null)
    {
        var campus = configuredCampus ?? SettingsManager.Shared.DormCampus ?? string.Empty;
        return campus.StartsWith("合肥", StringComparison.Ordinal) ? campus : "宣城校区";
    }

    public static string CalendarURL(string? configuredCampus = null)
    {
        var campus = configuredCampus ?? SettingsManager.Shared.DormCampus ?? string.Empty;
        return campus.StartsWith("合肥", StringComparison.Ordinal) ? HefeiCalendarURL : XuanChengCalendarURL;
    }

    public static CampusCalendarTerm? Term(int semesterId, string? campus = null)
    {
        _ = SelectedCampusName(campus);
        return VerifiedTerms.TryGetValue(semesterId, out var term) ? term : null;
    }

    public static List<CampusCalendarEvent> UpcomingEvents(string? campus = null, DateTime? now = null)
    {
        var campusName = SelectedCampusName(campus);
        var schedule = new List<(string Start, string End, string Title)>
        {
            ("2026-09-05", "2026-09-06", "第一学期注册"),
            ("2026-09-07", "2026-09-07", "第一学期上课"),
            ("2027-01-11", "2027-01-17", "第一学期期末考试周"),
            ("2027-01-18", "2027-02-19", "寒假"),
            ("2027-02-20", "2027-02-21", "第二学期注册"),
            ("2027-02-22", "2027-02-22", "第二学期上课"),
            ("2027-05-13", "2027-05-14", "校区运动会（计划）"),
            ("2027-06-28", "2027-07-04", "第二学期期末考试周"),
            ("2027-07-05", "2027-07-05", "暑假开始（学期结束后）")
        };

        var today = CourseCalendarHelper.ToBeijingTime(now ?? CourseCalendarHelper.BeijingNow).Date;
        var result = new List<CampusCalendarEvent>();

        foreach (var (start, end, title) in schedule)
        {
            var endDate = ParseInvariantDate(end);
            if (endDate.HasValue && endDate.Value >= today)
            {
                var range = start == end ? start : $"{start} 至 {end}";
                result.Add(new CampusCalendarEvent
                {
                    DateRange = range,
                    Title = title,
                    CampusName = campusName
                });
            }
        }

        return result;
    }
}
