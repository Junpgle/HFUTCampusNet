import Foundation

private var failures = 0

private func expect(_ condition: @autoclosure () -> Bool, _ message: String) {
    if !condition() {
        fputs("❌ FAIL: \(message)\n", stderr)
        failures += 1
    }
}

private func expectEqual<T: Equatable>(_ actual: T, _ expected: T, _ message: String) {
    if actual != expected {
        fputs("❌ FAIL: \(message) — expected \(expected), got \(actual)\n", stderr)
        failures += 1
    }
}

private func testDecodingAPIKeysAndMetrics() throws {
    let listJSON = """
    {
      "items": [
        {
          "id": 42,
          "name": "codex-key",
          "masked_value": "sk-ai4s****1234",
          "can_reveal": true,
          "description": "local cli",
          "created_at": "2026-12-01T10:00:00Z",
          "expires_at": null,
          "scope": ["inference", "mcp"],
          "allowed_model_names": ["qwen2.5-72b", "deepseek-r1"],
          "model_payment_priority": "group_first",
          "model_payment_group_ids": [7],
          "rate_limit": {"concurrency": 4, "rpm": 60, "tpm": 120000},
          "allowed_cidrs": ["172.31.0.0/16"],
          "budget_limit": 50.5,
          "budget_used": 12.25,
          "token_limit": 1000000,
          "total_requests": 120,
          "total_tokens": 55000,
          "total_throttled_hits": 2
        }
      ]
    }
    """.data(using: .utf8)!

    let list = try JSONDecoder().decode(AI4SItemsEnvelope<AI4SAPIKey>.self, from: listJSON).items
    expectEqual(list.count, 1, "api keys count")
    let key = list[0]
    expectEqual(key.id, 42, "key id")
    expectEqual(key.effectiveConcurrency, 4, "fallback rate_limit.concurrency")
    expectEqual(key.effectiveRPM, 60, "fallback rate_limit.rpm")
    expectEqual(key.effectiveTPM, 120000, "fallback rate_limit.tpm")
    expectEqual(key.allowsAllModels, false, "custom models")
    expectEqual(key.isRevealable, true, "can_reveal")

    let metricsJSON = """
    {
      "name": "codex-key",
      "masked_value": "sk-ai4s****1234",
      "last_throttled_at": "2026-12-20T08:00:00Z",
      "total_requests": 120,
      "total_tokens": 55000,
      "active_concurrency": 1,
      "max_concurrency": 4,
      "current_rpm": 5,
      "rpm_limit": 60,
      "current_tpm": 8000,
      "tpm_limit": 120000,
      "budget_used": 12.25,
      "budget_limit": 50.5,
      "budget_utilization_pct": 24.3,
      "token_limit": 1000000,
      "allowed_cidrs": ["172.31.0.0/16"],
      "total_throttled_hits": 2,
      "rpm_limit_hits": 1,
      "tpm_limit_hits": 0,
      "concurrency_limit_hits": 1,
      "budget_exceeded_hits": 0,
      "cidr_denied_hits": 0,
      "recent_rejections": [
        {
          "timestamp": "2026-12-20T08:00:00Z",
          "reason": "rpm_limit",
          "client_ip": "172.31.1.2",
          "model": "qwen2.5-72b",
          "detail": "exceeded"
        }
      ]
    }
    """.data(using: .utf8)!
    let metrics = try JSONDecoder().decode(AI4SAPIKeyMetrics.self, from: metricsJSON)
    expectEqual(metrics.rpmLimitHits, 1, "rpm_limit_hits")
    expectEqual(metrics.recentRejections.first?.reasonDisplayName, "RPM 限流", "rejection label")
}

private func testEncodingCreateAndUpdatePayloads() throws {
    let fixedNow = Date(timeIntervalSince1970: 1_700_000_000)
    expectEqual(AI4SExpirationPreset.never.expiresInSeconds(from: fixedNow), 0, "never expires_in is 0")
    expect(AI4SExpirationPreset.sevenDays.expiresInSeconds(from: fixedNow) >= 604_700, "7d expires_in approx 604800")

    let createReq = AI4SAPIKeyCreateRequest(
        name: "  my-key  ",
        description: "desc",
        scope: ["inference"],
        allowedAllModels: false,
        allowedModelNames: ["m1", "m2", "m1"],
        modelPaymentPriority: "group_first",
        modelPaymentGroupIds: [3, 3, 5],
        concurrency: 2,
        rpm: 30,
        tpm: 50000,
        allowedCidrs: AI4SNumberFormatter.parseCIDRs("172.31.0.0/16, 10.0.0.1 172.31.0.0/16"),
        budgetLimit: 100.0,
        tokenLimit: 200_000,
        expiresIn: AI4SExpirationPreset.sevenDays.expiresInSeconds(from: fixedNow)
    )
    let createData = try JSONEncoder().encode(createReq)
    let createDict = try JSONSerialization.jsonObject(with: createData) as! [String: Any]
    expectEqual(createDict["name"] as? String, "my-key", "trimmed name")
    expectEqual(createDict["allowed_model_names"] as? [String], ["m1", "m2"], "dedup models")
    expectEqual(createDict["allowed_cidrs"] as? [String], ["172.31.0.0/16", "10.0.0.1"], "dedup cidrs")
    expectEqual(createDict["rpm_limit"] as? Int, 30, "flat rpm_limit")
    expectEqual(createDict["tpm_limit"] as? Int, 50000, "flat tpm_limit")
    expectEqual(createDict["max_concurrency"] as? Int, 2, "flat max_concurrency")
    let rl = createDict["rate_limit"] as? [String: Int]
    expectEqual(rl?["rpm"], 30, "nested rate_limit.rpm")
    expect(createDict["expires_in"] != nil, "create includes expires_in")

    // Non-inference scope must clear allowed_model_names
    let mgmtReq = AI4SAPIKeyCreateRequest(
        name: "mgmt",
        scope: ["management"],
        allowedAllModels: false,
        allowedModelNames: ["m1"],
        expiresIn: 0
    )
    let mgmtDict = try JSONSerialization.jsonObject(with: JSONEncoder().encode(mgmtReq)) as! [String: Any]
    expectEqual(mgmtDict["allowed_model_names"] as? [String], [], "non-inference clears allowed_model_names")
    expect(mgmtDict["rate_limit"] is NSNull, "empty rate_limit encoded as JSON null")
    expectEqual(mgmtDict["expires_in"] as? Int, 0, "never expires_in encoded as 0")

    // Update MUST omit expires_in
    let updateReq = AI4SAPIKeyUpdateRequest(name: "my-key", scope: ["inference"], allowedAllModels: true)
    let updateDict = try JSONSerialization.jsonObject(with: JSONEncoder().encode(updateReq)) as! [String: Any]
    expect(updateDict["expires_in"] == nil, "PUT update must omit expires_in")
}

private func testDecodingBillingUsageModelsAndQuotas() throws {
    let billingJSON = """
    {
      "unlimited": false,
      "balance": 128.5,
      "daily_token_limit": 500000,
      "daily_token_used": 125000,
      "monthly_token_limit": "5000000",
      "monthly_token_used": 1250000,
      "daily_request_limit": 1000,
      "daily_request_used": 42
    }
    """.data(using: .utf8)!
    let billing = try JSONDecoder().decode(AI4SBillingQuota.self, from: billingJSON)
    expectEqual(billing.dailyTokenLimit, 500000, "daily_token_limit")
    expectEqual(billing.monthlyTokenLimit, 5000000, "lossy string monthly_token_limit")

    let dailyJSON = """
    {
      "summary": {"total_tokens": 9000, "input_tokens": 6000, "output_tokens": 3000, "api_requests": 12},
      "items": [
        {"date": {"value": "2026-12-24", "label": "12-24"}, "total_tokens": 4000, "input_tokens": 2500, "output_tokens": 1500, "api_requests": 5}
      ]
    }
    """.data(using: .utf8)!
    let daily = try JSONDecoder().decode(AI4SDailyBreakdownResponse.self, from: dailyJSON)
    expectEqual(daily.summary.totalTokens, 9000, "usage summary total")
    expectEqual(daily.items.first?.date, "2026-12-24", "nested date bucket")

    let routeJSON = """
    {
      "items": [
        {"route": {"label": "deepseek-v3", "identity": {"value": {"route_name": "ds-v3"}}}, "total_tokens": 8000, "api_requests": 9}
      ]
    }
    """.data(using: .utf8)!
    let routes = try JSONDecoder().decode(AI4SRouteBreakdownResponse.self, from: routeJSON)
    expectEqual(routes.items.first?.routeName, "deepseek-v3", "route label extraction")

    let modelsJSON = """
    {
      "items": [
        {"name": "m-nested", "effective_name": "qwen-max", "is_external": true, "meta": {"description": "from meta", "categories": ["llm"]}},
        {"name": "m-flat", "source_kind": "local", "description": "flat desc", "categories": ["embedding"], "ready_targets": 1}
      ]
    }
    """.data(using: .utf8)!
    let models = try JSONDecoder().decode(AI4SItemsEnvelope<AI4SModelItem>.self, from: modelsJSON).items
    expectEqual(models[0].modelId, "qwen-max", "effective_name preferred")
    expectEqual(models[0].description, "from meta", "meta.description fallback")
    expectEqual(models[0].isExternal, true, "is_external flag")
    expectEqual(models[1].description, "flat desc", "flat description")
    expectEqual(models[1].displayCategories, ["embedding"], "flat categories")

    let quotaReqJSON = """
    {
      "items": [
        {"id": 9, "quota_type": "daily_token_limit", "amount": 1000000, "status": "approved", "review_note": "ok", "decided_by_full_name": "管理员"}
      ]
    }
    """.data(using: .utf8)!
    let qReqs = try JSONDecoder().decode(AI4SItemsEnvelope<AI4SQuotaRequestItem>.self, from: quotaReqJSON).items
    expectEqual(qReqs.first?.reviewComment, "ok", "review_note coalesced")
    expectEqual(qReqs.first?.decidedByName, "管理员", "decided_by_full_name coalesced")

    let balanceReq = AI4SQuotaRequestPayload(
        quotaType: .modelToken,
        amount: 50000,
        reason: "实验需求",
        effectiveMode: "temporary",
        durationDays: 7,
        adjustmentMode: "set"
    )
    let balanceDict = try JSONSerialization.jsonObject(with: JSONEncoder().encode(balanceReq)) as! [String: Any]
    expectEqual(balanceDict["effective_mode"] as? String, "permanent", "model_token forced permanent")
    expectEqual(balanceDict["adjustment_mode"] as? String, "increase", "model_token forced increase")
    expect(balanceDict["duration_days"] == nil, "model_token omits duration_days")

    let limitReq = AI4SQuotaRequestPayload(
        quotaType: .dailyTokenLimit,
        amount: 2000000,
        reason: "论文冲刺",
        effectiveMode: "temporary",
        durationDays: 14,
        adjustmentMode: "set"
    )
    let limitDict = try JSONSerialization.jsonObject(with: JSONEncoder().encode(limitReq)) as! [String: Any]
    expectEqual(limitDict["effective_mode"] as? String, "temporary", "daily_token_limit keeps temporary")
    expectEqual(limitDict["duration_days"] as? Int, 14, "daily_token_limit keeps duration_days")
    expectEqual(limitDict["adjustment_mode"] as? String, "set", "daily_token_limit keeps set")
}

private func testSSELineParser() {
    let parser = AI4SSSELineParser()
    let part1 = "data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"思考"
    let part2 = "中\"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"你好\"}}]}\n"
    let part3 = "data: {\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":5,\"total_tokens\":15}}\ndata: [DONE]\n"

    let e1 = parser.feed(part1.data(using: .utf8)!)
    expectEqual(e1.count, 0, "incomplete chunk buffered")
    let e2 = parser.feed(part2.data(using: .utf8)!)
    expectEqual(e2.count, 2, "two complete sse events")
    expectEqual(e2[0].reasoningDelta, "思考中", "utf-8 split reasoning_content")
    expectEqual(e2[1].contentDelta, "你好", "content delta")
    let e3 = parser.feed(part3.data(using: .utf8)!)
    expectEqual(e3[0].usage?.totalTokens, 15, "usage parsed")
    expectEqual(e3[1].isDone, true, "[DONE] parsed")
}

private func testAgentIntegrationGenerator() {
    let ep = AI4SEndpoints(inference: "http://172.31.243.207")
    let claude = AI4SAgentIntegrationGenerator.generate(
        target: .claudeCode,
        endpoints: ep,
        apiKey: "sk-test-123",
        modelId: "claude-sonnet"
    )
    expect(claude.snippet.contains("ANTHROPIC_BASE_URL=\"http://172.31.243.207\""), "Claude Code strips /v1")
    expect(!claude.snippet.contains("ANTHROPIC_BASE_URL=\"http://172.31.243.207/v1\""), "Claude Code must not keep /v1")

    let codex = AI4SAgentIntegrationGenerator.generate(
        target: .codexCLI,
        endpoints: ep,
        apiKey: "sk-test-123",
        modelId: "gpt-4.1"
    )
    expect(codex.snippet.contains("OPENAI_BASE_URL=\"http://172.31.243.207/v1\""), "Codex keeps /v1")
    expect(codex.snippet.contains("wire_api = \"responses\""), "Codex config.toml present")

    let cherry = AI4SAgentIntegrationGenerator.generate(
        target: .cherryStudio,
        endpoints: ep,
        apiKey: "sk-test-123",
        modelId: "qwen"
    )
    expect(cherry.deepLinkURL?.absoluteString.hasPrefix("cherrystudio://providers/api-keys?v=1&data=") == true, "Cherry Studio deep link prefix")
}

private func testCompactTokensAndMenubarQuotaDisplay() {
    expectEqual(AI4SNumberFormatter.formatCompactTokens(0), "0", "compact 0")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(950), "950", "compact 950")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(2_500), "2.5K", "compact 2.5K")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(850_000), "850K", "compact 850K")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(4_800_000), "4.8M", "compact 4.8M")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(46_300_000), "46.3M", "compact 46.3M")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(100_000_000), "100M", "compact 100M")
    expectEqual(AI4SNumberFormatter.formatCompactTokens(1_250_000_000), "1.2B", "compact 1.2B")

    // nil snapshot -> unavailable
    let empty = AI4SMenubarQuotaDisplay(snapshot: nil)
    expectEqual(empty.severity, .unavailable, "nil snapshot unavailable")
    expectEqual(empty.menubarTitle(style: 0), " --", "unavailable style 0")
    expectEqual(empty.menubarTitle(style: 3), "", "unavailable style 3")

    // 0 / 100M -> normal
    let fresh = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(dailyTokenLimit: 100_000_000, dailyTokenUsed: 0)
    ))
    expectEqual(fresh.severity, .normal, "0/100M normal")
    expectEqual(fresh.menubarTitle(style: 0), " 100M", "0/100M style 0")
    expectEqual(fresh.menubarTitle(style: 1), " 0/100M", "0/100M style 1")
    expectEqual(fresh.menubarTitle(style: 2), " 100%", "0/100M style 2")
    expectEqual(fresh.menubarTitle(style: 3), "", "0/100M style 3")

    // 53.74M / 100M -> normal
    let mid = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(dailyTokenLimit: 100_000_000, dailyTokenUsed: 53_740_000)
    ))
    expectEqual(mid.severity, .normal, "53.74M/100M normal")
    expectEqual(mid.menubarTitle(style: 0), " 46.3M", "53.74M/100M remaining")
    expectEqual(mid.menubarTitle(style: 1), " 53.7M/100M", "53.74M/100M used/limit")
    expectEqual(mid.menubarTitle(style: 2), " 46%", "53.74M/100M percent")

    // 85M / 100M -> warning (15% remaining)
    let warn = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(dailyTokenLimit: 100_000_000, dailyTokenUsed: 85_000_000)
    ))
    expectEqual(warn.severity, .warning, "85M/100M warning")
    expectEqual(warn.menubarTitle(style: 0), " 15M", "85M/100M remaining")

    // 96M / 100M -> critical (4% remaining)
    let crit = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(dailyTokenLimit: 100_000_000, dailyTokenUsed: 96_000_000)
    ))
    expectEqual(crit.severity, .critical, "96M/100M critical")
    expectEqual(crit.menubarTitle(style: 0), " 4M", "96M/100M remaining")

    // 100M / 100M -> exhausted
    let exhausted = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(dailyTokenLimit: 100_000_000, dailyTokenUsed: 100_000_000)
    ))
    expectEqual(exhausted.severity, .critical, "100M/100M critical")
    expectEqual(exhausted.menubarTitle(style: 0), " 0", "100M/100M exhausted")
    expectEqual(exhausted.menubarTitle(style: 3), "", "100M/100M style 3 empty")

    // unlimited
    let unlim = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(unlimited: true, dailyTokenUsed: 5_000_000)
    ))
    expectEqual(unlim.severity, .unlimited, "unlimited severity")
    expectEqual(unlim.menubarTitle(style: 0), " ∞", "unlimited text")

    // monthly fallback
    let monthly = AI4SMenubarQuotaDisplay(snapshot: AI4SDashboardSnapshot(
        billing: AI4SBillingQuota(monthlyTokenLimit: 500_000_000, monthlyTokenUsed: 100_000_000)
    ))
    expectEqual(monthly.isMonthlyFallback, true, "monthly fallback flag")
    expectEqual(monthly.menubarTitle(style: 0), " 400M", "monthly fallback title")

    // inline summary helper
    expectEqual(empty.inlineSummaryText(), nil, "unavailable inline nil")
    expectEqual(unlim.inlineSummaryText(), "AI ∞", "unlimited inline")
    expectEqual(fresh.inlineSummaryText(), "AI 100M", "0/100M inline")
    expectEqual(mid.inlineSummaryText(style: 1), "AI 53.7M/100M", "inline used/limit")
    expectEqual(mid.inlineSummaryText(style: 2), "AI 46%", "inline percent")
    expectEqual(exhausted.inlineSummaryText(style: 2), "AI 0%", "exhausted percent")
    expectEqual(mid.inlineSummaryText(), "AI 46.3M", "53.74M/100M inline")
    expectEqual(exhausted.inlineSummaryText(), "AI 0", "exhausted inline")
    expectEqual(monthly.inlineSummaryText(), "AI 400M", "monthly inline")
}

@main
struct AI4SModelsTests {
    static func main() throws {
        try testDecodingAPIKeysAndMetrics()
        try testEncodingCreateAndUpdatePayloads()
        try testDecodingBillingUsageModelsAndQuotas()
        testSSELineParser()
        testAgentIntegrationGenerator()
        testCompactTokensAndMenubarQuotaDisplay()
        // Verify inferenceOrigin strips trailing /v1 and shortDateLabel handles ISO timestamps
        let epWithV1 = AI4SEndpoints(inference: "http://172.31.243.207:8000/v1/")
        expectEqual(epWithV1.inferenceOrigin, "http://172.31.243.207:8000", "inferenceOrigin strips /v1/")
        expectEqual(epWithV1.openAIBaseURL, "http://172.31.243.207:8000/v1", "openAIBaseURL appends /v1 once")
        let proxy = AI4SEndpoints(inference: "http://127.0.0.1:18761/ai4s/fixture")
        for target in AI4SAgentIntegrationTarget.allCases {
            let output = AI4SAgentIntegrationGenerator.generate(target: target, endpoints: proxy, apiKey: "test", modelId: "demo")
            expect(output.snippet.contains(proxy.inferenceOrigin), "local proxy endpoint for \(target)")
            if let link = output.deepLinkURL {
                let items = URLComponents(url: link, resolvingAgainstBaseURL: false)?.queryItems ?? []
                if target == .cherryStudio {
                    var payload = items.first { $0.name == "data" }?.value ?? ""
                    payload = payload.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
                    while payload.count % 4 != 0 { payload += "=" }
                    let json = try? JSONSerialization.jsonObject(with: Data(base64Encoded: payload) ?? Data()) as? [String: String]
                    expectEqual(json?["baseUrl"], Optional(proxy.inferenceOrigin), "Cherry Studio local proxy import")
                } else {
                    expectEqual(items.first { $0.name == "baseUrl" }?.value, Optional(proxy.openAIBaseURL), "local proxy import for \(target)")
                }
            }
            expect(!output.snippet.contains("webvpn.hfut.edu.cn") && !output.snippet.contains("/v1/v1") && !output.snippet.contains("172.31.243.207"), "no duplicated version or direct address")
        }
        let isoPoint = AI4SDailyUsagePoint(date: "2026-04-01T00:00:00Z", label: "", totalTokens: 10, apiRequests: 1)
        expectEqual(isoPoint.shortDateLabel, "04-01", "shortDateLabel handles ISO timestamps")

        // Verify AI4SSSELineParser surfaces in-stream JSON error events
        let errParserObj = AI4SSSELineParser()
        let errObjEvents = errParserObj.feed("data: {\"error\":{\"message\":\"rate limit exceeded\",\"code\":\"rate_limit\"}}\n".data(using: .utf8)!)
        expectEqual(errObjEvents.count, 1, "SSE object error count")
        expectEqual(errObjEvents.first?.errorMessage, "rate limit exceeded", "SSE object error message")
        expectEqual(errObjEvents.first?.isDone, true, "SSE object error marks done")

        let errParserStr = AI4SSSELineParser()
        let errStrEvents = errParserStr.feed("data: {\"error\":\"upstream timeout\"}\n".data(using: .utf8)!)
        expectEqual(errStrEvents.count, 1, "SSE string error count")
        expectEqual(errStrEvents.first?.errorMessage, "upstream timeout", "SSE string error message")
        expectEqual(errStrEvents.first?.isDone, true, "SSE string error marks done")

        if failures > 0 {
            fputs("Total failures: \(failures)\n", stderr)
            exit(1)
        }
        print("✅ All AI4SModelsTests passed!")
    }
}
