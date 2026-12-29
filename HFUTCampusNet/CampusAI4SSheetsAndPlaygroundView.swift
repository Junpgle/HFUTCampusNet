import SwiftUI
import AppKit

@available(macOS 13.0, *)
func ai4sCopyToClipboard(_ text: String) {
    NSPasteboard.general.clearContents()
    NSPasteboard.general.setString(text, forType: .string)
}

@available(macOS 13.0, *)
struct AI4SBadge: View {
    let text: String
    let color: Color

    var body: some View {
        Text(text)
            .font(.system(size: 10.5, weight: .semibold))
            .foregroundStyle(color)
            .padding(.horizontal, 7)
            .padding(.vertical, 2)
            .background(color.opacity(0.14), in: Capsule())
    }
}

// MARK: - API Key Create / Edit Sheet

@available(macOS 13.0, *)
public struct AI4SAPIKeyEditorSheet: View {
    @Environment(\.dismiss) private var dismiss

    let editingKey: AI4SAPIKey?
    let availableModels: [String]
    let paymentGroups: [AI4SPaymentGroup]
    let onCreated: (AI4SAPIKeyCreatedResponse) -> Void
    let onUpdated: () -> Void
    let onToast: (String, Bool) -> Void

    @State private var name: String = ""
    @State private var descriptionText: String = ""
    @State private var expirationPreset: AI4SExpirationPreset = .sixMonths
    @State private var scopeInference: Bool = true
    @State private var scopeManagement: Bool = false
    @State private var scopeMCP: Bool = false
    @State private var allowAllModels: Bool = true
    @State private var selectedModels: Set<String> = []
    @State private var modelSearch: String = ""
    @State private var paymentPriority: String = "personal_first"
    @State private var selectedGroupIds: Set<Int> = []
    @State private var showAdvanced: Bool = false
    @State private var concurrencyText: String = ""
    @State private var rpmText: String = ""
    @State private var tpmText: String = ""
    @State private var budgetLimitText: String = ""
    @State private var tokenLimitText: String = ""
    @State private var cidrsText: String = ""
    @State private var isSubmitting: Bool = false
    @State private var errorMessage: String? = nil

    private var isEditMode: Bool { editingKey != nil }

    private var selectablePaymentGroups: [AI4SPaymentGroup] {
        paymentGroups.filter(\.isSelectable)
    }

    private var filteredModels: [String] {
        let q = modelSearch.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !q.isEmpty else { return availableModels }
        return availableModels.filter { $0.lowercased().contains(q) }
    }

    public init(
        editingKey: AI4SAPIKey? = nil,
        availableModels: [String],
        paymentGroups: [AI4SPaymentGroup],
        onCreated: @escaping (AI4SAPIKeyCreatedResponse) -> Void,
        onUpdated: @escaping () -> Void,
        onToast: @escaping (String, Bool) -> Void
    ) {
        self.editingKey = editingKey
        self.availableModels = availableModels
        self.paymentGroups = paymentGroups
        self.onCreated = onCreated
        self.onUpdated = onUpdated
        self.onToast = onToast
    }

    public var body: some View {
        VStack(spacing: 0) {
            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text(isEditMode ? "编辑 API Key" : "新建 API Key")
                        .font(.system(size: 16, weight: .bold))
                    Text(isEditMode ? "编辑模式下名称与有效期不可修改，保存后立即生效" : "创建后仅展示一次完整明文 Key，请及时复制保存")
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                }
                Spacer()
                Button {
                    dismiss()
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 17))
                        .foregroundStyle(.tertiary)
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 16)

            Divider()

            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    // 基本信息
                    VStack(alignment: .leading, spacing: 10) {
                        Text("基本信息")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundStyle(.secondary)

                        VStack(alignment: .leading, spacing: 4) {
                            Text("名称 *").font(.system(size: 12))
                            TextField("例如：Claude Code / 实验脚本", text: $name)
                                .textFieldStyle(.roundedBorder)
                                .disabled(isEditMode)
                        }

                        VStack(alignment: .leading, spacing: 4) {
                            Text("备注说明（可选）").font(.system(size: 12))
                            TextField("记录用途或所属项目", text: $descriptionText)
                                .textFieldStyle(.roundedBorder)
                        }

                        if !isEditMode {
                            VStack(alignment: .leading, spacing: 4) {
                                Text("有效期").font(.system(size: 12))
                                Picker("", selection: $expirationPreset) {
                                    ForEach(AI4SExpirationPreset.allCases) { preset in
                                        Text(preset.displayName).tag(preset)
                                    }
                                }
                                .pickerStyle(.segmented)
                                .labelsHidden()
                            }
                        } else if let key = editingKey {
                            HStack {
                                Text("到期时间").font(.system(size: 12)).foregroundStyle(.secondary)
                                Spacer()
                                Text(key.expiresAt == nil ? "永不过期" : AI4SNumberFormatter.formatDateTime(key.expiresAt))
                                    .font(.system(size: 12, weight: .medium))
                            }
                        }
                    }
                    .padding(14)
                    .contentCardSurface(cornerRadius: 12)

                    // 权限范围
                    VStack(alignment: .leading, spacing: 10) {
                        Text("权限范围 (Scope)")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundStyle(.secondary)

                        HStack(spacing: 18) {
                            Toggle("模型推理 (v1/)", isOn: $scopeInference)
                            Toggle("平台管理 (v2/)", isOn: $scopeManagement)
                            Toggle("MCP 服务", isOn: $scopeMCP)
                        }
                        .toggleStyle(.checkbox)
                        .font(.system(size: 12.5))

                        if scopeInference {
                            Divider()
                            HStack {
                                Text("可调用模型")
                                    .font(.system(size: 12, weight: .medium))
                                Spacer()
                                Picker("", selection: $allowAllModels) {
                                    Text("全部模型").tag(true)
                                    Text("指定模型").tag(false)
                                }
                                .pickerStyle(.segmented)
                                .labelsHidden()
                                .frame(width: 180)
                            }

                            if !allowAllModels {
                                LiquidGlassSearchBar(placeholder: "筛选模型名称…", text: $modelSearch)
                                if filteredModels.isEmpty {
                                    Text("暂无可选模型")
                                        .font(.system(size: 11.5))
                                        .foregroundStyle(.secondary)
                                } else {
                                    LazyVStack(alignment: .leading, spacing: 4) {
                                        ForEach(filteredModels, id: \.self) { modelId in
                                            let isOn = Binding<Bool>(
                                                get: { selectedModels.contains(modelId) },
                                                set: { checked in
                                                    if checked { selectedModels.insert(modelId) }
                                                    else { selectedModels.remove(modelId) }
                                                }
                                            )
                                            Toggle(modelId, isOn: isOn)
                                                .toggleStyle(.checkbox)
                                                .font(.system(size: 12, design: .monospaced))
                                        }
                                    }
                                    .padding(8)
                                    .frame(maxHeight: 160, alignment: .top)
                                    .background(Color.primary.opacity(0.03), in: RoundedRectangle(cornerRadius: 8))
                                }
                                Text("已选 \(selectedModels.count) 个模型")
                                    .font(.system(size: 11))
                                    .foregroundStyle(.secondary)
                            }
                        }
                    }
                    .padding(14)
                    .contentCardSurface(cornerRadius: 12)

                    // 扣费策略
                    if !selectablePaymentGroups.isEmpty {
                        VStack(alignment: .leading, spacing: 10) {
                            Text("扣费优先级")
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundStyle(.secondary)

                            Picker("", selection: $paymentPriority) {
                                Text("个人配额优先").tag("personal_first")
                                Text("课题组配额优先").tag("group_first")
                            }
                            .pickerStyle(.segmented)
                            .labelsHidden()

                            Text("允许扣费的课题组 / 项目组")
                                .font(.system(size: 12))
                                .foregroundStyle(.secondary)
                            ForEach(selectablePaymentGroups) { group in
                                let binding = Binding<Bool>(
                                    get: { selectedGroupIds.contains(group.groupId) },
                                    set: { checked in
                                        if checked { selectedGroupIds.insert(group.groupId) }
                                        else { selectedGroupIds.remove(group.groupId) }
                                    }
                                )
                                Toggle(group.groupName, isOn: binding)
                                    .toggleStyle(.checkbox)
                                    .font(.system(size: 12.5))
                            }
                        }
                        .padding(14)
                        .contentCardSurface(cornerRadius: 12)
                    }

                    // 高级限流与安全
                    DisclosureGroup("高级限流与访问控制（可选）", isExpanded: $showAdvanced) {
                        VStack(alignment: .leading, spacing: 10) {
                            HStack(spacing: 12) {
                                labeledField("并发上限", placeholder: "不限", text: $concurrencyText)
                                labeledField("RPM (次/分)", placeholder: "不限", text: $rpmText)
                                labeledField("TPM (Token/分)", placeholder: "不限", text: $tpmText)
                            }
                            HStack(spacing: 12) {
                                labeledField("预算上限 (¥)", placeholder: "不限", text: $budgetLimitText)
                                labeledField("Token 上限", placeholder: "不限", text: $tokenLimitText)
                            }
                            VStack(alignment: .leading, spacing: 4) {
                                Text("允许的 IP / CIDR（空格或逗号分隔）").font(.system(size: 11.5)).foregroundStyle(.secondary)
                                TextField("例如：172.31.0.0/16, 10.0.0.1", text: $cidrsText)
                                    .textFieldStyle(.roundedBorder)
                            }
                        }
                        .padding(.top, 10)
                    }
                    .font(.system(size: 12.5, weight: .semibold))
                    .padding(14)
                    .contentCardSurface(cornerRadius: 12)

                    if let errorMessage {
                        HStack(spacing: 6) {
                            Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.red)
                            Text(errorMessage).font(.system(size: 12)).foregroundStyle(.red)
                        }
                    }
                }
                .padding(20)
            }

            Divider()

            HStack {
                Spacer()
                Button("取消") {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)

                Button {
                    submit()
                } label: {
                    HStack(spacing: 6) {
                        if isSubmitting { ProgressView().controlSize(.small) }
                        Text(isEditMode ? "保存修改" : "立即创建")
                    }
                }
                .liquidGlassButton(prominent: true)
                .disabled(isSubmitting || name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                .keyboardShortcut(.defaultAction)
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 12)
        }
        .frame(width: 560, height: 610)
        .onAppear {
            if let key = editingKey {
                name = key.name
                descriptionText = key.description ?? ""
                let hasWildcard = key.scope.contains("*")
                scopeInference = hasWildcard || key.scope.contains("inference")
                scopeManagement = hasWildcard || key.scope.contains("management")
                scopeMCP = hasWildcard || key.scope.contains("mcp")
                allowAllModels = key.allowsAllModels
                selectedModels = Set(key.allowedModelNames)
                paymentPriority = key.modelPaymentPriority
                selectedGroupIds = Set(key.modelPaymentGroupIds)
                if let c = key.effectiveConcurrency, c > 0 { concurrencyText = "\(c)" }
                if let r = key.effectiveRPM, r > 0 { rpmText = "\(r)" }
                if let t = key.effectiveTPM, t > 0 { tpmText = "\(t)" }
                if let b = key.budgetLimit, b > 0 { budgetLimitText = String(b) }
                if let tok = key.tokenLimit, tok > 0 { tokenLimitText = "\(tok)" }
                cidrsText = key.allowedCidrs.joined(separator: ", ")
                if !concurrencyText.isEmpty || !rpmText.isEmpty || !tpmText.isEmpty || !budgetLimitText.isEmpty || !tokenLimitText.isEmpty || !cidrsText.isEmpty {
                    showAdvanced = true
                }
            }
        }
    }

    private func labeledField(_ title: String, placeholder: String, text: Binding<String>) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.system(size: 11.5)).foregroundStyle(.secondary)
            TextField(placeholder, text: text)
                .textFieldStyle(.roundedBorder)
        }
    }

    private func submit() {
        let trimmedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedName.isEmpty else {
            errorMessage = "请填写 API Key 名称"
            return
        }
        var scopes: [String] = []
        if scopeInference { scopes.append("inference") }
        if scopeManagement { scopes.append("management") }
        if scopeMCP { scopes.append("mcp") }
        if scopes.isEmpty {
            errorMessage = "请至少勾选一项权限范围"
            return
        }
        if !allowAllModels && scopeInference && selectedModels.isEmpty {
            errorMessage = "选择“指定模型”时请至少勾选一个模型"
            return
        }

        func parseOptionalPositiveInt(_ raw: String, label: String) -> (ok: Bool, value: Int?) {
            let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.isEmpty { return (true, nil) }
            guard let v = Int(trimmed), v > 0 else {
                errorMessage = "\(label)必须是大于 0 的整数（留空表示不限制）"
                return (false, nil)
            }
            return (true, v)
        }
        func parseOptionalPositiveInt64(_ raw: String, label: String) -> (ok: Bool, value: Int64?) {
            let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.isEmpty { return (true, nil) }
            guard let v = Int64(trimmed), v > 0 else {
                errorMessage = "\(label)必须是大于 0 的整数（留空表示不限制）"
                return (false, nil)
            }
            return (true, v)
        }
        func parseOptionalPositiveDouble(_ raw: String, label: String) -> (ok: Bool, value: Double?) {
            let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.isEmpty { return (true, nil) }
            guard let v = Double(trimmed), v.isFinite, v > 0 else {
                errorMessage = "\(label)必须是大于 0 的数字（留空表示不限制）"
                return (false, nil)
            }
            return (true, v)
        }

        let concRes = parseOptionalPositiveInt(concurrencyText, label: "并发上限")
        guard concRes.ok else { return }
        let rpmRes = parseOptionalPositiveInt(rpmText, label: "RPM 上限")
        guard rpmRes.ok else { return }
        let tpmRes = parseOptionalPositiveInt(tpmText, label: "TPM 上限")
        guard tpmRes.ok else { return }
        let budgetRes = parseOptionalPositiveDouble(budgetLimitText, label: "预算上限")
        guard budgetRes.ok else { return }
        let tokenLimitRes = parseOptionalPositiveInt64(tokenLimitText, label: "Token 上限")
        guard tokenLimitRes.ok else { return }

        let concurrency = concRes.value
        let rpm = rpmRes.value
        let tpm = tpmRes.value
        let budget = budgetRes.value
        let tokenLimit = tokenLimitRes.value
        let cidrs = AI4SNumberFormatter.parseCIDRs(cidrsText)
        let desc = descriptionText.trimmingCharacters(in: .whitespacesAndNewlines)

        errorMessage = nil
        isSubmitting = true

        if let existing = editingKey {
            let payload = AI4SAPIKeyUpdateRequest(
                name: existing.name,
                description: desc.isEmpty ? nil : desc,
                scope: scopes,
                allowedAllModels: allowAllModels,
                allowedModelNames: Array(selectedModels).sorted(),
                modelPaymentPriority: paymentPriority,
                modelPaymentGroupIds: Array(selectedGroupIds).sorted(),
                concurrency: concurrency,
                rpm: rpm,
                tpm: tpm,
                allowedCidrs: cidrs,
                budgetLimit: budget,
                tokenLimit: tokenLimit
            )
            AI4SModelService.shared.updateAPIKey(id: existing.id, payload: payload) { res in
                isSubmitting = false
                switch res {
                case .success:
                    onUpdated()
                    onToast("已保存 API Key 设置", false)
                    dismiss()
                case .failure(let err):
                    errorMessage = err.localizedDescription
                }
            }
        } else {
            let payload = AI4SAPIKeyCreateRequest(
                name: trimmedName,
                description: desc.isEmpty ? nil : desc,
                scope: scopes,
                allowedAllModels: allowAllModels,
                allowedModelNames: Array(selectedModels).sorted(),
                modelPaymentPriority: paymentPriority,
                modelPaymentGroupIds: Array(selectedGroupIds).sorted(),
                concurrency: concurrency,
                rpm: rpm,
                tpm: tpm,
                allowedCidrs: cidrs,
                budgetLimit: budget,
                tokenLimit: tokenLimit,
                expiresIn: expirationPreset.expiresInSeconds()
            )
            AI4SModelService.shared.createAPIKey(payload) { res in
                isSubmitting = false
                switch res {
                case .success(let created):
                    onCreated(created)
                    dismiss()
                case .failure(let err):
                    errorMessage = err.localizedDescription
                }
            }
        }
    }
}

private enum AI4SAccessMode {
    case direct, local

    static var preferred: Self {
        if AI4SLocalProxy.shared.ready { return .local }
        return AI4SModelService.shared.usesWebVPN ? .local : .direct
    }

    func resolve(_ endpoints: AI4SEndpoints) -> AI4SEndpoints {
        switch self {
        case .direct: return endpoints
        case .local: return AI4SLocalProxy.shared.endpoints
        }
    }
}

@available(macOS 13.0, *)
struct AI4SProxyControl: View {
    @ObservedObject private var proxy = AI4SLocalProxy.shared
    @ObservedObject private var vpn = WebVPNQuery.shared
    @State private var copied = false

    var body: some View {
        VStack(alignment: .leading, spacing: 7) {
            HStack {
                Label("WebVPN 本地代理", systemImage: "network").font(.headline)
                if proxy.ready {
                    Text(vpn.hasSession ? "已启动" : "等待 WebVPN 登录")
                        .foregroundStyle(vpn.hasSession ? Color.green : Color.orange).font(.caption)
                }
                Spacer()
                if proxy.ready && !vpn.hasSession {
                    Button("登录 WebVPN") { WebVPNWindow.shared.open(WebVPN.login) }
                }
                Toggle("启用 WebVPN 本地代理", isOn: Binding(get: { proxy.enabled }, set: proxy.setEnabled))
                    .labelsHidden().toggleStyle(.switch).controlSize(.small)
            }
            if let error = proxy.error {
                Text(error).foregroundStyle(.orange).font(.caption)
            } else if proxy.ready {
                HStack {
                    Text(proxy.endpoints.openAIBaseURL).textSelection(.enabled)
                        .font(.system(size: 12, design: .monospaced)).fixedSize(horizontal: false, vertical: true)
                    Spacer()
                    Button(copied ? "已复制" : "复制 Base URL") {
                        ai4sCopyToClipboard(proxy.endpoints.openAIBaseURL)
                        copied = true
                        DispatchQueue.main.asyncAfter(deadline: .now() + 2) { copied = false }
                    }
                }
                Text("保持应用运行。第三方工具使用自己的 AI4S Key，通过本机转发到学校 WebVPN。")
                    .font(.caption).foregroundStyle(.secondary)
            } else {
                Text("让本机的第三方工具复用 WebVPN 登录状态。").font(.caption).foregroundStyle(.secondary)
            }
        }
        .padding(14).contentCardSurface(cornerRadius: 14)
    }
}

@available(macOS 13.0, *)
private struct AI4SAddressPicker: View {
    let endpoints: AI4SEndpoints
    @Binding var mode: AI4SAccessMode
    let target: AI4SAgentIntegrationTarget
    let onToast: (String, Bool) -> Void
    @ObservedObject private var proxy = AI4SLocalProxy.shared
    @ObservedObject private var vpn = WebVPNQuery.shared

    var body: some View {
        let selected = mode.resolve(endpoints)
        let useRoot = [.claudeCode, .curlAnthropic, .cherryStudio].contains(target)
        let address = useRoot ? selected.inferenceOrigin : selected.openAIBaseURL
        VStack(alignment: .leading, spacing: 5) {
            HStack {
                Text(useRoot ? "API 根地址" : "OpenAI Base URL").font(.caption.bold())
                Picker("访问方式", selection: $mode) {
                    Text("校内直连").tag(AI4SAccessMode.direct)
                    Text("WebVPN 本地代理").tag(AI4SAccessMode.local)
                }
                .labelsHidden().pickerStyle(.segmented).frame(width: 270)
                .onChange(of: mode) { selection in
                    if selection == .local { proxy.setEnabled(true) }
                }
                Spacer()
                Button("复制地址") {
                    ai4sCopyToClipboard(address)
                    onToast("已复制 API 地址", false)
                }.buttonStyle(.link).disabled(mode == .local && !proxy.ready)
            }
            Text(address).font(.system(size: 11.5, design: .monospaced))
                .textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
            if mode == .local {
                HStack {
                    if !proxy.enabled {
                        Text(proxy.error ?? "代理尚未启动").font(.caption).foregroundStyle(.secondary)
                        Button("启动代理") { proxy.setEnabled(true) }
                    } else if !proxy.ready {
                        Text("正在启动代理…").font(.caption).foregroundStyle(.secondary)
                    } else if !vpn.hasSession {
                        Button("登录 WebVPN") { WebVPNWindow.shared.open(WebVPN.login) }
                    } else {
                        Text("代理已启动，请保持应用运行。").font(.caption).foregroundStyle(.secondary)
                    }
                }
            }
        }
    }
}

// MARK: - One-Time Created Key Sheet

@available(macOS 13.0, *)
public struct AI4SAPIKeyCreatedSheet: View {
    @Environment(\.dismiss) private var dismiss

    let created: AI4SAPIKeyCreatedResponse
    let endpoints: AI4SEndpoints
    @State private var mode = AI4SAccessMode.preferred
    @ObservedObject private var proxy = AI4SLocalProxy.shared
    let defaultModel: String
    let onOpenAgentIntegration: (String) -> Void
    let onToast: (String, Bool) -> Void

    private var curlSnippet: String {
        AI4SAgentIntegrationGenerator.generate(
            target: .curlOpenAI,
            endpoints: mode.resolve(endpoints),
            apiKey: created.value,
            modelId: defaultModel
        ).snippet
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Label("API Key 创建成功", systemImage: "checkmark.seal.fill")
                    .font(.system(size: 16, weight: .bold))
                    .foregroundStyle(.green)
                Spacer()
                Button {
                    dismiss()
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 17))
                        .foregroundStyle(.tertiary)
                }
                .buttonStyle(.plain)
            }

            HStack(spacing: 8) {
                Image(systemName: "exclamationmark.shield.fill").foregroundStyle(.orange)
                Text("为保障安全，完整密钥不会保存到本地缓存。关闭此弹窗后若平台未开启回显权限，将无法再次查看明文。")
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
            }
            .padding(10)
            .background(Color.orange.opacity(0.10), in: RoundedRectangle(cornerRadius: 10))

            VStack(alignment: .leading, spacing: 6) {
                Text("API Key（\(created.name ?? "新建密钥")）")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(.secondary)
                HStack {
                    Text(created.value)
                        .font(.system(size: 12.5, design: .monospaced))
                        .textSelection(.enabled)
                        .lineLimit(2)
                    Spacer()
                    Button("复制 Key") {
                        ai4sCopyToClipboard(created.value)
                        onToast("已复制完整 API Key", false)
                    }
                    .liquidGlassButton(prominent: true)
                }
                .padding(10)
                .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
            }

            AI4SAddressPicker(endpoints: endpoints, mode: $mode, target: .curlOpenAI, onToast: onToast)
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Text("cURL 示例").font(.caption)
                    Spacer()
                    Button("复制示例") {
                        ai4sCopyToClipboard(curlSnippet)
                        onToast("已复制 cURL 调用示例", false)
                    }
                    .buttonStyle(.link)
                    .disabled(mode == .local && !proxy.ready)
                    .font(.system(size: 11.5))
                }
                ScrollView {
                    Text(curlSnippet)
                        .font(.system(size: 11, design: .monospaced))
                        .textSelection(.enabled)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                .padding(10)
                .frame(height: 150)
                .background(Color.primary.opacity(0.045), in: RoundedRectangle(cornerRadius: 10))
            }

            HStack {
                Button {
                    let key = created.value
                    dismiss()
                    onOpenAgentIntegration(key)
                } label: {
                    Label("接入外部工具 (Claude Code / Codex / Cherry Studio…)", systemImage: "terminal")
                }
                .liquidGlassButton(prominent: false)

                Spacer()

                Button("我已保存，关闭") {
                    dismiss()
                }
                .liquidGlassButton(prominent: true)
            }
        }
        .padding(22)
        .frame(width: 590)
    }
}

// MARK: - External Agent Integration Sheet

@available(macOS 13.0, *)
public struct AI4SExternalAgentSheet: View {
    @Environment(\.dismiss) private var dismiss

    let endpoints: AI4SEndpoints
    @State private var mode = AI4SAccessMode.preferred
    @ObservedObject private var proxy = AI4SLocalProxy.shared
    let sourceKey: AI4SAPIKey?
    let availableModels: [String]
    let onToast: (String, Bool) -> Void

    @State private var selectedTarget: AI4SAgentIntegrationTarget = .claudeCode
    @State private var selectedModel: String = ""
    @State private var apiKeyValue: String = ""
    @State private var isRevealing: Bool = false

    public init(
        endpoints: AI4SEndpoints,
        sourceKey: AI4SAPIKey? = nil,
        initialPlainKey: String = "",
        initialModel: String = "",
        availableModels: [String],
        onToast: @escaping (String, Bool) -> Void
    ) {
        self.endpoints = endpoints
        self.sourceKey = sourceKey
        self.availableModels = availableModels
        self.onToast = onToast
        _apiKeyValue = State(initialValue: initialPlainKey)
        _selectedModel = State(initialValue: initialModel.isEmpty ? (availableModels.first ?? "") : initialModel)
    }

    private var output: AI4SAgentIntegrationOutput {
        AI4SAgentIntegrationGenerator.generate(
            target: selectedTarget,
            endpoints: mode.resolve(endpoints),
            apiKey: apiKeyValue.trimmingCharacters(in: .whitespacesAndNewlines),
            modelId: selectedModel
        )
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text("接入外部工具与 SDK")
                        .font(.system(size: 16, weight: .bold))
                    Text(selectedTarget.hint)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                }
                Spacer()
                Button {
                    dismiss()
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 17))
                        .foregroundStyle(.tertiary)
                }
                .buttonStyle(.plain)
            }

            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("目标工具").font(.system(size: 11.5)).foregroundStyle(.secondary)
                    Picker("", selection: $selectedTarget) {
                        ForEach(AI4SAgentIntegrationTarget.allCases) { t in
                            Text(t.displayName).tag(t)
                        }
                    }
                    .labelsHidden()
                }

                VStack(alignment: .leading, spacing: 4) {
                    Text("默认模型").font(.system(size: 11.5)).foregroundStyle(.secondary)
                    if availableModels.isEmpty {
                        TextField("输入模型 ID", text: $selectedModel)
                            .textFieldStyle(.roundedBorder)
                    } else {
                        Picker("", selection: $selectedModel) {
                            ForEach(availableModels, id: \.self) { id in
                                Text(id).tag(id)
                            }
                        }
                        .labelsHidden()
                    }
                }
            }

            HStack(spacing: 8) {
                SecureField("在此填入完整 API Key（仅内存使用，不落盘）", text: $apiKeyValue)
                    .textFieldStyle(.roundedBorder)
                if let key = sourceKey, key.isRevealable {
                    Button {
                        revealKey(key.id)
                    } label: {
                        HStack(spacing: 4) {
                            if isRevealing { ProgressView().controlSize(.mini) }
                            Text("读取当前 Key")
                        }
                    }
                    .liquidGlassButton(prominent: false)
                    .disabled(isRevealing)
                }
            }

            AI4SAddressPicker(endpoints: endpoints, mode: $mode, target: selectedTarget, onToast: onToast)

            ScrollView {
                Text(output.snippet)
                    .font(.system(size: 11.5, design: .monospaced))
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(12)
            }
            .frame(minHeight: 100, idealHeight: 180, maxHeight: 210)
            .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))

            HStack {
                if let deepLink = output.deepLinkURL, mode != .local || proxy.ready {
                    Button {
                        NSWorkspace.shared.open(deepLink)
                    } label: {
                        Label("一键唤起 \(selectedTarget.displayName)", systemImage: "arrow.up.right.square")
                    }
                    .liquidGlassButton(prominent: false)
                }
                Spacer()
                Button("关闭") { dismiss() }
                Button {
                    ai4sCopyToClipboard(output.snippet)
                    onToast("已复制 \(selectedTarget.displayName) 配置", false)
                } label: {
                    Label("一键复制配置", systemImage: "doc.on.doc")
                }
                .liquidGlassButton(prominent: true)
                .disabled(mode == .local && !proxy.ready)
            }
        }
        .padding(22)
        .frame(width: 620)
    }

    private func revealKey(_ id: Int) {
        isRevealing = true
        AI4SModelService.shared.revealAPIKey(id: id) { res in
            isRevealing = false
            switch res {
            case .success(let value):
                apiKeyValue = value
                onToast("已获取完整 Key（仅当前弹窗内存使用）", false)
            case .failure(let err):
                onToast("获取 Key 失败：\(err.localizedDescription)", true)
            }
        }
    }
}

// MARK: - API Key Metrics & Intercept Monitor Sheet

@available(macOS 13.0, *)
public struct AI4SAPIKeyMetricsSheet: View {
    @Environment(\.dismiss) private var dismiss

    let apiKey: AI4SAPIKey

    @State private var metrics: AI4SAPIKeyMetrics? = nil
    @State private var isLoading: Bool = true
    @State private var errorMessage: String? = nil

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text("限流与拦截监控 · \(apiKey.name)")
                        .font(.system(size: 16, weight: .bold))
                    Text(apiKey.maskedValue)
                        .font(.system(size: 11.5, design: .monospaced))
                        .foregroundStyle(.secondary)
                }
                Spacer()
                Button {
                    loadMetrics()
                } label: {
                    if isLoading { ProgressView().controlSize(.small) }
                    else { Image(systemName: "arrow.clockwise") }
                }
                .liquidGlassButton(prominent: false)
                .disabled(isLoading)

                Button("关闭") { dismiss() }
            }

            if let errorMessage {
                Text(errorMessage)
                    .font(.system(size: 12.5))
                    .foregroundStyle(.red)
                    .padding(12)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentCardSurface(cornerRadius: 12)
            } else if isLoading && metrics == nil {
                HStack {
                    Spacer()
                    ProgressView("正在读取监控指标…")
                    Spacer()
                }
                .padding(.vertical, 50)
            } else if let m = metrics {
                ScrollView {
                    VStack(alignment: .leading, spacing: 14) {
                        LazyVGrid(columns: [GridItem(.adaptive(minimum: 150), spacing: 10)], spacing: 10) {
                            metricCard("累计请求", AI4SNumberFormatter.formatNumber(m.totalRequests), color: .blue)
                            metricCard("累计 Token", AI4SNumberFormatter.formatTokens(m.totalTokens), color: .indigo)
                            metricCard("当前并发", "\(m.activeConcurrency) / \(m.maxConcurrency.map(String.init) ?? "不限")", color: .cyan)
                            metricCard("当前 RPM", "\(m.currentRpm) / \(m.rpmLimit.map(String.init) ?? "不限")", color: .teal)
                            metricCard("当前 TPM", "\(AI4SNumberFormatter.formatTokens(m.currentTpm)) / \(m.tpmLimit.map { AI4SNumberFormatter.formatTokens($0) } ?? "不限")", color: .purple)
                            metricCard(
                                "预算使用",
                                m.budgetLimit.map { String(format: "¥%.2f / ¥%.2f", m.budgetUsed, $0) } ?? String(format: "¥%.2f / 不限", m.budgetUsed),
                                color: (m.budgetUtilizationPct ?? 0) >= 85 ? .orange : .green
                            )
                        }

                        VStack(alignment: .leading, spacing: 8) {
                            Text("拦截命中统计（共 \(m.totalThrottledHits) 次）")
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundStyle(.secondary)
                            HStack(spacing: 8) {
                                AI4SBadge(text: "RPM 限流 \(m.rpmLimitHits)", color: m.rpmLimitHits > 0 ? .orange : .secondary)
                                AI4SBadge(text: "TPM 限流 \(m.tpmLimitHits)", color: m.tpmLimitHits > 0 ? .orange : .secondary)
                                AI4SBadge(text: "并发超限 \(m.concurrencyLimitHits)", color: m.concurrencyLimitHits > 0 ? .red : .secondary)
                                AI4SBadge(text: "预算超限 \(m.budgetExceededHits)", color: m.budgetExceededHits > 0 ? .red : .secondary)
                                AI4SBadge(text: "CIDR 拒绝 \(m.cidrDeniedHits)", color: m.cidrDeniedHits > 0 ? .purple : .secondary)
                            }
                            if !m.allowedCidrs.isEmpty {
                                Text("IP 白名单：\(m.allowedCidrs.joined(separator: ", "))")
                                    .font(.system(size: 11, design: .monospaced))
                                    .foregroundStyle(.secondary)
                            }
                        }
                        .padding(12)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentCardSurface(cornerRadius: 12)

                        VStack(alignment: .leading, spacing: 8) {
                            Text("最近拦截记录")
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundStyle(.secondary)
                            if m.recentRejections.isEmpty {
                                Text("近期无拦截或限流记录")
                                    .font(.system(size: 12))
                                    .foregroundStyle(.tertiary)
                                    .padding(.vertical, 8)
                            } else {
                                ForEach(m.recentRejections) { row in
                                    HStack(alignment: .top, spacing: 10) {
                                        AI4SBadge(text: row.reasonDisplayName, color: .orange)
                                        VStack(alignment: .leading, spacing: 2) {
                                            Text([row.model, row.clientIp].compactMap { $0 }.joined(separator: " · "))
                                                .font(.system(size: 11.5, design: .monospaced))
                                            if let detail = row.detail, !detail.isEmpty {
                                                Text(detail).font(.system(size: 11)).foregroundStyle(.secondary)
                                            }
                                        }
                                        Spacer()
                                        Text(AI4SNumberFormatter.formatDateTime(row.timestamp))
                                            .font(.system(size: 10.5))
                                            .foregroundStyle(.tertiary)
                                    }
                                    .padding(.vertical, 4)
                                    Divider()
                                }
                            }
                        }
                        .padding(12)
                        .contentCardSurface(cornerRadius: 12)
                    }
                }
            }
        }
        .padding(20)
        .frame(width: 640, height: 500)
        .onAppear { loadMetrics() }
    }

    private func metricCard(_ title: String, _ value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.system(size: 11)).foregroundStyle(.secondary)
            Text(value).font(.system(size: 14.5, weight: .bold).monospacedDigit()).foregroundStyle(color).lineLimit(1)
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .contentCardSurface(cornerRadius: 12)
    }

    private func loadMetrics() {
        isLoading = true
        errorMessage = nil
        AI4SModelService.shared.fetchAPIKeyMetrics(id: apiKey.id) { res in
            isLoading = false
            switch res {
            case .success(let m):
                metrics = m
            case .failure(let err):
                errorMessage = err.localizedDescription
            }
        }
    }
}

// MARK: - Model Detail Sheet

@available(macOS 13.0, *)
public struct AI4SModelDetailSheet: View {
    @Environment(\.dismiss) private var dismiss

    let model: AI4SModelItem
    let endpoints: AI4SEndpoints
    @State private var mode = AI4SAccessMode.preferred
    @ObservedObject private var proxy = AI4SLocalProxy.shared
    let onGoChat: (String) -> Void
    let onToast: (String, Bool) -> Void

    @State private var exampleTarget: AI4SAgentIntegrationTarget = .openAIPython

    private var snippet: String {
        AI4SAgentIntegrationGenerator.generate(
            target: exampleTarget,
            endpoints: mode.resolve(endpoints),
            apiKey: "<YOUR_API_KEY>",
            modelId: model.modelId
        ).snippet
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 6) {
                    Text(model.modelId)
                        .font(.system(size: 16, weight: .bold, design: .monospaced))
                        .textSelection(.enabled)
                    HStack(spacing: 6) {
                        AI4SBadge(text: model.isReady ? "就绪" : "不可用", color: model.isReady ? .green : .orange)
                        AI4SBadge(text: model.isExternal ? "外部模型" : "校内部署", color: model.isExternal ? .purple : .blue)
                        ForEach(model.displayCategories, id: \.self) { cat in
                            AI4SBadge(text: cat, color: .secondary)
                        }
                    }
                }
                Spacer()
                Button {
                    dismiss()
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 17))
                        .foregroundStyle(.tertiary)
                }
                .buttonStyle(.plain)
            }

            if let desc = model.description, !desc.isEmpty {
                Text(desc)
                    .font(.system(size: 12.5))
                    .foregroundStyle(.secondary)
            }

            if !model.providerNames.isEmpty {
                Text("提供方：\(model.providerNames.joined(separator: "、"))")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.tertiary)
            }

            HStack {
                Text("调用示例")
                    .font(.system(size: 12.5, weight: .semibold))
                    .foregroundStyle(.secondary)
                Spacer()
                Picker("", selection: $exampleTarget) {
                    Text("Python").tag(AI4SAgentIntegrationTarget.openAIPython)
                    Text("cURL").tag(AI4SAgentIntegrationTarget.curlOpenAI)
                    Text("Anthropic").tag(AI4SAgentIntegrationTarget.curlAnthropic)
                    Text("Claude Code").tag(AI4SAgentIntegrationTarget.claudeCode)
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .frame(width: 280)
            }

            AI4SAddressPicker(endpoints: endpoints, mode: $mode, target: exampleTarget, onToast: onToast)

            ScrollView {
                Text(snippet)
                    .font(.system(size: 11.5, design: .monospaced))
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(12)
            }
            .frame(height: 190)
            .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 12))

            HStack {
                Button {
                    ai4sCopyToClipboard(model.modelId)
                    onToast("已复制模型 ID", false)
                } label: {
                    Label("复制 ID", systemImage: "doc.on.doc")
                }
                .liquidGlassButton(prominent: false)

                Button {
                    ai4sCopyToClipboard(snippet)
                    onToast("已复制调用示例", false)
                } label: {
                    Label("复制示例", systemImage: "chevron.left.forwardslash.chevron.right")
                }
                .liquidGlassButton(prominent: false)
                .disabled(mode == .local && !proxy.ready)

                Spacer()

                Button {
                    let id = model.modelId
                    dismiss()
                    onGoChat(id)
                } label: {
                    Label("去试验场对话", systemImage: "bubble.left.and.text.bubble.right")
                }
                .liquidGlassButton(prominent: true)
            }
        }
        .padding(22)
        .frame(width: 580)
    }
}

// MARK: - Model Access Request Sheet

@available(macOS 13.0, *)
public struct AI4SModelAccessRequestSheet: View {
    @Environment(\.dismiss) private var dismiss

    let item: AI4SModelAccessCatalogItem
    let onSubmitted: () -> Void
    let onToast: (String, Bool) -> Void

    @State private var reason: String = ""
    @State private var isSubmitting: Bool = false
    @State private var errorMessage: String? = nil

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("申请模型使用权限")
                .font(.system(size: 16, weight: .bold))
            Text(item.name)
                .font(.system(size: 13.5, weight: .semibold, design: .monospaced))
            if let desc = item.description, !desc.isEmpty {
                Text(desc).font(.system(size: 12)).foregroundStyle(.secondary)
            }

            VStack(alignment: .leading, spacing: 4) {
                Text("申请理由（可选）").font(.system(size: 12)).foregroundStyle(.secondary)
                TextEditor(text: $reason)
                    .font(.system(size: 12.5))
                    .frame(height: 90)
                    .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.primary.opacity(0.12), lineWidth: 1))
            }

            if let errorMessage {
                Text(errorMessage).font(.system(size: 12)).foregroundStyle(.red)
            }

            HStack {
                Spacer()
                Button("取消") { dismiss() }
                Button {
                    isSubmitting = true
                    errorMessage = nil
                    AI4SModelService.shared.submitModelAccessRequest(routeId: item.routeId, reason: reason) { res in
                        isSubmitting = false
                        switch res {
                        case .success:
                            onSubmitted()
                            onToast("已提交 \(item.name) 访问申请", false)
                            dismiss()
                        case .failure(let err):
                            errorMessage = err.localizedDescription
                        }
                    }
                } label: {
                    HStack(spacing: 5) {
                        if isSubmitting { ProgressView().controlSize(.small) }
                        Text("提交申请")
                    }
                }
                .liquidGlassButton(prominent: true)
                .disabled(isSubmitting)
            }
        }
        .padding(22)
        .frame(width: 440)
    }
}

// MARK: - Quota Adjustment Request Sheet

@available(macOS 13.0, *)
public struct AI4SQuotaRequestSheet: View {
    @Environment(\.dismiss) private var dismiss

    let onSubmitted: () -> Void
    let onToast: (String, Bool) -> Void

    @State private var quotaType: AI4SQuotaType = .dailyTokenLimit
    @State private var adjustmentMode: String = "increase"
    @State private var effectiveMode: String = "permanent"
    @State private var durationDaysText: String = "7"
    @State private var amountText: String = ""
    @State private var reason: String = ""
    @State private var isSubmitting: Bool = false
    @State private var errorMessage: String? = nil

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("申请配额调整")
                .font(.system(size: 16, weight: .bold))

            VStack(alignment: .leading, spacing: 6) {
                Text("配额类型").font(.system(size: 12)).foregroundStyle(.secondary)
                Picker("", selection: $quotaType) {
                    ForEach(AI4SQuotaType.allCases) { t in
                        Text("\(t.displayName) (\(t.unitHint))").tag(t)
                    }
                }
                .labelsHidden()
            }

            if quotaType.supportsTemporaryAndSet {
                HStack(spacing: 14) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("调整方式").font(.system(size: 12)).foregroundStyle(.secondary)
                        Picker("", selection: $adjustmentMode) {
                            Text("增加").tag("increase")
                            Text("设为目标值").tag("set")
                        }
                        .pickerStyle(.segmented)
                        .labelsHidden()
                    }
                    VStack(alignment: .leading, spacing: 4) {
                        Text("生效模式").font(.system(size: 12)).foregroundStyle(.secondary)
                        Picker("", selection: $effectiveMode) {
                            Text("永久").tag("permanent")
                            Text("临时").tag("temporary")
                        }
                        .pickerStyle(.segmented)
                        .labelsHidden()
                    }
                }

                if effectiveMode == "temporary" {
                    HStack {
                        Text("临时有效天数").font(.system(size: 12)).foregroundStyle(.secondary)
                        TextField("7", text: $durationDaysText)
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 90)
                        Text("天").font(.system(size: 12)).foregroundStyle(.secondary)
                    }
                }
            } else {
                Text("余额类配额仅支持永久增加（increase / permanent）。")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)
            }

            VStack(alignment: .leading, spacing: 4) {
                Text("申请数量（\(quotaType.unitHint)） *").font(.system(size: 12)).foregroundStyle(.secondary)
                TextField("请输入正数", text: $amountText)
                    .textFieldStyle(.roundedBorder)
            }

            VStack(alignment: .leading, spacing: 4) {
                Text("申请理由 *").font(.system(size: 12)).foregroundStyle(.secondary)
                TextEditor(text: $reason)
                    .font(.system(size: 12.5))
                    .frame(height: 84)
                    .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.primary.opacity(0.12), lineWidth: 1))
            }

            if let errorMessage {
                Text(errorMessage).font(.system(size: 12)).foregroundStyle(.red)
            }

            HStack {
                Spacer()
                Button("取消") { dismiss() }
                Button {
                    submit()
                } label: {
                    HStack(spacing: 5) {
                        if isSubmitting { ProgressView().controlSize(.small) }
                        Text("提交申请")
                    }
                }
                .liquidGlassButton(prominent: true)
                .disabled(isSubmitting)
            }
        }
        .padding(22)
        .frame(width: 480)
    }

    private func submit() {
        guard let amount = Double(amountText.trimmingCharacters(in: .whitespacesAndNewlines)), amount > 0 else {
            errorMessage = "请输入大于 0 的申请数量"
            return
        }
        let trimmedReason = reason.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedReason.isEmpty else {
            errorMessage = "请填写申请理由"
            return
        }
        let days = Int(durationDaysText.trimmingCharacters(in: .whitespacesAndNewlines))
        if quotaType.supportsTemporaryAndSet && effectiveMode == "temporary" && (days == nil || days! <= 0) {
            errorMessage = "临时调额请填写有效的天数"
            return
        }

        isSubmitting = true
        errorMessage = nil
        let payload = AI4SQuotaRequestPayload(
            quotaType: quotaType,
            amount: amount,
            reason: trimmedReason,
            effectiveMode: effectiveMode,
            durationDays: days,
            adjustmentMode: adjustmentMode
        )
        AI4SModelService.shared.submitQuotaRequest(payload) { res in
            isSubmitting = false
            switch res {
            case .success:
                onSubmitted()
                onToast("调额申请已提交，等待审批", false)
                dismiss()
            case .failure(let err):
                errorMessage = err.localizedDescription
            }
        }
    }
}

// MARK: - Playground (Chat SSE / Embedding / Rerank)

@available(macOS 13.0, *)
public struct CampusAI4SPlaygroundView: View {
    @ObservedObject var store: CampusAppStore

    @State private var mode: Int = 0 // 0: Chat, 1: Embedding, 2: Rerank
    @State private var apiKeyOverride: String = ""
    @State private var showParams: Bool = false

    // Chat state
    @State private var systemPrompt: String = ""
    @State private var temperature: Double = 0.7
    @State private var topP: Double = 0.9
    @State private var maxTokens: Int = 4096
    @State private var disableThinking: Bool = false
    @State private var messages: [AI4SPlaygroundMessage] = []
    @State private var inputText: String = ""
    @State private var isStreaming: Bool = false
    @State private var streamHandle: AI4SStreamHandle? = nil
    @State private var activeStreamId: UUID? = nil
    @State private var expandedReasoningIds: Set<UUID> = []
    @State private var showCodeSheet: Bool = false

    // Embedding state
    @State private var embedInput: String = ""
    @State private var embedResult: AI4SEmbeddingResult? = nil
    @State private var isEmbedding: Bool = false

    // Rerank state
    @State private var rerankQuery: String = ""
    @State private var rerankDocsText: String = ""
    @State private var rerankTopN: Int = 5
    @State private var rerankResults: [AI4SRerankResultItem] = []
    @State private var isReranking: Bool = false

    private var selectableModels: [String] {
        store.ai4sSnapshot?.allSelectableModelIds ?? []
    }

    private var currentEndpoints: AI4SEndpoints {
        store.ai4sSnapshot?.endpoints ?? AI4SEndpoints()
    }

    public init(store: CampusAppStore) {
        self.store = store
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            // 顶部控制条
            HStack(spacing: 10) {
                Picker("", selection: $mode) {
                    Text("对话 Chat").tag(0)
                    Text("向量 Embedding").tag(1)
                    Text("重排 Rerank").tag(2)
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .frame(width: 290)

                if selectableModels.isEmpty {
                    TextField("模型 ID", text: $store.ai4sSelectedPlaygroundModel)
                        .textFieldStyle(.roundedBorder)
                        .frame(maxWidth: 260)
                } else {
                    Picker("", selection: $store.ai4sSelectedPlaygroundModel) {
                        ForEach(selectableModels, id: \.self) { id in
                            Text(id).tag(id)
                        }
                    }
                    .labelsHidden()
                    .frame(maxWidth: 270)
                }

                Spacer()

                if mode == 0 {
                    Button {
                        showParams.toggle()
                    } label: {
                        Label("参数", systemImage: "slider.horizontal.3")
                    }
                    .liquidGlassButton(prominent: false)

                    Button {
                        showCodeSheet = true
                    } label: {
                        Label("调用代码", systemImage: "chevron.left.forwardslash.chevron.right")
                    }
                    .liquidGlassButton(prominent: false)

                    Button {
                        stopStream()
                        messages.removeAll()
                    } label: {
                        Label("清空", systemImage: "trash")
                    }
                    .liquidGlassButton(prominent: false)
                    .disabled(messages.isEmpty && !isStreaming)
                }
            }
            .padding(12)
            .liquidGlassCard(cornerRadius: 16)

            if showParams && mode == 0 {
                parameterPanel
            }

            if mode == 0 {
                chatBody
            } else if mode == 1 {
                embeddingBody
            } else {
                rerankBody
            }
        }
        .onAppear {
            if store.ai4sSelectedPlaygroundModel.isEmpty, let first = selectableModels.first {
                store.ai4sSelectedPlaygroundModel = first
            }
        }
        .onDisappear {
            stopStream()
        }
        .sheet(isPresented: $showCodeSheet) {
            AI4SExternalAgentSheet(
                endpoints: currentEndpoints,
                initialPlainKey: apiKeyOverride,
                initialModel: store.ai4sSelectedPlaygroundModel,
                availableModels: selectableModels,
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
    }

    private var parameterPanel: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 12) {
                Text("系统提示预设").font(.system(size: 11.5)).foregroundStyle(.secondary)
                Button("默认") { systemPrompt = "" }.buttonStyle(.bordered).controlSize(.small)
                Button("科研助手") { systemPrompt = "你是一名严谨的高校科研助手，请用结构化、可核验的方式回答问题，并明确标注假设与局限。" }.buttonStyle(.bordered).controlSize(.small)
                Button("代码专家") { systemPrompt = "你是精通 Python/Swift/C++ 与科学计算的资深工程师，优先给出可直接运行的简洁代码。" }.buttonStyle(.bordered).controlSize(.small)
                Button("JSON 输出") { systemPrompt = "请仅输出合法的 JSON 对象，不要附加额外解释。" }.buttonStyle(.bordered).controlSize(.small)
                Spacer()
                Toggle("关闭深度思考", isOn: $disableThinking)
                    .toggleStyle(.checkbox)
                    .font(.system(size: 12))
            }

            TextField("自定义 System Prompt（可选）", text: $systemPrompt)
                .textFieldStyle(.roundedBorder)

            HStack(spacing: 18) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(String(format: "Temperature: %.2f", temperature)).font(.system(size: 11.5)).foregroundStyle(.secondary)
                    Slider(value: $temperature, in: 0...2, step: 0.05)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text(String(format: "Top P: %.2f", topP)).font(.system(size: 11.5)).foregroundStyle(.secondary)
                    Slider(value: $topP, in: 0.05...1.0, step: 0.05)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text("Max Tokens: \(maxTokens)").font(.system(size: 11.5)).foregroundStyle(.secondary)
                    Slider(value: Binding(get: { Double(maxTokens) }, set: { maxTokens = Int($0) }), in: 64...8192, step: 64)
                }
            }

            SecureField("可选：使用指定 API Key 覆盖会话 Cookie", text: $apiKeyOverride)
                .textFieldStyle(.roundedBorder)
        }
        .padding(14)
        .contentCardSurface(cornerRadius: 14)
    }

    private var chatBody: some View {
        VStack(spacing: 12) {
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 12) {
                    if messages.isEmpty {
                        VStack(spacing: 8) {
                            Image(systemName: "bubble.left.and.text.bubble.right")
                                .font(.system(size: 28))
                                .foregroundStyle(.tertiary)
                            Text("选择模型后直接发起流式对话（默认使用当前统一认证会话）")
                                .font(.system(size: 12.5))
                                .foregroundStyle(.secondary)
                        }
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 64)
                    } else {
                        ForEach(messages) { msg in
                            messageRow(msg)
                        }
                    }
                }
                .padding(14)
            }
            .frame(minHeight: 340, maxHeight: 520)
            .contentCardSurface(cornerRadius: 16)

            VStack(alignment: .trailing, spacing: 8) {
                TextEditor(text: $inputText)
                    .font(.system(size: 13))
                    .frame(height: 78)
                    .padding(6)
                    .background(Color.primary.opacity(0.035), in: RoundedRectangle(cornerRadius: 12))
                    .overlay(RoundedRectangle(cornerRadius: 12).stroke(Color.primary.opacity(0.10), lineWidth: 0.8))

                HStack {
                    Text("⌘↩ 发送 · 模型：\(store.ai4sSelectedPlaygroundModel.isEmpty ? "未选择" : store.ai4sSelectedPlaygroundModel)")
                        .font(.system(size: 11))
                        .foregroundStyle(.tertiary)
                    Spacer()
                    if isStreaming {
                        Button {
                            stopStream()
                        } label: {
                            Label("停止生成", systemImage: "stop.circle.fill")
                        }
                        .liquidGlassButton(prominent: false)
                        .tint(.red)
                    }
                    Button {
                        sendChat()
                    } label: {
                        Label(isStreaming ? "生成中…" : "发送", systemImage: "paperplane.fill")
                    }
                    .liquidGlassButton(prominent: true)
                    .keyboardShortcut(.return, modifiers: .command)
                    .disabled(isStreaming || inputText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || store.ai4sSelectedPlaygroundModel.isEmpty)
                }
            }
        }
    }

    private func messageRow(_ msg: AI4SPlaygroundMessage) -> some View {
        let isUser = msg.role == .user
        return VStack(alignment: isUser ? .trailing : .leading, spacing: 6) {
            HStack(spacing: 6) {
                if !isUser {
                    Image(systemName: "cpu")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(Color.accentColor)
                    Text("模型回复")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(.secondary)
                    Spacer()
                    if let usage = msg.usage {
                        Text("\(AI4SNumberFormatter.formatTokens(usage.totalTokens)) tok")
                            .font(.system(size: 10.5).monospacedDigit())
                            .foregroundStyle(.tertiary)
                    }
                    Button {
                        ai4sCopyToClipboard(msg.content)
                        store.showToast("已复制回复内容")
                    } label: {
                        Image(systemName: "doc.on.doc")
                            .font(.system(size: 11))
                    }
                    .buttonStyle(.plain)
                    .foregroundStyle(.secondary)
                } else {
                    Spacer()
                    Text("我").font(.system(size: 11, weight: .semibold)).foregroundStyle(.secondary)
                }
            }

            if !msg.reasoning.isEmpty {
                let expanded = Binding<Bool>(
                    get: { expandedReasoningIds.contains(msg.id) },
                    set: { on in
                        if on { expandedReasoningIds.insert(msg.id) }
                        else { expandedReasoningIds.remove(msg.id) }
                    }
                )
                DisclosureGroup("思考过程（\(msg.reasoning.count) 字符）", isExpanded: expanded) {
                    Text(msg.reasoning)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .textSelection(.enabled)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.top, 4)
                }
                .font(.system(size: 11, weight: .medium))
                .foregroundStyle(.secondary)
                .padding(10)
                .background(Color.primary.opacity(0.035), in: RoundedRectangle(cornerRadius: 10))
            }

            Text(msg.content.isEmpty && isStreaming && msg.id == messages.last?.id ? "…" : msg.content)
                .font(.system(size: 13))
                .textSelection(.enabled)
                .padding(12)
                .background(
                    isUser ? Color.accentColor.opacity(0.16) : Color.primary.opacity(0.05),
                    in: RoundedRectangle(cornerRadius: 12)
                )
        }
        .frame(maxWidth: .infinity, alignment: isUser ? .trailing : .leading)
    }

    private func sendChat() {
        let prompt = inputText.trimmingCharacters(in: .whitespacesAndNewlines)
        let model = store.ai4sSelectedPlaygroundModel.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !prompt.isEmpty, !model.isEmpty else { return }

        inputText = ""
        let userMsg = AI4SPlaygroundMessage(role: .user, content: prompt)
        let assistantMsg = AI4SPlaygroundMessage(role: .assistant, content: "")
        let assistantId = assistantMsg.id

        var requestMessages: [AI4SPlaygroundMessage] = []
        let sys = systemPrompt.trimmingCharacters(in: .whitespacesAndNewlines)
        if !sys.isEmpty {
            requestMessages.append(AI4SPlaygroundMessage(role: .system, content: sys))
        }
        requestMessages.append(contentsOf: messages)
        requestMessages.append(userMsg)

        messages.append(userMsg)
        messages.append(assistantMsg)
        let streamId = UUID()
        activeStreamId = streamId
        isStreaming = true

        streamHandle = AI4SModelService.shared.streamChatCompletion(
            model: model,
            messages: requestMessages,
            temperature: temperature,
            topP: topP,
            maxTokens: maxTokens,
            disableThinking: disableThinking,
            apiKeyOverride: apiKeyOverride,
            onDelta: { event in
                guard activeStreamId == streamId else { return }
                guard let idx = messages.firstIndex(where: { $0.id == assistantId }) else { return }
                if let c = event.contentDelta { messages[idx].content += c }
                if let r = event.reasoningDelta { messages[idx].reasoning += r }
                if let u = event.usage { messages[idx].usage = u }
            },
            onCompletion: { result in
                guard activeStreamId == streamId else { return }
                activeStreamId = nil
                isStreaming = false
                streamHandle = nil
                switch result {
                case .success(let usage):
                    if let usage, let idx = messages.firstIndex(where: { $0.id == assistantId }) {
                        messages[idx].usage = usage
                    }
                case .failure(let err):
                    let ns = err as NSError
                    if ns.code != NSURLErrorCancelled {
                        if let idx = messages.firstIndex(where: { $0.id == assistantId }), messages[idx].content.isEmpty {
                            messages[idx].content = "调用失败：\(err.localizedDescription)"
                        }
                        store.showToast(err.localizedDescription, isError: true)
                    }
                }
            }
        )
    }

    private func stopStream() {
        activeStreamId = nil
        streamHandle?.cancel()
        streamHandle = nil
        isStreaming = false
    }

    private var embeddingBody: some View {
        VStack(alignment: .leading, spacing: 12) {
            TextEditor(text: $embedInput)
                .font(.system(size: 13))
                .frame(height: 120)
                .padding(6)
                .contentCardSurface(cornerRadius: 12)

            HStack {
                SecureField("可选 API Key 覆盖", text: $apiKeyOverride)
                    .textFieldStyle(.roundedBorder)
                    .frame(maxWidth: 260)
                Spacer()
                Button {
                    let text = embedInput.trimmingCharacters(in: .whitespacesAndNewlines)
                    guard !text.isEmpty, !store.ai4sSelectedPlaygroundModel.isEmpty else { return }
                    isEmbedding = true
                    AI4SModelService.shared.runEmbedding(
                        model: store.ai4sSelectedPlaygroundModel,
                        input: text,
                        apiKeyOverride: apiKeyOverride
                    ) { res in
                        isEmbedding = false
                        switch res {
                        case .success(let r): embedResult = r
                        case .failure(let err): store.showToast(err.localizedDescription, isError: true)
                        }
                    }
                } label: {
                    HStack(spacing: 5) {
                        if isEmbedding { ProgressView().controlSize(.small) }
                        Text("生成向量")
                    }
                }
                .liquidGlassButton(prominent: true)
                .disabled(isEmbedding || embedInput.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || store.ai4sSelectedPlaygroundModel.isEmpty)
            }

            if let r = embedResult {
                VStack(alignment: .leading, spacing: 10) {
                    HStack(spacing: 14) {
                        AI4SBadge(text: "维度 \(r.dimension)", color: .blue)
                        AI4SBadge(text: String(format: "L2 范数 %.4f", r.l2Norm), color: .teal)
                        if let t = r.totalTokens {
                            AI4SBadge(text: "\(t) tokens", color: .secondary)
                        }
                        Spacer()
                        Button("复制完整 JSON") {
                            if let data = try? JSONSerialization.data(withJSONObject: r.vector),
                               let json = String(data: data, encoding: .utf8) {
                                ai4sCopyToClipboard(json)
                                store.showToast("已复制向量 JSON")
                            }
                        }
                        .liquidGlassButton(prominent: false)
                    }
                    let preview = r.vector.prefix(12).map { String(format: "%.6f", $0) }.joined(separator: ", ")
                    Text("[\(preview)\(r.vector.count > 12 ? ", …" : "")]")
                        .font(.system(size: 11.5, design: .monospaced))
                        .textSelection(.enabled)
                        .foregroundStyle(.secondary)
                }
                .padding(14)
                .contentCardSurface(cornerRadius: 14)
            }
        }
    }

    private var rerankBody: some View {
        VStack(alignment: .leading, spacing: 12) {
            TextField("输入查询语句 (Query)", text: $rerankQuery)
                .textFieldStyle(.roundedBorder)

            VStack(alignment: .leading, spacing: 4) {
                Text("候选文档（每行一条）").font(.system(size: 12)).foregroundStyle(.secondary)
                TextEditor(text: $rerankDocsText)
                    .font(.system(size: 12.5))
                    .frame(height: 130)
                    .padding(6)
                    .contentCardSurface(cornerRadius: 12)
            }

            HStack {
                Stepper("Top N：\(rerankTopN)", value: $rerankTopN, in: 1...50)
                    .frame(width: 140)
                SecureField("可选 API Key 覆盖", text: $apiKeyOverride)
                    .textFieldStyle(.roundedBorder)
                    .frame(maxWidth: 240)
                Spacer()
                Button {
                    let docs = rerankDocsText
                        .components(separatedBy: .newlines)
                        .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
                        .filter { !$0.isEmpty }
                    let q = rerankQuery.trimmingCharacters(in: .whitespacesAndNewlines)
                    guard !q.isEmpty, !docs.isEmpty, !store.ai4sSelectedPlaygroundModel.isEmpty else { return }
                    isReranking = true
                    AI4SModelService.shared.runRerank(
                        model: store.ai4sSelectedPlaygroundModel,
                        query: q,
                        documents: docs,
                        topN: rerankTopN,
                        apiKeyOverride: apiKeyOverride
                    ) { res in
                        isReranking = false
                        switch res {
                        case .success(let items): rerankResults = items
                        case .failure(let err): store.showToast(err.localizedDescription, isError: true)
                        }
                    }
                } label: {
                    HStack(spacing: 5) {
                        if isReranking { ProgressView().controlSize(.small) }
                        Text("执行重排")
                    }
                }
                .liquidGlassButton(prominent: true)
                .disabled(isReranking || rerankQuery.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || store.ai4sSelectedPlaygroundModel.isEmpty)
            }

            if !rerankResults.isEmpty {
                VStack(spacing: 8) {
                    ForEach(rerankResults) { item in
                        VStack(alignment: .leading, spacing: 6) {
                            HStack {
                                AI4SBadge(text: "#\(item.index + 1)", color: .accentColor)
                                Spacer()
                                Text(String(format: "%.4f", item.relevanceScore))
                                    .font(.system(size: 12, weight: .bold).monospacedDigit())
                                    .foregroundStyle(Color.accentColor)
                            }
                            CampusAnimatedProgressBar(
                                ratio: max(0, min(1, item.relevanceScore)),
                                tint: .accentColor,
                                height: 6
                            )
                            Text(item.document)
                                .font(.system(size: 12.5))
                                .textSelection(.enabled)
                        }
                        .padding(12)
                        .contentCardSurface(cornerRadius: 12)
                    }
                }
            }
        }
    }
}
