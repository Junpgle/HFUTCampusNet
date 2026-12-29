import SwiftUI
import AppKit

/// 极简 macOS 27 SwiftUI Liquid Glass 图书馆视图：
/// 将「我的借阅」与「馆藏检索」拆为顶部简洁双标签页，彻底告别上下双表格拥挤堆砌。
@available(macOS 13.0, *)
public struct CampusLibraryView: View {
    @ObservedObject var store: CampusAppStore

    @State private var showHistoryBorrows: Bool = false

    @State private var searchKeyword: String = ""
    @State private var selectedCampusIndex: Int = 0 // 0: 全部, 1: 翡翠湖, 2: 屯溪路, 3: 宣城
    @State private var onlyWithHoldings: Bool = false
    @State private var isSearching: Bool = false
    @State private var searchGeneration: Int = 0
    @State private var hasAttemptedAutoSync: Bool = false
    @State private var searchResults: [CampusBookItem] = []

    private var currentLoans: [CampusBorrowedBook] { store.currentLoans }
    private var historyLoans: [CampusBorrowedBook] { store.historyLoans }

    private let campusOptions = ["全部", "翡翠湖", "屯溪路", "宣城"]
    private let quickTags = ["编译原理", "计算机网络", "操作系统", "算法导论", "考研英语"]

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var filteredSearchResults: [CampusBookItem] {
        let kw = selectedCampusIndex > 0 ? campusOptions[selectedCampusIndex] : ""
        return searchResults.filter { item in
            if !kw.isEmpty {
                guard item.holdings.contains(where: { $0.campus.contains(kw) }) else { return false }
            }
            if onlyWithHoldings {
                if kw.isEmpty {
                    if item.holdings.isEmpty { return false }
                } else {
                    if item.holdings.filter({ $0.campus.contains(kw) }).isEmpty { return false }
                }
            }
            return true
        }
    }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                WebVPNNotice(isAI4S: false)
                Group {
                    if store.libraryTab == 0 {
                        borrowSection
                    } else {
                        searchSection
                    }
                }
                .id(store.libraryTab)
                .transition(.opacity.combined(with: .offset(y: 6)))
            }
            .animation(CampusMotion.snappy, value: store.libraryTab)
            .padding(.horizontal, 24)
            .padding(.vertical, 18)
            .frame(maxWidth: 1080)
            .frame(maxWidth: .infinity)
        }
        .onAppear {
            store.syncAllSnapshots()
            syncSearchToolbarState()
            if !hasAttemptedAutoSync && currentLoans.isEmpty && historyLoans.isEmpty {
                hasAttemptedAutoSync = true
                store.syncLibraryBorrows()
            }
        }
        .onChange(of: searchKeyword) { _ in
            syncSearchToolbarState()
        }
        .onChange(of: store.librarySearchRefreshToken) { _ in
            performSearch()
        }
    }

    // MARK: - Tab 0: 我的借阅（去掉二级胶囊 Tab，改为在借主列表 + 历史折叠分组）

    private var borrowSection: some View {
        let overdueCount = LibraryBorrowManager.shared.overdueLoans.count
        let dueSoonCount = LibraryBorrowManager.shared.dueSoonLoans.count

        return VStack(alignment: .leading, spacing: 16) {
            LiquidGlassGroup(spacing: 12) {
                HStack(spacing: 12) {
                    kpiCard(title: "当前在借", value: "\(currentLoans.count) 本", color: .blue)
                    kpiCard(
                        title: overdueCount > 0 ? "逾期未还" : "7 天内待还",
                        value: "\(overdueCount > 0 ? overdueCount : dueSoonCount) 本",
                        color: overdueCount > 0 ? .red : (dueSoonCount > 0 ? .orange : .green)
                    )
                    kpiCard(title: "历史累计", value: "\(historyLoans.count) 本", color: .brown)
                }
            }
            .campusStaggeredAppear(index: 0)

            HStack {
                Text("当前在借 (\(currentLoans.count))")
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(.secondary)
                Spacer()
            }

            if currentLoans.isEmpty {
                emptyCard(icon: "books.vertical", text: "当前没有在借图书")
                    .campusStaggeredAppear(index: 1)
            } else {
                LazyVStack(spacing: 10) {
                    ForEach(currentLoans, id: \.id) { book in
                        borrowCardRow(book)
                    }
                }
                .campusStaggeredAppear(index: 1)
            }

            if !historyLoans.isEmpty {
                DisclosureGroup(isExpanded: $showHistoryBorrows) {
                    LazyVStack(spacing: 8) {
                        ForEach(historyLoans, id: \.id) { book in
                            borrowCardRow(book)
                        }
                    }
                    .padding(.top, 10)
                } label: {
                    Text("历史借阅 (\(historyLoans.count))")
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundStyle(.secondary)
                }
                .padding(16)
                .liquidGlassCard(cornerRadius: 16)
            }
        }
    }

    private func borrowCardRow(_ book: CampusBorrowedBook) -> some View {
        let badgeColor = Color(nsColor: book.statusColor)
        return HStack(spacing: 14) {
            VStack(alignment: .leading, spacing: 4) {
                Text(book.title)
                    .font(.system(size: 13.5, weight: .semibold))
                    .lineLimit(1)
                HStack(spacing: 8) {
                    if !book.author.isEmpty {
                        Text(book.author)
                            .lineLimit(1)
                    }
                    if !book.callNumber.isEmpty {
                        Text(book.callNumber)
                            .font(.system(size: 11, design: .monospaced))
                    }
                }
                .font(.system(size: 11.5))
                .foregroundStyle(.secondary)
                if !book.location.isEmpty {
                    Text(book.location)
                        .font(.system(size: 11))
                        .foregroundStyle(.tertiary)
                        .lineLimit(1)
                }
            }

            Spacer(minLength: 10)

            VStack(alignment: .trailing, spacing: 4) {
                Text(book.statusBadgeText)
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(badgeColor)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3)
                    .background(badgeColor.opacity(0.14), in: Capsule())

                Text(book.isReturned ? "已归还 \(book.realReturnDate ?? "")" : "应还 \(book.dueDate)")
                    .font(.system(size: 11).monospacedDigit())
                    .foregroundStyle(.secondary)
            }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
        .contentCardSurface(cornerRadius: 14)
    }

    // MARK: - Tab 1: 馆藏检索

    private var searchSection: some View {
        let results = filteredSearchResults

        return VStack(alignment: .leading, spacing: 14) {
            // 液态玻璃搜索栏
            HStack(spacing: 10) {
                Image(systemName: "magnifyingglass")
                    .font(.system(size: 13.5, weight: .medium))
                    .foregroundStyle(.secondary)

                TextField("搜索书名、著者、ISBN 或索书号", text: $searchKeyword)
                    .textFieldStyle(.plain)
                    .font(.system(size: 13))
                    .onSubmit { performSearch() }

                if !searchKeyword.isEmpty {
                    Button {
                        searchKeyword = ""
                        searchResults = []
                    } label: {
                        Image(systemName: "xmark.circle.fill")
                            .foregroundStyle(.tertiary)
                    }
                    .buttonStyle(.plain)
                }

                Button {
                    performSearch()
                } label: {
                    HStack(spacing: 5) {
                        if isSearching {
                            ProgressView().controlSize(.small)
                        }
                        Text(isSearching ? "检索中" : "检索")
                    }
                    .padding(.horizontal, 6)
                }
                .liquidGlassButton(prominent: true)
                .controlSize(.regular)
                .disabled(isSearching)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            .liquidGlassCard(cornerRadius: 16)

            if !searchResults.isEmpty {
                Text("共找到 \(searchResults.count) 本 · 当前筛选 \(results.count) 本")
                    .font(.system(size: 11.5).monospacedDigit())
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 2)
            }

            // 校区筛选与快捷标签
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 8) {
                    ForEach(campusOptions.indices, id: \.self) { idx in
                        chipButton(title: campusOptions[idx], active: selectedCampusIndex == idx) {
                            selectedCampusIndex = idx
                        }
                    }
                    Spacer()
                    Toggle("仅看纸质馆藏", isOn: $onlyWithHoldings)
                        .toggleStyle(.switch)
                        .controlSize(.small)
                        .font(.system(size: 12))
                }

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        Text("热门")
                            .font(.system(size: 11))
                            .foregroundStyle(.tertiary)
                        ForEach(quickTags, id: \.self) { tag in
                            Button(tag) {
                                searchKeyword = tag
                                performSearch()
                            }
                            .buttonStyle(.plain)
                            .font(.system(size: 11))
                            .foregroundStyle(.secondary)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 3)
                            .background(Color.primary.opacity(0.06), in: Capsule())
                        }
                    }
                }
            }

            if isSearching && results.isEmpty {
                VStack(spacing: 10) {
                    ProgressView()
                    Text("正在检索全校馆藏...")
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity, minHeight: 160)
            } else if results.isEmpty {
                emptyCard(
                    icon: "magnifyingglass",
                    text: searchResults.isEmpty ? "输入关键词搜索全校馆藏与借阅状态" : "当前校区筛选下暂无匹配图书"
                )
            } else {
                LazyVStack(spacing: 10) {
                    ForEach(results, id: \.id) { item in
                        bookResultCard(item)
                    }
                }
            }
        }
    }

    private func bookResultCard(_ item: CampusBookItem) -> some View {
        let campusKw = selectedCampusIndex > 0 ? campusOptions[selectedCampusIndex] : ""
        let visibleHoldings = campusKw.isEmpty
            ? item.holdings
            : item.holdings.filter { $0.campus.contains(campusKw) }

        return VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top, spacing: 12) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(item.title)
                        .font(.system(size: 14, weight: .semibold))
                        .lineLimit(2)
                    Text([item.authors, item.publishers, item.year].filter { !$0.isEmpty }.joined(separator: " · "))
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
                Spacer()
                HStack(spacing: 6) {
                    Button("收藏") {
                        LibrarySearchService.shared.collectBook(item: item) { result in
                            DispatchQueue.main.async {
                                switch result {
                                case .success(let msg): store.showToast(msg.isEmpty ? "已收藏图书" : msg)
                                case .failure(let err): store.showToast(err.localizedDescription, isError: true)
                                }
                            }
                        }
                    }
                    .liquidGlassButton(prominent: false)
                    .controlSize(.small)

                    Button("书架") {
                        LibrarySearchService.shared.addBookToShelf(item: item) { result in
                            DispatchQueue.main.async {
                                switch result {
                                case .success(let msg): store.showToast(msg.isEmpty ? "已加入书架" : msg)
                                case .failure(let err): store.showToast(err.localizedDescription, isError: true)
                                }
                            }
                        }
                    }
                    .liquidGlassButton(prominent: false)
                    .controlSize(.small)
                }
            }

            if !visibleHoldings.isEmpty {
                Divider().opacity(0.3)
                VStack(spacing: 5) {
                    ForEach(Array(visibleHoldings.prefix(4).enumerated()), id: \.offset) { _, h in
                        HStack(spacing: 8) {
                            Text(h.campus)
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundStyle(.secondary)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 1.5)
                                .background(Color.primary.opacity(0.06), in: Capsule())
                            Text(h.location)
                                .font(.system(size: 11.5))
                                .foregroundStyle(.primary.opacity(0.85))
                                .lineLimit(1)
                            Spacer()
                            Text(h.callNumber)
                                .font(.system(size: 11, design: .monospaced))
                                .foregroundStyle(.secondary)
                            Text(h.status)
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundStyle(h.isAvailable ? .green : .secondary)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 1.5)
                                .background((h.isAvailable ? Color.green : Color.primary).opacity(h.isAvailable ? 0.14 : 0.07), in: Capsule())

                            if !h.isAvailable && !h.barcode.isEmpty {
                                Button("预约") {
                                    LibrarySearchService.shared.reserveBook(barcode: h.barcode) { result in
                                        DispatchQueue.main.async {
                                            switch result {
                                            case .success(let msg): store.showToast(msg.isEmpty ? "已提交预约" : msg)
                                            case .failure(let err): store.showToast(err.localizedDescription, isError: true)
                                            }
                                        }
                                    }
                                }
                                .liquidGlassButton(prominent: false)
                                .controlSize(.mini)
                            }
                        }
                    }
                }
            }
        }
        .padding(16)
        .contentCardSurface(cornerRadius: 14)
    }

    // MARK: - 通用组件与动作

    private func kpiCard(title: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.system(size: 11.5, weight: .medium))
                .foregroundStyle(.secondary)
            Text(value)
                .font(.system(size: 21, weight: .bold).monospacedDigit())
                .foregroundStyle(color)
                .campusNumeric(value: value)
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .liquidGlassCard(cornerRadius: 16)
        .campusHoverLift(scale: 1.015, yOffset: -1.5, accent: color, cornerRadius: 16)
    }

    private func chipButton(title: String, active: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 12, weight: active ? .semibold : .medium))
                .foregroundStyle(active ? Color.white : Color.primary)
                .padding(.horizontal, 12)
                .padding(.vertical, 5)
                .background(
                    Capsule().fill(active ? Color.accentColor : Color.primary.opacity(0.07))
                )
        }
        .buttonStyle(.plain)
    }

    private func emptyCard(icon: String, text: String) -> some View {
        HStack(spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 16))
                .foregroundStyle(.secondary)
            Text(text)
                .font(.system(size: 13))
                .foregroundStyle(.secondary)
        }
        .padding(24)
        .frame(maxWidth: .infinity, alignment: .leading)
        .liquidGlassCard(cornerRadius: 16)
    }

    private func syncSearchToolbarState() {
        let hasQuery = !searchKeyword.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        if store.librarySearchHasQuery != hasQuery {
            store.librarySearchHasQuery = hasQuery
        }
        if store.libraryIsSearching != isSearching {
            store.libraryIsSearching = isSearching
        }
    }

    private func performSearch() {
        let kw = searchKeyword.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !kw.isEmpty else { return }
        searchGeneration &+= 1
        let gen = searchGeneration
        isSearching = true
        store.libraryIsSearching = true
        LibrarySearchService.shared.search(keyword: kw, page: 1, size: 20) { result in
            DispatchQueue.main.async {
                guard self.searchGeneration == gen else { return }
                self.isSearching = false
                self.store.libraryIsSearching = false
                switch result {
                case .success(let items):
                    self.searchResults = items
                case .failure(let err):
                    self.store.showToast("馆藏检索失败：\(err.localizedDescription)", isError: true)
                }
            }
        }
    }
}
