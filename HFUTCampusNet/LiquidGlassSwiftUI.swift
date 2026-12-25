import SwiftUI
import AppKit

/// macOS 26/27 原生 SwiftUI Liquid Glass（液态玻璃）修饰符与组件，自动兼容 macOS 12–25。
@available(macOS 13.0, *)
public extension View {
    /// 应用液态玻璃卡片外观。交互式卡片在 macOS 26/27 上具备原生光标与点击玻璃高光响应。
    @ViewBuilder
    func liquidGlassCard(
        cornerRadius: CGFloat = 20,
        interactive: Bool = false,
        tint: Color? = nil
    ) -> some View {
        if #available(macOS 26.0, *) {
            let base: Glass = {
                var g: Glass = .regular
                if let tint = tint {
                    g = g.tint(tint)
                }
                if interactive {
                    g = g.interactive()
                }
                return g
            }()
            self.glassEffect(base, in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
        } else {
            self
                .background(
                    .ultraThinMaterial,
                    in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                )
                .overlay(
                    RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                        .strokeBorder(Color.primary.opacity(0.08), lineWidth: 0.8)
                )
        }
    }

    /// 应用液态玻璃胶囊外观。
    @ViewBuilder
    func liquidGlassPill(interactive: Bool = false, tint: Color? = nil) -> some View {
        if #available(macOS 26.0, *) {
            let base: Glass = {
                var g: Glass = .regular
                if let tint = tint {
                    g = g.tint(tint)
                }
                if interactive {
                    g = g.interactive()
                }
                return g
            }()
            self.glassEffect(base, in: Capsule())
        } else {
            self
                .background(.ultraThinMaterial, in: Capsule())
                .overlay(Capsule().strokeBorder(Color.primary.opacity(0.10), lineWidth: 0.8))
        }
    }

    /// 轻量内容行表面（遵循 macOS 26/27 HIG：Liquid Glass 仅用于导航/工具栏/KPI/悬浮控件，普通滚动行使用柔和平面卡片）。
    func contentCardSurface(cornerRadius: CGFloat = 14, tint: Color? = nil) -> some View {
        self
            .background(
                (tint ?? Color.primary.opacity(0.038)),
                in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
            )
            .overlay(
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(Color.primary.opacity(0.065), lineWidth: 0.6)
            )
    }

    /// 应用 macOS 26/27 原生玻璃按钮样式。
    @ViewBuilder
    func liquidGlassButton(prominent: Bool = false) -> some View {
        if #available(macOS 26.0, *) {
            if prominent {
                self.buttonStyle(.glassProminent)
            } else {
                self.buttonStyle(.glass)
            }
        } else {
            if prominent {
                self.buttonStyle(.borderedProminent)
            } else {
                self.buttonStyle(.bordered)
            }
        }
    }
}

/// 将相邻的液态玻璃元素放入同一渲染容器，实现 macOS 26/27 原生玻璃融合与批处理优化。
@available(macOS 13.0, *)
public struct LiquidGlassGroup<Content: View>: View {
    private let spacing: CGFloat
    private let content: () -> Content

    public init(spacing: CGFloat = 12, @ViewBuilder content: @escaping () -> Content) {
        self.spacing = spacing
        self.content = content
    }

    public var body: some View {
        if #available(macOS 26.0, *) {
            GlassEffectContainer(spacing: spacing) {
                content()
            }
        } else {
            content()
        }
    }
}

/// 底部浮动液态玻璃提示胶囊（Toast）。
@available(macOS 13.0, *)
public struct LiquidGlassToastView: View {
    public let message: String
    public let isError: Bool

    public init(message: String, isError: Bool = false) {
        self.message = message
        self.isError = isError
    }

    public var body: some View {
        HStack(spacing: 8) {
            Image(systemName: isError ? "exclamationmark.triangle.fill" : "checkmark.circle.fill")
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(isError ? Color.orange : Color.green)
            Text(message)
                .font(.system(size: 12.5, weight: .medium))
                .foregroundStyle(.primary)
                .lineLimit(2)
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 10)
        .liquidGlassPill(interactive: false, tint: isError ? Color.orange.opacity(0.18) : nil)
        .shadow(color: Color.black.opacity(0.18), radius: 14, y: 6)
    }
}

/// 统一风格的液态玻璃搜索框（用于空教室、图书馆、教材搜索等处）。
@available(macOS 13.0, *)
public struct LiquidGlassSearchBar: View {
    public let placeholder: String
    @Binding public var text: String
    public var onSubmit: (() -> Void)?

    public init(placeholder: String, text: Binding<String>, onSubmit: (() -> Void)? = nil) {
        self.placeholder = placeholder
        self._text = text
        self.onSubmit = onSubmit
    }

    public var body: some View {
        HStack(spacing: 7) {
            Image(systemName: "magnifyingglass")
                .font(.system(size: 12, weight: .medium))
                .foregroundStyle(.secondary)
            TextField(placeholder, text: $text)
                .textFieldStyle(.plain)
                .font(.system(size: 12.5))
                .onSubmit { onSubmit?() }
            if !text.isEmpty {
                Button {
                    text = ""
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 12))
                        .foregroundStyle(.tertiary)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 5.5)
        .liquidGlassCard(cornerRadius: 10)
    }
}

/// 统一的柔和氛围背景（让液态玻璃卡片透出细腻光影层次）。
@available(macOS 13.0, *)
public struct CampusAmbientBackground: View {
    public init() {}

    public var body: some View {
        ZStack {
            Color(nsColor: .windowBackgroundColor)
            LinearGradient(
                colors: [
                    Color.accentColor.opacity(0.08),
                    Color.clear,
                    Color.teal.opacity(0.05)
                ],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            RadialGradient(
                colors: [Color.blue.opacity(0.07), Color.clear],
                center: .topTrailing,
                startRadius: 40,
                endRadius: 520
            )
        }
        .ignoresSafeArea()
    }
}
