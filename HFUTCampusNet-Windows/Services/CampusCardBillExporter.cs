using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace HFUTCampusNet;

/// <summary>账单收支方向筛选，与 macOS CampusCardBillDirectionFilter 等价。</summary>
public enum CampusCardBillDirection
{
    All = 0,
    ExpenseOnly = 1,
    IncomeAndRefund = 2,
    RechargeOnly = 3
}

public static class CampusCardBillDirectionExtensions
{
    public static string DisplayName(this CampusCardBillDirection direction) => direction switch
    {
        CampusCardBillDirection.All => "全部",
        CampusCardBillDirection.ExpenseOnly => "支出",
        CampusCardBillDirection.IncomeAndRefund => "收入与退款",
        CampusCardBillDirection.RechargeOnly => "圈存充值",
        _ => "全部"
    };
}

/// <summary>账单导出格式，与 macOS CampusCardBillExportFormat 等价。</summary>
public enum CampusCardBillFormat
{
    WeChatCsv = 0,
    StandardCsv = 1,
    Json = 2
}

public static class CampusCardBillFormatExtensions
{
    public static string DisplayName(this CampusCardBillFormat format) => format switch
    {
        CampusCardBillFormat.WeChatCsv => "微信账单兼容格式 (.csv)",
        CampusCardBillFormat.StandardCsv => "通用详细账单 (.csv)",
        CampusCardBillFormat.Json => "JSON 数据 (.json)",
        _ => "微信账单兼容格式 (.csv)"
    };

    public static string FileExtension(this CampusCardBillFormat format) =>
        format == CampusCardBillFormat.Json ? "json" : "csv";

    public static string FilenameTag(this CampusCardBillFormat format) => format switch
    {
        CampusCardBillFormat.WeChatCsv => "微信兼容",
        CampusCardBillFormat.StandardCsv => "详细明细",
        CampusCardBillFormat.Json => "JSON",
        _ => "账单"
    };
}

/// <summary>账单筛选条件，与 macOS CampusCardBillFilter 等价。</summary>
public sealed class CampusCardBillFilter
{
    public string? StartDateString { get; set; }
    public string? EndDateString { get; set; }
    public string MerchantKeyword { get; set; } = string.Empty;
    public string? SceneTag { get; set; }
    public CampusCardBillDirection Direction { get; set; } = CampusCardBillDirection.All;

    public bool Matches(CampusCardTransaction tx)
    {
        var txDate = tx.DateOnlyString;
        if (!string.IsNullOrEmpty(StartDateString) && string.CompareOrdinal(txDate, StartDateString) < 0)
            return false;
        if (!string.IsNullOrEmpty(EndDateString) && string.CompareOrdinal(txDate, EndDateString) > 0)
            return false;

        if (!string.IsNullOrEmpty(SceneTag) && SceneTag != "全部分类")
        {
            if (tx.SceneCategoryTag != SceneTag) return false;
        }

        switch (Direction)
        {
            case CampusCardBillDirection.ExpenseOnly:
                if (!tx.IsExpense) return false;
                break;
            case CampusCardBillDirection.IncomeAndRefund:
                if (!tx.IsRefund && !tx.IsRecharge) return false;
                break;
            case CampusCardBillDirection.RechargeOnly:
                if (!tx.IsRecharge) return false;
                break;
        }

        var keyword = (MerchantKeyword ?? string.Empty).Trim();
        if (keyword.Length > 0)
        {
            var candidates = new[]
            {
                tx.CleanMerchantName,
                tx.MerchantName,
                tx.TxType,
                tx.SceneCategoryTag,
                tx.Id
            };
            if (!candidates.Any(c => c.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
                return false;
        }

        return true;
    }

    /// <summary>按时间倒序应用筛选，与 macOS apply(to:) 等价。</summary>
    public List<CampusCardTransaction> Apply(IEnumerable<CampusCardTransaction> transactions) =>
        transactions
            .Where(Matches)
            .OrderByDescending(tx => tx.DateTimeString, StringComparer.Ordinal)
            .ToList();
}

/// <summary>账单汇总统计，与 macOS CampusCardBillSummary 等价。</summary>
public sealed class CampusCardBillSummary
{
    public int Count { get; set; }
    public int ExpenseCount { get; set; }
    public double ExpenseRMB { get; set; }
    public int IncomeCount { get; set; }
    public double IncomeRMB { get; set; }
    public int NeutralCount { get; set; }
    public double NeutralRMB { get; set; }
}

/// <summary>账单导出选项，与 macOS CampusCardBillExportOptions 等价。</summary>
public sealed class CampusCardBillExportOptions
{
    public CampusCardBillFormat Format { get; set; } = CampusCardBillFormat.WeChatCsv;
    /// <summary>圈存充值是否计为「不计收支」（微信账单口径）；false 时计为收入。</summary>
    public bool TreatRechargeAsNeutral { get; set; } = true;
    public DateTime ExportDate { get; set; } = CourseCalendarHelper.BeijingNow;
}

/// <summary>
/// 校园一卡通账单导出（微信账单兼容 CSV / 通用详细 CSV / JSON），与 macOS CampusCardBillExporter 等价。
/// </summary>
public static class CampusCardBillExporter
{
    private const string ExportTimestampFormat = "yyyy-MM-dd HH:mm:ss";
    private const string FilenameDateFormat = "yyyyMMdd";

    public static string DateString(DateTime date) =>
        CourseCalendarHelper.ToBeijingTime(date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static List<string> AvailableSceneTags(IEnumerable<CampusCardTransaction> transactions) =>
        transactions
            .Select(tx => tx.SceneCategoryTag)
            .Distinct()
            .OrderBy(tag => tag, StringComparer.Ordinal)
            .ToList();

    public static CampusCardBillSummary Summarize(
        IReadOnlyList<CampusCardTransaction> transactions,
        bool treatRechargeAsNeutral = true)
    {
        var summary = new CampusCardBillSummary { Count = transactions.Count };
        foreach (var tx in transactions)
        {
            var amount = double.IsFinite(tx.AmountRMB) ? Math.Abs(tx.AmountRMB) : 0.0;
            switch (WeChatDirection(tx, treatRechargeAsNeutral))
            {
                case "支出":
                    summary.ExpenseCount++;
                    summary.ExpenseRMB += amount;
                    break;
                case "收入":
                    summary.IncomeCount++;
                    summary.IncomeRMB += amount;
                    break;
                default:
                    summary.NeutralCount++;
                    summary.NeutralRMB += amount;
                    break;
            }
        }
        return summary;
    }

    public static string SuggestedFilename(
        CampusCardBillFormat format,
        CampusCardBillFilter filter,
        DateTime? date = null)
    {
        var stamp = CourseCalendarHelper.ToBeijingTime(date ?? CourseCalendarHelper.BeijingNow)
            .ToString(FilenameDateFormat, CultureInfo.InvariantCulture);
        var keyword = (filter.MerchantKeyword ?? string.Empty).Trim();
        keyword = new string(keyword.Where(c => !char.IsControl(c)).ToArray());
        foreach (var bad in new[] { "\\", "/", ":", "*", "?", "\"", "<", ">", "|" })
        {
            keyword = keyword.Replace(bad, "-");
        }
        if (keyword.Length == 0)
            return $"校园一卡通账单_{format.FilenameTag()}_{stamp}.{format.FileExtension()}";
        return $"校园一卡通账单_{format.FilenameTag()}_{keyword}_{stamp}.{format.FileExtension()}";
    }

    /// <summary>生成文件内容（CSV 带 UTF-8 BOM，Excel / 记账软件直开无乱码）。</summary>
    public static byte[] ExportData(
        IReadOnlyList<CampusCardTransaction> transactions,
        CampusCardData? cardData,
        CampusCardBillFilter? filter = null,
        CampusCardBillExportOptions? options = null)
    {
        var text = ExportString(transactions, cardData, filter, options);
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if ((options ?? new CampusCardBillExportOptions()).Format == CampusCardBillFormat.Json)
        {
            return encoding.GetBytes(text);
        }
        // CSV：BOM + 正文
        var body = encoding.GetBytes(text);
        var payload = new byte[body.Length + 3];
        payload[0] = 0xEF;
        payload[1] = 0xBB;
        payload[2] = 0xBF;
        body.CopyTo(payload, 3);
        return payload;
    }

    public static string ExportString(
        IReadOnlyList<CampusCardTransaction> transactions,
        CampusCardData? cardData,
        CampusCardBillFilter? filter = null,
        CampusCardBillExportOptions? options = null)
    {
        var effectiveFilter = filter ?? new CampusCardBillFilter();
        var effectiveOptions = options ?? new CampusCardBillExportOptions();
        var filtered = effectiveFilter.Apply(transactions);

        return effectiveOptions.Format switch
        {
            CampusCardBillFormat.WeChatCsv => BuildWeChatCsv(filtered, cardData, effectiveFilter, effectiveOptions),
            CampusCardBillFormat.StandardCsv => BuildStandardCsv(filtered, effectiveOptions.TreatRechargeAsNeutral),
            _ => BuildJson(filtered, cardData, effectiveOptions.ExportDate)
        };
    }

    private static string WeChatDirection(CampusCardTransaction tx, bool treatRechargeAsNeutral)
    {
        if (tx.IsRefund) return "收入";
        if (tx.IsRecharge) return treatRechargeAsNeutral ? "不计收支" : "收入";
        return "支出";
    }

    private static string WeChatStatus(CampusCardTransaction tx)
    {
        if (tx.IsRefund) return "已退款";
        if (tx.IsRecharge) return "已存入";
        return "支付成功";
    }

    private static string BuildWeChatCsv(
        IReadOnlyList<CampusCardTransaction> transactions,
        CampusCardData? cardData,
        CampusCardBillFilter filter,
        CampusCardBillExportOptions options)
    {
        var summary = Summarize(transactions, options.TreatRechargeAsNeutral);

        string holderPart;
        if (cardData != null)
        {
            var name = string.IsNullOrEmpty(cardData.HolderName) ? "校园卡用户" : cardData.HolderName;
            holderPart = string.IsNullOrEmpty(cardData.CardAccount)
                ? $"一卡通 · {name}"
                : $"一卡通 · {name}({cardData.CardAccount})";
        }
        else
        {
            holderPart = "校园一卡通";
        }

        var today = DateString(options.ExportDate);
        var minDate = transactions.Count > 0 ? transactions.Min(tx => tx.DateOnlyString) : today;
        var maxDate = transactions.Count > 0 ? transactions.Max(tx => tx.DateOnlyString) : today;
        var startStr = string.IsNullOrEmpty(filter.StartDateString) ? minDate : filter.StartDateString!;
        var endStr = string.IsNullOrEmpty(filter.EndDateString) ? maxDate : filter.EndDateString!;
        var exportTimeStr = CourseCalendarHelper.ToBeijingTime(options.ExportDate)
            .ToString(ExportTimestampFormat, CultureInfo.InvariantCulture);

        var lines = new List<string>
        {
            "微信支付账单明细,,,,,,,,",
            $"{CsvEscape($"微信昵称：[{holderPart}]")},,,,,,,,",
            $"起始时间：[{startStr} 00:00:00] 终止时间：[{endStr} 23:59:59],,,,,,,,",
            $"导出类型：[{filter.Direction.DisplayName()}],,,,,,,,",
            $"导出时间：[{exportTimeStr}],,,,,,,,",
            $"共{summary.Count}笔记录,,,,,,,,",
            string.Format(CultureInfo.InvariantCulture, "支出：{0}笔 {1:F2}元,,,,,,,,", summary.ExpenseCount, summary.ExpenseRMB),
            string.Format(CultureInfo.InvariantCulture, "收入：{0}笔 {1:F2}元,,,,,,,,", summary.IncomeCount, summary.IncomeRMB),
            string.Format(CultureInfo.InvariantCulture, "中性交易：{0}笔 {1:F2}元,,,,,,,,", summary.NeutralCount, summary.NeutralRMB),
            "注：由 HFUT校园网助手 导出（兼容微信账单格式）,,,,,,,,",
            "----------------------微信支付账单明细列表--------------------,,,,,,,,",
            "交易时间,交易类型,交易对方,商品,收/支,金额(元),支付方式,当前状态,交易单号,商户单号,备注"
        };

        var paymentMethod = string.IsNullOrEmpty(cardData?.CardAccount)
            ? "校园一卡通"
            : $"校园一卡通({cardData!.CardAccount})";

        foreach (var tx in transactions)
        {
            var typeText = string.IsNullOrWhiteSpace(tx.TxType) ? "商户消费" : tx.TxType;
            var counterparty = tx.CleanMerchantName;
            var product = tx.SceneCategoryTag;
            var direction = WeChatDirection(tx, options.TreatRechargeAsNeutral);
            var safeAmount = double.IsFinite(tx.AmountRMB) ? Math.Abs(tx.AmountRMB) : 0.0;
            var amountText = string.Format(CultureInfo.InvariantCulture, "¥{0:F2}", safeAmount);
            var status = WeChatStatus(tx);
            var note = tx.BalanceAfterRMB.HasValue && double.IsFinite(tx.BalanceAfterRMB.Value)
                ? string.Format(CultureInfo.InvariantCulture, "余额 ¥{0:F2} | {1}", tx.BalanceAfterRMB.Value, tx.MerchantName)
                : (string.IsNullOrEmpty(tx.MerchantName) ? "/" : tx.MerchantName);

            var row = new[]
            {
                tx.DateTimeString,
                typeText,
                counterparty,
                product,
                direction,
                amountText,
                paymentMethod,
                status,
                tx.Id,
                "/",
                note
            }.Select(CsvEscape);

            lines.Add(string.Join(",", row));
        }

        return string.Join("\r\n", lines);
    }

    private static string BuildStandardCsv(
        IReadOnlyList<CampusCardTransaction> transactions,
        bool treatRechargeAsNeutral)
    {
        var lines = new List<string>
        {
            "交易时间,订单号,交易类型,消费场景,商户名称,原始摘要,收支方向,金额(元),交易后余额(元)"
        };

        foreach (var tx in transactions)
        {
            var direction = WeChatDirection(tx, treatRechargeAsNeutral);
            var safeAmount = double.IsFinite(tx.AmountRMB) ? Math.Abs(tx.AmountRMB) : 0.0;
            var amountText = safeAmount.ToString("F2", CultureInfo.InvariantCulture);
            var balanceText = tx.BalanceAfterRMB.HasValue && double.IsFinite(tx.BalanceAfterRMB.Value)
                ? tx.BalanceAfterRMB.Value.ToString("F2", CultureInfo.InvariantCulture)
                : "";

            var row = new[]
            {
                tx.DateTimeString,
                tx.Id,
                tx.TxType,
                tx.SceneCategoryTag,
                tx.CleanMerchantName,
                tx.MerchantName,
                direction,
                amountText,
                balanceText
            }.Select(CsvEscape);

            lines.Add(string.Join(",", row));
        }

        return string.Join("\r\n", lines);
    }

    private static string BuildJson(
        IReadOnlyList<CampusCardTransaction> transactions,
        CampusCardData? cardData,
        DateTime exportDate)
    {
        // 与 macOS CampusCardTransaction Codable 字段保持一致（camelCase，仅核心字段）
        var txDtos = transactions.Select(tx => new Dictionary<string, object?>
        {
            ["id"] = tx.Id,
            ["merchantName"] = tx.MerchantName,
            ["amountRMB"] = double.IsFinite(tx.AmountRMB) ? tx.AmountRMB : 0.0,
            ["balanceAfterRMB"] = tx.BalanceAfterRMB.HasValue && double.IsFinite(tx.BalanceAfterRMB.Value)
                ? tx.BalanceAfterRMB.Value
                : null,
            ["turnoverType"] = tx.TurnoverType,
            ["dateTimeString"] = tx.DateTimeString
        }).ToList();

        var payload = new Dictionary<string, object?>
        {
            ["exportedAt"] = CourseCalendarHelper.ToBeijingTime(exportDate).ToString(ExportTimestampFormat, CultureInfo.InvariantCulture),
            ["cardAccount"] = cardData?.CardAccount ?? "",
            ["holderName"] = cardData?.HolderName ?? "",
            ["count"] = txDtos.Count,
            ["transactions"] = txDtos
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    private static string CsvEscape(string value)
    {
        value ??= string.Empty;
        var needsQuotes = value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r');
        if (!needsQuotes) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
