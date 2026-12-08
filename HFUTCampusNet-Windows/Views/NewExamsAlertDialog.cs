using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HFUTCampusNet;

/// <summary>
/// 新考试安排桌面提醒弹窗，对应 macOS AcademicService.showNewExamsAlert。
/// 与托盘通知并行：通知用于手边不在电脑前的场景，本弹窗用于主动打断提醒。
/// </summary>
public sealed class NewExamsAlertDialog
{
    private static bool _isShowing;

    private readonly Window _window;
    private readonly IReadOnlyList<ExamItem> _exams;

    private NewExamsAlertDialog(IReadOnlyList<ExamItem> exams, DateTime now)
    {
        _exams = exams;

        _window = new Window
        {
            Title = "发现新的考试安排",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = true,
            Topmost = true,
            Background = ThemeManager.Shared.WindowBackground,
            Foreground = ThemeManager.Shared.TextPrimary
        };

        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 16) };

        root.Children.Add(new TextBlock
        {
            Text = exams.Count == 1
                ? $"发现新的考试安排：{exams[0].CourseName}"
                : $"发现 {exams.Count} 门新的考试安排",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var lines = exams.Take(5).Select(exam =>
        {
            var typeText = exam.ExamType?.Trim();
            var typeSuffix = string.IsNullOrEmpty(typeText) ? string.Empty : $"（{typeText}）";
            return $"• 《{exam.CourseName}》{typeSuffix}\n    时间：{exam.DateTimeString}（{exam.CountdownBadgeText(now)}）\n    考场：{exam.DisplayLocation}";
        }).ToList();

        var body = string.Join("\n\n", lines);
        if (exams.Count > 5)
        {
            body += $"\n\n……等共 {exams.Count} 场新考试安排";
        }

        var bodyBox = new Border
        {
            Background = ThemeManager.Shared.ControlBackground,
            BorderBrush = ThemeManager.Shared.ControlBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 16),
            Child = new TextBlock
            {
                Text = body,
                FontSize = 12.5,
                LineHeight = 20,
                Foreground = ThemeManager.Shared.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            }
        };
        root.Children.Add(bodyBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var viewBtn = new Button
        {
            Content = "查看考试安排",
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(0, 0, 10, 0),
            Background = ThemeManager.Shared.Accent,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            IsDefault = true
        };
        viewBtn.Click += (_, _) =>
        {
            _window.Close();
            AppEvents.InvokeOnUI(() => AcademicWindow.Shared.ShowWindow(mode: 1));
        };

        var okBtn = new Button
        {
            Content = "知道了",
            Padding = new Thickness(16, 6, 16, 6),
            Background = ThemeManager.Shared.ControlBackground,
            Foreground = ThemeManager.Shared.TextPrimary,
            BorderBrush = ThemeManager.Shared.ControlBorderBrush,
            BorderThickness = new Thickness(1),
            Cursor = System.Windows.Input.Cursors.Hand,
            IsCancel = true
        };
        okBtn.Click += (_, _) => _window.Close();

        buttons.Children.Add(viewBtn);
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);

        _window.Content = root;
    }

    /// <summary>
    /// 在 UI 线程弹出提醒。已有弹窗未关闭时不重复弹。
    /// </summary>
    public static void Show(IReadOnlyList<ExamItem> exams, DateTime? now = null)
    {
        if (exams == null || exams.Count == 0) return;
        if (_isShowing) return;

        AppEvents.InvokeOnUI(() =>
        {
            if (_isShowing) return;
            _isShowing = true;
            try
            {
                var dialog = new NewExamsAlertDialog(exams, now ?? CourseCalendarHelper.BeijingNow);
                dialog._window.ShowDialog();
            }
            finally
            {
                _isShowing = false;
            }
        });
    }
}
