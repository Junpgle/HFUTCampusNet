import SwiftUI

/// 原生 SwiftUI 动效系统（参考 WearBar 的轻量级动效架构）。
/// 遵循节能与无障碍原则：不使用常驻 60fps TimelineView，所有动效均响应系统「减少动态效果」设置。
@available(macOS 13.0, *)
public enum CampusMotion {
    public static let snappy = Animation.spring(response: 0.32, dampingFraction: 0.82)
    public static let smooth = Animation.spring(response: 0.44, dampingFraction: 0.86)
    public static let cardEntrance = Animation.spring(response: 0.48, dampingFraction: 0.84)
    public static let gauge = Animation.spring(response: 0.65, dampingFraction: 0.82)
    public static let barGrow = Animation.timingCurve(0.22, 1.0, 0.36, 1.0, duration: 0.68)
    public static let barRedraw = Animation.timingCurve(0.22, 1.0, 0.36, 1.0, duration: 0.48)

    public static func staggerDelay(index: Int, step: Double = 0.045, maxIndex: Int = 8) -> Double {
        let clamped = max(0, min(index, maxIndex))
        return Double(clamped) * step
    }
}

@available(macOS 13.0, *)
private struct CampusStaggeredAppearModifier: ViewModifier {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var appeared = false

    let index: Int
    let yOffset: CGFloat

    func body(content: Content) -> some View {
        content
            .opacity(reduceMotion || appeared ? 1 : 0)
            .offset(y: reduceMotion || appeared ? 0 : yOffset)
            .scaleEffect(reduceMotion || appeared ? 1 : 0.985)
            .onAppear {
                guard !appeared else { return }
                if reduceMotion {
                    appeared = true
                } else {
                    withAnimation(CampusMotion.cardEntrance.delay(CampusMotion.staggerDelay(index: index))) {
                        appeared = true
                    }
                }
            }
    }
}

@available(macOS 13.0, *)
private struct CampusHoverLiftModifier: ViewModifier {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var isHovered = false

    let scale: CGFloat
    let yOffset: CGFloat
    let accent: Color?
    let cornerRadius: CGFloat

    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
        content
            .overlay(
                shape
                    .stroke((accent ?? .clear).opacity(accent != nil && isHovered ? 0.28 : 0), lineWidth: 1)
                    .allowsHitTesting(false)
            )
            .scaleEffect(!reduceMotion && isHovered ? scale : 1)
            .offset(y: !reduceMotion && isHovered ? yOffset : 0)
            .animation(CampusMotion.snappy, value: isHovered)
            .onHover { hovering in
                if reduceMotion {
                    isHovered = hovering
                } else {
                    withAnimation(CampusMotion.snappy) {
                        isHovered = hovering
                    }
                }
            }
    }
}

@available(macOS 13.0, *)
public extension View {
    func campusStaggeredAppear(index: Int, yOffset: CGFloat = 12) -> some View {
        modifier(CampusStaggeredAppearModifier(index: index, yOffset: yOffset))
    }

    func campusHoverLift(
        scale: CGFloat = 1.015,
        yOffset: CGFloat = -1.5,
        accent: Color? = nil,
        cornerRadius: CGFloat = 18
    ) -> some View {
        modifier(
            CampusHoverLiftModifier(
                scale: scale,
                yOffset: yOffset,
                accent: accent,
                cornerRadius: cornerRadius
            )
        )
    }

    func campusNumeric<Value: Equatable>(value: Value) -> some View {
        self
            .contentTransition(.numericText())
            .animation(CampusMotion.snappy, value: value)
    }
}

/// 呼吸脉冲状态圆点（用于在线网速、认证检测与正在上课提示）。
@available(macOS 13.0, *)
public struct CampusPulsingStatusDot: View {
    public let color: Color
    public let isPulsing: Bool
    public var size: CGFloat = 7

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var pulseActive = false

    public init(color: Color, isPulsing: Bool, size: CGFloat = 7) {
        self.color = color
        self.isPulsing = isPulsing
        self.size = size
    }

    public var body: some View {
        ZStack {
            if isPulsing && !reduceMotion {
                Circle()
                    .fill(color.opacity(pulseActive ? 0 : 0.45))
                    .frame(width: size, height: size)
                    .scaleEffect(pulseActive ? 2.1 : 1.0)
            }
            Circle()
                .fill(color)
                .frame(width: size, height: size)
        }
        .frame(width: size, height: size)
        .onAppear {
            updatePulse()
        }
        .onChange(of: isPulsing) { _ in
            updatePulse()
        }
        .onChange(of: reduceMotion) { _ in
            updatePulse()
        }
    }

    private func updatePulse() {
        if isPulsing && !reduceMotion {
            pulseActive = false
            withAnimation(.easeOut(duration: 1.25).repeatForever(autoreverses: false)) {
                pulseActive = true
            }
        } else {
            withAnimation(.easeOut(duration: 0.2)) {
                pulseActive = false
            }
        }
    }
}

/// 平滑弹性生长的进度条胶囊（从 0 弹性展开，数据变化时自动过渡）。
@available(macOS 13.0, *)
public struct CampusAnimatedProgressBar: View {
    public let ratio: Double
    public let tint: Color
    public var height: CGFloat = 8
    public var delay: Double = 0.08

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var animatedRatio: Double = 0

    public init(ratio: Double, tint: Color, height: CGFloat = 8, delay: Double = 0.08) {
        self.ratio = ratio
        self.tint = tint
        self.height = height
        self.delay = delay
    }

    public var body: some View {
        let clamped = ratio.isFinite ? max(0, min(1, ratio)) : 0
        GeometryReader { geo in
            ZStack(alignment: .leading) {
                Capsule().fill(Color.primary.opacity(0.08))
                Capsule()
                    .fill(
                        LinearGradient(
                            colors: [tint.opacity(0.85), tint],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                    .frame(width: max(0, geo.size.width * (reduceMotion ? clamped : animatedRatio)))
            }
        }
        .frame(height: height)
        .onAppear {
            if reduceMotion {
                animatedRatio = clamped
            } else {
                animatedRatio = 0
                withAnimation(CampusMotion.gauge.delay(delay)) {
                    animatedRatio = clamped
                }
            }
        }
        .onChange(of: ratio) { newValue in
            let target = newValue.isFinite ? max(0, min(1, newValue)) : 0
            if reduceMotion {
                animatedRatio = target
            } else {
                withAnimation(CampusMotion.gauge) {
                    animatedRatio = target
                }
            }
        }
        .onChange(of: reduceMotion) { newValue in
            if newValue {
                animatedRatio = clamped
            }
        }
    }
}
