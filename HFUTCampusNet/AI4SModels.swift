import Foundation

// MARK: - Endpoints & User Profile

public struct AI4SEndpoints: Codable, Equatable, Sendable {
    public var management: String?
    public var inference: String?
    public var instances: String?
    public var monitoring: String?
    public var registration: String?

    public static let defaultOrigin = "http://172.31.243.207"

    public init(
        management: String? = nil,
        inference: String? = nil,
        instances: String? = nil,
        monitoring: String? = nil,
        registration: String? = nil
    ) {
        self.management = management
        self.inference = inference
        self.instances = instances
        self.monitoring = monitoring
        self.registration = registration
    }

    public var inferenceOrigin: String {
        let candidate = (inference ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        var base = candidate.isEmpty ? Self.defaultOrigin : candidate
        while base.hasSuffix("/") { base.removeLast() }
        if base.lowercased().hasSuffix("/v1") {
            base = String(base.dropLast(3))
            while base.hasSuffix("/") { base.removeLast() }
        }
        return base.isEmpty ? Self.defaultOrigin : base
    }

    public var openAIBaseURL: String {
        let origin = inferenceOrigin
        return origin.hasSuffix("/v1") ? origin : "\(origin)/v1"
    }
}

public struct AI4SUserProfile: Codable, Equatable, Identifiable, Sendable {
    public var id: Int
    public var username: String
    public var fullName: String?
    public var avatarUrl: String?
    public var isAdmin: Bool?
    public var platformRole: String?
    public var source: String?

    enum CodingKeys: String, CodingKey {
        case id
        case username
        case fullName = "full_name"
        case avatarUrl = "avatar_url"
        case isAdmin = "is_admin"
        case platformRole = "platform_role"
        case source
    }

    public init(
        id: Int,
        username: String,
        fullName: String? = nil,
        avatarUrl: String? = nil,
        isAdmin: Bool? = nil,
        platformRole: String? = nil,
        source: String? = nil
    ) {
        self.id = id
        self.username = username
        self.fullName = fullName
        self.avatarUrl = avatarUrl
        self.isAdmin = isAdmin
        self.platformRole = platformRole
        self.source = source
    }

    public var displayName: String {
        if let full = fullName?.trimmingCharacters(in: .whitespacesAndNewlines), !full.isEmpty {
            return full
        }
        return username
    }
}

public struct AI4SAffiliationGroup: Codable, Equatable, Identifiable, Sendable {
    public var groupId: Int
    public var displayName: String?
    public var name: String?

    public var id: Int { groupId }

    enum CodingKeys: String, CodingKey {
        case groupId = "group_id"
        case displayName = "display_name"
        case name
    }

    public init(groupId: Int, displayName: String? = nil, name: String? = nil) {
        self.groupId = groupId
        self.displayName = displayName
        self.name = name
    }

    public var label: String {
        if let d = displayName?.trimmingCharacters(in: .whitespacesAndNewlines), !d.isEmpty {
            return d
        }
        if let n = name?.trimmingCharacters(in: .whitespacesAndNewlines), !n.isEmpty {
            return n
        }
        return "组 #\(groupId)"
    }
}

public struct AI4SAffiliationResponse: Codable, Equatable, Sendable {
    public var groups: [AI4SAffiliationGroup]

    enum CodingKeys: String, CodingKey {
        case groups
    }

    public init(groups: [AI4SAffiliationGroup] = []) {
        self.groups = groups
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.groups = (try? container.decode([AI4SAffiliationGroup].self, forKey: .groups)) ?? []
    }
}

// MARK: - Billing & Quota

public struct AI4SBillingQuota: Codable, Equatable, Sendable {
    public var unlimited: Bool
    public var balance: Double?
    public var computeCreditBalance: Double?
    public var warningThreshold: Double?
    public var alertThreshold: Double?
    public var warningThresholdPercent: Double
    public var dailyTokenLimit: Int64?
    public var dailyTokenUsed: Int64
    public var monthlyTokenLimit: Int64?
    public var monthlyTokenUsed: Int64
    public var dailyRequestLimit: Int64?
    public var dailyRequestUsed: Int64
    public var monthlyRequestLimit: Int64?
    public var monthlyRequestUsed: Int64
    public var dailyComputeCreditLimit: Double?
    public var dailyComputeCreditUsed: Double
    public var monthlyComputeCreditLimit: Double?
    public var monthlyComputeCreditUsed: Double

    enum CodingKeys: String, CodingKey {
        case unlimited
        case balance
        case computeCreditBalance = "compute_credit_balance"
        case warningThreshold = "warning_threshold"
        case alertThreshold = "alert_threshold"
        case warningThresholdPercent = "warning_threshold_percent"
        case dailyTokenLimit = "daily_token_limit"
        case dailyTokenUsed = "daily_token_used"
        case monthlyTokenLimit = "monthly_token_limit"
        case monthlyTokenUsed = "monthly_token_used"
        case dailyRequestLimit = "daily_request_limit"
        case dailyRequestUsed = "daily_request_used"
        case monthlyRequestLimit = "monthly_request_limit"
        case monthlyRequestUsed = "monthly_request_used"
        case dailyComputeCreditLimit = "daily_compute_credit_limit"
        case dailyComputeCreditUsed = "daily_compute_credit_used"
        case monthlyComputeCreditLimit = "monthly_compute_credit_limit"
        case monthlyComputeCreditUsed = "monthly_compute_credit_used"
    }

    public init(
        unlimited: Bool = false,
        balance: Double? = nil,
        computeCreditBalance: Double? = nil,
        warningThreshold: Double? = nil,
        alertThreshold: Double? = nil,
        warningThresholdPercent: Double = 80,
        dailyTokenLimit: Int64? = nil,
        dailyTokenUsed: Int64 = 0,
        monthlyTokenLimit: Int64? = nil,
        monthlyTokenUsed: Int64 = 0,
        dailyRequestLimit: Int64? = nil,
        dailyRequestUsed: Int64 = 0,
        monthlyRequestLimit: Int64? = nil,
        monthlyRequestUsed: Int64 = 0,
        dailyComputeCreditLimit: Double? = nil,
        dailyComputeCreditUsed: Double = 0,
        monthlyComputeCreditLimit: Double? = nil,
        monthlyComputeCreditUsed: Double = 0
    ) {
        self.unlimited = unlimited
        self.balance = balance
        self.computeCreditBalance = computeCreditBalance
        self.warningThreshold = warningThreshold
        self.alertThreshold = alertThreshold
        self.warningThresholdPercent = warningThresholdPercent
        self.dailyTokenLimit = dailyTokenLimit
        self.dailyTokenUsed = dailyTokenUsed
        self.monthlyTokenLimit = monthlyTokenLimit
        self.monthlyTokenUsed = monthlyTokenUsed
        self.dailyRequestLimit = dailyRequestLimit
        self.dailyRequestUsed = dailyRequestUsed
        self.monthlyRequestLimit = monthlyRequestLimit
        self.monthlyRequestUsed = monthlyRequestUsed
        self.dailyComputeCreditLimit = dailyComputeCreditLimit
        self.dailyComputeCreditUsed = dailyComputeCreditUsed
        self.monthlyComputeCreditLimit = monthlyComputeCreditLimit
        self.monthlyComputeCreditUsed = monthlyComputeCreditUsed
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.unlimited = (try? c.decode(Bool.self, forKey: .unlimited)) ?? false
        self.balance = Self.decodeDoubleLossy(c, forKey: .balance)
        self.computeCreditBalance = Self.decodeDoubleLossy(c, forKey: .computeCreditBalance)
        self.warningThreshold = Self.decodeDoubleLossy(c, forKey: .warningThreshold)
        self.alertThreshold = Self.decodeDoubleLossy(c, forKey: .alertThreshold)
        self.warningThresholdPercent = Self.decodeDoubleLossy(c, forKey: .warningThresholdPercent) ?? 80
        self.dailyTokenLimit = Self.decodeInt64Lossy(c, forKey: .dailyTokenLimit)
        self.dailyTokenUsed = Self.decodeInt64Lossy(c, forKey: .dailyTokenUsed) ?? 0
        self.monthlyTokenLimit = Self.decodeInt64Lossy(c, forKey: .monthlyTokenLimit)
        self.monthlyTokenUsed = Self.decodeInt64Lossy(c, forKey: .monthlyTokenUsed) ?? 0
        self.dailyRequestLimit = Self.decodeInt64Lossy(c, forKey: .dailyRequestLimit)
        self.dailyRequestUsed = Self.decodeInt64Lossy(c, forKey: .dailyRequestUsed) ?? 0
        self.monthlyRequestLimit = Self.decodeInt64Lossy(c, forKey: .monthlyRequestLimit)
        self.monthlyRequestUsed = Self.decodeInt64Lossy(c, forKey: .monthlyRequestUsed) ?? 0
        self.dailyComputeCreditLimit = Self.decodeDoubleLossy(c, forKey: .dailyComputeCreditLimit)
        self.dailyComputeCreditUsed = Self.decodeDoubleLossy(c, forKey: .dailyComputeCreditUsed) ?? 0
        self.monthlyComputeCreditLimit = Self.decodeDoubleLossy(c, forKey: .monthlyComputeCreditLimit)
        self.monthlyComputeCreditUsed = Self.decodeDoubleLossy(c, forKey: .monthlyComputeCreditUsed) ?? 0
    }

    public var primarySummaryText: String {
        if unlimited { return "不限额度" }
        if let limit = dailyTokenLimit, limit > 0 {
            return "\(AI4SNumberFormatter.formatTokens(dailyTokenUsed)) / \(AI4SNumberFormatter.formatTokens(limit))"
        }
        if let limit = monthlyTokenLimit, limit > 0 {
            return "\(AI4SNumberFormatter.formatTokens(monthlyTokenUsed)) / \(AI4SNumberFormatter.formatTokens(limit))"
        }
        if let bal = balance {
            return String(format: "¥%.2f", bal)
        }
        return "按量计量"
    }

    private static func decodeDoubleLossy(_ c: KeyedDecodingContainer<CodingKeys>, forKey key: CodingKeys) -> Double? {
        if let v = try? c.decodeIfPresent(Double.self, forKey: key) { return v }
        if let s = try? c.decodeIfPresent(String.self, forKey: key), let v = Double(s) { return v }
        if let i = try? c.decodeIfPresent(Int64.self, forKey: key) { return Double(i) }
        return nil
    }

    private static func decodeInt64Lossy(_ c: KeyedDecodingContainer<CodingKeys>, forKey key: CodingKeys) -> Int64? {
        if let v = try? c.decodeIfPresent(Int64.self, forKey: key) { return v }
        if let d = try? c.decodeIfPresent(Double.self, forKey: key) { return Int64(d) }
        if let s = try? c.decodeIfPresent(String.self, forKey: key), let v = Int64(s) { return v }
        return nil
    }
}

// MARK: - Usage Breakdown

public struct AI4SUsageSummary: Codable, Equatable, Sendable {
    public var totalTokens: Int64
    public var inputTokens: Int64
    public var outputTokens: Int64
    public var apiRequests: Int64

    enum CodingKeys: String, CodingKey {
        case totalTokens = "total_tokens"
        case inputTokens = "input_tokens"
        case outputTokens = "output_tokens"
        case apiRequests = "api_requests"
    }

    public init(
        totalTokens: Int64 = 0,
        inputTokens: Int64 = 0,
        outputTokens: Int64 = 0,
        apiRequests: Int64 = 0
    ) {
        self.totalTokens = totalTokens
        self.inputTokens = inputTokens
        self.outputTokens = outputTokens
        self.apiRequests = apiRequests
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.totalTokens = (try? c.decode(Int64.self, forKey: .totalTokens)) ?? 0
        self.inputTokens = (try? c.decode(Int64.self, forKey: .inputTokens)) ?? 0
        self.outputTokens = (try? c.decode(Int64.self, forKey: .outputTokens)) ?? 0
        self.apiRequests = (try? c.decode(Int64.self, forKey: .apiRequests)) ?? 0
    }
}

public struct AI4SDailyUsagePoint: Codable, Equatable, Identifiable, Sendable {
    public var date: String
    public var label: String
    public var totalTokens: Int64
    public var inputTokens: Int64
    public var outputTokens: Int64
    public var apiRequests: Int64

    public var id: String { date }

    private struct DateBucket: Decodable {
        let value: String?
        let label: String?
    }

    enum CodingKeys: String, CodingKey {
        case date
        case label
        case totalTokens = "total_tokens"
        case inputTokens = "input_tokens"
        case outputTokens = "output_tokens"
        case apiRequests = "api_requests"
    }

    public init(
        date: String,
        label: String? = nil,
        totalTokens: Int64,
        inputTokens: Int64 = 0,
        outputTokens: Int64 = 0,
        apiRequests: Int64 = 0
    ) {
        self.date = date
        self.label = label ?? date
        self.totalTokens = totalTokens
        self.inputTokens = inputTokens
        self.outputTokens = outputTokens
        self.apiRequests = apiRequests
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        if let bucket = try? c.decode(DateBucket.self, forKey: .date) {
            let val = bucket.value ?? bucket.label ?? ""
            self.date = val
            self.label = bucket.label ?? val
        } else if let plain = try? c.decode(String.self, forKey: .date) {
            self.date = plain
            self.label = (try? c.decodeIfPresent(String.self, forKey: .label)) ?? plain
        } else {
            self.date = ""
            self.label = ""
        }
        self.totalTokens = (try? c.decode(Int64.self, forKey: .totalTokens)) ?? 0
        self.inputTokens = (try? c.decode(Int64.self, forKey: .inputTokens)) ?? 0
        self.outputTokens = (try? c.decode(Int64.self, forKey: .outputTokens)) ?? 0
        self.apiRequests = (try? c.decode(Int64.self, forKey: .apiRequests)) ?? 0
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(date, forKey: .date)
        try c.encode(label, forKey: .label)
        try c.encode(totalTokens, forKey: .totalTokens)
        try c.encode(inputTokens, forKey: .inputTokens)
        try c.encode(outputTokens, forKey: .outputTokens)
        try c.encode(apiRequests, forKey: .apiRequests)
    }

    public var shortDateLabel: String {
        if date.count >= 10 {
            return String(date.prefix(10).suffix(5))
        }
        return label.isEmpty ? date : label
    }
}

public struct AI4SRouteUsageItem: Codable, Equatable, Identifiable, Sendable {
    public var routeName: String
    public var totalTokens: Int64
    public var apiRequests: Int64

    public var id: String { routeName }

    private struct RouteIdentityValue: Decodable {
        let routeName: String?
        enum CodingKeys: String, CodingKey {
            case routeName = "route_name"
        }
    }

    private struct RouteIdentity: Decodable {
        let value: RouteIdentityValue?
    }

    private struct LabelContainer: Decodable {
        let label: String?
        let identity: RouteIdentity?
    }

    enum CodingKeys: String, CodingKey {
        case routeName = "route_name"
        case route
        case model
        case totalTokens = "total_tokens"
        case apiRequests = "api_requests"
    }

    public init(routeName: String, totalTokens: Int64, apiRequests: Int64 = 0) {
        self.routeName = routeName
        self.totalTokens = totalTokens
        self.apiRequests = apiRequests
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        if let direct = try? c.decodeIfPresent(String.self, forKey: .routeName), !direct.isEmpty {
            self.routeName = direct
        } else {
            let routeObj = try? c.decodeIfPresent(LabelContainer.self, forKey: .route)
            let modelObj = try? c.decodeIfPresent(LabelContainer.self, forKey: .model)
            let resolved = [
                routeObj?.label,
                routeObj?.identity?.value?.routeName,
                modelObj?.label
            ]
            .compactMap { $0?.trimmingCharacters(in: .whitespacesAndNewlines) }
            .first(where: { !$0.isEmpty })
            self.routeName = resolved ?? "未知模型"
        }
        self.totalTokens = (try? c.decode(Int64.self, forKey: .totalTokens)) ?? 0
        self.apiRequests = (try? c.decode(Int64.self, forKey: .apiRequests)) ?? 0
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(routeName, forKey: .routeName)
        try c.encode(totalTokens, forKey: .totalTokens)
        try c.encode(apiRequests, forKey: .apiRequests)
    }
}

public struct AI4SDailyBreakdownResponse: Decodable, Sendable {
    public var summary: AI4SUsageSummary
    public var items: [AI4SDailyUsagePoint]

    enum CodingKeys: String, CodingKey {
        case summary
        case items
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.summary = (try? c.decode(AI4SUsageSummary.self, forKey: .summary)) ?? AI4SUsageSummary()
        self.items = (try? c.decode([AI4SDailyUsagePoint].self, forKey: .items)) ?? []
    }
}

public struct AI4SRouteBreakdownResponse: Decodable, Sendable {
    public var items: [AI4SRouteUsageItem]

    enum CodingKeys: String, CodingKey {
        case items
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.items = (try? c.decode([AI4SRouteUsageItem].self, forKey: .items)) ?? []
    }
}

// MARK: - Payment Groups

public struct AI4SPaymentGroup: Codable, Equatable, Identifiable, Sendable {
    public var groupId: Int
    public var groupName: String
    public var hasPublicQuota: Bool?

    public var id: Int { groupId }

    enum CodingKeys: String, CodingKey {
        case groupId = "group_id"
        case groupName = "group_name"
        case hasPublicQuota = "has_public_quota"
    }

    public init(groupId: Int, groupName: String, hasPublicQuota: Bool? = true) {
        self.groupId = groupId
        self.groupName = groupName
        self.hasPublicQuota = hasPublicQuota
    }

    public var isSelectable: Bool {
        hasPublicQuota != false
    }
}

// MARK: - API Keys

public struct AI4SRateLimit: Codable, Equatable, Sendable {
    public var concurrency: Int?
    public var rpm: Int?
    public var tpm: Int?

    public init(concurrency: Int? = nil, rpm: Int? = nil, tpm: Int? = nil) {
        self.concurrency = concurrency
        self.rpm = rpm
        self.tpm = tpm
    }

    public var isEmpty: Bool {
        let hasC = (concurrency ?? 0) > 0
        let hasR = (rpm ?? 0) > 0
        let hasT = (tpm ?? 0) > 0
        return !(hasC || hasR || hasT)
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        if let concurrency, concurrency > 0 { try c.encode(concurrency, forKey: .concurrency) }
        if let rpm, rpm > 0 { try c.encode(rpm, forKey: .rpm) }
        if let tpm, tpm > 0 { try c.encode(tpm, forKey: .tpm) }
    }

    enum CodingKeys: String, CodingKey {
        case concurrency
        case rpm
        case tpm
    }
}

public struct AI4SAPIKey: Codable, Equatable, Identifiable, Sendable {
    public var id: Int
    public var name: String
    public var maskedValue: String
    public var canReveal: Bool?
    public var description: String?
    public var createdAt: String?
    public var expiresAt: String?
    public var lastUsedAt: String?
    public var status: String?
    public var userName: String?
    public var scope: [String]
    public var allowedModelNames: [String]
    public var modelPaymentPriority: String
    public var modelPaymentGroupIds: [Int]
    public var rateLimit: AI4SRateLimit?
    public var maxConcurrency: Int?
    public var rpmLimit: Int?
    public var tpmLimit: Int?
    public var allowedCidrs: [String]
    public var budgetLimit: Double?
    public var budgetUsed: Double
    public var tokenLimit: Int64?
    public var totalRequests: Int64
    public var totalTokens: Int64
    public var totalThrottledHits: Int64

    enum CodingKeys: String, CodingKey {
        case id
        case name
        case maskedValue = "masked_value"
        case canReveal = "can_reveal"
        case description
        case createdAt = "created_at"
        case expiresAt = "expires_at"
        case lastUsedAt = "last_used_at"
        case status
        case userName = "user_name"
        case scope
        case allowedModelNames = "allowed_model_names"
        case modelPaymentPriority = "model_payment_priority"
        case modelPaymentGroupIds = "model_payment_group_ids"
        case rateLimit = "rate_limit"
        case maxConcurrency = "max_concurrency"
        case rpmLimit = "rpm_limit"
        case tpmLimit = "tpm_limit"
        case allowedCidrs = "allowed_cidrs"
        case budgetLimit = "budget_limit"
        case budgetUsed = "budget_used"
        case tokenLimit = "token_limit"
        case totalRequests = "total_requests"
        case totalTokens = "total_tokens"
        case totalThrottledHits = "total_throttled_hits"
    }

    public init(
        id: Int,
        name: String,
        maskedValue: String,
        canReveal: Bool? = true,
        description: String? = nil,
        createdAt: String? = nil,
        expiresAt: String? = nil,
        lastUsedAt: String? = nil,
        status: String? = nil,
        userName: String? = nil,
        scope: [String] = ["inference"],
        allowedModelNames: [String] = [],
        modelPaymentPriority: String = "personal_first",
        modelPaymentGroupIds: [Int] = [],
        rateLimit: AI4SRateLimit? = nil,
        maxConcurrency: Int? = nil,
        rpmLimit: Int? = nil,
        tpmLimit: Int? = nil,
        allowedCidrs: [String] = [],
        budgetLimit: Double? = nil,
        budgetUsed: Double = 0,
        tokenLimit: Int64? = nil,
        totalRequests: Int64 = 0,
        totalTokens: Int64 = 0,
        totalThrottledHits: Int64 = 0
    ) {
        self.id = id
        self.name = name
        self.maskedValue = maskedValue
        self.canReveal = canReveal
        self.description = description
        self.createdAt = createdAt
        self.expiresAt = expiresAt
        self.lastUsedAt = lastUsedAt
        self.status = status
        self.userName = userName
        self.scope = scope
        self.allowedModelNames = allowedModelNames
        self.modelPaymentPriority = modelPaymentPriority
        self.modelPaymentGroupIds = modelPaymentGroupIds
        self.rateLimit = rateLimit
        self.maxConcurrency = maxConcurrency
        self.rpmLimit = rpmLimit
        self.tpmLimit = tpmLimit
        self.allowedCidrs = allowedCidrs
        self.budgetLimit = budgetLimit
        self.budgetUsed = budgetUsed
        self.tokenLimit = tokenLimit
        self.totalRequests = totalRequests
        self.totalTokens = totalTokens
        self.totalThrottledHits = totalThrottledHits
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.id = try c.decode(Int.self, forKey: .id)
        self.name = (try? c.decode(String.self, forKey: .name)) ?? ""
        self.maskedValue = (try? c.decode(String.self, forKey: .maskedValue)) ?? ""
        self.canReveal = try? c.decodeIfPresent(Bool.self, forKey: .canReveal)
        self.description = try? c.decodeIfPresent(String.self, forKey: .description)
        self.createdAt = try? c.decodeIfPresent(String.self, forKey: .createdAt)
        self.expiresAt = try? c.decodeIfPresent(String.self, forKey: .expiresAt)
        self.lastUsedAt = try? c.decodeIfPresent(String.self, forKey: .lastUsedAt)
        self.status = try? c.decodeIfPresent(String.self, forKey: .status)
        self.userName = try? c.decodeIfPresent(String.self, forKey: .userName)
        self.scope = (try? c.decode([String].self, forKey: .scope)) ?? ["inference"]
        self.allowedModelNames = (try? c.decode([String].self, forKey: .allowedModelNames)) ?? []
        self.modelPaymentPriority = (try? c.decode(String.self, forKey: .modelPaymentPriority)) ?? "personal_first"
        self.modelPaymentGroupIds = (try? c.decode([Int].self, forKey: .modelPaymentGroupIds)) ?? []
        self.rateLimit = try? c.decodeIfPresent(AI4SRateLimit.self, forKey: .rateLimit)
        self.maxConcurrency = try? c.decodeIfPresent(Int.self, forKey: .maxConcurrency)
        self.rpmLimit = try? c.decodeIfPresent(Int.self, forKey: .rpmLimit)
        self.tpmLimit = try? c.decodeIfPresent(Int.self, forKey: .tpmLimit)
        self.allowedCidrs = (try? c.decode([String].self, forKey: .allowedCidrs)) ?? []
        self.budgetLimit = try? c.decodeIfPresent(Double.self, forKey: .budgetLimit)
        self.budgetUsed = (try? c.decode(Double.self, forKey: .budgetUsed)) ?? 0
        self.tokenLimit = try? c.decodeIfPresent(Int64.self, forKey: .tokenLimit)
        self.totalRequests = (try? c.decode(Int64.self, forKey: .totalRequests)) ?? 0
        self.totalTokens = (try? c.decode(Int64.self, forKey: .totalTokens)) ?? 0
        self.totalThrottledHits = (try? c.decode(Int64.self, forKey: .totalThrottledHits)) ?? 0
    }

    public var effectiveConcurrency: Int? { maxConcurrency ?? rateLimit?.concurrency }
    public var effectiveRPM: Int? { rpmLimit ?? rateLimit?.rpm }
    public var effectiveTPM: Int? { tpmLimit ?? rateLimit?.tpm }
    public var allowsAllModels: Bool { allowedModelNames.isEmpty }
    public var isRevealable: Bool { canReveal != false }

    public var isExpired: Bool {
        guard let date = AI4SNumberFormatter.parseISO8601(expiresAt) else { return false }
        return date < Date()
    }

    public var scopeSummary: String {
        if scope.contains("*") { return "全部权限" }
        let labels = scope.map { item -> String in
            switch item {
            case "inference": return "推理"
            case "management": return "管理"
            case "mcp": return "MCP"
            default: return item
            }
        }
        return labels.isEmpty ? "推理" : labels.joined(separator: " / ")
    }
}

public enum AI4SExpirationPreset: String, CaseIterable, Identifiable, Sendable {
    case sevenDays
    case oneMonth
    case sixMonths
    case never

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .sevenDays: return "7 天"
        case .oneMonth: return "1 个月"
        case .sixMonths: return "6 个月"
        case .never: return "永不过期"
        }
    }

    public func expiresInSeconds(from now: Date = Date(), calendar: Calendar = .current) -> Int {
        let target: Date?
        switch self {
        case .sevenDays:
            target = calendar.date(byAdding: .day, value: 7, to: now)
        case .oneMonth:
            target = calendar.date(byAdding: .month, value: 1, to: now)
        case .sixMonths:
            target = calendar.date(byAdding: .month, value: 6, to: now)
        case .never:
            return 0
        }
        guard let target else { return 0 }
        return max(0, Int(target.timeIntervalSince(now)))
    }
}

public struct AI4SAPIKeyCreateRequest: Encodable, Equatable, Sendable {
    public var name: String
    public var description: String?
    public var scope: [String]
    public var allowedAllModels: Bool
    public var allowedModelNames: [String]
    public var modelPaymentPriority: String
    public var modelPaymentGroupIds: [Int]
    public var concurrency: Int?
    public var rpm: Int?
    public var tpm: Int?
    public var allowedCidrs: [String]
    public var budgetLimit: Double?
    public var tokenLimit: Int64?
    public var expiresIn: Int

    public init(
        name: String,
        description: String? = nil,
        scope: [String] = ["inference"],
        allowedAllModels: Bool = true,
        allowedModelNames: [String] = [],
        modelPaymentPriority: String = "personal_first",
        modelPaymentGroupIds: [Int] = [],
        concurrency: Int? = nil,
        rpm: Int? = nil,
        tpm: Int? = nil,
        allowedCidrs: [String] = [],
        budgetLimit: Double? = nil,
        tokenLimit: Int64? = nil,
        expiresIn: Int = 0
    ) {
        self.name = name
        self.description = description
        self.scope = scope
        self.allowedAllModels = allowedAllModels
        self.allowedModelNames = allowedModelNames
        self.modelPaymentPriority = modelPaymentPriority
        self.modelPaymentGroupIds = modelPaymentGroupIds
        self.concurrency = concurrency
        self.rpm = rpm
        self.tpm = tpm
        self.allowedCidrs = allowedCidrs
        self.budgetLimit = budgetLimit
        self.tokenLimit = tokenLimit
        self.expiresIn = expiresIn
    }

    enum CodingKeys: String, CodingKey {
        case name
        case description
        case scope
        case allowedModelNames = "allowed_model_names"
        case modelPaymentPriority = "model_payment_priority"
        case modelPaymentGroupIds = "model_payment_group_ids"
        case rateLimit = "rate_limit"
        case rpmLimit = "rpm_limit"
        case tpmLimit = "tpm_limit"
        case maxConcurrency = "max_concurrency"
        case allowedCidrs = "allowed_cidrs"
        case budgetLimit = "budget_limit"
        case tokenLimit = "token_limit"
        case expiresIn = "expires_in"
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        let trimmedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        try c.encode(trimmedName, forKey: .name)
        if let desc = description?.trimmingCharacters(in: .whitespacesAndNewlines), !desc.isEmpty {
            try c.encode(desc, forKey: .description)
        }
        let normalizedScope = scope.isEmpty ? ["inference"] : scope
        try c.encode(normalizedScope, forKey: .scope)

        let includesInference = normalizedScope.contains("inference") || normalizedScope.contains("*")
        let resolvedModels: [String] = (!allowedAllModels && includesInference)
            ? AI4SNumberFormatter.uniquePreservingOrder(allowedModelNames)
            : []
        try c.encode(resolvedModels, forKey: .allowedModelNames)

        try c.encode(modelPaymentPriority, forKey: .modelPaymentPriority)
        try c.encode(AI4SNumberFormatter.uniquePreservingOrder(modelPaymentGroupIds), forKey: .modelPaymentGroupIds)

        let normalizedConcurrency = concurrency.flatMap { $0 > 0 ? $0 : nil }
        let normalizedRPM = rpm.flatMap { $0 > 0 ? $0 : nil }
        let normalizedTPM = tpm.flatMap { $0 > 0 ? $0 : nil }
        let rateLimitObj = AI4SRateLimit(concurrency: normalizedConcurrency, rpm: normalizedRPM, tpm: normalizedTPM)
        if rateLimitObj.isEmpty {
            try c.encodeNil(forKey: .rateLimit)
        } else {
            try c.encode(rateLimitObj, forKey: .rateLimit)
        }

        if let normalizedRPM { try c.encode(normalizedRPM, forKey: .rpmLimit) } else { try c.encodeNil(forKey: .rpmLimit) }
        if let normalizedTPM { try c.encode(normalizedTPM, forKey: .tpmLimit) } else { try c.encodeNil(forKey: .tpmLimit) }
        if let normalizedConcurrency { try c.encode(normalizedConcurrency, forKey: .maxConcurrency) } else { try c.encodeNil(forKey: .maxConcurrency) }

        try c.encode(AI4SNumberFormatter.uniquePreservingOrder(allowedCidrs), forKey: .allowedCidrs)

        if let budgetLimit, budgetLimit > 0 { try c.encode(budgetLimit, forKey: .budgetLimit) } else { try c.encodeNil(forKey: .budgetLimit) }
        if let tokenLimit, tokenLimit > 0 { try c.encode(tokenLimit, forKey: .tokenLimit) } else { try c.encodeNil(forKey: .tokenLimit) }

        try c.encode(max(0, expiresIn), forKey: .expiresIn)
    }
}

public struct AI4SAPIKeyUpdateRequest: Encodable, Equatable, Sendable {
    public var name: String
    public var description: String?
    public var scope: [String]
    public var allowedAllModels: Bool
    public var allowedModelNames: [String]
    public var modelPaymentPriority: String
    public var modelPaymentGroupIds: [Int]
    public var concurrency: Int?
    public var rpm: Int?
    public var tpm: Int?
    public var allowedCidrs: [String]
    public var budgetLimit: Double?
    public var tokenLimit: Int64?

    public init(
        name: String,
        description: String? = nil,
        scope: [String] = ["inference"],
        allowedAllModels: Bool = true,
        allowedModelNames: [String] = [],
        modelPaymentPriority: String = "personal_first",
        modelPaymentGroupIds: [Int] = [],
        concurrency: Int? = nil,
        rpm: Int? = nil,
        tpm: Int? = nil,
        allowedCidrs: [String] = [],
        budgetLimit: Double? = nil,
        tokenLimit: Int64? = nil
    ) {
        self.name = name
        self.description = description
        self.scope = scope
        self.allowedAllModels = allowedAllModels
        self.allowedModelNames = allowedModelNames
        self.modelPaymentPriority = modelPaymentPriority
        self.modelPaymentGroupIds = modelPaymentGroupIds
        self.concurrency = concurrency
        self.rpm = rpm
        self.tpm = tpm
        self.allowedCidrs = allowedCidrs
        self.budgetLimit = budgetLimit
        self.tokenLimit = tokenLimit
    }

    enum CodingKeys: String, CodingKey {
        case name
        case description
        case scope
        case allowedModelNames = "allowed_model_names"
        case modelPaymentPriority = "model_payment_priority"
        case modelPaymentGroupIds = "model_payment_group_ids"
        case rateLimit = "rate_limit"
        case rpmLimit = "rpm_limit"
        case tpmLimit = "tpm_limit"
        case maxConcurrency = "max_concurrency"
        case allowedCidrs = "allowed_cidrs"
        case budgetLimit = "budget_limit"
        case tokenLimit = "token_limit"
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        let trimmedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        try c.encode(trimmedName, forKey: .name)
        if let desc = description?.trimmingCharacters(in: .whitespacesAndNewlines), !desc.isEmpty {
            try c.encode(desc, forKey: .description)
        }
        let normalizedScope = scope.isEmpty ? ["inference"] : scope
        try c.encode(normalizedScope, forKey: .scope)

        let includesInference = normalizedScope.contains("inference") || normalizedScope.contains("*")
        let resolvedModels: [String] = (!allowedAllModels && includesInference)
            ? AI4SNumberFormatter.uniquePreservingOrder(allowedModelNames)
            : []
        try c.encode(resolvedModels, forKey: .allowedModelNames)

        try c.encode(modelPaymentPriority, forKey: .modelPaymentPriority)
        try c.encode(AI4SNumberFormatter.uniquePreservingOrder(modelPaymentGroupIds), forKey: .modelPaymentGroupIds)

        let normalizedConcurrency = concurrency.flatMap { $0 > 0 ? $0 : nil }
        let normalizedRPM = rpm.flatMap { $0 > 0 ? $0 : nil }
        let normalizedTPM = tpm.flatMap { $0 > 0 ? $0 : nil }
        let rateLimitObj = AI4SRateLimit(concurrency: normalizedConcurrency, rpm: normalizedRPM, tpm: normalizedTPM)
        if rateLimitObj.isEmpty {
            try c.encodeNil(forKey: .rateLimit)
        } else {
            try c.encode(rateLimitObj, forKey: .rateLimit)
        }

        if let normalizedRPM { try c.encode(normalizedRPM, forKey: .rpmLimit) } else { try c.encodeNil(forKey: .rpmLimit) }
        if let normalizedTPM { try c.encode(normalizedTPM, forKey: .tpmLimit) } else { try c.encodeNil(forKey: .tpmLimit) }
        if let normalizedConcurrency { try c.encode(normalizedConcurrency, forKey: .maxConcurrency) } else { try c.encodeNil(forKey: .maxConcurrency) }

        try c.encode(AI4SNumberFormatter.uniquePreservingOrder(allowedCidrs), forKey: .allowedCidrs)

        if let budgetLimit, budgetLimit > 0 { try c.encode(budgetLimit, forKey: .budgetLimit) } else { try c.encodeNil(forKey: .budgetLimit) }
        if let tokenLimit, tokenLimit > 0 { try c.encode(tokenLimit, forKey: .tokenLimit) } else { try c.encodeNil(forKey: .tokenLimit) }
    }
}

public struct AI4SAPIKeyCreatedResponse: Decodable, Equatable, Sendable {
    public var id: Int?
    public var name: String?
    public var value: String
    public var maskedValue: String?
    public var expiresAt: String?

    enum CodingKeys: String, CodingKey {
        case id
        case name
        case value
        case maskedValue = "masked_value"
        case expiresAt = "expires_at"
    }

    public init(id: Int? = nil, name: String? = nil, value: String, maskedValue: String? = nil, expiresAt: String? = nil) {
        self.id = id
        self.name = name
        self.value = value
        self.maskedValue = maskedValue
        self.expiresAt = expiresAt
    }
}

public struct AI4SAPIKeyRevealResponse: Decodable, Sendable {
    public var value: String
}

public struct AI4SAPIKeyRejection: Codable, Equatable, Identifiable, Sendable {
    public var timestamp: String
    public var reason: String
    public var clientIp: String?
    public var model: String?
    public var detail: String?

    public var id: String { "\(timestamp)|\(reason)|\(clientIp ?? "")|\(model ?? "")" }

    enum CodingKeys: String, CodingKey {
        case timestamp
        case reason
        case clientIp = "client_ip"
        case model
        case detail
    }

    public var reasonDisplayName: String {
        Self.rejectionReasonLabel(reason)
    }

    public static func rejectionReasonLabel(_ reason: String) -> String {
        switch reason {
        case "rpm_limit": return "RPM 限流"
        case "tpm_limit": return "TPM 限流"
        case "concurrency_limit": return "并发超限"
        case "budget_exceeded": return "预算超限"
        case "cidr_denied": return "IP/CIDR 拒绝"
        default: return reason
        }
    }
}

public struct AI4SAPIKeyMetrics: Codable, Equatable, Sendable {
    public var name: String
    public var maskedValue: String
    public var lastThrottledAt: String?
    public var totalRequests: Int64
    public var totalTokens: Int64
    public var activeConcurrency: Int
    public var maxConcurrency: Int?
    public var currentRpm: Int
    public var rpmLimit: Int?
    public var currentTpm: Int64
    public var tpmLimit: Int64?
    public var budgetUsed: Double
    public var budgetLimit: Double?
    public var budgetUtilizationPct: Double?
    public var tokenLimit: Int64?
    public var allowedCidrs: [String]
    public var totalThrottledHits: Int64
    public var rpmLimitHits: Int64
    public var tpmLimitHits: Int64
    public var concurrencyLimitHits: Int64
    public var budgetExceededHits: Int64
    public var cidrDeniedHits: Int64
    public var recentRejections: [AI4SAPIKeyRejection]

    enum CodingKeys: String, CodingKey {
        case name
        case maskedValue = "masked_value"
        case lastThrottledAt = "last_throttled_at"
        case totalRequests = "total_requests"
        case totalTokens = "total_tokens"
        case activeConcurrency = "active_concurrency"
        case maxConcurrency = "max_concurrency"
        case currentRpm = "current_rpm"
        case rpmLimit = "rpm_limit"
        case currentTpm = "current_tpm"
        case tpmLimit = "tpm_limit"
        case budgetUsed = "budget_used"
        case budgetLimit = "budget_limit"
        case budgetUtilizationPct = "budget_utilization_pct"
        case tokenLimit = "token_limit"
        case allowedCidrs = "allowed_cidrs"
        case totalThrottledHits = "total_throttled_hits"
        case rpmLimitHits = "rpm_limit_hits"
        case tpmLimitHits = "tpm_limit_hits"
        case concurrencyLimitHits = "concurrency_limit_hits"
        case budgetExceededHits = "budget_exceeded_hits"
        case cidrDeniedHits = "cidr_denied_hits"
        case recentRejections = "recent_rejections"
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.name = (try? c.decode(String.self, forKey: .name)) ?? ""
        self.maskedValue = (try? c.decode(String.self, forKey: .maskedValue)) ?? ""
        self.lastThrottledAt = try? c.decodeIfPresent(String.self, forKey: .lastThrottledAt)
        self.totalRequests = (try? c.decode(Int64.self, forKey: .totalRequests)) ?? 0
        self.totalTokens = (try? c.decode(Int64.self, forKey: .totalTokens)) ?? 0
        self.activeConcurrency = (try? c.decode(Int.self, forKey: .activeConcurrency)) ?? 0
        self.maxConcurrency = try? c.decodeIfPresent(Int.self, forKey: .maxConcurrency)
        self.currentRpm = (try? c.decode(Int.self, forKey: .currentRpm)) ?? 0
        self.rpmLimit = try? c.decodeIfPresent(Int.self, forKey: .rpmLimit)
        self.currentTpm = (try? c.decode(Int64.self, forKey: .currentTpm)) ?? 0
        self.tpmLimit = try? c.decodeIfPresent(Int64.self, forKey: .tpmLimit)
        self.budgetUsed = (try? c.decode(Double.self, forKey: .budgetUsed)) ?? 0
        self.budgetLimit = try? c.decodeIfPresent(Double.self, forKey: .budgetLimit)
        self.budgetUtilizationPct = try? c.decodeIfPresent(Double.self, forKey: .budgetUtilizationPct)
        self.tokenLimit = try? c.decodeIfPresent(Int64.self, forKey: .tokenLimit)
        self.allowedCidrs = (try? c.decode([String].self, forKey: .allowedCidrs)) ?? []
        self.totalThrottledHits = (try? c.decode(Int64.self, forKey: .totalThrottledHits)) ?? 0
        self.rpmLimitHits = (try? c.decode(Int64.self, forKey: .rpmLimitHits)) ?? 0
        self.tpmLimitHits = (try? c.decode(Int64.self, forKey: .tpmLimitHits)) ?? 0
        self.concurrencyLimitHits = (try? c.decode(Int64.self, forKey: .concurrencyLimitHits)) ?? 0
        self.budgetExceededHits = (try? c.decode(Int64.self, forKey: .budgetExceededHits)) ?? 0
        self.cidrDeniedHits = (try? c.decode(Int64.self, forKey: .cidrDeniedHits)) ?? 0
        self.recentRejections = (try? c.decode([AI4SAPIKeyRejection].self, forKey: .recentRejections)) ?? []
    }
}

// MARK: - Models & Access Requests

public struct AI4SModelItem: Codable, Equatable, Identifiable, Sendable {
    public var name: String
    public var effectiveName: String?
    public var sourceKind: String?
    public var isExternalFlag: Bool?
    public var accessible: Bool?
    public var reason: String?
    public var description: String?
    public var categories: [String]
    public var tags: [String]
    public var readyTargets: Int?
    public var readyReplicas: Int?
    public var providerNames: [String]

    public var id: String { modelId }

    private struct ModelMeta: Decodable {
        let description: String?
        let categories: [String]?
    }

    enum CodingKeys: String, CodingKey {
        case name
        case effectiveName = "effective_name"
        case sourceKind = "source_kind"
        case isExternalFlag = "is_external"
        case accessible
        case reason
        case description
        case categories
        case tags
        case readyTargets = "ready_targets"
        case readyReplicas = "ready_replicas"
        case providerNames = "provider_names"
        case meta
    }

    public init(
        name: String,
        effectiveName: String? = nil,
        sourceKind: String? = nil,
        isExternalFlag: Bool? = nil,
        accessible: Bool? = true,
        reason: String? = nil,
        description: String? = nil,
        categories: [String] = [],
        tags: [String] = [],
        readyTargets: Int? = nil,
        readyReplicas: Int? = nil,
        providerNames: [String] = []
    ) {
        self.name = name
        self.effectiveName = effectiveName
        self.sourceKind = sourceKind
        self.isExternalFlag = isExternalFlag
        self.accessible = accessible
        self.reason = reason
        self.description = description
        self.categories = categories
        self.tags = tags
        self.readyTargets = readyTargets
        self.readyReplicas = readyReplicas
        self.providerNames = providerNames
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.name = (try? c.decode(String.self, forKey: .name)) ?? ""
        self.effectiveName = try? c.decodeIfPresent(String.self, forKey: .effectiveName)
        self.sourceKind = try? c.decodeIfPresent(String.self, forKey: .sourceKind)
        self.isExternalFlag = try? c.decodeIfPresent(Bool.self, forKey: .isExternalFlag)
        self.accessible = try? c.decodeIfPresent(Bool.self, forKey: .accessible)
        self.reason = try? c.decodeIfPresent(String.self, forKey: .reason)
        let meta = try? c.decodeIfPresent(ModelMeta.self, forKey: .meta)
        let topDesc = try? c.decodeIfPresent(String.self, forKey: .description)
        self.description = (topDesc?.isEmpty == false) ? topDesc : meta?.description
        let topCats = (try? c.decode([String].self, forKey: .categories)) ?? []
        self.categories = topCats.isEmpty ? (meta?.categories ?? []) : topCats
        self.tags = (try? c.decode([String].self, forKey: .tags)) ?? []
        self.readyTargets = try? c.decodeIfPresent(Int.self, forKey: .readyTargets)
        self.readyReplicas = try? c.decodeIfPresent(Int.self, forKey: .readyReplicas)
        self.providerNames = (try? c.decode([String].self, forKey: .providerNames)) ?? []
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(name, forKey: .name)
        try c.encodeIfPresent(effectiveName, forKey: .effectiveName)
        try c.encodeIfPresent(sourceKind, forKey: .sourceKind)
        try c.encodeIfPresent(isExternalFlag, forKey: .isExternalFlag)
        try c.encodeIfPresent(accessible, forKey: .accessible)
        try c.encodeIfPresent(reason, forKey: .reason)
        try c.encodeIfPresent(description, forKey: .description)
        try c.encode(categories, forKey: .categories)
        try c.encode(tags, forKey: .tags)
        try c.encodeIfPresent(readyTargets, forKey: .readyTargets)
        try c.encodeIfPresent(readyReplicas, forKey: .readyReplicas)
        try c.encode(providerNames, forKey: .providerNames)
    }

    public var modelId: String {
        if let eff = effectiveName?.trimmingCharacters(in: .whitespacesAndNewlines), !eff.isEmpty {
            return eff
        }
        return name
    }

    public var isExternal: Bool {
        if let flag = isExternalFlag { return flag }
        return sourceKind?.lowercased() == "external"
    }

    public var isReady: Bool {
        if accessible == false { return false }
        if let rt = readyTargets { return rt > 0 }
        if let rr = readyReplicas { return rr > 0 }
        return true
    }

    public var displayCategories: [String] {
        let lower = categories.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
        return lower.isEmpty ? ["llm"] : lower
    }
}

public struct AI4SModelAccessCatalogItem: Codable, Equatable, Identifiable, Sendable {
    public var routeId: Int
    public var name: String
    public var description: String?
    public var hasAccess: Bool
    public var requestStatus: String?

    public var id: Int { routeId }

    enum CodingKeys: String, CodingKey {
        case routeId = "route_id"
        case name
        case description
        case hasAccess = "has_access"
        case requestStatus = "request_status"
    }

    public init(routeId: Int, name: String, description: String? = nil, hasAccess: Bool = false, requestStatus: String? = nil) {
        self.routeId = routeId
        self.name = name
        self.description = description
        self.hasAccess = hasAccess
        self.requestStatus = requestStatus
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.routeId = try c.decode(Int.self, forKey: .routeId)
        self.name = (try? c.decode(String.self, forKey: .name)) ?? ""
        self.description = try? c.decodeIfPresent(String.self, forKey: .description)
        self.hasAccess = (try? c.decode(Bool.self, forKey: .hasAccess)) ?? false
        self.requestStatus = try? c.decodeIfPresent(String.self, forKey: .requestStatus)
    }
}

public struct AI4SModelAccessRequestItem: Codable, Equatable, Identifiable, Sendable {
    public var id: Int
    public var routeId: Int
    public var routeName: String?
    public var status: String
    public var reason: String?
    public var decisionReason: String?
    public var createdAt: String?

    enum CodingKeys: String, CodingKey {
        case id
        case routeId = "route_id"
        case routeName = "route_name"
        case status
        case reason
        case decisionReason = "decision_reason"
        case createdAt = "created_at"
    }

    public var statusDisplayName: String {
        switch status.lowercased() {
        case "pending": return "待审批"
        case "approved": return "已通过"
        case "rejected": return "已拒绝"
        default: return status
        }
    }
}

// MARK: - Quota Requests & Fee Bills

public enum AI4SQuotaType: String, CaseIterable, Identifiable, Codable, Sendable {
    case dailyTokenLimit = "daily_token_limit"
    case monthlyTokenLimit = "monthly_token_limit"
    case dailyRequestLimit = "daily_request_limit"
    case monthlyRequestLimit = "monthly_request_limit"
    case modelToken = "model_token"
    case computeCredit = "compute_credit"
    case dailyComputeCreditLimit = "daily_compute_credit_limit"
    case monthlyComputeCreditLimit = "monthly_compute_credit_limit"

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .dailyTokenLimit: return "每日 Token 上限"
        case .monthlyTokenLimit: return "每月 Token 上限"
        case .dailyRequestLimit: return "每日请求次数上限"
        case .monthlyRequestLimit: return "每月请求次数上限"
        case .modelToken: return "模型 Token 余额"
        case .computeCredit: return "算力积分余额"
        case .dailyComputeCreditLimit: return "每日算力积分上限"
        case .monthlyComputeCreditLimit: return "每月算力积分上限"
        }
    }

    public var unitHint: String {
        switch self {
        case .dailyTokenLimit, .monthlyTokenLimit, .modelToken: return "Token"
        case .dailyRequestLimit, .monthlyRequestLimit: return "次"
        case .computeCredit, .dailyComputeCreditLimit, .monthlyComputeCreditLimit: return "积分"
        }
    }

    /// 匹配前端 `(0, c.qc)(quota_type)`：仅 `*_limit` 支持临时调额与 `set` 调整模式。
    public var supportsTemporaryAndSet: Bool {
        rawValue.hasSuffix("_limit")
    }
}

public struct AI4SQuotaRequestPayload: Encodable, Equatable, Sendable {
    public var quotaType: AI4SQuotaType
    public var amount: Double
    public var reason: String
    public var effectiveMode: String
    public var durationDays: Int?
    public var adjustmentMode: String

    public init(
        quotaType: AI4SQuotaType,
        amount: Double,
        reason: String,
        effectiveMode: String = "permanent",
        durationDays: Int? = nil,
        adjustmentMode: String = "increase"
    ) {
        self.quotaType = quotaType
        self.amount = amount
        self.reason = reason
        self.effectiveMode = effectiveMode
        self.durationDays = durationDays
        self.adjustmentMode = adjustmentMode
    }

    enum CodingKeys: String, CodingKey {
        case quotaType = "quota_type"
        case amount
        case reason
        case effectiveMode = "effective_mode"
        case durationDays = "duration_days"
        case adjustmentMode = "adjustment_mode"
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(quotaType.rawValue, forKey: .quotaType)
        try c.encode(amount, forKey: .amount)
        try c.encode(reason.trimmingCharacters(in: .whitespacesAndNewlines), forKey: .reason)

        let supportsTemp = quotaType.supportsTemporaryAndSet
        let resolvedEffective = supportsTemp ? effectiveMode : "permanent"
        let resolvedAdjustment = supportsTemp ? adjustmentMode : "increase"
        try c.encode(resolvedEffective, forKey: .effectiveMode)
        if supportsTemp && resolvedEffective == "temporary", let days = durationDays, days > 0 {
            try c.encode(days, forKey: .durationDays)
        }
        try c.encode(resolvedAdjustment, forKey: .adjustmentMode)
    }
}

public struct AI4SQuotaRequestItem: Codable, Equatable, Identifiable, Sendable {
    public var id: Int
    public var quotaType: String
    public var amount: Double?
    public var unit: String?
    public var effectiveMode: String?
    public var adjustmentMode: String?
    public var effectiveLimit: Double?
    public var status: String
    public var reason: String?
    public var reviewComment: String?
    public var decidedByName: String?
    public var createdAt: String?
    public var expiresAt: String?

    enum CodingKeys: String, CodingKey {
        case id
        case quotaType = "quota_type"
        case amount
        case unit
        case effectiveMode = "effective_mode"
        case adjustmentMode = "adjustment_mode"
        case effectiveLimit = "effective_limit"
        case status
        case reason
        case comment
        case reviewComment = "review_comment"
        case reviewNote = "review_note"
        case decidedByFullName = "decided_by_full_name"
        case decidedBy = "decided_by"
        case createdAt = "created_at"
        case expiresAt = "expires_at"
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.id = try c.decode(Int.self, forKey: .id)
        self.quotaType = (try? c.decode(String.self, forKey: .quotaType)) ?? ""
        self.amount = try? c.decodeIfPresent(Double.self, forKey: .amount)
        self.unit = try? c.decodeIfPresent(String.self, forKey: .unit)
        self.effectiveMode = try? c.decodeIfPresent(String.self, forKey: .effectiveMode)
        self.adjustmentMode = try? c.decodeIfPresent(String.self, forKey: .adjustmentMode)
        self.effectiveLimit = try? c.decodeIfPresent(Double.self, forKey: .effectiveLimit)
        self.status = (try? c.decode(String.self, forKey: .status)) ?? "pending"
        self.reason = try? c.decodeIfPresent(String.self, forKey: .reason)
        let r1 = try? c.decodeIfPresent(String.self, forKey: .comment)
        let r2 = try? c.decodeIfPresent(String.self, forKey: .reviewComment)
        let r3 = try? c.decodeIfPresent(String.self, forKey: .reviewNote)
        self.reviewComment = [r2, r3, r1].compactMap { $0 }.first(where: { !$0.isEmpty })
        let d1 = try? c.decodeIfPresent(String.self, forKey: .decidedByFullName)
        let d2 = try? c.decodeIfPresent(String.self, forKey: .decidedBy)
        self.decidedByName = [d1, d2].compactMap { $0 }.first(where: { !$0.isEmpty })
        self.createdAt = try? c.decodeIfPresent(String.self, forKey: .createdAt)
        self.expiresAt = try? c.decodeIfPresent(String.self, forKey: .expiresAt)
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(id, forKey: .id)
        try c.encode(quotaType, forKey: .quotaType)
        try c.encodeIfPresent(amount, forKey: .amount)
        try c.encodeIfPresent(unit, forKey: .unit)
        try c.encodeIfPresent(effectiveMode, forKey: .effectiveMode)
        try c.encodeIfPresent(adjustmentMode, forKey: .adjustmentMode)
        try c.encodeIfPresent(effectiveLimit, forKey: .effectiveLimit)
        try c.encode(status, forKey: .status)
        try c.encodeIfPresent(reason, forKey: .reason)
        try c.encodeIfPresent(reviewComment, forKey: .reviewComment)
        try c.encodeIfPresent(decidedByName, forKey: .decidedByFullName)
        try c.encodeIfPresent(createdAt, forKey: .createdAt)
        try c.encodeIfPresent(expiresAt, forKey: .expiresAt)
    }

    public var quotaTypeDisplayName: String {
        AI4SQuotaType(rawValue: quotaType)?.displayName ?? quotaType
    }

    public var statusDisplayName: String {
        switch status.lowercased() {
        case "pending": return "待审批"
        case "approved": return "已通过"
        case "rejected": return "已拒绝"
        default: return status
        }
    }
}

public struct AI4SFeeBillSummary: Codable, Equatable, Sendable {
    public var totalAmount: Double?
    public var recordCount: Int?

    enum CodingKeys: String, CodingKey {
        case totalAmount = "total_amount"
        case recordCount = "record_count"
    }
}

public struct AI4SFeeBillItem: Codable, Equatable, Identifiable, Sendable {
    public var id: Int
    public var modelName: String?
    public var routeName: String?
    public var itemName: String?
    public var description: String?
    public var createdAt: String?
    public var totalTokens: Int64?
    public var amount: Double?
    public var cost: Double?

    enum CodingKeys: String, CodingKey {
        case id
        case modelName = "model_name"
        case routeName = "route_name"
        case itemName = "item_name"
        case description
        case createdAt = "created_at"
        case totalTokens = "total_tokens"
        case amount
        case cost
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.id = (try? c.decode(Int.self, forKey: .id)) ?? Int.random(in: 1_000_000...9_999_999)
        self.modelName = try? c.decodeIfPresent(String.self, forKey: .modelName)
        self.routeName = try? c.decodeIfPresent(String.self, forKey: .routeName)
        self.itemName = try? c.decodeIfPresent(String.self, forKey: .itemName)
        self.description = try? c.decodeIfPresent(String.self, forKey: .description)
        self.createdAt = try? c.decodeIfPresent(String.self, forKey: .createdAt)
        self.totalTokens = try? c.decodeIfPresent(Int64.self, forKey: .totalTokens)
        self.amount = try? c.decodeIfPresent(Double.self, forKey: .amount)
        self.cost = try? c.decodeIfPresent(Double.self, forKey: .cost)
    }

    public var displayTitle: String {
        [modelName, routeName, itemName, description]
            .compactMap { $0?.trimmingCharacters(in: .whitespacesAndNewlines) }
            .first(where: { !$0.isEmpty }) ?? "模型调用账单"
    }

    public var displayAmount: Double {
        amount ?? cost ?? 0
    }
}

public struct AI4SFeeBillsResponse: Decodable, Sendable {
    public var summary: AI4SFeeBillSummary?
    public var items: [AI4SFeeBillItem]

    enum CodingKeys: String, CodingKey {
        case summary
        case items
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.summary = try? c.decodeIfPresent(AI4SFeeBillSummary.self, forKey: .summary)
        self.items = (try? c.decode([AI4SFeeBillItem].self, forKey: .items)) ?? []
    }
}

// MARK: - Generic Items Envelope

public struct AI4SItemsEnvelope<T: Decodable>: Decodable {
    public let items: [T]

    enum CodingKeys: String, CodingKey {
        case items
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.items = (try? c.decode([T].self, forKey: .items)) ?? []
    }
}

public struct AI4SInferenceModelListResponse: Decodable, Sendable {
    public struct Entry: Decodable, Sendable {
        public let id: String
    }
    public let data: [Entry]

    enum CodingKeys: String, CodingKey {
        case data
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        self.data = (try? c.decode([Entry].self, forKey: .data)) ?? []
    }
}

// MARK: - Playground Models

public struct AI4SPlaygroundMessage: Identifiable, Equatable, Sendable {
    public enum Role: String, Sendable {
        case system
        case user
        case assistant
    }

    public let id: UUID
    public var role: Role
    public var content: String
    public var reasoning: String
    public var usage: AI4SUsageSummary?
    public var createdAt: Date

    public init(
        id: UUID = UUID(),
        role: Role,
        content: String,
        reasoning: String = "",
        usage: AI4SUsageSummary? = nil,
        createdAt: Date = Date()
    ) {
        self.id = id
        self.role = role
        self.content = content
        self.reasoning = reasoning
        self.usage = usage
        self.createdAt = createdAt
    }
}

public struct AI4SEmbeddingResult: Equatable, Sendable {
    public let model: String
    public let vector: [Double]
    public let totalTokens: Int64?

    public var dimension: Int { vector.count }

    public var l2Norm: Double {
        sqrt(vector.reduce(0.0) { $0 + $1 * $1 })
    }
}

public struct AI4SRerankResultItem: Equatable, Identifiable, Sendable {
    public let index: Int
    public let document: String
    public let relevanceScore: Double

    public var id: Int { index }
}

// MARK: - Dashboard Snapshot (Account-Scoped Cache, Zero Plaintext Keys)

public struct AI4SDashboardSnapshot: Codable, Equatable, Sendable {
    public var endpoints: AI4SEndpoints
    public var user: AI4SUserProfile?
    public var affiliations: [AI4SAffiliationGroup]
    public var billing: AI4SBillingQuota?
    public var usageSummary30d: AI4SUsageSummary
    public var dailyUsage30d: [AI4SDailyUsagePoint]
    public var topRouteUsage: [AI4SRouteUsageItem]
    public var apiKeys: [AI4SAPIKey]
    public var myModels: [AI4SModelItem]
    public var inferenceModelIds: [String]
    public var accessCatalog: [AI4SModelAccessCatalogItem]
    public var accessRequests: [AI4SModelAccessRequestItem]
    public var quotaRequests: [AI4SQuotaRequestItem]
    public var paymentGroups: [AI4SPaymentGroup]
    public var feeBills: [AI4SFeeBillItem]
    public var feeBillsTotalAmount: Double?
    public var lastSyncTime: Date

    public init(
        endpoints: AI4SEndpoints = AI4SEndpoints(),
        user: AI4SUserProfile? = nil,
        affiliations: [AI4SAffiliationGroup] = [],
        billing: AI4SBillingQuota? = nil,
        usageSummary30d: AI4SUsageSummary = AI4SUsageSummary(),
        dailyUsage30d: [AI4SDailyUsagePoint] = [],
        topRouteUsage: [AI4SRouteUsageItem] = [],
        apiKeys: [AI4SAPIKey] = [],
        myModels: [AI4SModelItem] = [],
        inferenceModelIds: [String] = [],
        accessCatalog: [AI4SModelAccessCatalogItem] = [],
        accessRequests: [AI4SModelAccessRequestItem] = [],
        quotaRequests: [AI4SQuotaRequestItem] = [],
        paymentGroups: [AI4SPaymentGroup] = [],
        feeBills: [AI4SFeeBillItem] = [],
        feeBillsTotalAmount: Double? = nil,
        lastSyncTime: Date = Date()
    ) {
        self.endpoints = endpoints
        self.user = user
        self.affiliations = affiliations
        self.billing = billing
        self.usageSummary30d = usageSummary30d
        self.dailyUsage30d = dailyUsage30d
        self.topRouteUsage = topRouteUsage
        self.apiKeys = apiKeys
        self.myModels = myModels
        self.inferenceModelIds = inferenceModelIds
        self.accessCatalog = accessCatalog
        self.accessRequests = accessRequests
        self.quotaRequests = quotaRequests
        self.paymentGroups = paymentGroups
        self.feeBills = feeBills
        self.feeBillsTotalAmount = feeBillsTotalAmount
        self.lastSyncTime = lastSyncTime
    }

    public var allSelectableModelIds: [String] {
        let fromMyModels = myModels.map(\.modelId)
        return AI4SNumberFormatter.uniquePreservingOrder(fromMyModels + inferenceModelIds)
    }
}

// MARK: - Menubar Quota Display Model

public enum AI4SMenubarQuotaSeverity: Equatable, Sendable {
    case normal
    case warning
    case critical
    case unlimited
    case unavailable
}

public struct AI4SMenubarQuotaDisplay: Equatable, Sendable {
    public let severity: AI4SMenubarQuotaSeverity
    public let isMonthlyFallback: Bool
    public let scopeLabel: String
    public let used: Int64
    public let limit: Int64?
    public let remaining: Int64?
    public let remainingRatio: Double
    public let cardTitle: String
    public let cardBadgeText: String
    public let cardHeadline: String
    public let cardDetail: String
    public let footerHint: String
    public let lastSyncTime: Date?
    public let tooltip: String

    public init(snapshot: AI4SDashboardSnapshot?) {
        self.lastSyncTime = snapshot?.lastSyncTime
        guard let billing = snapshot?.billing else {
            self.severity = .unavailable
            self.isMonthlyFallback = false
            self.scopeLabel = "今日"
            self.used = 0
            self.limit = nil
            self.remaining = nil
            self.remainingRatio = 0.0
            self.cardTitle = "AI4S 今日 Token 配额"
            self.cardBadgeText = "待同步"
            self.cardHeadline = "尚未同步 AI4S 配额"
            self.cardDetail = "点击刷新或完成统一身份认证"
            self.footerHint = "需要校园网"
            self.tooltip = "AI4S Token 配额：尚未同步（点击刷新或登录统一身份认证）"
            return
        }

        let summary30d = snapshot?.usageSummary30d
        let footer30d: String = {
            if let s = summary30d, s.totalTokens > 0 || s.apiRequests > 0 {
                return "近30天 \(AI4SNumberFormatter.formatTokens(s.totalTokens)) · \(AI4SNumberFormatter.formatNumber(s.apiRequests)) 次"
            }
            if let reqLimit = billing.dailyRequestLimit, reqLimit > 0 {
                return "今日请求 \(billing.dailyRequestUsed)/\(reqLimit)"
            }
            return "每日 172.31.243.207 实时配额"
        }()

        if billing.unlimited {
            self.severity = .unlimited
            self.isMonthlyFallback = false
            self.scopeLabel = "今日"
            self.used = max(0, billing.dailyTokenUsed)
            self.limit = nil
            self.remaining = nil
            self.remainingRatio = 1.0
            self.cardTitle = "AI4S 今日 Token 配额"
            self.cardBadgeText = "不限额"
            self.cardHeadline = "无限额账号"
            self.cardDetail = "今日已用 \(AI4SNumberFormatter.formatTokens(max(0, billing.dailyTokenUsed)))"
            self.footerHint = footer30d
            self.tooltip = "AI4S Token 配额：无限额账号（今日已用 \(AI4SNumberFormatter.formatTokens(max(0, billing.dailyTokenUsed)))）"
            return
        }

        let resolvedLimit: Int64?
        let resolvedUsed: Int64
        let monthlyFallback: Bool
        if let dLimit = billing.dailyTokenLimit, dLimit > 0 {
            resolvedLimit = dLimit
            resolvedUsed = max(0, billing.dailyTokenUsed)
            monthlyFallback = false
        } else if let mLimit = billing.monthlyTokenLimit, mLimit > 0 {
            resolvedLimit = mLimit
            resolvedUsed = max(0, billing.monthlyTokenUsed)
            monthlyFallback = true
        } else {
            resolvedLimit = nil
            resolvedUsed = max(0, billing.dailyTokenUsed)
            monthlyFallback = false
        }

        self.isMonthlyFallback = monthlyFallback
        self.scopeLabel = monthlyFallback ? "本月" : "今日"
        self.used = resolvedUsed
        self.limit = resolvedLimit
        self.cardTitle = "AI4S \(self.scopeLabel) Token 配额"
        self.footerHint = footer30d

        guard let limit = resolvedLimit, limit > 0 else {
            self.severity = .unavailable
            self.remaining = nil
            self.remainingRatio = 0.0
            self.cardBadgeText = "按量计量"
            self.cardHeadline = "已用 \(AI4SNumberFormatter.formatTokens(resolvedUsed))"
            if let bal = billing.balance {
                self.cardDetail = String(format: "账户余额 ¥%.2f", bal)
            } else {
                self.cardDetail = "未设置每日/每月 Token 上限"
            }
            self.tooltip = "AI4S \(self.scopeLabel) Token：\(self.cardHeadline)（\(self.cardDetail)）"
            return
        }

        let rem = max(0, limit - resolvedUsed)
        let usedRatio = min(1.0, Double(resolvedUsed) / Double(limit))
        let remRatio = max(0.0, 1.0 - usedRatio)
        self.remaining = rem
        self.remainingRatio = remRatio

        if rem == 0 || remRatio <= 0.05 {
            self.severity = .critical
        } else if remRatio <= 0.20 {
            self.severity = .warning
        } else {
            self.severity = .normal
        }

        let pctString = String(format: "%.1f%%", remRatio * 100.0)
        self.cardBadgeText = rem == 0 ? "已耗尽" : "剩余 \(pctString)"
        self.cardHeadline = rem == 0 ? "\(self.scopeLabel)已耗尽" : "余 \(AI4SNumberFormatter.formatTokens(rem))"
        self.cardDetail = "已用 \(AI4SNumberFormatter.formatTokens(resolvedUsed)) / 限额 \(AI4SNumberFormatter.formatTokens(limit))"
        self.tooltip = "AI4S \(self.scopeLabel) Token：\(self.cardDetail)（\(self.cardBadgeText)）"
    }

    public func menubarTitle(style: Int) -> String {
        if style == 3 {
            return ""
        }
        switch severity {
        case .unavailable:
            return " --"
        case .unlimited:
            return " ∞"
        case .normal, .warning, .critical:
            guard let limit, limit > 0, let remaining else {
                return " --"
            }
            switch style {
            case 0:
                return " \(AI4SNumberFormatter.formatCompactTokens(remaining))"
            case 1:
                return " \(AI4SNumberFormatter.formatCompactTokens(used))/\(AI4SNumberFormatter.formatCompactTokens(limit))"
            case 2:
                return " \(Int((remainingRatio * 100.0).rounded()))%"
            default:
                return " \(AI4SNumberFormatter.formatCompactTokens(remaining))"
            }
        }
    }

    /// 合并标题与轮播使用相同的额度格式。
    public func inlineSummaryText(style: Int = 0) -> String? {
        guard severity != .unavailable, style != 3 else { return nil }
        return "AI" + menubarTitle(style: style)
    }
}

// MARK: - Formatting & Parsing Helpers

public enum AI4SNumberFormatter {
    public static func formatTokens(_ count: Int64) -> String {
        let absVal = abs(count)
        let sign = count < 0 ? "-" : ""
        if absVal >= 1_000_000_000 {
            return String(format: "%@%.2fB", sign, Double(absVal) / 1_000_000_000.0)
        }
        if absVal >= 1_000_000 {
            return String(format: "%@%.2fM", sign, Double(absVal) / 1_000_000.0)
        }
        if absVal >= 1_000 {
            return String(format: "%@%.1fK", sign, Double(absVal) / 1_000.0)
        }
        return "\(count)"
    }

    /// 用于顶部状态栏的紧凑 Token 格式化（如 `100M`、`46.3M`、`50M`、`850K`、`2.5K`、`1.2B`）。
    public static func formatCompactTokens(_ count: Int64) -> String {
        let absVal = abs(count)
        let sign = count < 0 ? "-" : ""
        func stripTrailingZero(_ formatted: String) -> String {
            formatted.hasSuffix(".0") ? String(formatted.dropLast(2)) : formatted
        }
        if absVal >= 1_000_000_000 {
            let scaled = Double(absVal) / 1_000_000_000.0
            return "\(sign)\(stripTrailingZero(String(format: "%.1f", scaled)))B"
        }
        if absVal >= 100_000_000 {
            let scaled = (Double(absVal) / 1_000_000.0).rounded()
            return String(format: "%@%.0fM", sign, scaled)
        }
        if absVal >= 1_000_000 {
            let scaled = Double(absVal) / 1_000_000.0
            return "\(sign)\(stripTrailingZero(String(format: "%.1f", scaled)))M"
        }
        if absVal >= 10_000 {
            let scaled = (Double(absVal) / 1_000.0).rounded()
            return String(format: "%@%.0fK", sign, scaled)
        }
        if absVal >= 1_000 {
            let scaled = Double(absVal) / 1_000.0
            return "\(sign)\(stripTrailingZero(String(format: "%.1f", scaled)))K"
        }
        return "\(count)"
    }

    public static func formatNumber(_ count: Int64) -> String {
        let fmt = NumberFormatter()
        fmt.numberStyle = .decimal
        return fmt.string(from: NSNumber(value: count)) ?? "\(count)"
    }

    public static func parseISO8601(_ raw: String?) -> Date? {
        guard let raw = raw?.trimmingCharacters(in: .whitespacesAndNewlines), !raw.isEmpty else {
            return nil
        }
        let f1 = ISO8601DateFormatter()
        f1.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let d = f1.date(from: raw) { return d }
        let f2 = ISO8601DateFormatter()
        f2.formatOptions = [.withInternetDateTime]
        if let d = f2.date(from: raw) { return d }
        let fallback = DateFormatter()
        fallback.locale = Locale(identifier: "en_US_POSIX")
        fallback.timeZone = TimeZone(identifier: "Asia/Shanghai")
        for pattern in ["yyyy-MM-dd'T'HH:mm:ss.SSSSSS", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd"] {
            fallback.dateFormat = pattern
            if let d = fallback.date(from: raw) { return d }
        }
        return nil
    }

    public static func formatDateTime(_ iso: String?) -> String {
        guard let date = parseISO8601(iso) else {
            return (iso?.isEmpty == false) ? iso! : "—"
        }
        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "zh_CN")
        fmt.timeZone = TimeZone(identifier: "Asia/Shanghai")
        fmt.dateFormat = "yyyy-MM-dd HH:mm"
        return fmt.string(from: date)
    }

    public static func formatShortDate(_ iso: String?) -> String {
        guard let date = parseISO8601(iso) else {
            return (iso?.isEmpty == false) ? iso! : "—"
        }
        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "zh_CN")
        fmt.timeZone = TimeZone(identifier: "Asia/Shanghai")
        fmt.dateFormat = "yyyy-MM-dd"
        return fmt.string(from: date)
    }

    public static func beijingDateString(daysAgo: Int = 0, from now: Date = Date()) -> String {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(identifier: "Asia/Shanghai") ?? .current
        let target = cal.date(byAdding: .day, value: -daysAgo, to: now) ?? now
        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "en_US_POSIX")
        fmt.timeZone = cal.timeZone
        fmt.dateFormat = "yyyy-MM-dd"
        return fmt.string(from: target)
    }

    public static func parseCIDRs(_ raw: String) -> [String] {
        let parts = raw
            .components(separatedBy: CharacterSet.whitespacesAndNewlines.union(CharacterSet(charactersIn: ",，;；")))
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }
        return uniquePreservingOrder(parts)
    }

    public static func uniquePreservingOrder<T: Hashable>(_ items: [T]) -> [T] {
        var seen = Set<T>()
        var result: [T] = []
        for item in items {
            if seen.insert(item).inserted {
                result.append(item)
            }
        }
        return result
    }
}

// MARK: - SSE Line Parser (Streaming Chat Completions)

public struct AI4SSSEEvent: Equatable, Sendable {
    public var contentDelta: String?
    public var reasoningDelta: String?
    public var usage: AI4SUsageSummary?
    public var errorMessage: String?
    public var isDone: Bool

    public init(
        contentDelta: String? = nil,
        reasoningDelta: String? = nil,
        usage: AI4SUsageSummary? = nil,
        errorMessage: String? = nil,
        isDone: Bool = false
    ) {
        self.contentDelta = contentDelta
        self.reasoningDelta = reasoningDelta
        self.usage = usage
        self.errorMessage = errorMessage
        self.isDone = isDone
    }
}

public final class AI4SSSELineParser {
    private var buffer = Data()

    public init() {}

    public func feed(_ chunk: Data) -> [AI4SSSEEvent] {
        buffer.append(chunk)
        var events: [AI4SSSEEvent] = []
        while let newlineIndex = buffer.firstIndex(of: 0x0A) {
            let lineData = buffer.subdata(in: buffer.startIndex..<newlineIndex)
            buffer.removeSubrange(buffer.startIndex...newlineIndex)
            if let event = Self.parseLine(lineData) {
                events.append(event)
            }
        }
        return events
    }

    public func finish() -> [AI4SSSEEvent] {
        guard !buffer.isEmpty else { return [] }
        let remaining = buffer
        buffer.removeAll(keepingCapacity: false)
        if let event = Self.parseLine(remaining) {
            return [event]
        }
        return []
    }

    private static func parseLine(_ lineData: Data) -> AI4SSSEEvent? {
        guard let rawLine = String(data: lineData, encoding: .utf8) else { return nil }
        let line = rawLine.trimmingCharacters(in: CharacterSet(charactersIn: "\r\n "))
        guard line.hasPrefix("data:") else { return nil }
        let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
        if payload.isEmpty { return nil }
        if payload == "[DONE]" {
            return AI4SSSEEvent(isDone: true)
        }
        guard let jsonData = payload.data(using: .utf8),
              let dict = (try? JSONSerialization.jsonObject(with: jsonData)) as? [String: Any] else {
            return nil
        }

        if let errObj = dict["error"] as? [String: Any] {
            let msg = (errObj["message"] as? String)
                ?? (errObj["error"] as? String)
                ?? (errObj["code"] as? String)
                ?? "流式响应返回错误"
            return AI4SSSEEvent(errorMessage: msg, isDone: true)
        }
        if let errStr = dict["error"] as? String, !errStr.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return AI4SSSEEvent(errorMessage: errStr, isDone: true)
        }

        var contentDelta: String?
        var reasoningDelta: String?
        if let choices = dict["choices"] as? [[String: Any]], let first = choices.first {
            if let delta = first["delta"] as? [String: Any] {
                if let c = delta["content"] as? String, !c.isEmpty {
                    contentDelta = c
                }
                if let r = delta["reasoning_content"] as? String, !r.isEmpty {
                    reasoningDelta = r
                } else if let r = delta["reasoning"] as? String, !r.isEmpty {
                    reasoningDelta = r
                }
            } else if let message = first["message"] as? [String: Any] {
                if let c = message["content"] as? String, !c.isEmpty {
                    contentDelta = c
                }
                if let r = message["reasoning_content"] as? String, !r.isEmpty {
                    reasoningDelta = r
                }
            }
        }

        var usage: AI4SUsageSummary?
        if let u = dict["usage"] as? [String: Any] {
            let prompt = (u["prompt_tokens"] as? NSNumber)?.int64Value ?? (u["input_tokens"] as? NSNumber)?.int64Value ?? 0
            let completion = (u["completion_tokens"] as? NSNumber)?.int64Value ?? (u["output_tokens"] as? NSNumber)?.int64Value ?? 0
            let total = (u["total_tokens"] as? NSNumber)?.int64Value ?? (prompt + completion)
            if total > 0 || prompt > 0 || completion > 0 {
                usage = AI4SUsageSummary(totalTokens: total, inputTokens: prompt, outputTokens: completion, apiRequests: 1)
            }
        }

        if contentDelta == nil && reasoningDelta == nil && usage == nil {
            return nil
        }
        return AI4SSSEEvent(contentDelta: contentDelta, reasoningDelta: reasoningDelta, usage: usage, isDone: false)
    }
}

// MARK: - External Agent Integration Generator

public enum AI4SAgentIntegrationTarget: String, CaseIterable, Identifiable, Sendable {
    case claudeCode
    case codexCLI
    case openAIPython
    case openAINode
    case curlOpenAI
    case curlAnthropic
    case cherryStudio
    case workBuddy
    case openCode
    case qwenCode
    case deepSeekHarness
    case difyOpenWebUI

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .claudeCode: return "Claude Code"
        case .codexCLI: return "Codex CLI"
        case .openAIPython: return "OpenAI Python SDK"
        case .openAINode: return "OpenAI Node SDK"
        case .curlOpenAI: return "cURL (OpenAI)"
        case .curlAnthropic: return "cURL (Anthropic)"
        case .cherryStudio: return "Cherry Studio"
        case .workBuddy: return "WorkBuddy"
        case .openCode: return "OpenCode"
        case .qwenCode: return "Qwen Code"
        case .deepSeekHarness: return "DeepSeek Harness"
        case .difyOpenWebUI: return "Dify / OpenWebUI"
        }
    }

    public var hint: String {
        switch self {
        case .claudeCode: return "使用 Anthropic 协议（Base URL 不含 /v1）"
        case .codexCLI: return "支持环境变量与 ~/.codex/config.toml"
        case .openAIPython: return "兼容 openai>=1.0 官方 SDK"
        case .openAINode: return "兼容 Node.js / TypeScript openai SDK"
        case .curlOpenAI: return "直接验证 /v1/models 与 /v1/chat/completions"
        case .curlAnthropic: return "直接验证 /v1/messages（Anthropic 协议）"
        case .cherryStudio: return "支持一键唤起导入供应商配置"
        case .workBuddy: return "支持一键唤起或粘贴 JSON 配置"
        case .openCode: return "粘贴至项目根目录 opencode.json"
        case .qwenCode: return "支持环境变量或 deep link 导入"
        case .deepSeekHarness: return "支持环境变量或 deep link 导入"
        case .difyOpenWebUI: return "通用 OpenAI 兼容接入参数"
        }
    }
}

public struct AI4SAgentIntegrationOutput: Equatable, Sendable {
    public let snippet: String
    public let deepLinkURL: URL?

    public init(snippet: String, deepLinkURL: URL? = nil) {
        self.snippet = snippet
        self.deepLinkURL = deepLinkURL
    }
}

public enum AI4SAgentIntegrationGenerator {
    public static func generate(
        target: AI4SAgentIntegrationTarget,
        endpoints: AI4SEndpoints = AI4SEndpoints(),
        apiKey: String,
        modelId: String
    ) -> AI4SAgentIntegrationOutput {
        let origin = endpoints.inferenceOrigin
        let baseURL = endpoints.openAIBaseURL
        let key = apiKey.isEmpty ? "<YOUR_API_KEY>" : apiKey
        let model = modelId.isEmpty ? "<MODEL_ID>" : modelId

        switch target {
        case .claudeCode:
            let snippet = """
            export ANTHROPIC_BASE_URL="\(origin)"
            export ANTHROPIC_AUTH_TOKEN="\(key)"
            export ANTHROPIC_MODEL="\(model)"
            claude
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .codexCLI:
            let snippet = """
            # 方式一：环境变量
            export OPENAI_BASE_URL="\(baseURL)"
            export OPENAI_API_KEY="\(key)"
            codex --model "\(model)"

            # 方式二：~/.codex/config.toml
            model = "\(model)"
            model_provider = "ai4s"

            [model_providers.ai4s]
            name = "AI4S"
            base_url = "\(baseURL)"
            env_key = "AI4S_API_KEY"
            wire_api = "responses"
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .openAIPython:
            let snippet = """
            from openai import OpenAI

            client = OpenAI(
                base_url="\(baseURL)",
                api_key="\(key)",
            )

            resp = client.chat.completions.create(
                model="\(model)",
                messages=[{"role": "user", "content": "你好，请介绍一下你自己"}],
            )
            print(resp.choices[0].message.content)
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .openAINode:
            let snippet = """
            import OpenAI from "openai";

            const client = new OpenAI({
              baseURL: "\(baseURL)",
              apiKey: "\(key)",
            });

            const resp = await client.chat.completions.create({
              model: "\(model)",
              messages: [{ role: "user", content: "你好，请介绍一下你自己" }],
            });
            console.log(resp.choices[0].message.content);
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .curlOpenAI:
            let snippet = """
            # 1. 查看可用模型
            curl "\(baseURL)/models" \\
              -H "Authorization: Bearer \(key)"

            # 2. 对话调用
            curl "\(baseURL)/chat/completions" \\
              -H "Authorization: Bearer \(key)" \\
              -H "Content-Type: application/json" \\
              -d '{
                "model": "\(model)",
                "messages": [{"role": "user", "content": "你好"}]
              }'
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .curlAnthropic:
            let snippet = """
            curl "\(origin)/v1/messages" \\
              -H "x-api-key: \(key)" \\
              -H "anthropic-version: 2023-06-01" \\
              -H "Content-Type: application/json" \\
              -d '{
                "model": "\(model)",
                "max_tokens": 1024,
                "messages": [{"role": "user", "content": "你好"}]
              }'
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .cherryStudio:
            let payloadDict: [String: Any] = [
                "id": "ai4s-platform",
                "name": "AI4S",
                "type": "openai",
                "baseUrl": origin,
                "apiKey": key
            ]
            let b64: String = {
                guard let data = try? JSONSerialization.data(withJSONObject: payloadDict) else { return "" }
                return data.base64EncodedString()
                    .replacingOccurrences(of: "+", with: "-")
                    .replacingOccurrences(of: "/", with: "_")
                    .replacingOccurrences(of: "=", with: "")
            }()
            let deepLink = URL(string: "cherrystudio://providers/api-keys?v=1&data=\(b64)")
            let snippet = """
            供应商名称：HFUT AI4S
            协议类型：OpenAI
            API 地址：\(origin)
            API Key：\(key)
            默认模型：\(model)
            """
            return AI4SAgentIntegrationOutput(snippet: snippet, deepLinkURL: deepLink)

        case .workBuddy:
            let snippet = """
            {
              "provider": "openai-compatible",
              "name": "校内 AI4S 平台",
              "baseURL": "\(baseURL)",
              "apiKey": "\(key)",
              "models": ["\(model)"]
            }
            """
            var comps = URLComponents(string: "workbuddy://settings/provider")
            comps?.queryItems = [
                URLQueryItem(name: "type", value: "openai"),
                URLQueryItem(name: "baseUrl", value: baseURL),
                URLQueryItem(name: "model", value: model)
            ]
            return AI4SAgentIntegrationOutput(snippet: snippet, deepLinkURL: comps?.url)

        case .openCode:
            let snippet = """
            {
              "$schema": "https://opencode.ai/config.json",
              "provider": {
                "ai4s": {
                  "npm": "@ai-sdk/openai-compatible",
                  "name": "HFUT AI4S",
                  "options": {
                    "baseURL": "\(baseURL)",
                    "apiKey": "\(key)"
                  },
                  "models": {
                    "\(model)": {
                      "name": "\(model)"
                    }
                  }
                }
              }
            }
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)

        case .qwenCode:
            let snippet = """
            export OPENAI_BASE_URL="\(baseURL)"
            export OPENAI_API_KEY="\(key)"
            export OPENAI_MODEL="\(model)"
            qwen
            """
            var comps = URLComponents(string: "qwen://settings/api")
            comps?.queryItems = [
                URLQueryItem(name: "baseUrl", value: baseURL),
                URLQueryItem(name: "model", value: model)
            ]
            return AI4SAgentIntegrationOutput(snippet: snippet, deepLinkURL: comps?.url)

        case .deepSeekHarness:
            let snippet = """
            export OPENAI_BASE_URL="\(baseURL)"
            export OPENAI_API_KEY="\(key)"
            export HARNESS_DEFAULT_MODEL="\(model)"
            """
            var comps = URLComponents(string: "deepseek-harness://configure")
            comps?.queryItems = [
                URLQueryItem(name: "provider", value: "openai-compatible"),
                URLQueryItem(name: "baseUrl", value: baseURL),
                URLQueryItem(name: "model", value: model)
            ]
            return AI4SAgentIntegrationOutput(snippet: snippet, deepLinkURL: comps?.url)

        case .difyOpenWebUI:
            let snippet = """
            Endpoint / Base URL：\(baseURL)
            API Key：\(key)
            Model ID：\(model)
            协议类型：OpenAI Compatible
            """
            return AI4SAgentIntegrationOutput(snippet: snippet)
        }
    }
}
