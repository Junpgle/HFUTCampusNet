import Foundation

public struct CountDownTodoImportTransactionPayload: Codable, Equatable {
    public let external_id: String
    public let type: String
    public let amount_minor: Int
    public let currency_code: String
    public let category_uuid: String
    public let transaction_date: String
    public let occurred_at: Int64?
    public let timezone_offset_minutes: Int
    public let merchant: String
    public let note: String

    public init(
        external_id: String,
        type: String,
        amount_minor: Int,
        currency_code: String = "CNY",
        category_uuid: String,
        transaction_date: String,
        occurred_at: Int64?,
        timezone_offset_minutes: Int = 480,
        merchant: String,
        note: String
    ) {
        self.external_id = external_id
        self.type = type
        self.amount_minor = amount_minor
        self.currency_code = currency_code
        self.category_uuid = category_uuid
        self.transaction_date = transaction_date
        self.occurred_at = occurred_at
        self.timezone_offset_minutes = timezone_offset_minutes
        self.merchant = merchant
        self.note = note
    }
}

public struct CountDownTodoBalanceSnapshotPayload: Codable, Equatable {
    public let amount_minor: Int
    public let month_key: String
    public let snapshot_at: Int64
    public let currency_code: String

    public init(
        amount_minor: Int,
        month_key: String,
        snapshot_at: Int64,
        currency_code: String = "CNY"
    ) {
        self.amount_minor = amount_minor
        self.month_key = month_key
        self.snapshot_at = snapshot_at
        self.currency_code = currency_code
    }
}

public struct CountDownTodoImportRequestPayload: Codable, Equatable {
    public let external_source: String
    public let device_id: String
    public let account_name: String
    public let transactions: [CountDownTodoImportTransactionPayload]
    public let balance_snapshot: CountDownTodoBalanceSnapshotPayload?

    public init(
        external_source: String = "hfut_campus_card",
        device_id: String = "hfut_campus_net_macos",
        account_name: String = "校园一卡通",
        transactions: [CountDownTodoImportTransactionPayload],
        balance_snapshot: CountDownTodoBalanceSnapshotPayload?
    ) {
        self.external_source = external_source
        self.device_id = device_id
        self.account_name = account_name
        self.transactions = transactions
        self.balance_snapshot = balance_snapshot
    }
}

public struct CountDownTodoPreparedBatch: Equatable {
    public let items: [CountDownTodoImportTransactionPayload]
    public let skippedNeutralCount: Int
    public let skippedZeroAmountCount: Int
    public let balanceSnapshot: CountDownTodoBalanceSnapshotPayload?
}

public struct CountDownTodoSyncResult: Equatable {
    public let importedCount: Int
    public let skippedExistingCount: Int
    public let skippedDeletedCount: Int
    public let skippedDuplicateCount: Int
    public let skippedNeutralCount: Int
    public let invalidCount: Int
    public let paymentMethodName: String?
    public let paymentMethodCreated: Bool
    public let balanceUpdated: Bool

    public var summaryText: String {
        var parts: [String] = []
        parts.append("新增 \(importedCount) 笔")
        if skippedExistingCount > 0 {
            if skippedDeletedCount > 0 {
                parts.append("已存在跳过 \(skippedExistingCount) 笔（含已删除 \(skippedDeletedCount) 笔）")
            } else {
                parts.append("已存在跳过 \(skippedExistingCount) 笔")
            }
        }
        if skippedDuplicateCount > 0 {
            parts.append("重复跳过 \(skippedDuplicateCount) 笔")
        }
        if skippedNeutralCount > 0 {
            parts.append("忽略圈存 \(skippedNeutralCount) 笔")
        }
        if invalidCount > 0 {
            parts.append("无效跳过 \(invalidCount) 笔")
        }
        if balanceUpdated {
            let name = paymentMethodName ?? "校园一卡通"
            parts.append("已更新「\(name)」余额快照")
        }
        return parts.joined(separator: " · ")
    }
}

public struct CountDownTodoConnectionStatus: Equatable {
    public let username: String
    public let authMode: String
    public let tokenName: String?
    public let matchedAccountName: String?
}

public enum CountDownTodoBillMapper {
    public static let defaultServerURL = "https://api-cdt.junpgle.dev"
    public static let defaultAccountName = "校园一卡通"

    private static let beijingTimeZone = TimeZone(identifier: "Asia/Shanghai") ?? TimeZone(secondsFromGMT: 8 * 3600)!

    private static let fullDateTimeFormatter: DateFormatter = {
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.timeZone = beijingTimeZone
        df.dateFormat = "yyyy-MM-dd HH:mm:ss"
        return df
    }()

    private static let shortDateTimeFormatter: DateFormatter = {
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.timeZone = beijingTimeZone
        df.dateFormat = "yyyy-MM-dd HH:mm"
        return df
    }()

    private static let monthKeyFormatter: DateFormatter = {
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.timeZone = beijingTimeZone
        df.dateFormat = "yyyy-MM"
        return df
    }()

    private static let posixLocale = Locale(identifier: "en_US_POSIX")

    private static let strictDateFormatter: DateFormatter = {
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.timeZone = beijingTimeZone
        df.calendar = Calendar(identifier: .gregorian)
        df.isLenient = false
        df.dateFormat = "yyyy-MM-dd"
        return df
    }()

    public static func isValidDateOnly(_ value: String) -> Bool {
        guard value.count == 10 else { return false }
        let bytes = Array(value.utf8)
        guard bytes[4] == 45 && bytes[7] == 45 else { return false }
        for idx in [0, 1, 2, 3, 5, 6, 8, 9] {
            if bytes[idx] < 48 || bytes[idx] > 57 { return false }
        }
        return strictDateFormatter.date(from: value) != nil
    }

    public static func normalizeBaseURL(_ raw: String) -> String {
        var trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        while trimmed.hasSuffix("/") {
            trimmed.removeLast()
        }
        let lower = trimmed.lowercased()
        if trimmed.isEmpty || lower == "http:" || lower == "https:" {
            return defaultServerURL
        }
        if !lower.hasPrefix("http://") && !lower.hasPrefix("https://") {
            trimmed = "https://\(trimmed)"
        }
        return trimmed
    }

    public static func categoryUuid(for tx: CampusCardTransaction) -> String {
        if tx.isRefund {
            return "finance-system-category-refund"
        }
        if tx.isRecharge {
            return "finance-system-category-other-income"
        }
        switch tx.sceneCategoryTag {
        case "早餐 · 餐饮":
            return "finance-system-category-food-breakfast"
        case "午餐 · 餐饮":
            return "finance-system-category-food-lunch"
        case "晚餐 · 餐饮":
            return "finance-system-category-food-dinner"
        case "加餐 · 餐饮":
            return "finance-system-category-food-snacks"
        default:
            return "finance-system-category-food"
        }
    }

    public static func occurredAtMillis(for dateTimeString: String) -> Int64? {
        let trimmed = dateTimeString.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        if let date = fullDateTimeFormatter.date(from: trimmed) ?? shortDateTimeFormatter.date(from: trimmed) {
            return Int64((date.timeIntervalSince1970 * 1000.0).rounded())
        }
        return nil
    }

    public static func buildNote(for tx: CampusCardTransaction) -> String {
        let baseMerchant = tx.merchantName.trimmingCharacters(in: .whitespacesAndNewlines)
        let prefix: String
        if let balance = tx.balanceAfterRMB {
            if baseMerchant.isEmpty {
                prefix = String(format: "余额 ¥%.2f", locale: posixLocale, balance)
            } else {
                prefix = String(format: "余额 ¥%.2f | %@", locale: posixLocale, balance, baseMerchant)
            }
        } else {
            prefix = baseMerchant
        }

        let orderId = tx.id.trimmingCharacters(in: .whitespacesAndNewlines)
        if orderId.isEmpty {
            return prefix
        }
        if prefix.isEmpty {
            return "[单号:\(orderId)]"
        }
        return "\(prefix) [单号:\(orderId)]"
    }

    public static func prepareBatch(
        transactions: [CampusCardTransaction],
        cardData: CampusCardData?,
        filter: CampusCardBillFilter = CampusCardBillFilter(),
        treatRechargeAsNeutral: Bool = true,
        syncBalanceSnapshot: Bool = true
    ) -> CountDownTodoPreparedBatch {
        let filtered = filter.apply(to: transactions)
        var items: [CountDownTodoImportTransactionPayload] = []
        var skippedNeutralCount = 0
        var skippedZeroAmountCount = 0

        for tx in filtered {
            if !tx.isRefund && tx.isRecharge && treatRechargeAsNeutral {
                skippedNeutralCount += 1
                continue
            }

            let amountMinor = Int((abs(tx.amountRMB) * 100.0).rounded())
            guard amountMinor > 0 else {
                skippedZeroAmountCount += 1
                continue
            }

            let type: String
            if tx.isRefund {
                type = "refund"
            } else if tx.isRecharge {
                type = "income"
            } else {
                type = "expense"
            }

            let dateOnly = tx.dateOnlyString
            guard isValidDateOnly(dateOnly) else {
                skippedZeroAmountCount += 1
                continue
            }

            let trimmedId = tx.id.trimmingCharacters(in: .whitespacesAndNewlines)
            let externalId: String
            if trimmedId.isEmpty {
                let balMinor = tx.balanceAfterRMB.map { Int(($0 * 100.0).rounded()) } ?? -1
                externalId = "tx-\(tx.dateTimeString)|\(tx.merchantName)|\(tx.turnoverType)|\(amountMinor)|\(balMinor)"
            } else {
                externalId = trimmedId
            }

            let payload = CountDownTodoImportTransactionPayload(
                external_id: externalId,
                type: type,
                amount_minor: amountMinor,
                currency_code: "CNY",
                category_uuid: categoryUuid(for: tx),
                transaction_date: dateOnly,
                occurred_at: occurredAtMillis(for: tx.dateTimeString),
                timezone_offset_minutes: 480,
                merchant: tx.cleanMerchantName,
                note: buildNote(for: tx)
            )
            items.append(payload)
        }

        var balanceSnapshot: CountDownTodoBalanceSnapshotPayload? = nil
        if syncBalanceSnapshot, let card = cardData, card.balanceRMB >= 0 {
            let balanceMinor = Int((card.balanceRMB * 100.0).rounded())
            let snapshotDate = card.lastUpdated
            let monthKey = monthKeyFormatter.string(from: snapshotDate)
            let snapshotAt = Int64((snapshotDate.timeIntervalSince1970 * 1000.0).rounded())
            balanceSnapshot = CountDownTodoBalanceSnapshotPayload(
                amount_minor: balanceMinor,
                month_key: monthKey,
                snapshot_at: snapshotAt,
                currency_code: "CNY"
            )
        }

        return CountDownTodoPreparedBatch(
            items: items,
            skippedNeutralCount: skippedNeutralCount,
            skippedZeroAmountCount: skippedZeroAmountCount,
            balanceSnapshot: balanceSnapshot
        )
    }
}

public final class CountDownTodoSyncService {
    public static let shared = CountDownTodoSyncService()

    private let chunkSize = 500
    private let session: URLSession
    private let stateLock = NSLock()
    private var isAutoSyncRunning = false

    private static let syncDateFormatter: DateFormatter = {
        let df = DateFormatter()
        df.locale = Locale(identifier: "en_US_POSIX")
        df.timeZone = TimeZone(identifier: "Asia/Shanghai") ?? TimeZone(secondsFromGMT: 8 * 3600)!
        df.dateFormat = "MM-dd HH:mm"
        return df
    }()

    private init() {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 25.0
        config.timeoutIntervalForResource = 60.0
        self.session = URLSession(configuration: config)
    }

    public func testConnection(
        token: String,
        completion: @escaping (Result<CountDownTodoConnectionStatus, Error>) -> Void
    ) {
        let baseURL = CountDownTodoBillMapper.defaultServerURL
        let trimmedToken = token.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedToken.isEmpty else {
            finishOnMain(completion, .failure(makeError(code: -1, message: "请先填写 CountDownTodo 同步 Token")))
            return
        }
        guard let url = Self.makeValidatedEndpointURL(baseURL: baseURL, path: "/api/finance/import/status") else {
            finishOnMain(completion, .failure(makeError(code: -2, message: "服务器地址格式无效：\(baseURL)")))
            return
        }

        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15.0)
        request.httpMethod = "GET"
        request.setValue("Bearer \(trimmedToken)", forHTTPHeaderField: "Authorization")

        session.dataTask(with: request) { [weak self] data, response, error in
            guard let self = self else { return }
            if let error = error {
                self.finishOnMain(completion, .failure(error))
                return
            }

            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            let json = data.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] }
            guard (200..<300).contains(statusCode) else {
                let serverMsg = json?["error"] as? String
                let msg = self.friendlyErrorMessage(statusCode: statusCode, serverMessage: serverMsg, endpointPath: "/api/finance/import/status")
                self.finishOnMain(completion, .failure(self.makeError(code: statusCode, message: msg)))
                return
            }

            guard let json = json else {
                self.finishOnMain(completion, .failure(self.makeError(code: -4, message: "服务器返回了非 JSON 响应，请检查校园网认证状态")))
                return
            }
            guard let username = json["username"] as? String, !username.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
                self.finishOnMain(completion, .failure(self.makeError(code: -4, message: "服务器响应缺少预期字段，请稍后重试")))
                return
            }
            let authMode = (json["auth_mode"] as? String) ?? "unknown"
            let tokenName = json["token_name"] as? String
            let matchedAccountName = json["matched_account_name"] as? String
            self.finishOnMain(
                completion,
                .success(
                    CountDownTodoConnectionStatus(
                        username: username,
                        authMode: authMode,
                        tokenName: tokenName,
                        matchedAccountName: matchedAccountName
                    )
                )
            )
        }.resume()
    }

    public func syncBills(
        transactions: [CampusCardTransaction],
        cardData: CampusCardData?,
        filter: CampusCardBillFilter = CampusCardBillFilter(),
        treatRechargeAsNeutral: Bool = true,
        syncBalanceSnapshot: Bool? = nil,
        token: String? = nil,
        accountName: String? = nil,
        completion: @escaping (Result<CountDownTodoSyncResult, Error>) -> Void
    ) {
        let effectiveServerURL = CountDownTodoBillMapper.defaultServerURL
        let effectiveToken = (token ?? SettingsManager.shared.cdtAuthToken)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        let rawAccount = (accountName ?? SettingsManager.shared.cdtAccountName)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        let effectiveAccountName = rawAccount.isEmpty ? CountDownTodoBillMapper.defaultAccountName : rawAccount
        let effectiveSyncBalance = syncBalanceSnapshot ?? SettingsManager.shared.cdtSyncBalanceSnapshot

        guard !effectiveToken.isEmpty else {
            finishOnMain(completion, .failure(makeError(code: -1, message: "尚未配置 CountDownTodo 同步 Token")))
            return
        }
        guard let url = Self.makeValidatedEndpointURL(baseURL: effectiveServerURL, path: "/api/finance/import") else {
            finishOnMain(completion, .failure(makeError(code: -2, message: "服务器地址格式无效：\(effectiveServerURL)")))
            return
        }

        let batch = CountDownTodoBillMapper.prepareBatch(
            transactions: transactions,
            cardData: cardData,
            filter: filter,
            treatRechargeAsNeutral: treatRechargeAsNeutral,
            syncBalanceSnapshot: effectiveSyncBalance
        )

        if batch.items.isEmpty && batch.balanceSnapshot == nil {
            let emptyResult = CountDownTodoSyncResult(
                importedCount: 0,
                skippedExistingCount: 0,
                skippedDeletedCount: 0,
                skippedDuplicateCount: 0,
                skippedNeutralCount: batch.skippedNeutralCount,
                invalidCount: batch.skippedZeroAmountCount,
                paymentMethodName: nil,
                paymentMethodCreated: false,
                balanceUpdated: false
            )
            recordSyncSummary(emptyResult)
            finishOnMain(completion, .success(emptyResult))
            return
        }

        var chunks: [[CountDownTodoImportTransactionPayload]] = []
        if batch.items.isEmpty {
            chunks.append([])
        } else {
            var idx = 0
            while idx < batch.items.count {
                let end = min(idx + chunkSize, batch.items.count)
                chunks.append(Array(batch.items[idx..<end]))
                idx = end
            }
        }

        postChunksSequentially(
            url: url,
            token: effectiveToken,
            accountName: effectiveAccountName,
            chunks: chunks,
            chunkIndex: 0,
            balanceSnapshot: batch.balanceSnapshot,
            importedCount: 0,
            skippedExistingCount: 0,
            skippedDeletedCount: 0,
            skippedDuplicateCount: 0,
            skippedNeutralCount: batch.skippedNeutralCount,
            invalidCount: batch.skippedZeroAmountCount,
            paymentMethodName: nil,
            paymentMethodCreated: false,
            balanceUpdated: false,
            completion: completion
        )
    }

    public func autoSyncIfEnabled(cardData: CampusCardData) {
        let settings = SettingsManager.shared
        guard settings.cdtAutoSyncCardBills, settings.isCountDownTodoConfigured else { return }

        stateLock.lock()
        if isAutoSyncRunning {
            stateLock.unlock()
            return
        }
        isAutoSyncRunning = true
        stateLock.unlock()

        syncBills(
            transactions: cardData.transactions,
            cardData: cardData,
            filter: CampusCardBillFilter(),
            treatRechargeAsNeutral: true,
            syncBalanceSnapshot: settings.cdtSyncBalanceSnapshot
        ) { [weak self] result in
            guard let self = self else { return }
            self.stateLock.lock()
            self.isAutoSyncRunning = false
            self.stateLock.unlock()

            switch result {
            case .success(let summary):
                print("CountDownTodo 自动同步完成：\(summary.summaryText)")
            case .failure(let error):
                print("CountDownTodo 自动同步失败：\(error.localizedDescription)")
                SettingsManager.shared.cdtLastSyncSummary = "自动同步失败：\(error.localizedDescription)"
            }
        }
    }

    private func postChunksSequentially(
        url: URL,
        token: String,
        accountName: String,
        chunks: [[CountDownTodoImportTransactionPayload]],
        chunkIndex: Int,
        balanceSnapshot: CountDownTodoBalanceSnapshotPayload?,
        importedCount: Int,
        skippedExistingCount: Int,
        skippedDeletedCount: Int,
        skippedDuplicateCount: Int,
        skippedNeutralCount: Int,
        invalidCount: Int,
        paymentMethodName: String?,
        paymentMethodCreated: Bool,
        balanceUpdated: Bool,
        completion: @escaping (Result<CountDownTodoSyncResult, Error>) -> Void
    ) {
        let isLastChunk = chunkIndex == chunks.count - 1
        let payload = CountDownTodoImportRequestPayload(
            external_source: "hfut_campus_card",
            device_id: "hfut_campus_net_macos",
            account_name: accountName,
            transactions: chunks[chunkIndex],
            balance_snapshot: isLastChunk ? balanceSnapshot : nil
        )

        guard let bodyData = try? JSONEncoder().encode(payload) else {
            finishOnMain(completion, .failure(makeError(code: -3, message: "编码账单同步请求失败")))
            return
        }

        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 25.0)
        request.httpMethod = "POST"
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue("application/json; charset=utf-8", forHTTPHeaderField: "Content-Type")
        request.httpBody = bodyData

        session.dataTask(with: request) { [weak self] data, response, error in
            guard let self = self else { return }
            if let error = error {
                self.finishOnMain(completion, .failure(error))
                return
            }

            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
            let json = data.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] }
            guard (200..<300).contains(statusCode) else {
                let serverMsg = json?["error"] as? String
                let msg = self.friendlyErrorMessage(statusCode: statusCode, serverMessage: serverMsg, endpointPath: "/api/finance/import")
                self.finishOnMain(completion, .failure(self.makeError(code: statusCode, message: msg)))
                return
            }

            guard let json = json else {
                self.finishOnMain(completion, .failure(self.makeError(code: -4, message: "服务器返回了非 JSON 响应，请检查校园网认证状态")))
                return
            }
            guard json["imported_count"] != nil || json["duplicate_count"] != nil || json["skipped_duplicate"] != nil || json["ok"] != nil else {
                self.finishOnMain(completion, .failure(self.makeError(code: -4, message: "服务器响应缺少预期字段，请稍后重试")))
                return
            }

            let nextImported = importedCount + ((json["imported_count"] as? Int) ?? 0)
            let nextExisting = skippedExistingCount + ((json["skipped_existing"] as? Int) ?? 0)
            let nextDeleted = skippedDeletedCount + ((json["skipped_deleted"] as? Int) ?? 0)
            let nextDuplicate = skippedDuplicateCount + ((json["skipped_duplicate"] as? Int) ?? 0)
            let nextInvalid = invalidCount + ((json["invalid_count"] as? Int) ?? 0)
            let pmObj = json["payment_method"] as? [String: Any]
            let nextPmName = (pmObj?["name"] as? String) ?? paymentMethodName
            let nextPmCreated = paymentMethodCreated || ((pmObj?["created"] as? Bool) ?? false)
            let nextBalanceUpdated = balanceUpdated || ((json["balance_updated"] as? Bool) ?? false)

            if isLastChunk {
                let finalResult = CountDownTodoSyncResult(
                    importedCount: nextImported,
                    skippedExistingCount: nextExisting,
                    skippedDeletedCount: nextDeleted,
                    skippedDuplicateCount: nextDuplicate,
                    skippedNeutralCount: skippedNeutralCount,
                    invalidCount: nextInvalid,
                    paymentMethodName: nextPmName,
                    paymentMethodCreated: nextPmCreated,
                    balanceUpdated: nextBalanceUpdated
                )
                self.recordSyncSummary(finalResult)
                self.finishOnMain(completion, .success(finalResult))
            } else {
                self.postChunksSequentially(
                    url: url,
                    token: token,
                    accountName: accountName,
                    chunks: chunks,
                    chunkIndex: chunkIndex + 1,
                    balanceSnapshot: balanceSnapshot,
                    importedCount: nextImported,
                    skippedExistingCount: nextExisting,
                    skippedDeletedCount: nextDeleted,
                    skippedDuplicateCount: nextDuplicate,
                    skippedNeutralCount: skippedNeutralCount,
                    invalidCount: nextInvalid,
                    paymentMethodName: nextPmName,
                    paymentMethodCreated: nextPmCreated,
                    balanceUpdated: nextBalanceUpdated,
                    completion: completion
                )
            }
        }.resume()
    }

    private func recordSyncSummary(_ result: CountDownTodoSyncResult) {
        let now = Date()
        let stamp = Self.syncDateFormatter.string(from: now)
        DispatchQueue.main.async {
            SettingsManager.shared.cdtLastSyncTime = now.timeIntervalSince1970
            SettingsManager.shared.cdtLastSyncSummary = "[\(stamp)] \(result.summaryText)"
        }
    }

    private static func makeValidatedEndpointURL(baseURL: String, path: String) -> URL? {
        guard var comps = URLComponents(string: baseURL),
              let scheme = comps.scheme?.lowercased(),
              scheme == "http" || scheme == "https",
              let host = comps.host, !host.isEmpty else {
            return nil
        }
        let basePath = comps.path.hasSuffix("/") ? String(comps.path.dropLast()) : comps.path
        comps.path = basePath + path
        return comps.url
    }

    private func friendlyErrorMessage(statusCode: Int, serverMessage: String?, endpointPath: String) -> String {
        let trimmedMsg = serverMessage?.trimmingCharacters(in: .whitespacesAndNewlines)
        let nonEmptyMsg = (trimmedMsg?.isEmpty == false) ? trimmedMsg : nil
        if statusCode == 401 {
            return nonEmptyMsg ?? "Token 无效或已吊销，请重新在 CountDownTodo「设置 → 云端 MCP」生成"
        }
        if statusCode == 403 {
            return nonEmptyMsg ?? "权限不足：请确保该 MCP Token 已关闭「只读」并开启「个人记账 (finance)」模块"
        }
        if statusCode == 404 {
            return nonEmptyMsg ?? "服务端未找到 \(endpointPath) 接口，请确认 CDT-server 已更新并重启"
        }
        if let msg = nonEmptyMsg {
            return msg
        }
        return "请求失败 (HTTP \(statusCode))"
    }

    private func makeError(code: Int, message: String) -> NSError {
        NSError(
            domain: "cn.edu.hfut.countdownTodoSync",
            code: code,
            userInfo: [NSLocalizedDescriptionKey: message]
        )
    }

    private func finishOnMain<T>(_ completion: @escaping (Result<T, Error>) -> Void, _ result: Result<T, Error>) {
        if Thread.isMainThread {
            completion(result)
        } else {
            DispatchQueue.main.async { completion(result) }
        }
    }
}
