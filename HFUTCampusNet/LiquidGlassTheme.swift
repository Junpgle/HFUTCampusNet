import Foundation
import AppKit

/// macOS 26/27 原生 Liquid Glass（液态玻璃）表面视图封装，自动兼容 macOS 12–25（NSVisualEffectView 回退）。
/// **重要**：所有子视图必须添加到 `glassContentView`，切勿直接添加到 `NSGlassEffectView` 本身。
public final class LiquidGlassSurfaceView: NSView {
    public let glassContentView: NSView
    private var glassEffectView: NSView?
    private var fallbackVisualEffectView: NSVisualEffectView?

    public var cornerRadius: CGFloat {
        didSet { applyAppearance() }
    }

    public var tintColor: NSColor? {
        didSet { applyAppearance() }
    }

    public var isInteractive: Bool {
        didSet { applyAppearance() }
    }

    public var isClear: Bool {
        didSet { applyAppearance() }
    }

    public init(
        frame: NSRect = .zero,
        cornerRadius: CGFloat = 16,
        tintColor: NSColor? = nil,
        isInteractive: Bool = false,
        isClear: Bool = false
    ) {
        self.glassContentView = NSView(frame: NSRect(origin: .zero, size: frame.size))
        self.cornerRadius = cornerRadius
        self.tintColor = tintColor
        self.isInteractive = isInteractive
        self.isClear = isClear
        super.init(frame: frame)
        setup()
    }

    required init?(coder: NSCoder) {
        self.glassContentView = NSView(frame: .zero)
        self.cornerRadius = 16
        self.tintColor = nil
        self.isInteractive = false
        self.isClear = false
        super.init(coder: coder)
        setup()
    }

    private func setup() {
        wantsLayer = true
        layer?.backgroundColor = .clear
        glassContentView.frame = bounds
        glassContentView.autoresizingMask = [.width, .height]

        if #available(macOS 26.0, *) {
            let glass = NSGlassEffectView(frame: bounds)
            glass.autoresizingMask = [.width, .height]
            glass.contentView = glassContentView
            addSubview(glass)
            self.glassEffectView = glass
        } else {
            let vfx = NSVisualEffectView(frame: bounds)
            vfx.autoresizingMask = [.width, .height]
            vfx.material = .hudWindow
            vfx.blendingMode = .withinWindow
            vfx.state = .followsWindowActiveState
            vfx.wantsLayer = true
            vfx.layer?.masksToBounds = true
            if #available(macOS 11.0, *) {
                vfx.layer?.cornerCurve = .continuous
            }
            vfx.addSubview(glassContentView)
            addSubview(vfx)
            self.fallbackVisualEffectView = vfx
        }
        applyAppearance()
    }

    private func applyAppearance() {
        if #available(macOS 26.0, *), let glass = glassEffectView as? NSGlassEffectView {
            glass.cornerRadius = cornerRadius
            glass.tintColor = tintColor
            glass.style = isClear ? .clear : .regular
            if glass.responds(to: NSSelectorFromString("setEffectIsInteractive:")) {
                glass.setValue(isInteractive, forKey: "effectIsInteractive")
            }
        } else if let vfx = fallbackVisualEffectView {
            vfx.layer?.cornerRadius = cornerRadius
            vfx.layer?.borderWidth = 0.8
            vfx.layer?.borderColor = NSColor.labelColor.withAlphaComponent(0.10).cgColor
            if let tint = tintColor {
                vfx.layer?.backgroundColor = tint.withAlphaComponent(0.10).cgColor
            } else {
                vfx.layer?.backgroundColor = NSColor.clear.cgColor
            }
        }
    }
}

/// 可将相邻的 `LiquidGlassSurfaceView` 高效合并渲染的液态玻璃容器。
/// 在 macOS 26+ 使用 `NSGlassEffectContainerView`，在旧版本上退化为透明容器。
public final class LiquidGlassContainerView: NSView {
    public let containerContentView: NSView
    private var glassContainer: NSView?

    public var spacing: CGFloat {
        didSet {
            if #available(macOS 26.0, *), let c = glassContainer as? NSGlassEffectContainerView {
                c.spacing = spacing
            }
        }
    }

    public init(frame: NSRect = .zero, spacing: CGFloat = 12) {
        self.containerContentView = NSView(frame: NSRect(origin: .zero, size: frame.size))
        self.spacing = spacing
        super.init(frame: frame)
        setup()
    }

    required init?(coder: NSCoder) {
        self.containerContentView = NSView(frame: .zero)
        self.spacing = 12
        super.init(coder: coder)
        setup()
    }

    private func setup() {
        containerContentView.frame = bounds
        containerContentView.autoresizingMask = [.width, .height]
        if #available(macOS 26.0, *) {
            let container = NSGlassEffectContainerView(frame: bounds)
            container.autoresizingMask = [.width, .height]
            container.spacing = spacing
            container.contentView = containerContentView
            addSubview(container)
            self.glassContainer = container
        } else {
            addSubview(containerContentView)
        }
    }
}

/// 统一 Liquid Glass 风格辅助方法，确保所有模块与窗口风格一致。
public enum LiquidGlassStyle {
    /// 将按钮配置为 macOS 26/27 原生玻璃胶囊按钮（旧系统回退为圆角按钮），并统一尺寸与字号。
    public static func applyGlassButton(_ button: NSButton, prominent: Bool = false) {
        if #available(macOS 26.0, *) {
            button.bezelStyle = .glass
        } else {
            button.bezelStyle = .rounded
        }
        button.controlSize = .regular
        button.font = NSFont.systemFont(ofSize: 12.5, weight: .medium)
        if prominent {
            button.bezelColor = .controlAccentColor
        }
    }

    /// 配置主窗口（透明标题栏 + 统一工具栏 + 全尺寸内容区域），触发 macOS 26/27 原生浮动液态玻璃侧边栏与工具栏。
    public static func configureMainWindow(_ window: NSWindow) {
        if !window.styleMask.contains(.fullSizeContentView) {
            window.styleMask.insert(.fullSizeContentView)
        }
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .visible
        window.isMovableByWindowBackground = false
        if #available(macOS 11.0, *) {
            window.toolbarStyle = .unified
        }
    }

    /// 创建统一粗细的 SF Symbol 模板图标。
    public static func symbolImage(_ name: String, pointSize: CGFloat = 14, weight: NSFont.Weight = .medium) -> NSImage? {
        let config = NSImage.SymbolConfiguration(pointSize: pointSize, weight: weight)
        let img = NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(config)
        img?.isTemplate = true
        return img
    }

    /// 将现有 AdaptiveBoxView 卡片调整为与液态玻璃主窗口协调的半透明柔光卡片。
    public static func styleCardView(_ view: AdaptiveBoxView, cornerRadius: CGFloat = 14) {
        view.dynamicCornerRadius = cornerRadius
        view.dynamicBackgroundColor = NSColor.labelColor.withAlphaComponent(0.04)
        view.dynamicBorderColor = NSColor.labelColor.withAlphaComponent(0.09)
        view.dynamicBorderWidth = 0.8
    }

    /// 清除嵌入式模块顶栏的实色灰底，使其与主窗口液态玻璃背景自然融合。
    public static func styleTopBarClear(_ view: AdaptiveBoxView) {
        view.dynamicBackgroundColor = .clear
        view.dynamicBorderColor = nil
        view.dynamicBorderWidth = 0
    }
}

/// 辅助的 flipped 文档视图，便于滚动视图和表单布局。
public final class FlippedGlassDocumentView: NSView {
    public override var isFlipped: Bool { true }
}
