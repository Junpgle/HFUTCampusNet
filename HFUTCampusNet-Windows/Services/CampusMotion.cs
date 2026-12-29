using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 原生 WPF 动效系统（1:1 复刻 macOS CampusMotion.swift）。
/// 遵循节能与无障碍原则：不使用常驻 60fps 定时器，所有动效均响应系统「减少动态效果」设置（SystemParameters.ClientAreaAnimation）。
/// </summary>
public static class CampusMotion
{
    public static bool ReduceMotion
    {
        get
        {
            try
            {
                return !SystemParameters.ClientAreaAnimation;
            }
            catch
            {
                return false;
            }
        }
    }

    public static readonly Duration SnappyDuration = new(TimeSpan.FromMilliseconds(280));
    public static readonly Duration SmoothDuration = new(TimeSpan.FromMilliseconds(380));
    public static readonly Duration CardEntranceDuration = new(TimeSpan.FromMilliseconds(420));
    public static readonly Duration GaugeDuration = new(TimeSpan.FromMilliseconds(580));
    public static readonly Duration BarGrowDuration = new(TimeSpan.FromMilliseconds(680));
    public static readonly Duration BarRedrawDuration = new(TimeSpan.FromMilliseconds(480));

    public static IEasingFunction SnappyEase { get; } = CreateFrozenEase(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static IEasingFunction SmoothEase { get; } = CreateFrozenEase(new QuarticEase { EasingMode = EasingMode.EaseOut });
    public static IEasingFunction EntranceEase { get; } = CreateFrozenEase(new QuinticEase { EasingMode = EasingMode.EaseOut });
    public static IEasingFunction BarEase { get; } = CreateFrozenEase(new QuarticEase { EasingMode = EasingMode.EaseOut });
    public static IEasingFunction SpringEase { get; } = CreateFrozenEase(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.28 });

    private static IEasingFunction CreateFrozenEase(Freezable ease)
    {
        if (ease.CanFreeze) ease.Freeze();
        return (IEasingFunction)ease;
    }

    public static double StaggerDelay(int index, double stepSeconds = 0.045, int maxIndex = 8)
    {
        int clamped = Math.Clamp(index, 0, Math.Max(0, maxIndex));
        return clamped * stepSeconds;
    }

    /// <summary>
    /// 在元素 RenderTransform 上复用或挂载 (ScaleTransform, TranslateTransform) 组合，避免入场动画与悬停动画互相覆盖。
    /// </summary>
    public static (ScaleTransform Scale, TranslateTransform Translate) EnsureMotionTransforms(FrameworkElement element, Point? origin = null)
    {
        element.RenderTransformOrigin = origin ?? new Point(0.5, 0.5);

        if (element.RenderTransform is TransformGroup group
            && group.Children.Count >= 2
            && group.Children[0] is ScaleTransform existingScale
            && group.Children[1] is TranslateTransform existingTranslate)
        {
            return (existingScale, existingTranslate);
        }

        var scale = new ScaleTransform(1.0, 1.0);
        var translate = new TranslateTransform(0.0, 0.0);
        var newGroup = new TransformGroup();
        newGroup.Children.Add(scale);
        newGroup.Children.Add(translate);
        element.RenderTransform = newGroup;
        return (scale, translate);
    }

    /// <summary>
    /// 安全的单属性 Double 动画：
    /// 1) 立即写入起始值，避免 [0, beginTime) 延迟期内闪现终态后瞬移回起点；
    /// 2) 动画期间保持 HoldEnd 绝不回跳；
    /// 3) 完成时写入最终基础值并立即 BeginAnimation(prop, null) 解除锁定。
    /// </summary>
    public static void AnimateDouble(
        IAnimatable target,
        DependencyProperty prop,
        double from,
        double to,
        Duration duration,
        TimeSpan beginTime,
        IEasingFunction ease,
        Action<double> setBaseValue)
    {
        setBaseValue(from);

        var anim = new DoubleAnimation(from, to, duration)
        {
            BeginTime = beginTime,
            EasingFunction = ease,
            FillBehavior = FillBehavior.HoldEnd
        };
        anim.Completed += (_, _) =>
        {
            setBaseValue(to);
            target.BeginAnimation(prop, null);
        };
        target.BeginAnimation(prop, anim);
    }

    /// <summary>
    /// 交错卡片入场动效（透明度 + 轻微上移 + 微缩放），对应 SwiftUI campusStaggeredAppear。
    /// </summary>
    public static void ApplyStaggeredAppear(FrameworkElement element, int index, double yOffset = 12)
    {
        if (ReduceMotion) return;

        var (scale, translate) = EnsureMotionTransforms(element);
        double delaySec = StaggerDelay(index);
        bool started = false;

        // 立即置为起始帧，避免首次绘制与 Loaded 之间出现终态闪烁
        element.Opacity = 0.0;
        scale.ScaleX = 0.985;
        scale.ScaleY = 0.985;
        translate.Y = yOffset;

        void Run()
        {
            if (started) return;
            started = true;

            var delay = TimeSpan.FromSeconds(delaySec);
            AnimateDouble(element, UIElement.OpacityProperty, 0.0, 1.0, CardEntranceDuration, delay, EntranceEase, v => element.Opacity = v);
            AnimateDouble(scale, ScaleTransform.ScaleXProperty, 0.985, 1.0, CardEntranceDuration, delay, EntranceEase, v => scale.ScaleX = v);
            AnimateDouble(scale, ScaleTransform.ScaleYProperty, 0.985, 1.0, CardEntranceDuration, delay, EntranceEase, v => scale.ScaleY = v);
            AnimateDouble(translate, TranslateTransform.YProperty, yOffset, 0.0, CardEntranceDuration, delay, EntranceEase, v => translate.Y = v);
        }

        if (element.IsLoaded)
            Run();
        else
            element.Loaded += (_, _) => Run();
    }

    /// <summary>
    /// 卡片悬停微浮高亮动效，对应 SwiftUI campusHoverLift。
    /// 关键防抖设计：若 element 为 Border 且含子元素，则保持外层静止仅负责稳定命中测试，
    /// 仅对内部 Child 施加 Scale/Translate 变换，彻底根治光标停在卡片底边时的反复弹跳抽搐。
    /// </summary>
    public static void ApplyHoverLift(
        FrameworkElement element,
        double scale = 1.015,
        double yOffset = -1.5,
        Color? accent = null,
        Border? strokeTarget = null)
    {
        FrameworkElement visualTarget = (element is Border container && container.Child is FrameworkElement inner)
            ? inner
            : element;

        var (scaleTf, translateTf) = EnsureMotionTransforms(visualTarget);
        var borderSurface = strokeTarget ?? (element is Border b ? LiquidGlassUI.TryGetGlassCardSurface(b) : null);
        Brush? normalBorder = null;
        Brush? hoverBorder = accent.HasValue ? LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(accent.Value, 76)) : null;

        element.MouseEnter += (_, _) =>
        {
            if (borderSurface != null && hoverBorder != null)
            {
                normalBorder = borderSurface.BorderBrush;
                borderSurface.BorderBrush = hoverBorder;
            }

            if (ReduceMotion)
            {
                scaleTf.ScaleX = 1.0;
                scaleTf.ScaleY = 1.0;
                translateTf.Y = 0.0;
                return;
            }

            scaleTf.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, SnappyDuration) { EasingFunction = SnappyEase });
            scaleTf.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, SnappyDuration) { EasingFunction = SnappyEase });
            translateTf.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(yOffset, SnappyDuration) { EasingFunction = SnappyEase });
        };

        element.MouseLeave += (_, _) =>
        {
            if (borderSurface != null && normalBorder != null)
            {
                borderSurface.BorderBrush = normalBorder;
                normalBorder = null;
            }

            if (ReduceMotion)
            {
                scaleTf.ScaleX = 1.0;
                scaleTf.ScaleY = 1.0;
                translateTf.Y = 0.0;
                return;
            }

            scaleTf.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, SnappyDuration) { EasingFunction = SnappyEase });
            scaleTf.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, SnappyDuration) { EasingFunction = SnappyEase });
            translateTf.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, SnappyDuration) { EasingFunction = SnappyEase });
        };
    }

    /// <summary>
    /// 轻量级淡入过渡（用于切回已缓存模块视图，避免外层与内层多重位移叠加）。
    /// </summary>
    public static void ApplyFadeTransition(FrameworkElement element, double fromOpacity = 0.0, int durationMs = 180)
    {
        if (ReduceMotion) return;
        AnimateDouble(
            element,
            UIElement.OpacityProperty,
            fromOpacity,
            1.0,
            new Duration(TimeSpan.FromMilliseconds(durationMs)),
            TimeSpan.Zero,
            SnappyEase,
            v => element.Opacity = v);
    }

    /// <summary>
    /// 模块 / Tab 切换时的轻柔淡入 + 上移过渡，对应 SwiftUI .transition(.opacity.combined(with: .offset(y: 6)))。
    /// </summary>
    public static void ApplyPageTransition(FrameworkElement element, double yOffset = 6)
    {
        if (ReduceMotion) return;

        var (_, translate) = EnsureMotionTransforms(element);
        var duration = new Duration(TimeSpan.FromMilliseconds(260));
        AnimateDouble(element, UIElement.OpacityProperty, 0.0, 1.0, duration, TimeSpan.Zero, SnappyEase, v => element.Opacity = v);
        AnimateDouble(translate, TranslateTransform.YProperty, yOffset, 0.0, duration, TimeSpan.Zero, SnappyEase, v => translate.Y = v);
    }

    /// <summary>
    /// 课程表切换教学周时的淡入 + 微缩放过渡，对应 SwiftUI .transition(.opacity.combined(with: .scale(scale: 0.99)))。
    /// </summary>
    public static void ApplyScaleFadeTransition(FrameworkElement element, double fromScale = 0.99)
    {
        if (ReduceMotion) return;

        var (scale, _) = EnsureMotionTransforms(element);
        var duration = new Duration(TimeSpan.FromMilliseconds(260));
        AnimateDouble(element, UIElement.OpacityProperty, 0.0, 1.0, duration, TimeSpan.Zero, SnappyEase, v => element.Opacity = v);
        AnimateDouble(scale, ScaleTransform.ScaleXProperty, fromScale, 1.0, duration, TimeSpan.Zero, SnappyEase, v => scale.ScaleX = v);
        AnimateDouble(scale, ScaleTransform.ScaleYProperty, fromScale, 1.0, duration, TimeSpan.Zero, SnappyEase, v => scale.ScaleY = v);
    }

    /// <summary>
    /// 轻量级数值文本更新过渡（对应 SwiftUI contentTransition(.numericText())）。
    /// </summary>
    public static void AnimateNumericChange(TextBlock textBlock)
    {
        if (ReduceMotion) return;
        var (_, translate) = EnsureMotionTransforms(textBlock);
        var duration = new Duration(TimeSpan.FromMilliseconds(180));
        AnimateDouble(textBlock, UIElement.OpacityProperty, 0.65, 1.0, duration, TimeSpan.Zero, SnappyEase, v => textBlock.Opacity = v);
        AnimateDouble(translate, TranslateTransform.YProperty, 3.0, 0.0, duration, TimeSpan.Zero, SnappyEase, v => translate.Y = v);
    }

    /// <summary>
    /// 侧边栏项等元素的平滑背景色过渡。
    /// </summary>
    public static void AnimateBackgroundColor(Border border, Color targetColor, int durationMs = 150)
    {
        var brush = border.Background as SolidColorBrush;
        if (brush == null || brush.IsFrozen)
        {
            var startColor = brush?.Color ?? Colors.Transparent;
            brush = new SolidColorBrush(startColor);
            border.Background = brush;
        }

        if (ReduceMotion)
        {
            brush.Color = targetColor;
            return;
        }

        brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetColor, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = SnappyEase
        });
    }
}

/// <summary>
/// 呼吸脉冲状态圆点（1:1 复刻 macOS CampusPulsingStatusDot）。
/// 用于在线网速、认证状态与正在上课提示；不可见/卸载时自动停止动画避免后台 GPU 空耗。
/// </summary>
public sealed class CampusPulsingStatusDot : Grid
{
    private readonly Ellipse _ring;
    private readonly Ellipse _core;
    private readonly ScaleTransform _ringScale;
    private Color _color;
    private bool _isPulsing;

    public Color DotColor => _color;
    public bool IsPulsing => _isPulsing;

    public CampusPulsingStatusDot(Color color, bool isPulsing, double size = 7.5)
    {
        _color = color;
        _isPulsing = isPulsing;

        Width = size;
        Height = size;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        ClipToBounds = false;

        _ringScale = new ScaleTransform(1.0, 1.0);
        _ring = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = LiquidGlassUI.FrozenBrush(color),
            Opacity = 0.0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _ringScale,
            IsHitTestVisible = false
        };

        _core = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = LiquidGlassUI.FrozenBrush(color),
            IsHitTestVisible = false
        };

        Children.Add(_ring);
        Children.Add(_core);

        Loaded += (_, _) => UpdatePulseAnimation();
        Unloaded += (_, _) => StopPulseAnimation();
    }

    public void Update(Color color, bool isPulsing)
    {
        bool colorChanged = _color != color;
        bool pulseChanged = _isPulsing != isPulsing;
        _color = color;
        _isPulsing = isPulsing;

        if (colorChanged)
        {
            var frozen = LiquidGlassUI.FrozenBrush(color);
            _ring.Fill = frozen;
            _core.Fill = frozen;
        }

        if (pulseChanged || colorChanged)
        {
            if (IsLoaded) UpdatePulseAnimation();
        }
    }

    private void UpdatePulseAnimation()
    {
        if (_isPulsing && !CampusMotion.ReduceMotion)
        {
            var duration = new Duration(TimeSpan.FromMilliseconds(1250));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();

            var scaleAnim = new DoubleAnimation(1.0, 2.1, duration)
            {
                EasingFunction = ease,
                RepeatBehavior = RepeatBehavior.Forever
            };
            var opacityAnim = new DoubleAnimation(0.45, 0.0, duration)
            {
                EasingFunction = ease,
                RepeatBehavior = RepeatBehavior.Forever
            };

            _ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            _ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            _ring.BeginAnimation(OpacityProperty, opacityAnim);
        }
        else
        {
            StopPulseAnimation();
        }
    }

    private void StopPulseAnimation()
    {
        _ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _ring.BeginAnimation(OpacityProperty, null);
        _ringScale.ScaleX = 1.0;
        _ringScale.ScaleY = 1.0;
        _ring.Opacity = 0.0;
    }
}
