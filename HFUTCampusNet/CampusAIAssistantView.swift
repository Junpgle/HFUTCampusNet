import SwiftUI
import AppKit
import Combine

/// 仅承载透明无边框 AI 对话/门户/CAS 登录画布的轻量宿主视图。
@available(macOS 13.0, *)
private struct CampusAISurfaceBridge: NSViewRepresentable {
    func makeNSView(context: Context) -> NSView {
        let host = NSView(frame: NSRect(x: 0, y: 0, width: 880, height: 520))
        mount(into: host)
        return host
    }

    func updateNSView(_ nsView: NSView, context: Context) {
        mount(into: nsView)
    }

    private func mount(into host: NSView) {
        let surface = CampusAIAssistantWindowController.shared.chatSurfaceView
        if surface.superview !== host {
            surface.removeFromSuperview()
            surface.translatesAutoresizingMaskIntoConstraints = true
            surface.autoresizingMask = [.width, .height]
            surface.frame = host.bounds
            host.addSubview(surface)
        } else if host.bounds.width > 50 && host.bounds.height > 50 {
            surface.frame = host.bounds
        }
    }
}

/// 用来为 SwiftUI 按钮提供原生 `NSView` 锚点，以便精确弹出历史会话 `NSPopover`。
@available(macOS 13.0, *)
private struct HistoryAnchorView: NSViewRepresentable {
    let onReady: (NSView) -> Void
    func makeNSView(context: Context) -> NSView {
        let v = NSView(frame: .zero)
        DispatchQueue.main.async { onReady(v) }
        return v
    }
    func updateNSView(_ nsView: NSView, context: Context) {}
}

/// 现代 macOS 27 SwiftUI Liquid Glass 校园 AI 助手视图。
/// 底层完整复用 `CampusAIAssistantWindowController` 的 CAS SSO、WKWebView、验证码与 SSE 流式引擎。
@available(macOS 13.0, *)
public struct CampusAIAssistantView: View {
    @ObservedObject var store: CampusAppStore

    @State private var promptText: String = ""
    @State private var selectedThinkingIdx: Int = 0
    @State private var isDisplayingLogin: Bool = false
    @State private var isSending: Bool = false
    @State private var statusText: String = "正在准备校园 AI 助手..."
    @State private var attachmentSummary: String = ""
    @State private var hasAttachments: Bool = false
    @State private var historyAnchor: NSView? = nil

    private let syncTimer = Timer.publish(every: 0.35, on: .main, in: .common).autoconnect()

    private var controller: CampusAIAssistantWindowController {
        CampusAIAssistantWindowController.shared
    }

    public init(store: CampusAppStore) {
        self.store = store
    }

    public var body: some View {
        VStack(spacing: 12) {
            // 中央液态玻璃画布（承载透明对话区或信息门户/CAS 登录面板）
            CampusAISurfaceBridge()
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
                .liquidGlassCard(cornerRadius: 18)

            // 底部输入条（登录网页态自动隐藏）
            if !isDisplayingLogin {
                composerBar
            }

            // 简洁单行状态提示
            HStack {
                Text(statusText)
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                Spacer()
            }
            .padding(.horizontal, 4)
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 14)
        .overlay(alignment: .topTrailing) {
            HistoryAnchorView { view in historyAnchor = view }
                .frame(width: 1, height: 1)
                .padding(.top, 2)
                .padding(.trailing, 108)
                .allowsHitTesting(false)
        }
        .onAppear {
            selectedThinkingIdx = controller.selectedThinkingModeIndex
            controller.prepareAssistant()
            pullState()
        }
        .onDisappear {
            controller.handleHostDisappear()
        }
        .onChange(of: store.aiShowHistoryToken) { _ in
            if let anchor = historyAnchor {
                controller.triggerHistoryPopover(from: anchor)
            }
        }
        .onReceive(syncTimer) { _ in
            pullState()
        }
    }

    // MARK: - 底部玻璃输入栏

    private var composerBar: some View {
        VStack(spacing: 8) {
            if hasAttachments {
                HStack(spacing: 8) {
                    Image(systemName: "paperclip")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                    Text(attachmentSummary)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                    Spacer()
                    Button("清除") {
                        controller.triggerClearAttachments()
                        pullState()
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 11.5))
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 6)
                .background(Color.primary.opacity(0.05), in: Capsule())
            }

            HStack(spacing: 10) {
                Button {
                    controller.triggerChooseAttachments()
                } label: {
                    Image(systemName: "paperclip")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.regular)
                .help("添加附件（最大 100 MB）")
                .disabled(isSending)

                TextField("输入你想咨询的问题，例如：查询我本人的课程成绩", text: $promptText)
                    .textFieldStyle(.plain)
                    .font(.system(size: 13))
                    .onSubmit {
                        sendCurrentPrompt()
                    }

                let modes = controller.thinkingModeTitles
                if !modes.isEmpty {
                    Picker("", selection: $selectedThinkingIdx) {
                        ForEach(modes.indices, id: \.self) { idx in
                            Text(modes[idx]).tag(idx)
                        }
                    }
                    .labelsHidden()
                    .frame(width: 112)
                    .onChange(of: selectedThinkingIdx) { newIdx in
                        controller.triggerSelectThinkingMode(newIdx)
                    }
                }

                Button {
                    sendCurrentPrompt()
                } label: {
                    HStack(spacing: 5) {
                        if isSending {
                            ProgressView().controlSize(.small)
                        } else {
                            Image(systemName: "paperplane.fill")
                        }
                        Text(isSending ? "生成中" : "发送")
                    }
                    .padding(.horizontal, 4)
                }
                .liquidGlassButton(prominent: true)
                .controlSize(.regular)
                .disabled(isSending || promptText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 9)
            .liquidGlassCard(cornerRadius: 16)
        }
    }

    private func sendCurrentPrompt() {
        let trimmed = promptText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, !isSending else { return }
        promptText = ""
        controller.triggerSend(prompt: trimmed)
        pullState()
    }

    private func pullState() {
        let loginState = controller.isDisplayingLogin
        let sendingState = controller.isSending
        isDisplayingLogin = loginState
        isSending = sendingState
        statusText = controller.currentStatusText
        hasAttachments = controller.hasAttachments
        attachmentSummary = controller.currentAttachmentSummary

        if store.aiIsDisplayingLogin != loginState {
            store.aiIsDisplayingLogin = loginState
        }
        if store.aiIsSending != sendingState {
            store.aiIsSending = sendingState
        }
    }
}
