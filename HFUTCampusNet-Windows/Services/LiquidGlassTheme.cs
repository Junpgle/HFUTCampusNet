using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 极简液态玻璃柱状图数据点（供「用量统计」与「综合画像」共享，1:1 对齐 LiquidGlassBarDatum）。
/// </summary>
public sealed record LiquidGlassBarDatum(string Label, double Value, string ValueText);

/// <summary>
/// macOS 3.0 Liquid Glass 风格的 WPF 公共 UI 组件库。
/// 全部配色动态读取 ThemeManager，自动适配 Windows 10/11 深浅主题。
/// </summary>
public static class LiquidGlassUI
{
    public const string IconFontFamilyName = "Segoe Fluent Icons, Segoe MDL2 Assets";
    private static readonly FontFamily IconFont = new(IconFontFamilyName);

    public static SolidColorBrush FrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    public static Color WithAlpha(Color color, byte alpha) =>
        Color.FromArgb(alpha, color.R, color.G, color.B);

    /// <summary>
    /// 创建柔和渐变氛围背景层（不拦截鼠标事件）。
    /// </summary>
    public static Grid CreateAmbientBackground()
    {
        var root = new Grid
        {
            Background = ThemeManager.Shared.WindowBackground,
            IsHitTestVisible = false
        };

        root.Children.Add(new Border
        {
            Background = ThemeManager.Shared.AmbientOverlayBrush,
            IsHitTestVisible = false
        });

        var radial = new RadialGradientBrush
        {
            Center = new Point(0.92, 0.08),
            GradientOrigin = new Point(0.92, 0.08),
            RadiusX = 0.55,
            RadiusY = 0.65
        };
        radial.GradientStops.Add(new GradientStop(
            WithAlpha(ThemeManager.Shared.ColorBlue, ThemeManager.Shared.IsDarkTheme ? (byte)24 : (byte)16), 0.0));
        radial.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
        radial.Freeze();

        root.Children.Add(new Border
        {
            Background = radial,
            IsHitTestVisible = false
        });

        return root;
    }

    public static TextBlock CreateIcon(string glyph, double size = 14, Brush? foreground = null)
    {
        return new TextBlock
        {
            Text = glyph,
            FontFamily = IconFont,
            FontSize = size,
            Foreground = foreground ?? ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    /// <summary>
    /// 让 Border 始终呈现真实胶囊圆角（min(Width, Height) / 2），避免 WPF 大 CornerRadius 缩放出椭圆变形。
    /// </summary>
    public static Border ApplyCapsuleRadius(Border border, double initialRadius = 10)
    {
        border.CornerRadius = new CornerRadius(initialRadius);
        border.SizeChanged += (_, e) =>
        {
            double r = Math.Min(e.NewSize.Width, e.NewSize.Height) / 2.0;
            if (r > 0 && Math.Abs(border.CornerRadius.TopLeft - r) > 0.25)
            {
                border.CornerRadius = new CornerRadius(r);
            }
        };
        return border;
    }

    /// <summary>
    /// 创建 Liquid Glass 主卡片（用于 Hero、KPI、工具容器、推荐栏）。
    /// 将阴影分离到底层独立 Border，避免子树文字被软件栅格化而失去 ClearType 清晰度。
    /// </summary>
    public static Border CreateGlassCard(
        UIElement child,
        double cornerRadius = 18,
        Thickness? padding = null,
        Color? tint = null,
        bool interactive = false)
    {
        var bg = tint.HasValue
            ? FrozenBrush(tint.Value)
            : ThemeManager.Shared.GlassCardBackground;

        var bgSurface = new Border
        {
            CornerRadius = new CornerRadius(cornerRadius),
            Background = bg,
            BorderBrush = ThemeManager.Shared.GlassCardBorder,
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                BlurRadius = ThemeManager.Shared.IsDarkTheme ? 18 : 16,
                ShadowDepth = 3,
                Opacity = ThemeManager.Shared.IsDarkTheme ? 0.28 : 0.06,
                Color = Colors.Black
            }
        };

        var contentHost = new Border
        {
            Child = child,
            Padding = padding ?? new Thickness(18),
            Background = Brushes.Transparent
        };

        var root = new Grid();
        root.Children.Add(bgSurface);
        root.Children.Add(contentHost);

        var border = new Border
        {
            Child = root,
            Background = Brushes.Transparent,
            SnapsToDevicePixels = true
        };

        if (interactive)
        {
            border.Cursor = Cursors.Hand;
            border.MouseEnter += (_, _) =>
            {
                if (!tint.HasValue)
                    bgSurface.Background = ThemeManager.Shared.GlassCardHoverBackground;
                bgSurface.BorderBrush = FrozenBrush(WithAlpha(ThemeManager.Shared.ColorBlue, 90));
            };
            border.MouseLeave += (_, _) =>
            {
                bgSurface.Background = bg;
                bgSurface.BorderBrush = ThemeManager.Shared.GlassCardBorder;
            };
        }

        return border;
    }

    /// <summary>
    /// 创建轻量平面内容卡片（用于滚动列表行，避免过多阴影开销）。
    /// </summary>
    public static Border CreateContentCard(
        UIElement child,
        double cornerRadius = 12,
        Thickness? padding = null,
        Color? tint = null)
    {
        return new Border
        {
            Child = child,
            CornerRadius = new CornerRadius(cornerRadius),
            Padding = padding ?? new Thickness(14, 10, 14, 10),
            Background = tint.HasValue ? FrozenBrush(tint.Value) : ThemeManager.Shared.ContentCardBackground,
            BorderBrush = ThemeManager.Shared.ContentCardBorder,
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true
        };
    }

    /// <summary>
    /// 创建彩色半透明胶囊标签。
    /// </summary>
    public static Border CreatePillBadge(string text, Color accentColor, bool showDot = false, double fontSize = 11)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (showDot)
        {
            row.Children.Add(new Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                Fill = FrozenBrush(accentColor),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = FrozenBrush(accentColor),
            VerticalAlignment = VerticalAlignment.Center
        });

        var badge = new Border
        {
            Child = row,
            Padding = new Thickness(9, 3, 9, 3),
            Background = FrozenBrush(WithAlpha(accentColor, ThemeManager.Shared.IsDarkTheme ? (byte)42 : (byte)28)),
            VerticalAlignment = VerticalAlignment.Center
        };
        return ApplyCapsuleRadius(badge, initialRadius: 10);
    }

    /// <summary>
    /// 创建统一风格圆角玻璃按钮。
    /// </summary>
    public static Button CreateGlassButton(
        string text,
        string? iconGlyph = null,
        bool prominent = false,
        Color? tint = null,
        bool compact = false)
    {
        var accent = tint ?? ThemeManager.Shared.ColorBlue;
        var fg = prominent ? Brushes.White : (tint.HasValue ? FrozenBrush(tint.Value) : ThemeManager.Shared.TextPrimary);
        var bg = prominent
            ? FrozenBrush(accent)
            : (tint.HasValue
                ? FrozenBrush(WithAlpha(tint.Value, ThemeManager.Shared.IsDarkTheme ? (byte)36 : (byte)22))
                : ThemeManager.Shared.GlassCardBackground);
        var borderBrush = prominent
            ? FrozenBrush(accent)
            : (tint.HasValue
                ? FrozenBrush(WithAlpha(tint.Value, 90))
                : ThemeManager.Shared.GlassCardBorder);

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!string.IsNullOrEmpty(iconGlyph))
        {
            content.Children.Add(new TextBlock
            {
                Text = iconGlyph,
                FontFamily = IconFont,
                FontSize = compact ? 11.5 : 12.5,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = string.IsNullOrEmpty(text) ? new Thickness(0) : new Thickness(0, 0, 6, 0)
            });
        }

        if (!string.IsNullOrEmpty(text))
        {
            content.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = compact ? 11.5 : 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var btn = new Button
        {
            Content = content,
            Background = bg,
            Foreground = fg,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            Padding = compact ? new Thickness(10, 4, 10, 4) : new Thickness(13, 6, 13, 6),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };

        btn.Template = BuildRoundedButtonTemplate(compact ? 8 : 10);
        return btn;
    }

    private static ControlTemplate BuildRoundedButtonTemplate(double radius)
    {
        var template = new ControlTemplate(typeof(Button));
        var gridFactory = new FrameworkElementFactory(typeof(Grid));

        var borderFactory = new FrameworkElementFactory(typeof(Border), "Surface");
        borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderBrushProperty));
        borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderThicknessProperty));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));

        var overlayFactory = new FrameworkElementFactory(typeof(Border), "HoverOverlay");
        overlayFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        overlayFactory.SetValue(Border.BackgroundProperty, ThemeManager.Shared.IsDarkTheme
            ? FrozenBrush(Color.FromArgb(26, 255, 255, 255))
            : FrozenBrush(Color.FromArgb(14, 0, 0, 0)));
        overlayFactory.SetValue(UIElement.OpacityProperty, 0.0);
        overlayFactory.SetValue(UIElement.IsHitTestVisibleProperty, false);

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        contentFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contentFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

        gridFactory.AppendChild(borderFactory);
        gridFactory.AppendChild(overlayFactory);
        gridFactory.AppendChild(contentFactory);
        template.VisualTree = gridFactory;

        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0, "HoverOverlay"));
        template.Triggers.Add(hoverTrigger);

        var pressedTrigger = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
        pressedTrigger.Setters.Add(new Setter(Border.BackgroundProperty,
            ThemeManager.Shared.IsDarkTheme
                ? FrozenBrush(Color.FromArgb(48, 255, 255, 255))
                : FrozenBrush(Color.FromArgb(28, 0, 0, 0)),
            "HoverOverlay"));
        pressedTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0, "HoverOverlay"));
        template.Triggers.Add(pressedTrigger);

        var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48));
        template.Triggers.Add(disabledTrigger);

        return template;
    }

    public static Button CreateLinkButton(string text)
    {
        var btn = new Button
        {
            Content = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = FrozenBrush(ThemeManager.Shared.ColorBlue)
            },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 1, 2, 1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };

        var tpl = new ControlTemplate(typeof(Button));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        tpl.VisualTree = cp;
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
        tpl.Triggers.Add(disabled);
        btn.Template = tpl;
        return btn;
    }

    /// <summary>
    /// 苹果风圆角分段选择器（真实胶囊底轨 + 无文字模糊的独立高亮滑块卡片）。
    /// </summary>
    public static Border CreateSegmentedControl(string[] labels, int selectedIndex, Action<int> onChanged)
    {
        var track = new Border
        {
            Background = ThemeManager.Shared.SegmentTrackBackground,
            BorderBrush = ThemeManager.Shared.GlassCardBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true
        };
        ApplyCapsuleRadius(track, initialRadius: 14);

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var bgPills = new List<Border>();
        var labelBlocks = new List<TextBlock>();

        void UpdateStyles(int activeIdx)
        {
            for (int i = 0; i < bgPills.Count; i++)
            {
                bool active = i == activeIdx;
                bgPills[i].Background = active ? ThemeManager.Shared.SegmentActiveBackground : Brushes.Transparent;
                bgPills[i].Effect = active
                    ? new DropShadowEffect
                    {
                        BlurRadius = 6,
                        ShadowDepth = 1,
                        Opacity = ThemeManager.Shared.IsDarkTheme ? 0.35 : 0.12,
                        Color = Colors.Black
                    }
                    : null;

                var tb = labelBlocks[i];
                tb.Foreground = active ? ThemeManager.Shared.TextPrimary : ThemeManager.Shared.TextSecondary;
                tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
            }
        }

        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            var bgPill = new Border
            {
                IsHitTestVisible = false,
                SnapsToDevicePixels = true
            };
            ApplyCapsuleRadius(bgPill, initialRadius: 11);

            var tb = new TextBlock
            {
                Text = labels[i],
                FontSize = 12,
                Margin = new Thickness(13, 4.5, 13, 4.5),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var seg = new Grid
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            seg.Children.Add(bgPill);
            seg.Children.Add(tb);

            seg.MouseLeftButtonUp += (_, _) =>
            {
                UpdateStyles(idx);
                onChanged(idx);
            };
            bgPills.Add(bgPill);
            labelBlocks.Add(tb);
            panel.Children.Add(seg);
        }

        UpdateStyles(Math.Clamp(selectedIndex, 0, Math.Max(0, labels.Length - 1)));
        track.Child = panel;
        return track;
    }

    /// <summary>
    /// 统一风格 Liquid Glass 搜索栏（带放大镜图标、占位符、清除按钮）。
    /// </summary>
    public static Border CreateSearchBar(string placeholder, string initialText, Action<string> onChanged, Action? onSubmit = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchIcon = CreateIcon("\uE721", 12, ThemeManager.Shared.TextSecondary);
        searchIcon.Margin = new Thickness(0, 0, 7, 0);
        Grid.SetColumn(searchIcon, 0);
        grid.Children.Add(searchIcon);

        var inputGrid = new Grid();
        var placeholderTb = new TextBlock
        {
            Text = placeholder,
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(initialText) ? Visibility.Visible : Visibility.Collapsed
        };

        var tb = new TextBox
        {
            Text = initialText,
            FontSize = 12.5,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Foreground = ThemeManager.Shared.TextPrimary,
            CaretBrush = ThemeManager.Shared.TextPrimary,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        var clearBtn = new Button
        {
            Content = CreateIcon("\uE711", 10, ThemeManager.Shared.TextMuted),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 2, 0, 2),
            Cursor = Cursors.Hand,
            Visibility = string.IsNullOrEmpty(initialText) ? Visibility.Collapsed : Visibility.Visible,
            VerticalAlignment = VerticalAlignment.Center
        };

        var clearTpl = new ControlTemplate(typeof(Button));
        clearTpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        clearBtn.Template = clearTpl;

        tb.TextChanged += (_, _) =>
        {
            bool empty = string.IsNullOrEmpty(tb.Text);
            placeholderTb.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            clearBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            onChanged(tb.Text);
        };
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) onSubmit?.Invoke();
        };
        clearBtn.Click += (_, _) =>
        {
            tb.Text = string.Empty;
            tb.Focus();
        };

        inputGrid.Children.Add(placeholderTb);
        inputGrid.Children.Add(tb);
        Grid.SetColumn(inputGrid, 1);
        grid.Children.Add(inputGrid);

        Grid.SetColumn(clearBtn, 2);
        grid.Children.Add(clearBtn);

        return new Border
        {
            Child = grid,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 5.5, 9, 5.5),
            Background = ThemeManager.Shared.GlassCardBackground,
            BorderBrush = ThemeManager.Shared.GlassCardBorder,
            BorderThickness = new Thickness(1),
            Tag = tb
        };
    }

    /// <summary>
    /// 极简液态玻璃柱状图卡片（无噪点网格线、圆角渐变柱、顶部数值、底部标签）。
    /// </summary>
    public static Border CreateBarChartCard(string title, IReadOnlyList<LiquidGlassBarDatum> data, Color accentColor)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 14)
        });

        if (data.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "暂无统计数据",
                FontSize = 12.5,
                Foreground = ThemeManager.Shared.TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 48, 0, 48)
            });
        }
        else
        {
            double maxVal = Math.Max(0.01, data.Max(d => d.Value));
            var barGrid = new Grid { Height = 158 };
            for (int i = 0; i < data.Count; i++)
            {
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            var barBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0.5, 0),
                EndPoint = new Point(0.5, 1)
            };
            barBrush.GradientStops.Add(new GradientStop(accentColor, 0));
            barBrush.GradientStops.Add(new GradientStop(WithAlpha(accentColor, 140), 1));
            barBrush.Freeze();

            for (int i = 0; i < data.Count; i++)
            {
                var item = data[i];
                double ratio = Math.Clamp(item.Value / maxVal, 0.03, 1.0);
                double barH = Math.Max(6, ratio * 114);

                var col = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(4, 0, 4, 0)
                };
                col.Children.Add(new TextBlock
                {
                    Text = item.ValueText,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextSecondary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 0, 5)
                });
                col.Children.Add(new Border
                {
                    Height = barH,
                    MaxWidth = 42,
                    CornerRadius = new CornerRadius(6),
                    Background = barBrush,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    ToolTip = $"{item.Label}: {item.ValueText}"
                });
                col.Children.Add(new TextBlock
                {
                    Text = item.Label,
                    FontSize = 10.5,
                    Foreground = ThemeManager.Shared.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 6, 0, 0)
                });

                Grid.SetColumn(col, i);
                barGrid.Children.Add(col);
            }

            stack.Children.Add(barGrid);
        }

        return CreateGlassCard(stack, cornerRadius: 18, padding: new Thickness(18));
    }

    public static Border CreateKpiCard(string title, string value, Color accentColor)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 6)
        });
        stack.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 21,
            FontWeight = FontWeights.Bold,
            Foreground = FrozenBrush(accentColor),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        return CreateGlassCard(stack, cornerRadius: 16, padding: new Thickness(16));
    }

    public static StackPanel CreateProgressRow(string title, string valueText, double ratio, Color tint, double barHeight = 8)
    {
        double clamped = Math.Clamp(ratio, 0.0, 1.0);
        var stack = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var left = new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextPrimary
        };
        var right = new TextBlock
        {
            Text = valueText,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(right, Dock.Right);
        header.Children.Add(right);
        header.Children.Add(left);
        stack.Children.Add(header);

        var track = new Border
        {
            Height = barHeight,
            CornerRadius = new CornerRadius(barHeight / 2.0),
            Background = ThemeManager.Shared.PillBackground,
            ClipToBounds = true
        };
        var fill = new Border
        {
            Height = barHeight,
            CornerRadius = new CornerRadius(barHeight / 2.0),
            Background = FrozenBrush(tint),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        track.Child = fill;
        track.SizeChanged += (_, _) =>
        {
            fill.Width = clamped > 0 ? Math.Max(barHeight, track.ActualWidth * clamped) : 0;
        };
        stack.Children.Add(track);
        return stack;
    }

    /// <summary>
    /// 现代 iOS/macOS 风格的滑动开关（Toggle Switch）。
    /// </summary>
    public static CheckBox CreateToggleSwitch(bool isChecked, Action<bool> onChanged)
    {
        var cb = new CheckBox
        {
            IsChecked = isChecked,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };

        var tpl = new ControlTemplate(typeof(CheckBox));
        var track = new FrameworkElementFactory(typeof(Border), "Track");
        track.SetValue(FrameworkElement.WidthProperty, 36.0);
        track.SetValue(FrameworkElement.HeightProperty, 20.0);
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        track.SetValue(Border.BackgroundProperty, ThemeManager.Shared.IsDarkTheme
            ? FrozenBrush(Color.FromRgb(72, 76, 90))
            : FrozenBrush(Color.FromRgb(210, 214, 222)));
        track.SetValue(Border.PaddingProperty, new Thickness(2));

        var thumb = new FrameworkElementFactory(typeof(Ellipse), "Thumb");
        thumb.SetValue(FrameworkElement.WidthProperty, 16.0);
        thumb.SetValue(FrameworkElement.HeightProperty, 16.0);
        thumb.SetValue(Shape.FillProperty, Brushes.White);
        thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        thumb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

        track.AppendChild(thumb);
        tpl.VisualTree = track;

        var checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, FrozenBrush(ThemeManager.Shared.ColorBlue), "Track"));
        checkedTrigger.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "Thumb"));
        tpl.Triggers.Add(checkedTrigger);

        var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
        tpl.Triggers.Add(disabledTrigger);

        cb.Template = tpl;
        cb.Checked += (_, _) => onChanged(true);
        cb.Unchecked += (_, _) => onChanged(false);
        return cb;
    }

    public static Border CreateEmptyHintCard(string iconGlyph, string text, string? actionTitle = null, Action? onAction = null)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(CreateIcon(iconGlyph, 18, ThemeManager.Shared.TextSecondary));
        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 13,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 14, 0),
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrEmpty(actionTitle) && onAction != null)
        {
            var btn = CreateGlassButton(actionTitle, prominent: true, compact: true);
            btn.Click += (_, _) => onAction();
            row.Children.Add(btn);
        }

        return CreateGlassCard(row, cornerRadius: 16, padding: new Thickness(22));
    }

    public static Border CreateToastPill(string message, bool isError)
    {
        var accent = isError ? ThemeManager.Shared.ColorOrange : ThemeManager.Shared.ColorGreen;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(CreateIcon(isError ? "\uE7BA" : "\uE73E", 13.5, FrozenBrush(accent)));
        row.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextPrimary,
            Margin = new Thickness(8, 0, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 520,
            VerticalAlignment = VerticalAlignment.Center
        });

        var bgSurface = new Border
        {
            Background = ThemeManager.Shared.IsDarkTheme
                ? FrozenBrush(Color.FromArgb(242, 42, 45, 58))
                : FrozenBrush(Color.FromArgb(248, 255, 255, 255)),
            BorderBrush = FrozenBrush(WithAlpha(accent, isError ? (byte)110 : (byte)80)),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            SnapsToDevicePixels = true,
            Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 6,
                Opacity = ThemeManager.Shared.IsDarkTheme ? 0.45 : 0.18,
                Color = Colors.Black
            }
        };
        ApplyCapsuleRadius(bgSurface, initialRadius: 18);

        var contentHost = new Border
        {
            Child = row,
            Padding = new Thickness(16, 10, 16, 10),
            Background = Brushes.Transparent
        };

        var root = new Grid();
        root.Children.Add(bgSurface);
        root.Children.Add(contentHost);

        return new Border
        {
            Child = root,
            Background = Brushes.Transparent
        };
    }
}
