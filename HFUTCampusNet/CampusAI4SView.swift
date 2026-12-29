import SwiftUI
import AppKit

/// AI4S 科研一体化平台（模型服务 `http://172.31.243.207/#/research/models`）原生 macOS SwiftUI Liquid Glass 视图。
@available(macOS 13.0, *)
public struct CampusAI4SView: View {
    @ObservedObject var store: CampusAppStore

    // Sheet states
    @State private var showKeyEditor: Bool = false
    @State private var editingKey: AI4SAPIKey? = nil
    @State private var createdKeyResult: AI4SAPIKeyCreatedResponse? = nil
    @State private var metricsKey: AI4SAPIKey? = nil
    @State private var agentSheetKey: AI4SAPIKey? = nil
    @State private var agentSheetPlainKey: String = ""
    @State private var showAgentSheet: Bool = false
    @State private var detailModel: AI4SModelItem? = nil
    @State private var accessRequestItem: AI4SModelAccessCatalogItem? = nil
    @State private var showQuotaRequestSheet: Bool = false
    @State private var pendingDeleteKey: AI4SAPIKey? = nil
    @State private var revealingKeyIds: Set<Int> = []

    // Filters
    @State private var keySearch: String = ""
    @State private var keyScopeFilter: String = "all"
    @State private var modelSearch: String = ""
    @State private var modelCategoryFilter: String = "all"
    @State private var modelSourceFilter: String = "all"
    @State private var showAccessHistory: Bool = true
    @State private var selectedChartDate: String? = nil
    @State private var chartAnimated: Bool = false

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var snapshot: AI4SDashboardSnapshot? { store.ai4sSnapshot }
    private var endpoints: AI4SEndpoints { snapshot?.endpoints ?? AI4SEndpoints() }
    private var selectableModels: [String] { snapshot?.allSelectableModelIds ?? [] }

    private var filteredKeys: [AI4SAPIKey] {
        let keys = snapshot?.apiKeys ?? []
        let q = keySearch.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return keys.filter { key in
            if keyScopeFilter != "all" {
                let hasScope = key.scope.contains("*") || key.scope.contains(keyScopeFilter)
                if !hasScope { return false }
            }
            if !q.isEmpty {
                let hay = "\(key.name) \(key.description ?? "") \(key.maskedValue)".lowercased()
                if !hay.contains(q) { return false }
            }
            return true
        }
    }

    private var availableCategories: [String] {
        let cats = (snapshot?.myModels ?? []).flatMap(\.displayCategories)
        return ["all"] + AI4SNumberFormatter.uniquePreservingOrder(cats).sorted()
    }

    private var filteredModels: [AI4SModelItem] {
        let models = snapshot?.myModels ?? []
        let q = modelSearch.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return models.filter { m in
            if modelCategoryFilter != "all" && !m.displayCategories.contains(modelCategoryFilter) {
                return false
            }
            if modelSourceFilter == "internal" && m.isExternal { return false }
            if modelSourceFilter == "external" && !m.isExternal { return false }
            if !q.isEmpty {
                let hay = "\(m.modelId) \(m.name) \(m.description ?? "") \(m.providerNames.joined(separator: " "))".lowercased()
                if !hay.contains(q) { return false }
            }
            return true
        }
    }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                WebVPNNotice(isAI4S: true)
                if store.ai4sTab == 0 || snapshot == nil { AI4SProxyControl() }
                if !AI4SModelService.shared.canAccessCampus && snapshot != nil {
                    Label("请登录统一身份认证或 WebVPN，当前显示上次同步的数据。", systemImage: "wifi.slash")
                        .foregroundColor(.secondary)
                }
                if snapshot == nil && !store.isSyncingAI4S {
                    emptyOrAuthStateCard
                } else {
                    Group {
                        switch store.ai4sTab {
                        case 0:
                            apiOverviewTab
                        case 1:
                            modelPlazaTab
                        case 2:
                            usageQuotaTab
                        default:
                            CampusAI4SPlaygroundView(store: store)
                        }
                    }
                    .id(store.ai4sTab)
                    .transition(.opacity.combined(with: .offset(y: 6)))
                }
            }
            .animation(CampusMotion.snappy, value: store.ai4sTab)
            .padding(.horizontal, 24)
            .padding(.vertical, 18)
            .frame(maxWidth: 1120)
            .frame(maxWidth: .infinity)
        }
        .onAppear {
            store.syncAllSnapshots()
            if AI4SModelService.shared.canAccessCampus && store.ai4sSnapshot == nil && !store.isSyncingAI4S {
                if WebVPNQuery.shared.hasSession || !(SettingsManager.shared.casTgcCookie ?? "").isEmpty {
                    store.syncAI4SModels(forceSSO: false)
                }
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.08) {
                chartAnimated = true
            }
        }
        .onChange(of: store.ai4sPresentCreateKeySheet) { shouldPresent in
            if shouldPresent {
                store.ai4sPresentCreateKeySheet = false
                editingKey = nil
                showKeyEditor = true
            }
        }
        .sheet(isPresented: $showKeyEditor) {
            AI4SAPIKeyEditorSheet(
                editingKey: editingKey,
                availableModels: selectableModels,
                paymentGroups: snapshot?.paymentGroups ?? [],
                onCreated: { created in
                    store.syncAllSnapshots()
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                        createdKeyResult = created
                    }
                },
                onUpdated: {
                    store.syncAllSnapshots()
                },
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
        .sheet(item: Binding(
            get: { createdKeyResult.map { IdentifiableWrapper(id: $0.value, payload: $0) } },
            set: { if $0 == nil { createdKeyResult = nil } }
        )) { wrap in
            AI4SAPIKeyCreatedSheet(
                created: wrap.payload,
                endpoints: endpoints,
                defaultModel: selectableModels.first ?? "",
                onOpenAgentIntegration: { plainKey in
                    agentSheetKey = nil
                    agentSheetPlainKey = plainKey
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                        showAgentSheet = true
                    }
                },
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
        .sheet(isPresented: $showAgentSheet) {
            AI4SExternalAgentSheet(
                endpoints: endpoints,
                sourceKey: agentSheetKey,
                initialPlainKey: agentSheetPlainKey,
                initialModel: selectableModels.first ?? "",
                availableModels: selectableModels,
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
        .sheet(item: $metricsKey) { key in
            AI4SAPIKeyMetricsSheet(apiKey: key)
        }
        .sheet(item: $detailModel) { model in
            AI4SModelDetailSheet(
                model: model,
                endpoints: endpoints,
                onGoChat: { modelId in
                    store.ai4sSelectedPlaygroundModel = modelId
                    store.ai4sTab = 3
                },
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
        .sheet(item: $accessRequestItem) { item in
            AI4SModelAccessRequestSheet(
                item: item,
                onSubmitted: { store.syncAllSnapshots() },
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
        .sheet(isPresented: $showQuotaRequestSheet) {
            AI4SQuotaRequestSheet(
                onSubmitted: { store.syncAllSnapshots() },
                onToast: { msg, isErr in store.showToast(msg, isError: isErr) }
            )
        }
        .alert("删除 API Key", isPresented: Binding(
            get: { pendingDeleteKey != nil },
            set: { if !$0 { pendingDeleteKey = nil } }
        )) {
            Button("取消", role: .cancel) { pendingDeleteKey = nil }
            Button("确认删除", role: .destructive) {
                if let key = pendingDeleteKey {
                    deleteKey(key)
                }
                pendingDeleteKey = nil
            }
        } message: {
            Text("确认永久删除「\(pendingDeleteKey?.name ?? "")」吗？删除后使用该 Key 的工具将立即无法调用。")
        }
    }

    // MARK: - Empty / Auth State

    private var emptyOrAuthStateCard: some View {
        VStack(spacing: 16) {
            Image(systemName: "cpu")
                .font(.system(size: 38, weight: .light))
                .foregroundStyle(Color.mint)
            Text("合肥工业大学 AI4S 科研模型平台")
                .font(.system(size: 18, weight: .bold))
            Text(store.ai4sLastError ?? "校内直连 AI4S，校外通过 WebVPN 访问。优先复用已有的统一身份认证，若需验证，请打开网页版完成登录。")
                .font(.system(size: 13))
                .foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
                .frame(maxWidth: 540)

            HStack(spacing: 12) {
                Button {
                    store.syncAI4SModels(forceSSO: true)
                } label: {
                    Label("自动换票连接", systemImage: "arrow.triangle.2.circlepath")
                }
                .liquidGlassButton(prominent: true)

                Button {
                    store.openUnifiedSSO()
                } label: {
                    Label("统一身份认证登录", systemImage: "person.badge.key")
                }
                .liquidGlassButton(prominent: false)

                Button {
                    AI4SModelService.shared.openWebsite(AI4SModelService.webModelsURL)
                } label: {
                    Label("打开网页版", systemImage: "safari")
                }
                .liquidGlassButton(prominent: false)
            }
        }
        .padding(.vertical, 52)
        .padding(.horizontal, 28)
        .frame(maxWidth: .infinity)
        .liquidGlassCard(cornerRadius: 22)
    }

    // MARK: - Tab 0: API 管理

    private var apiOverviewTab: some View {
        VStack(alignment: .leading, spacing: 18) {
            // 3 KPI Summary Cards
            LiquidGlassGroup(spacing: 12) {
                HStack(spacing: 12) {
                    Button {
                        store.ai4sTab = 2
                    } label: {
                        kpiCard(
                            title: "近 30 天 Token",
                            value: AI4SNumberFormatter.formatTokens(snapshot?.usageSummary30d.totalTokens ?? 0),
                            detail: "\(AI4SNumberFormatter.formatNumber(snapshot?.usageSummary30d.apiRequests ?? 0)) 次请求",
                            color: .blue
                        )
                    }
                    .buttonStyle(.plain)

                    VStack(alignment: .leading, spacing: 6) {
                        HStack {
                            Text("配额与余额")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundStyle(.secondary)
                            Spacer()
                            Button("申请调额 >") {
                                showQuotaRequestSheet = true
                            }
                            .buttonStyle(.link)
                            .font(.system(size: 11))
                        }
                        Text(snapshot?.billing?.primarySummaryText ?? "待同步")
                            .font(.system(size: 20, weight: .bold).monospacedDigit())
                            .foregroundStyle(.mint)
                            .lineLimit(1)
                        Text(snapshot?.billing?.unlimited == true ? "无限额账号" : "点击右上角提交调额申请")
                            .font(.system(size: 11))
                            .foregroundStyle(.tertiary)
                    }
                    .padding(16)
                    .frame(maxWidth: .infinity, minHeight: 100, alignment: .leading)
                    .liquidGlassCard(cornerRadius: 18, interactive: true)

                    Button {
                        store.ai4sTab = 1
                    } label: {
                        kpiCard(
                            title: "密钥 / 可用模型",
                            value: "\(snapshot?.apiKeys.count ?? 0) / \(selectableModels.count)",
                            detail: AI4SModelService.shared.usesWebVPN || AI4SLocalProxy.shared.ready ? "WebVPN 本地代理 · 接入外部工具" : "Endpoint：\(endpoints.openAIBaseURL)",
                            color: .indigo
                        )
                    }
                    .buttonStyle(.plain)
                }
            }
            .campusStaggeredAppear(index: 0)

            // 筛选与新建条
            HStack(spacing: 10) {
                LiquidGlassSearchBar(placeholder: "搜索 API Key 名称、备注或掩码…", text: $keySearch)
                    .frame(maxWidth: 320)

                Picker("", selection: $keyScopeFilter) {
                    Text("全部").tag("all")
                    Text("推理").tag("inference")
                    Text("管理").tag("management")
                    Text("MCP").tag("mcp")
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .frame(width: 220)

                Spacer()

                Button {
                    AI4SModelService.shared.openWebsite(AI4SModelService.webTrainingURL)
                } label: {
                    Label("模型微调", systemImage: "safari")
                }
                .liquidGlassButton(prominent: false)

                Button {
                    editingKey = nil
                    showKeyEditor = true
                } label: {
                    Label("新建 API Key", systemImage: "plus")
                }
                .liquidGlassButton(prominent: true)
            }

            if filteredKeys.isEmpty {
                VStack(spacing: 10) {
                    Image(systemName: "key.slash")
                        .font(.system(size: 28))
                        .foregroundStyle(.tertiary)
                    Text((snapshot?.apiKeys.isEmpty ?? true) ? "还没有创建个人 API Key" : "没有匹配的 API Key")
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                    if snapshot?.apiKeys.isEmpty ?? true {
                        Button("立即创建第一个 API Key") {
                            editingKey = nil
                            showKeyEditor = true
                        }
                        .liquidGlassButton(prominent: true)
                    }
                }
                .frame(maxWidth: .infinity)
                .padding(.vertical, 44)
                .contentCardSurface(cornerRadius: 16)
            } else {
                LazyVStack(spacing: 10) {
                    ForEach(filteredKeys) { key in
                        apiKeyCard(key)
                    }
                }
            }
        }
    }

    private func apiKeyCard(_ key: AI4SAPIKey) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top, spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 8) {
                        Text(key.name)
                            .font(.system(size: 14, weight: .semibold))
                        AI4SBadge(text: key.scopeSummary, color: .blue)
                        if key.isExpired {
                            AI4SBadge(text: "已过期", color: .red)
                        }
                        if key.totalThrottledHits > 0 {
                            AI4SBadge(text: "限流 \(key.totalThrottledHits) 次", color: .orange)
                        }
                    }

                    Text(key.maskedValue)
                        .font(.system(size: 11.5, design: .monospaced))
                        .foregroundStyle(.secondary)

                    if let desc = key.description, !desc.isEmpty {
                        Text(desc)
                            .font(.system(size: 11.5))
                            .foregroundStyle(.tertiary)
                            .lineLimit(1)
                    }
                }

                Spacer()

                VStack(alignment: .trailing, spacing: 3) {
                    Text("\(AI4SNumberFormatter.formatTokens(key.totalTokens)) tok · \(AI4SNumberFormatter.formatNumber(key.totalRequests)) req")
                        .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                        .foregroundStyle(.secondary)
                    Text(key.expiresAt == nil ? "永不过期" : "到期 \(AI4SNumberFormatter.formatShortDate(key.expiresAt))")
                        .font(.system(size: 11))
                        .foregroundStyle(.tertiary)
                }
            }

            HStack(spacing: 8) {
                AI4SBadge(
                    text: key.allowsAllModels ? "全部模型" : "限 \(key.allowedModelNames.count) 模型",
                    color: key.allowsAllModels ? .green : .indigo
                )
                if let c = key.effectiveConcurrency { AI4SBadge(text: "并发 \(c)", color: .secondary) }
                if let r = key.effectiveRPM { AI4SBadge(text: "RPM \(r)", color: .secondary) }
                if let t = key.effectiveTPM { AI4SBadge(text: "TPM \(AI4SNumberFormatter.formatTokens(Int64(t)))", color: .secondary) }
                if let b = key.budgetLimit { AI4SBadge(text: String(format: "预算 ¥%.0f", b), color: .secondary) }
                if !key.allowedCidrs.isEmpty { AI4SBadge(text: "IP 限制 \(key.allowedCidrs.count)", color: .purple) }

                Spacer()

                Button {
                    copyAPIKey(key)
                } label: {
                    HStack(spacing: 4) {
                        if revealingKeyIds.contains(key.id) {
                            ProgressView().controlSize(.mini)
                        } else {
                            Image(systemName: "doc.on.doc")
                        }
                        Text(key.isRevealable ? "复制" : "复制掩码")
                    }
                }
                .buttonStyle(.bordered)
                .controlSize(.small)

                Button {
                    agentSheetKey = key
                    agentSheetPlainKey = ""
                    showAgentSheet = true
                } label: {
                    Label("接入工具", systemImage: "terminal")
                }
                .buttonStyle(.bordered)
                .controlSize(.small)

                Button {
                    metricsKey = key
                } label: {
                    Label("监控", systemImage: "waveform.path.ecg")
                }
                .buttonStyle(.bordered)
                .controlSize(.small)

                Button {
                    editingKey = key
                    showKeyEditor = true
                } label: {
                    Label("编辑", systemImage: "pencil")
                }
                .buttonStyle(.bordered)
                .controlSize(.small)

                Button(role: .destructive) {
                    pendingDeleteKey = key
                } label: {
                    Image(systemName: "trash")
                }
                .buttonStyle(.bordered)
                .controlSize(.small)
                .help("删除此 API Key")
            }
        }
        .padding(14)
        .contentCardSurface(cornerRadius: 15)
    }

    private func copyAPIKey(_ key: AI4SAPIKey) {
        if !key.isRevealable {
            ai4sCopyToClipboard(key.maskedValue)
            store.showToast("该 Key 不支持回显，已复制掩码")
            return
        }
        revealingKeyIds.insert(key.id)
        AI4SModelService.shared.revealAPIKey(id: key.id) { res in
            revealingKeyIds.remove(key.id)
            switch res {
            case .success(let value):
                ai4sCopyToClipboard(value)
                store.showToast("已复制完整 API Key：\(key.name)")
            case .failure(let err):
                store.showToast("获取明文 Key 失败：\(err.localizedDescription)", isError: true)
            }
        }
    }

    private func deleteKey(_ key: AI4SAPIKey) {
        store.showToast("正在删除 \(key.name)…")
        AI4SModelService.shared.deleteAPIKey(id: key.id) { res in
            switch res {
            case .success:
                store.syncAllSnapshots()
                store.showToast("已删除 API Key：\(key.name)")
            case .failure(let err):
                store.showToast("删除失败：\(err.localizedDescription)", isError: true)
            }
        }
    }

    // MARK: - Tab 1: 模型广场

    private var modelPlazaTab: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack(spacing: 10) {
                LiquidGlassSearchBar(placeholder: "搜索模型 ID、描述或提供方…", text: $modelSearch)
                    .frame(maxWidth: 320)

                Picker("", selection: $modelSourceFilter) {
                    Text("全部来源").tag("all")
                    Text("校内").tag("internal")
                    Text("外部").tag("external")
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .frame(width: 210)

                Spacer()

                Picker("分类", selection: $modelCategoryFilter) {
                    ForEach(availableCategories, id: \.self) { cat in
                        Text(cat == "all" ? "全部分类" : cat).tag(cat)
                    }
                }
                .frame(width: 140)
            }

            if filteredModels.isEmpty {
                VStack(spacing: 8) {
                    Image(systemName: "square.grid.3x3")
                        .font(.system(size: 28))
                        .foregroundStyle(.tertiary)
                    Text("暂无匹配的可用模型")
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity)
                .padding(.vertical, 36)
                .contentCardSurface(cornerRadius: 16)
            } else {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 300), spacing: 12)], spacing: 12) {
                    ForEach(filteredModels) { model in
                        modelCard(model)
                    }
                }
            }

            // 可申请模型目录
            let catalog = (snapshot?.accessCatalog ?? []).filter { !$0.hasAccess }
            if !catalog.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    Text("可申请访问的模型目录 (\(catalog.count))")
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundStyle(.secondary)

                    ForEach(catalog) { item in
                        HStack(spacing: 12) {
                            VStack(alignment: .leading, spacing: 3) {
                                Text(item.name)
                                    .font(.system(size: 13, weight: .semibold, design: .monospaced))
                                if let desc = item.description, !desc.isEmpty {
                                    Text(desc)
                                        .font(.system(size: 11.5))
                                        .foregroundStyle(.secondary)
                                        .lineLimit(2)
                                }
                            }
                            Spacer()
                            if item.requestStatus == "pending" {
                                AI4SBadge(text: "审批中", color: .orange)
                            } else {
                                if item.requestStatus == "rejected" {
                                    AI4SBadge(text: "曾被拒", color: .red)
                                }
                                Button("申请权限") {
                                    accessRequestItem = item
                                }
                                .liquidGlassButton(prominent: false)
                                .controlSize(.small)
                            }
                        }
                        .padding(12)
                        .contentCardSurface(cornerRadius: 12)
                    }
                }
            }

            // 我的模型申请记录
            if let requests = snapshot?.accessRequests, !requests.isEmpty {
                DisclosureGroup("我的模型申请记录 (\(requests.count))", isExpanded: $showAccessHistory) {
                    LazyVStack(spacing: 8) {
                        ForEach(requests) { req in
                            HStack(spacing: 10) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(req.routeName ?? "模型 #\(req.routeId)")
                                        .font(.system(size: 12.5, weight: .semibold, design: .monospaced))
                                    if let reason = req.reason, !reason.isEmpty {
                                        Text("理由：\(reason)").font(.system(size: 11)).foregroundStyle(.secondary)
                                    }
                                    if let dReason = req.decisionReason, !dReason.isEmpty {
                                        Text("审批意见：\(dReason)").font(.system(size: 11)).foregroundStyle(.tertiary)
                                    }
                                }
                                Spacer()
                                AI4SBadge(
                                    text: req.statusDisplayName,
                                    color: req.status == "approved" ? .green : (req.status == "rejected" ? .red : .orange)
                                )
                                Text(AI4SNumberFormatter.formatShortDate(req.createdAt))
                                    .font(.system(size: 10.5))
                                    .foregroundStyle(.tertiary)
                            }
                            .padding(10)
                            .contentCardSurface(cornerRadius: 10)
                        }
                    }
                    .padding(.top, 8)
                }
                .font(.system(size: 13.5, weight: .semibold))
                .padding(14)
                .liquidGlassCard(cornerRadius: 16)
            }
        }
    }

    private func modelCard(_ model: AI4SModelItem) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(model.modelId)
                        .font(.system(size: 13.5, weight: .semibold, design: .monospaced))
                        .lineLimit(1)
                    HStack(spacing: 5) {
                        AI4SBadge(text: model.isReady ? "就绪" : "不可用", color: model.isReady ? .green : .orange)
                        AI4SBadge(text: model.isExternal ? "外部" : "校内", color: model.isExternal ? .purple : .blue)
                        ForEach(model.displayCategories.prefix(2), id: \.self) { cat in
                            AI4SBadge(text: cat, color: .secondary)
                        }
                    }
                }
                Spacer()
            }

            if let desc = model.description, !desc.isEmpty {
                Text(desc)
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)
                    .lineLimit(2)
            } else if !model.providerNames.isEmpty {
                Text("提供方：\(model.providerNames.joined(separator: "、"))")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.tertiary)
                    .lineLimit(1)
            }

            Spacer(minLength: 2)

            HStack(spacing: 8) {
                Button("复制 ID") {
                    ai4sCopyToClipboard(model.modelId)
                    store.showToast("已复制：\(model.modelId)")
                }
                .buttonStyle(.bordered)
                .controlSize(.small)

                Button("调用示例") {
                    detailModel = model
                }
                .buttonStyle(.bordered)
                .controlSize(.small)

                Spacer()

                Button("去对话") {
                    store.ai4sSelectedPlaygroundModel = model.modelId
                    store.ai4sTab = 3
                }
                .liquidGlassButton(prominent: true)
                .controlSize(.small)
            }
        }
        .padding(14)
        .frame(maxWidth: .infinity, minHeight: 136, alignment: .leading)
        .contentCardSurface(cornerRadius: 15)
    }

    // MARK: - Tab 2: 用量配额

    private var usageQuotaTab: some View {
        let billing = snapshot?.billing
        let dailySeries = snapshot?.dailyUsage30d ?? []
        let routes = snapshot?.topRouteUsage ?? []
        let maxDaily = max(1, dailySeries.map(\.totalTokens).max() ?? 1)
        let maxRoute = max(1, routes.map(\.totalTokens).max() ?? 1)
        let activePoint = dailySeries.first(where: { $0.date == selectedChartDate }) ?? dailySeries.last

        return VStack(alignment: .leading, spacing: 18) {
            // 用户与配额摘要头
            HStack(alignment: .center, spacing: 14) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(snapshot?.user?.displayName ?? "AI4S 平台用户")
                        .font(.system(size: 17, weight: .bold))
                    let groups = (snapshot?.affiliations ?? []).map(\.label)
                    Text(groups.isEmpty ? (snapshot?.user?.username ?? "已认证") : groups.joined(separator: " · "))
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                }
                Spacer()
                if let bal = billing?.balance {
                    VStack(alignment: .trailing, spacing: 2) {
                        Text("模型余额").font(.system(size: 11)).foregroundStyle(.secondary)
                        Text(String(format: "¥%.2f", bal))
                            .font(.system(size: 18, weight: .bold).monospacedDigit())
                            .foregroundStyle(.mint)
                    }
                }
                Button {
                    showQuotaRequestSheet = true
                } label: {
                    Label("申请调额", systemImage: "plus.circle")
                }
                .liquidGlassButton(prominent: true)
            }
            .padding(16)
            .liquidGlassCard(cornerRadius: 18)

            // 配额进度条网格
            if let b = billing {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 220), spacing: 12)], spacing: 12) {
                    quotaProgressTile(
                        title: "今日 Token",
                        used: b.dailyTokenUsed,
                        limit: b.dailyTokenLimit,
                        isToken: true,
                        color: .blue
                    )
                    quotaProgressTile(
                        title: "本月 Token",
                        used: b.monthlyTokenUsed,
                        limit: b.monthlyTokenLimit,
                        isToken: true,
                        color: .indigo
                    )
                    quotaProgressTile(
                        title: "今日请求",
                        used: b.dailyRequestUsed,
                        limit: b.dailyRequestLimit,
                        isToken: false,
                        color: .teal
                    )
                    quotaProgressTile(
                        title: "本月请求",
                        used: b.monthlyRequestUsed,
                        limit: b.monthlyRequestLimit,
                        isToken: false,
                        color: .purple
                    )
                }
            }

            // 30 天每日 Token 趋势柱状图
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    Text("近 30 天 Token 消耗趋势")
                        .font(.system(size: 13.5, weight: .semibold))
                    Spacer()
                    if let p = activePoint {
                        Text("\(p.date) · 总计 \(AI4SNumberFormatter.formatTokens(p.totalTokens))（输入 \(AI4SNumberFormatter.formatTokens(p.inputTokens)) / 输出 \(AI4SNumberFormatter.formatTokens(p.outputTokens)) · \(p.apiRequests) 次）")
                            .font(.system(size: 11).monospacedDigit())
                            .foregroundStyle(.secondary)
                    }
                }

                if dailySeries.isEmpty {
                    Text("暂无近 30 天调用记录")
                        .font(.system(size: 12))
                        .foregroundStyle(.tertiary)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 36)
                } else {
                    HStack(alignment: .bottom, spacing: 4) {
                        ForEach(dailySeries) { point in
                            let ratio = Double(point.totalTokens) / Double(maxDaily)
                            let isSelected = activePoint?.date == point.date
                            VStack(spacing: 3) {
                                RoundedRectangle(cornerRadius: 4, style: .continuous)
                                    .fill(isSelected ? Color.accentColor : Color.accentColor.opacity(0.45))
                                    .frame(height: chartAnimated ? max(3, CGFloat(ratio) * 124) : 3)
                                    .animation(CampusMotion.barGrow, value: chartAnimated)
                                Text(dailySeries.count <= 15 || point.date.hasSuffix("01") || point.date.hasSuffix("10") || point.date.hasSuffix("20") || point.date == dailySeries.last?.date ? point.shortDateLabel : "")
                                    .font(.system(size: 8.5))
                                    .foregroundStyle(.tertiary)
                                    .lineLimit(1)
                            }
                            .frame(maxWidth: .infinity)
                            .contentShape(Rectangle())
                            .onTapGesture {
                                selectedChartDate = point.date
                            }
                            .help("\(point.date)：\(AI4SNumberFormatter.formatTokens(point.totalTokens)) Token")
                        }
                    }
                    .frame(height: 146, alignment: .bottom)
                }
            }
            .padding(16)
            .liquidGlassCard(cornerRadius: 18)

            // Top 模型消耗分布
            if !routes.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    Text("模型消耗分布（Top \(routes.count)）")
                        .font(.system(size: 13.5, weight: .semibold))
                    ForEach(routes) { item in
                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text(item.routeName)
                                    .font(.system(size: 12, design: .monospaced))
                                    .lineLimit(1)
                                Spacer()
                                Text("\(AI4SNumberFormatter.formatTokens(item.totalTokens)) · \(item.apiRequests) 次")
                                    .font(.system(size: 11.5).monospacedDigit())
                                    .foregroundStyle(.secondary)
                            }
                            CampusAnimatedProgressBar(
                                ratio: Double(item.totalTokens) / Double(maxRoute),
                                tint: .mint,
                                height: 7
                            )
                        }
                    }
                }
                .padding(16)
                .contentCardSurface(cornerRadius: 16)
            }

            // 调额申请历史 & 模型账单
            HStack(alignment: .top, spacing: 14) {
                VStack(alignment: .leading, spacing: 10) {
                    Text("调额申请记录 (\(snapshot?.quotaRequests.count ?? 0))")
                        .font(.system(size: 13, weight: .semibold))
                    if let list = snapshot?.quotaRequests, !list.isEmpty {
                        ForEach(list.prefix(10)) { req in
                            VStack(alignment: .leading, spacing: 3) {
                                HStack {
                                    Text(req.quotaTypeDisplayName)
                                        .font(.system(size: 12, weight: .semibold))
                                    Spacer()
                                    AI4SBadge(
                                        text: req.statusDisplayName,
                                        color: req.status == "approved" ? .green : (req.status == "rejected" ? .red : .orange)
                                    )
                                }
                                HStack {
                                    if let amt = req.amount {
                                        Text("\(req.adjustmentMode == "set" ? "设为" : "+")\(String(format: "%.0f", amt)) \(req.unit ?? "")")
                                            .font(.system(size: 11.5).monospacedDigit())
                                            .foregroundStyle(.secondary)
                                    }
                                    Spacer()
                                    Text(AI4SNumberFormatter.formatShortDate(req.createdAt))
                                        .font(.system(size: 10.5))
                                        .foregroundStyle(.tertiary)
                                }
                                if let comment = req.reviewComment, !comment.isEmpty {
                                    Text("审批备注：\(comment)").font(.system(size: 11)).foregroundStyle(.tertiary)
                                }
                            }
                            .padding(10)
                            .contentCardSurface(cornerRadius: 10)
                        }
                    } else {
                        Text("暂无调额申请记录").font(.system(size: 12)).foregroundStyle(.tertiary)
                    }
                }
                .padding(14)
                .frame(maxWidth: .infinity, alignment: .leading)
                .contentCardSurface(cornerRadius: 16)

                VStack(alignment: .leading, spacing: 10) {
                    HStack {
                        Text("模型调用账单")
                            .font(.system(size: 13, weight: .semibold))
                        Spacer()
                        if let total = snapshot?.feeBillsTotalAmount {
                            Text(String(format: "合计 ¥%.2f", total))
                                .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                                .foregroundStyle(.secondary)
                        }
                    }
                    if let bills = snapshot?.feeBills, !bills.isEmpty {
                        ForEach(bills.prefix(10)) { bill in
                            HStack {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(bill.displayTitle)
                                        .font(.system(size: 12, design: .monospaced))
                                        .lineLimit(1)
                                    Text(AI4SNumberFormatter.formatDateTime(bill.createdAt))
                                        .font(.system(size: 10.5))
                                        .foregroundStyle(.tertiary)
                                }
                                Spacer()
                                VStack(alignment: .trailing, spacing: 2) {
                                    Text(String(format: "¥%.4f", bill.displayAmount))
                                        .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                                    if let t = bill.totalTokens {
                                        Text("\(AI4SNumberFormatter.formatTokens(t)) tok")
                                            .font(.system(size: 10))
                                            .foregroundStyle(.tertiary)
                                    }
                                }
                            }
                            .padding(10)
                            .contentCardSurface(cornerRadius: 10)
                        }
                    } else {
                        Text("暂无模型调用账单").font(.system(size: 12)).foregroundStyle(.tertiary)
                    }
                }
                .padding(14)
                .frame(maxWidth: .infinity, alignment: .leading)
                .contentCardSurface(cornerRadius: 16)
            }
        }
    }

    private func quotaProgressTile(title: String, used: Int64, limit: Int64?, isToken: Bool, color: Color) -> some View {
        let usedText = isToken ? AI4SNumberFormatter.formatTokens(used) : AI4SNumberFormatter.formatNumber(used)
        let limitText: String = {
            guard let limit, limit > 0 else { return "不限" }
            return isToken ? AI4SNumberFormatter.formatTokens(limit) : AI4SNumberFormatter.formatNumber(limit)
        }()
        let ratio: Double = {
            guard let limit, limit > 0 else { return 0 }
            return min(1.0, Double(used) / Double(limit))
        }()
        return VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text(title).font(.system(size: 12)).foregroundStyle(.secondary)
                Spacer()
                if let limit, limit > 0 {
                    Text(String(format: "%.0f%%", ratio * 100))
                        .font(.system(size: 11, weight: .semibold).monospacedDigit())
                        .foregroundStyle(ratio >= 0.85 ? .orange : color)
                }
            }
            Text("\(usedText) / \(limitText)")
                .font(.system(size: 15, weight: .bold).monospacedDigit())
            CampusAnimatedProgressBar(ratio: ratio, tint: ratio >= 0.85 ? .orange : color, height: 7)
        }
        .padding(14)
        .contentCardSurface(cornerRadius: 14)
    }

    private func kpiCard(title: String, value: String, detail: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundStyle(.secondary)
            Text(value)
                .font(.system(size: 20, weight: .bold).monospacedDigit())
                .foregroundStyle(color)
                .lineLimit(1)
            Text(detail)
                .font(.system(size: 11))
                .foregroundStyle(.tertiary)
                .lineLimit(1)
        }
        .padding(16)
        .frame(maxWidth: .infinity, minHeight: 100, alignment: .leading)
        .liquidGlassCard(cornerRadius: 18, interactive: true)
    }
}

private struct IdentifiableWrapper<Payload>: Identifiable {
    let id: String
    let payload: Payload
}
