import Foundation

private func assertTrue(_ condition: Bool, _ message: String) {
    if !condition {
        fputs("❌ Assertion failed: \(message)\n", stderr)
        exit(1)
    }
}

private func assertEqual<T: Equatable>(_ actual: T, _ expected: T, _ message: String) {
    if actual != expected {
        fputs("❌ Assertion failed: \(message)\n   actual:   \(actual)\n   expected: \(expected)\n", stderr)
        exit(1)
    }
}

@main
struct CountDownTodoSyncTests {
    static func main() {
        // 1. URL 规范化
        assertEqual(
            CountDownTodoBillMapper.normalizeBaseURL("  https://api-cdt.junpgle.dev///  "),
            "https://api-cdt.junpgle.dev",
            "Should trim whitespace and trailing slashes"
        )
        assertEqual(
            CountDownTodoBillMapper.normalizeBaseURL("api-cdt.junpgle.dev/"),
            "https://api-cdt.junpgle.dev",
            "Should prepend https:// when scheme is omitted"
        )
        assertEqual(
            CountDownTodoBillMapper.normalizeBaseURL("http://101.200.13.100:8082/"),
            "http://101.200.13.100:8082",
            "Should preserve explicit http://"
        )
        assertEqual(
            CountDownTodoBillMapper.normalizeBaseURL("   "),
            CountDownTodoBillMapper.defaultServerURL,
            "Empty URL should fallback to default"
        )

        // 2. 分类 UUID 映射（按三餐时段、退款、充值）
        let breakfast = CampusCardTransaction(
            id: "B-1",
            merchantName: "一食堂早餐-持卡人消费",
            amountRMB: 5.5,
            balanceAfterRMB: 100.0,
            turnoverType: "消费",
            dateTimeString: "2026-11-10 08:15:00"
        )
        let lunch = CampusCardTransaction(
            id: "L-1",
            merchantName: "黄山大厦餐厅-持卡人消费",
            amountRMB: 12.5,
            balanceAfterRMB: 87.5,
            turnoverType: "消费",
            dateTimeString: "2026-11-10 12:15:00"
        )
        let dinner = CampusCardTransaction(
            id: "D-1",
            merchantName: "二食堂晚餐-持卡人消费",
            amountRMB: 14.0,
            balanceAfterRMB: 73.5,
            turnoverType: "消费",
            dateTimeString: "2026-11-10 18:30:00"
        )
        let snack = CampusCardTransaction(
            id: "S-1",
            merchantName: "夜宵窗口-持卡人消费",
            amountRMB: 6.0,
            balanceAfterRMB: 67.5,
            turnoverType: "消费",
            dateTimeString: "2026-11-10 21:45:00"
        )
        let recharge = CampusCardTransaction(
            id: "R-1",
            merchantName: "支付宝圈存充值",
            amountRMB: 100.0,
            balanceAfterRMB: 167.5,
            turnoverType: "充值",
            dateTimeString: "2026-11-11 09:00:00"
        )
        let refund = CampusCardTransaction(
            id: "F-1",
            merchantName: "食堂窗口退费",
            amountRMB: 5.0,
            balanceAfterRMB: 172.5,
            turnoverType: "退款",
            dateTimeString: "2026-11-12 13:00:00"
        )

        assertEqual(CountDownTodoBillMapper.categoryUuid(for: breakfast), "finance-system-category-food-breakfast", "Breakfast mapping")
        assertEqual(CountDownTodoBillMapper.categoryUuid(for: lunch), "finance-system-category-food-lunch", "Lunch mapping")
        assertEqual(CountDownTodoBillMapper.categoryUuid(for: dinner), "finance-system-category-food-dinner", "Dinner mapping")
        assertEqual(CountDownTodoBillMapper.categoryUuid(for: snack), "finance-system-category-food-snacks", "Snack mapping")
        assertEqual(CountDownTodoBillMapper.categoryUuid(for: recharge), "finance-system-category-other-income", "Recharge mapping")
        assertEqual(CountDownTodoBillMapper.categoryUuid(for: refund), "finance-system-category-refund", "Refund mapping")

        // 3. 北京时间转换（2026-11-10 12:15:00 +08:00 == 2026-11-10 04:15:00 UTC）
        let expectedUtc = ISO8601DateFormatter().date(from: "2026-11-10T04:15:00Z")!
        let expectedMs = Int64((expectedUtc.timeIntervalSince1970 * 1000.0).rounded())
        assertEqual(
            CountDownTodoBillMapper.occurredAtMillis(for: "2026-11-10 12:15:00"),
            expectedMs,
            "Should interpret campus card timestamps in Asia/Shanghai (UTC+8)"
        )
        assertEqual(
            CountDownTodoBillMapper.occurredAtMillis(for: ""),
            nil,
            "Empty timestamp should return nil"
        )

        // 4. 备注格式包含余额、商户和订单号
        assertEqual(
            CountDownTodoBillMapper.buildNote(for: lunch),
            "余额 ¥87.50 | 黄山大厦餐厅-持卡人消费 [单号:L-1]",
            "Note should contain balance, raw merchant, and orderId"
        )

        // 5. prepareBatch: 圈存记为不计收支时跳过并计数；余额快照为分
        let cardData = CampusCardData(
            cardAccount: "57919",
            holderName: "张三",
            balanceRMB: 172.55,
            transactions: [breakfast, lunch, dinner, snack, recharge, refund],
            lastUpdated: expectedUtc
        )

        let neutralBatch = CountDownTodoBillMapper.prepareBatch(
            transactions: cardData.transactions,
            cardData: cardData,
            filter: CampusCardBillFilter(),
            treatRechargeAsNeutral: true,
            syncBalanceSnapshot: true
        )
        assertEqual(neutralBatch.items.count, 5, "Should skip recharge when treatRechargeAsNeutral=true")
        assertEqual(neutralBatch.skippedNeutralCount, 1, "Should count 1 skipped neutral recharge")
        assertEqual(neutralBatch.items.first?.external_id, "F-1", "Sorted descending by timestamp")
        assertEqual(neutralBatch.items.first?.type, "refund", "Refund type should be refund")
        assertEqual(neutralBatch.items.first?.amount_minor, 500, "Refund amount_minor should be 500 fen")
        assertEqual(neutralBatch.balanceSnapshot?.amount_minor, 17255, "Balance snapshot should be in fen")
        assertEqual(neutralBatch.balanceSnapshot?.month_key, "2026-11", "Balance month_key should be yyyy-MM in Beijing time")
        assertEqual(neutralBatch.balanceSnapshot?.snapshot_at, expectedMs, "Balance snapshot_at should match lastUpdated ms")

        // 6. prepareBatch: 圈存记为收入时包含
        let incomeBatch = CountDownTodoBillMapper.prepareBatch(
            transactions: cardData.transactions,
            cardData: cardData,
            filter: CampusCardBillFilter(),
            treatRechargeAsNeutral: false,
            syncBalanceSnapshot: false
        )
        assertEqual(incomeBatch.items.count, 6, "Should include recharge as income when treatRechargeAsNeutral=false")
        assertEqual(incomeBatch.skippedNeutralCount, 0, "Should skip 0 neutral records")
        assertTrue(incomeBatch.balanceSnapshot == nil, "Should omit balance snapshot when disabled")
        let rechargeItem = incomeBatch.items.first { $0.external_id == "R-1" }
        assertEqual(rechargeItem?.type, "income", "Recharge should map to income")
        assertEqual(rechargeItem?.amount_minor, 10000, "Recharge amount_minor should be 10000 fen")

        // 7. 边界用例：16 位时间戳（yyyy-MM-dd HH:mm）、裸协议 URL、充值退款优先级、空订单号、非法日期
        let shortMorning = CampusCardTransaction(
            id: "SM-1",
            merchantName: "一食堂早餐-持卡人消费",
            amountRMB: 4.5,
            balanceAfterRMB: 50.0,
            turnoverType: "消费",
            dateTimeString: "2026-11-10 08:15"
        )
        assertEqual(shortMorning.hourOfDay, 8, "16-char timestamp should parse hour 08, not 20 from year")
        assertEqual(
            CountDownTodoBillMapper.categoryUuid(for: shortMorning),
            "finance-system-category-food-breakfast",
            "16-char morning timestamp should classify as breakfast"
        )

        assertEqual(CountDownTodoBillMapper.normalizeBaseURL("https://"), CountDownTodoBillMapper.defaultServerURL, "Bare https:// should fallback to default")
        assertEqual(CountDownTodoBillMapper.normalizeBaseURL("http://"), CountDownTodoBillMapper.defaultServerURL, "Bare http:// should fallback to default")
        assertEqual(CountDownTodoBillMapper.normalizeBaseURL("https:///"), CountDownTodoBillMapper.defaultServerURL, "Bare https:/// should fallback to default")

        let rechargeRefund = CampusCardTransaction(
            id: "RR-1",
            merchantName: "充值退款",
            amountRMB: 20.0,
            balanceAfterRMB: 70.0,
            turnoverType: "退款",
            dateTimeString: "2026-11-12 10:00:00"
        )
        let emptyIdTx = CampusCardTransaction(
            id: "   ",
            merchantName: "二食堂午餐",
            amountRMB: 11.0,
            balanceAfterRMB: 59.0,
            turnoverType: "消费",
            dateTimeString: "2026-11-12 12:00:00"
        )
        let badDateTx = CampusCardTransaction(
            id: "BAD-1",
            merchantName: "异常日期流水",
            amountRMB: 9.0,
            balanceAfterRMB: 50.0,
            turnoverType: "消费",
            dateTimeString: "2026/11/12 12:00:00"
        )
        let edgeBatch = CountDownTodoBillMapper.prepareBatch(
            transactions: [rechargeRefund, emptyIdTx, badDateTx],
            cardData: nil,
            filter: CampusCardBillFilter(),
            treatRechargeAsNeutral: true,
            syncBalanceSnapshot: false
        )
        assertEqual(edgeBatch.skippedNeutralCount, 0, "Recharge refund must not be skipped as neutral recharge")
        assertEqual(edgeBatch.items.count, 2, "Valid refund + empty-id expense should be kept; bad date skipped")
        assertEqual(edgeBatch.skippedZeroAmountCount, 1, "Malformed date should be counted as skipped")
        assertTrue(edgeBatch.items.contains { $0.external_id == "RR-1" && $0.type == "refund" }, "Recharge refund should export as refund")
        let fallbackItem = edgeBatch.items.first { $0.merchant == "二食堂午餐" }
        assertTrue(fallbackItem != nil && !fallbackItem!.external_id.isEmpty, "Empty tx.id should synthesize deterministic external_id")

        print("✅ All CountDownTodoSync tests passed!")
    }
}
