using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace HFUTCampusNet;

/// <summary>
/// 省电措施的取值形态（1:1 对齐 macOS PowerSaver.swift）。
/// </summary>
public enum PowerSaverKind
{
    Toggle,
    Seconds,
    Minutes,
    Cycles
}

/// <summary>
/// 一条应用内省电措施（默认仅电池供电时生效，可选择插电同样生效）。
/// </summary>
public sealed record PowerSaverMeasure(
    string Key,
    string Title,
    string Detail,
    PowerSaverKind Kind,
    int MinValue,
    int MaxValue,
    string AcHint
);

/// <summary>
/// 应用内省电措施：清单、取值、生效间隔及 Windows 电源状态变更监听。
/// </summary>
public static class PowerSaver
{
    public const int AcHeartbeatSec = 30;
    public const int AcAcademicSec = 900;
    public const int AcStudyRoomSec = 60;

    private static bool _monitoringStarted;
    private static bool _lastOnBattery = SettingsManager.IsOnBatteryPower();
    private static readonly object MonitorLock = new();

    public static readonly IReadOnlyList<PowerSaverMeasure> Measures = new List<PowerSaverMeasure>
    {
        new("heartbeat", "网关心跳", "多久探测一次校园网网关是否在线", PowerSaverKind.Seconds, 10, 1800, $"插电 {AcHeartbeatSec} 秒"),
        new("dashboard", "自服务数据轮询", "流量余额、在线设备等数据的刷新周期", PowerSaverKind.Minutes, 1, 360, "插电跟随「刷新间隔」"),
        new("secondary", "电费 · 一卡通降频", "每 N 个轮询周期拉取一次，1 表示不降频", PowerSaverKind.Cycles, 1, 12, "插电每周期"),
        new("academic", "成绩 · 考场同步", "后台同步成绩、考试与考场安排的周期", PowerSaverKind.Minutes, 1, 480, $"插电 {AcAcademicSec / 60} 分钟"),
        new("studyroom", "自习室检查", "检查空教室提醒与跨天日切的周期", PowerSaverKind.Seconds, 10, 1800, $"插电 {AcStudyRoomSec} 秒"),
        new("hidespeed", "隐藏网速采样", "挂起网速采样，托盘与小组件改显省电状态", PowerSaverKind.Toggle, 0, 0, ""),
        new("pausecarousel", "暂停状态栏轮播", "停止多信息轮播定时器", PowerSaverKind.Toggle, 0, 0, ""),
        new("pausescreensleep", "息屏 / 睡眠时暂停", "屏幕熄灭或系统睡眠时停止监测与采样", PowerSaverKind.Toggle, 0, 0, "")
    };

    /// <summary>
    /// 启动全局电源状态监听，确保插拔电源时即时刷新省电策略。
    /// </summary>
    public static void StartMonitoringPowerSource()
    {
        lock (MonitorLock)
        {
            if (_monitoringStarted) return;
            _monitoringStarted = true;
            _lastOnBattery = SettingsManager.IsOnBatteryPower();
            try
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
            }
            catch { }
        }
    }

    private static void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange) return;
        AppEvents.InvokeOnUI(() =>
        {
            bool isOnBattery = SettingsManager.IsOnBatteryPower();
            if (isOnBattery == _lastOnBattery) return;
            _lastOnBattery = isOnBattery;
            NetworkSpeedMonitor.Shared.EvaluateState();
            AppEvents.RaisePowerSourceChanged();
        });
    }

    public static bool SavingActive(bool onBattery)
    {
        var s = SettingsManager.Shared;
        return s.PowerSaverEnabled && (onBattery || s.PowerSaverApplyOnAC);
    }

    public static bool IsIncluded(string key)
    {
        var s = SettingsManager.Shared;
        return key switch
        {
            "heartbeat" => s.PowerSaverIncludeHeartbeat,
            "dashboard" => s.PowerSaverIncludeDashboard,
            "secondary" => s.PowerSaverIncludeSecondary,
            "academic" => s.PowerSaverIncludeAcademic,
            "studyroom" => s.PowerSaverIncludeStudyRoom,
            "hidespeed" => s.HideSpeedOnBattery,
            "pausecarousel" => s.PowerSaverPauseCarousel,
            "pausescreensleep" => s.PowerSaverPauseScreenSleep,
            _ => false
        };
    }

    public static void SetIncluded(bool included, string key)
    {
        var s = SettingsManager.Shared;
        switch (key)
        {
            case "heartbeat": s.PowerSaverIncludeHeartbeat = included; break;
            case "dashboard": s.PowerSaverIncludeDashboard = included; break;
            case "secondary": s.PowerSaverIncludeSecondary = included; break;
            case "academic": s.PowerSaverIncludeAcademic = included; break;
            case "studyroom": s.PowerSaverIncludeStudyRoom = included; break;
            case "hidespeed": s.HideSpeedOnBattery = included; break;
            case "pausecarousel": s.PowerSaverPauseCarousel = included; break;
            case "pausescreensleep": s.PowerSaverPauseScreenSleep = included; break;
        }
        s.Save();
        NetworkSpeedMonitor.Shared.EvaluateState();
        AppEvents.RaisePowerModeConfigChanged();
    }

    public static int DisplayValue(string key)
    {
        var s = SettingsManager.Shared;
        return key switch
        {
            "heartbeat" => s.PowerSaverHeartbeatSec,
            "dashboard" => Math.Max(1, s.PowerSaverDashboardSec / 60),
            "secondary" => Math.Max(1, s.PowerSaverSecondaryDivisor),
            "academic" => Math.Max(1, s.PowerSaverAcademicSec / 60),
            "studyroom" => s.PowerSaverStudyRoomSec,
            _ => 0
        };
    }

    public static void SetDisplayValue(int value, string key)
    {
        var measure = Measures.FirstOrDefault(m => m.Key == key);
        if (measure == null) return;
        int clamped = Clamp(value, measure);
        var s = SettingsManager.Shared;
        switch (key)
        {
            case "heartbeat": s.PowerSaverHeartbeatSec = clamped; break;
            case "dashboard": s.PowerSaverDashboardSec = clamped * 60; break;
            case "secondary": s.PowerSaverSecondaryDivisor = clamped; break;
            case "academic": s.PowerSaverAcademicSec = clamped * 60; break;
            case "studyroom": s.PowerSaverStudyRoomSec = clamped; break;
        }
        s.Save();
        AppEvents.RaisePowerModeConfigChanged();
    }

    public static string Unit(PowerSaverKind kind) => kind switch
    {
        PowerSaverKind.Seconds => "秒",
        PowerSaverKind.Minutes => "分钟",
        PowerSaverKind.Cycles => "周期",
        _ => string.Empty
    };

    public static int Clamp(int value, PowerSaverMeasure measure) =>
        Math.Min(Math.Max(value, measure.MinValue), measure.MaxValue);

    public static double HeartbeatInterval(bool onBattery)
    {
        if (!SavingActive(onBattery) || !SettingsManager.Shared.PowerSaverIncludeHeartbeat)
            return AcHeartbeatSec;
        return SettingsManager.Shared.PowerSaverHeartbeatSec;
    }

    public static double DashboardInterval(bool onBattery)
    {
        double baseVal = SettingsManager.Shared.RefreshInterval;
        if (!SavingActive(onBattery) || !SettingsManager.Shared.PowerSaverIncludeDashboard)
            return baseVal;
        return Math.Max(baseVal, SettingsManager.Shared.PowerSaverDashboardSec);
    }

    public static int SecondaryDivisor(bool onBattery)
    {
        if (!SavingActive(onBattery) || !SettingsManager.Shared.PowerSaverIncludeSecondary)
            return 1;
        return Math.Max(1, SettingsManager.Shared.PowerSaverSecondaryDivisor);
    }

    public static double AcademicInterval(bool onBattery)
    {
        if (!SavingActive(onBattery) || !SettingsManager.Shared.PowerSaverIncludeAcademic)
            return AcAcademicSec;
        return SettingsManager.Shared.PowerSaverAcademicSec;
    }

    public static double StudyRoomInterval(bool onBattery)
    {
        if (!SavingActive(onBattery) || !SettingsManager.Shared.PowerSaverIncludeStudyRoom)
            return AcStudyRoomSec;
        return SettingsManager.Shared.PowerSaverStudyRoomSec;
    }

    public static int ActiveCount(bool onBattery)
    {
        if (!SavingActive(onBattery)) return 0;
        int count = 0;
        foreach (var m in Measures)
        {
            if (m.Kind != PowerSaverKind.Toggle && IsIncluded(m.Key)) count++;
        }
        if (IsIncluded("hidespeed")) count++;
        return count;
    }
}
