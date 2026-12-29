using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace HFUTCampusNet;

public sealed class CountDownTodoImportTransactionPayload
{
    [JsonPropertyName("external_id")]
    public string ExternalId { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "expense";

    [JsonPropertyName("amount_minor")]
    public int AmountMinor { get; set; }

    [JsonPropertyName("currency_code")]
    public string CurrencyCode { get; set; } = "CNY";

    [JsonPropertyName("category_uuid")]
    public string CategoryUuid { get; set; } = "finance-system-category-food";

    [JsonPropertyName("transaction_date")]
    public string TransactionDate { get; set; } = string.Empty;

    [JsonPropertyName("occurred_at")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OccurredAt { get; set; }

    [JsonPropertyName("timezone_offset_minutes")]
    public int TimezoneOffsetMinutes { get; set; } = 480;

    [JsonPropertyName("merchant")]
    public string Merchant { get; set; } = string.Empty;

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;
}

public sealed class CountDownTodoBalanceSnapshotPayload
{
    [JsonPropertyName("amount_minor")]
    public int AmountMinor { get; set; }

    [JsonPropertyName("month_key")]
    public string MonthKey { get; set; } = string.Empty;

    [JsonPropertyName("snapshot_at")]
    public long SnapshotAt { get; set; }

    [JsonPropertyName("currency_code")]
    public string CurrencyCode { get; set; } = "CNY";
}

public sealed class CountDownTodoImportRequestPayload
{
    [JsonPropertyName("external_source")]
    public string ExternalSource { get; set; } = "hfut_campus_card";

    [JsonPropertyName("device_id")]
    public string DeviceId { get; set; } = "hfut_campus_net_windows";

    [JsonPropertyName("account_name")]
    public string AccountName { get; set; } = "校园一卡通";

    [JsonPropertyName("transactions")]
    public List<CountDownTodoImportTransactionPayload> Transactions { get; set; } = new();

    [JsonPropertyName("balance_snapshot")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CountDownTodoBalanceSnapshotPayload? BalanceSnapshot { get; set; }
}

public sealed class CountDownTodoPreparedBatch
{
    public List<CountDownTodoImportTransactionPayload> Items { get; set; } = new();
    public int SkippedNeutralCount { get; set; }
    public int SkippedZeroAmountCount { get; set; }
    public CountDownTodoBalanceSnapshotPayload? BalanceSnapshot { get; set; }
}

public sealed class CountDownTodoSyncResult
{
    public int ImportedCount { get; set; }
    public int SkippedExistingCount { get; set; }
    public int SkippedDeletedCount { get; set; }
    public int SkippedDuplicateCount { get; set; }
    public int SkippedNeutralCount { get; set; }
    public int InvalidCount { get; set; }
    public string? PaymentMethodName { get; set; }
    public bool PaymentMethodCreated { get; set; }
    public bool BalanceUpdated { get; set; }

    public string SummaryText
    {
        get
        {
            var parts = new List<string> { $"新增 {ImportedCount} 笔" };
            if (SkippedExistingCount > 0)
            {
                parts.Add(SkippedDeletedCount > 0
                    ? $"已存在跳过 {SkippedExistingCount} 笔（含已删除 {SkippedDeletedCount} 笔）"
                    : $"已存在跳过 {SkippedExistingCount} 笔");
            }
            if (SkippedDuplicateCount > 0)
                parts.Add($"重复跳过 {SkippedDuplicateCount} 笔");
            if (SkippedNeutralCount > 0)
                parts.Add($"忽略圈存 {SkippedNeutralCount} 笔");
            if (InvalidCount > 0)
                parts.Add($"无效跳过 {InvalidCount} 笔");
            if (BalanceUpdated)
                parts.Add($"已更新「{PaymentMethodName ?? "校园一卡通"}」余额快照");
            return string.Join(" · ", parts);
        }
    }
}

public sealed class CountDownTodoConnectionStatus
{
    public string Username { get; set; } = string.Empty;
    public string AuthMode { get; set; } = string.Empty;
    public string? TokenName { get; set; }
    public string? MatchedAccountName { get; set; }
}

public static class CountDownTodoBillMapper
{
    public const string DefaultServerUrl = "https://api-cdt.junpgle.dev";
    public const string DefaultAccountName = "校园一卡通";
    private static readonly TimeSpan BeijingOffset = TimeSpan.FromHours(8);

    private static readonly string[] DateTimeFormats =
    {
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm"
    };

    public static string NormalizeBaseUrl(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim().TrimEnd('/');
        if (trimmed.Length == 0 ||
            trimmed.Equals("http:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("https:", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultServerUrl;
        }
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = $"https://{trimmed}";
        }
        return trimmed;
    }

    private static bool IsValidDateOnly(string value)
    {
        return value.Length == 10 &&
               DateTime.TryParseExact(
                   value,
                   "yyyy-MM-dd",
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.None,
                   out _);
    }

    public static string MapCategoryUuid(CampusCardTransaction tx)
    {
        if (tx.IsRefund) return "finance-system-category-refund";
        if (tx.IsRecharge) return "finance-system-category-other-income";

        return tx.SceneCategoryTag switch
        {
            "早餐 · 餐饮" => "finance-system-category-food-breakfast",
            "午餐 · 餐饮" => "finance-system-category-food-lunch",
            "晚餐 · 餐饮" => "finance-system-category-food-dinner",
            "加餐 · 餐饮" => "finance-system-category-food-snacks",
            _ => "finance-system-category-food"
        };
    }

    public static long? ParseBeijingTimestampMillis(string? dateTimeString)
    {
        var trimmed = (dateTimeString ?? string.Empty).Trim();
        if (trimmed.Length == 0) return null;

        if (DateTime.TryParseExact(
                trimmed,
                DateTimeFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var dt))
        {
            var unspecified = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
            return new DateTimeOffset(unspecified, BeijingOffset).ToUnixTimeMilliseconds();
        }
        return null;
    }

    private static long ToBeijingAwareUnixMillis(DateTime dt)
    {
        return dt.Kind switch
        {
            DateTimeKind.Utc => new DateTimeOffset(dt).ToUnixTimeMilliseconds(),
            DateTimeKind.Local => new DateTimeOffset(dt).ToUnixTimeMilliseconds(),
            // CourseCalendarHelper.BeijingNow returns Kind.Unspecified representing UTC+8 wall clock
            _ => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified), BeijingOffset)
                .ToUnixTimeMilliseconds()
        };
    }

    public static string BuildNote(CampusCardTransaction tx)
    {
        var baseMerchant = (tx.MerchantName ?? string.Empty).Trim();
        string prefix;
        if (tx.BalanceAfterRMB.HasValue)
        {
            prefix = baseMerchant.Length == 0
                ? string.Format(CultureInfo.InvariantCulture, "余额 ¥{0:F2}", tx.BalanceAfterRMB.Value)
                : string.Format(CultureInfo.InvariantCulture, "余额 ¥{0:F2} | {1}", tx.BalanceAfterRMB.Value, baseMerchant);
        }
        else
        {
            prefix = baseMerchant;
        }

        var orderId = (tx.Id ?? string.Empty).Trim();
        if (orderId.Length == 0) return prefix;
        if (prefix.Length == 0) return $"[单号:{orderId}]";
        return $"{prefix} [单号:{orderId}]";
    }

    public static CountDownTodoPreparedBatch PrepareBatch(
        IReadOnlyList<CampusCardTransaction> transactions,
        CampusCardData? cardData,
        CampusCardBillFilter? filter = null,
        bool treatRechargeAsNeutral = true,
        bool syncBalanceSnapshot = true)
    {
        var effectiveFilter = filter ?? new CampusCardBillFilter();
        var filtered = effectiveFilter.Apply(transactions);

        var batch = new CountDownTodoPreparedBatch();
        foreach (var tx in filtered)
        {
            if (!tx.IsRefund && tx.IsRecharge && treatRechargeAsNeutral)
            {
                batch.SkippedNeutralCount++;
                continue;
            }

            var amountMinor = (int)Math.Round(Math.Abs(tx.AmountRMB) * 100.0, MidpointRounding.AwayFromZero);
            if (amountMinor <= 0)
            {
                batch.SkippedZeroAmountCount++;
                continue;
            }

            var type = tx.IsRefund ? "refund" : (tx.IsRecharge ? "income" : "expense");
            var dateOnly = tx.DateOnlyString;
            if (!IsValidDateOnly(dateOnly))
            {
                batch.SkippedZeroAmountCount++;
                continue;
            }

            var trimmedId = (tx.Id ?? string.Empty).Trim();
            string externalId;
            if (trimmedId.Length == 0)
            {
                var balMinor = tx.BalanceAfterRMB.HasValue
                    ? (int)Math.Round(tx.BalanceAfterRMB.Value * 100.0, MidpointRounding.AwayFromZero)
                    : -1;
                externalId = $"tx-{tx.DateTimeString}|{tx.MerchantName}|{tx.TurnoverType}|{amountMinor}|{balMinor}";
            }
            else
            {
                externalId = trimmedId;
            }

            batch.Items.Add(new CountDownTodoImportTransactionPayload
            {
                ExternalId = externalId,
                Type = type,
                AmountMinor = amountMinor,
                CurrencyCode = "CNY",
                CategoryUuid = MapCategoryUuid(tx),
                TransactionDate = dateOnly,
                OccurredAt = ParseBeijingTimestampMillis(tx.DateTimeString),
                TimezoneOffsetMinutes = 480,
                Merchant = tx.CleanMerchantName,
                Note = BuildNote(tx)
            });
        }

        if (syncBalanceSnapshot && cardData != null && cardData.BalanceRMB >= 0)
        {
            var rawSnapshot = cardData.LastUpdated ?? CourseCalendarHelper.BeijingNow;
            var snapshotMs = ToBeijingAwareUnixMillis(rawSnapshot);
            var snapshotBeijing = DateTimeOffset.FromUnixTimeMilliseconds(snapshotMs).ToOffset(BeijingOffset);
            batch.BalanceSnapshot = new CountDownTodoBalanceSnapshotPayload
            {
                AmountMinor = (int)Math.Round(cardData.BalanceRMB * 100.0, MidpointRounding.AwayFromZero),
                MonthKey = snapshotBeijing.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                SnapshotAt = snapshotMs,
                CurrencyCode = "CNY"
            };
        }

        return batch;
    }
}

public sealed class CountDownTodoSyncService
{
    public static CountDownTodoSyncService Shared { get; } = new();

    private const int ChunkSize = 500;
    private readonly HttpClient _httpClient;
    private int _autoSyncRunning;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private CountDownTodoSyncService()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
    }

    private static Uri? TryBuildEndpointUri(string baseUrl, string path)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
            return null;
        if ((!string.Equals(baseUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(baseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) ||
            string.IsNullOrWhiteSpace(baseUri.Host))
        {
            return null;
        }
        return Uri.TryCreate($"{baseUrl.TrimEnd('/')}{path}", UriKind.Absolute, out var endpointUri)
            ? endpointUri
            : null;
    }

    private static bool IsValidBearerToken(string token)
    {
        if (token.Length == 0) return false;
        foreach (var ch in token)
        {
            if (ch <= 0x20 || ch > 0x7E) return false;
        }
        return true;
    }

    public async Task<(CountDownTodoConnectionStatus? Status, string? ErrorMessage)> TestConnectionAsync(
        string? token)
    {
        var baseUrl = CountDownTodoBillMapper.DefaultServerUrl;
        var trimmedToken = (token ?? string.Empty).Trim();
        if (trimmedToken.Length == 0)
        {
            return (null, "请先填写 CountDownTodo 同步 Token");
        }
        if (!IsValidBearerToken(trimmedToken))
        {
            return (null, "同步 Token 格式无效（不能包含空格、换行或非 ASCII 字符）");
        }
        var endpointUri = TryBuildEndpointUri(baseUrl, "/api/finance/import/status");
        if (endpointUri == null)
        {
            return (null, $"服务器地址格式无效：{baseUrl}");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpointUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", trimmedToken);

            using var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (null, FriendlyErrorMessage((int)response.StatusCode, TryReadError(body), "/api/finance/import/status"));
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                return (null, "服务器返回了非 JSON 响应，请检查校园网认证状态");
            }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return (null, "服务器返回了非 JSON 对象响应，请稍后重试");
                }
                var username = TryGetString(root, "username");
                if (string.IsNullOrWhiteSpace(username))
                {
                    return (null, "服务器响应缺少预期字段，请稍后重试");
                }
                var status = new CountDownTodoConnectionStatus
                {
                    Username = username!,
                    AuthMode = TryGetString(root, "auth_mode") ?? "unknown",
                    TokenName = TryGetString(root, "token_name"),
                    MatchedAccountName = TryGetString(root, "matched_account_name")
                };
                return (status, null);
            }
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public async Task<(CountDownTodoSyncResult? Result, string? ErrorMessage)> SyncBillsAsync(
        IReadOnlyList<CampusCardTransaction> transactions,
        CampusCardData? cardData,
        CampusCardBillFilter? filter = null,
        bool treatRechargeAsNeutral = true,
        bool? syncBalanceSnapshot = null,
        string? token = null,
        string? accountName = null)
    {
        var s = SettingsManager.Shared;
        var baseUrl = CountDownTodoBillMapper.DefaultServerUrl;
        var effectiveToken = (token ?? s.CdtAuthToken ?? string.Empty).Trim();
        var rawAccount = (accountName ?? s.CdtAccountName ?? string.Empty).Trim();
        var effectiveAccount = rawAccount.Length == 0 ? CountDownTodoBillMapper.DefaultAccountName : rawAccount;
        var effectiveSyncBalance = syncBalanceSnapshot ?? s.CdtSyncBalanceSnapshot;

        if (effectiveToken.Length == 0)
        {
            return (null, "尚未配置 CountDownTodo 同步 Token");
        }
        if (!IsValidBearerToken(effectiveToken))
        {
            return (null, "同步 Token 格式无效（不能包含空格、换行或非 ASCII 字符）");
        }
        var endpointUri = TryBuildEndpointUri(baseUrl, "/api/finance/import");
        if (endpointUri == null)
        {
            return (null, $"服务器地址格式无效：{baseUrl}");
        }

        var batch = CountDownTodoBillMapper.PrepareBatch(
            transactions,
            cardData,
            filter,
            treatRechargeAsNeutral,
            effectiveSyncBalance);

        if (batch.Items.Count == 0 && batch.BalanceSnapshot == null)
        {
            var emptyResult = new CountDownTodoSyncResult
            {
                SkippedNeutralCount = batch.SkippedNeutralCount,
                InvalidCount = batch.SkippedZeroAmountCount
            };
            RecordSyncSummary(emptyResult);
            return (emptyResult, null);
        }

        var chunks = new List<List<CountDownTodoImportTransactionPayload>>();
        if (batch.Items.Count == 0)
        {
            chunks.Add(new List<CountDownTodoImportTransactionPayload>());
        }
        else
        {
            for (int i = 0; i < batch.Items.Count; i += ChunkSize)
            {
                var count = Math.Min(ChunkSize, batch.Items.Count - i);
                chunks.Add(batch.Items.GetRange(i, count));
            }
        }

        var result = new CountDownTodoSyncResult
        {
            SkippedNeutralCount = batch.SkippedNeutralCount,
            InvalidCount = batch.SkippedZeroAmountCount
        };

        try
        {
            for (int i = 0; i < chunks.Count; i++)
            {
                var isLast = i == chunks.Count - 1;
                var payload = new CountDownTodoImportRequestPayload
                {
                    ExternalSource = "hfut_campus_card",
                    DeviceId = "hfut_campus_net_windows",
                    AccountName = effectiveAccount,
                    Transactions = chunks[i],
                    BalanceSnapshot = isLast ? batch.BalanceSnapshot : null
                };

                var json = JsonSerializer.Serialize(payload, JsonOptions);
                using var request = new HttpRequestMessage(HttpMethod.Post, endpointUri)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", effectiveToken);

                using var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return (null, FriendlyErrorMessage((int)response.StatusCode, TryReadError(body), "/api/finance/import"));
                }

                JsonDocument doc;
                try
                {
                    doc = JsonDocument.Parse(body);
                }
                catch (JsonException)
                {
                    return (null, "服务器返回了非 JSON 响应，请检查校园网认证状态");
                }
                using (doc)
                {
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                    {
                        return (null, "服务器返回了非 JSON 对象响应，请稍后重试");
                    }
                    if (!root.TryGetProperty("imported_count", out _) &&
                        !root.TryGetProperty("duplicate_count", out _) &&
                        !root.TryGetProperty("skipped_duplicate", out _) &&
                        !root.TryGetProperty("ok", out _))
                    {
                        return (null, "服务器响应缺少预期字段，请稍后重试");
                    }
                    result.ImportedCount += TryGetInt(root, "imported_count");
                    result.SkippedExistingCount += TryGetInt(root, "skipped_existing");
                    result.SkippedDeletedCount += TryGetInt(root, "skipped_deleted");
                    result.SkippedDuplicateCount += TryGetInt(root, "skipped_duplicate");
                    result.InvalidCount += TryGetInt(root, "invalid_count");
                    if (root.TryGetProperty("payment_method", out var pm) && pm.ValueKind == JsonValueKind.Object)
                    {
                        result.PaymentMethodName = TryGetString(pm, "name") ?? result.PaymentMethodName;
                        result.PaymentMethodCreated |= TryGetBool(pm, "created");
                    }
                    result.BalanceUpdated |= TryGetBool(root, "balance_updated");
                }
            }

            RecordSyncSummary(result);
            return (result, null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public async Task AutoSyncIfEnabledAsync(CampusCardData cardData)
    {
        var s = SettingsManager.Shared;
        if (!s.CdtAutoSyncCardBills || !s.IsCountDownTodoConfigured) return;
        if (Interlocked.CompareExchange(ref _autoSyncRunning, 1, 0) != 0) return;

        try
        {
            var (_, err) = await SyncBillsAsync(
                cardData.Transactions,
                cardData,
                new CampusCardBillFilter(),
                treatRechargeAsNeutral: true,
                syncBalanceSnapshot: s.CdtSyncBalanceSnapshot).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(err))
            {
                AppEvents.InvokeOnUI(() =>
                {
                    s.CdtLastSyncSummary = $"自动同步失败：{err}";
                    s.Save();
                });
            }
        }
        catch (Exception ex)
        {
            AppEvents.InvokeOnUI(() =>
            {
                s.CdtLastSyncSummary = $"自动同步失败：{ex.Message}";
                s.Save();
            });
        }
        finally
        {
            Interlocked.Exchange(ref _autoSyncRunning, 0);
        }
    }

    private static void RecordSyncSummary(CountDownTodoSyncResult result)
    {
        var now = CourseCalendarHelper.BeijingNow;
        var ts = new DateTimeOffset(
            DateTime.SpecifyKind(now, DateTimeKind.Unspecified),
            TimeSpan.FromHours(8)).ToUnixTimeSeconds();
        var summary = $"[{now:MM-dd HH:mm}] {result.SummaryText}";
        AppEvents.InvokeOnUI(() =>
        {
            var s = SettingsManager.Shared;
            s.CdtLastSyncTimeUnix = ts;
            s.CdtLastSyncSummary = summary;
            s.Save();
        });
    }

    private static string FriendlyErrorMessage(int statusCode, string? serverMessage, string endpointPath)
    {
        var nonEmptyMsg = string.IsNullOrWhiteSpace(serverMessage) ? null : serverMessage!.Trim();
        if (statusCode == 401)
            return nonEmptyMsg ?? "Token 无效或已吊销，请在 CountDownTodo「设置 → 云端 MCP」重新生成";
        if (statusCode == 403)
            return nonEmptyMsg ?? "权限不足：请确保该 MCP Token 已关闭「只读」并开启「个人记账 (finance)」模块";
        if (statusCode == 404)
            return nonEmptyMsg ?? $"服务端未找到 {endpointPath} 接口，请确认 CDT-server 已更新并重启";
        if (nonEmptyMsg != null)
            return nonEmptyMsg;
        return $"请求失败 (HTTP {statusCode})";
    }

    private static string? TryReadError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return TryGetString(doc.RootElement, "error");
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int TryGetInt(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

    private static bool TryGetBool(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;
}
