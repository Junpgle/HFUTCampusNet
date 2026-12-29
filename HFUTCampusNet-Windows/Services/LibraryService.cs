using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace HFUTCampusNet;

/// <summary>
/// 读者借阅数据管理服务（对齐 macOS 端 LibraryBorrowManager，支持 CAS SSO 自动免密登录与借阅记录同步）
/// </summary>
public sealed class LibraryBorrowManager
{
    public static LibraryBorrowManager Shared { get; } = new();

    private readonly string _storageFile;
    private readonly object _lock = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public List<CampusBorrowedBook> Books { get; private set; } = new();
    public bool IsSyncing { get; private set; }
    public int TotalBorrowStatsCount { get; private set; }
    public int TotalBookshelfStatsCount { get; private set; }
    public DateTime? LastSyncTime { get; private set; }

    public event Action? OnDataChanged;

    private LibraryBorrowManager()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _storageFile = Path.Combine(appData, "borrow_records_v3.json");
        LoadFromStorage();
    }

    public List<CampusBorrowedBook> CurrentLoans
    {
        get
        {
            lock (_lock)
            {
                return Books.Where(b => !b.IsReturned)
                    .OrderBy(b => b.DaysRemaining ?? 999)
                    .ToList();
            }
        }
    }

    public List<CampusBorrowedBook> HistoryLoans
    {
        get
        {
            lock (_lock)
            {
                return Books.Where(b => b.IsReturned)
                    .OrderByDescending(b => !string.IsNullOrEmpty(b.RealReturnDate) ? b.RealReturnDate : b.BorrowDate)
                    .ToList();
            }
        }
    }

    public List<CampusBorrowedBook> OverdueLoans => CurrentLoans.Where(b => (b.DaysRemaining ?? 0) < 0).ToList();
    public List<CampusBorrowedBook> DueSoonLoans => CurrentLoans.Where(b => b.DaysRemaining.HasValue && b.DaysRemaining.Value >= 0 && b.DaysRemaining.Value <= 7).ToList();
    public CampusBorrowedBook? NearestDueBook => CurrentLoans.FirstOrDefault();

    public string StatusSummaryText
    {
        get
        {
            if (!LastSyncTime.HasValue) return "尚未从校内同步";
            return $"同步于 {LastSyncTime.Value:MM-dd HH:mm}";
        }
    }

    private int _generation;
    private int _syncSeq;
    private int _activeSyncId;

    private static string? ReadJsonString(JsonElement elem, string prop) =>
        elem.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    public async Task<(bool Success, string Message)> SyncWithRemoteAsync(bool forceSSO = false)
    {
        int mySyncId = System.Threading.Interlocked.Increment(ref _syncSeq);
        if (System.Threading.Interlocked.CompareExchange(ref _activeSyncId, mySyncId, 0) != 0)
            return (true, "正在同步中");
        IsSyncing = true;
        int gen = System.Threading.Volatile.Read(ref _generation);

        try
        {
            var existingToken = SettingsManager.Shared.LibraryToken?.Trim();
            if (!forceSSO && !string.IsNullOrWhiteSpace(existingToken))
            {
                var (ok, books, _) = await FetchReaderRecordAsync(existingToken, gen);
                if (gen != System.Threading.Volatile.Read(ref _generation))
                    return (false, "账号已切换，已取消同步");
                if (ok && books != null)
                {
                    if (UpdateBooks(books, gen))
                    {
                        _ = FetchLibraryStatsAsync(existingToken, gen);
                        return (true, $"成功同步 {books.Count} 条借阅记录");
                    }
                    return (false, "账号已切换，已取消同步");
                }
            }

            // 无 Token 或 Token 过期，通过 CAS TGC 单点登录获取新 Token
            var (ssoOk, newToken, ssoMsg) = await LoginViaCasTgcAsync();
            if (gen != System.Threading.Volatile.Read(ref _generation))
                return (false, "账号已切换，已取消同步");
            if (!ssoOk || string.IsNullOrEmpty(newToken))
            {
                return (false, ssoMsg ?? "统一身份认证登录图书馆未返回凭证，请先在一键登录中完成认证");
            }

            lock (_lock)
            {
                if (gen != System.Threading.Volatile.Read(ref _generation))
                    return (false, "账号已切换，已取消同步");
                SettingsManager.Shared.LibraryToken = newToken;
                SettingsManager.Shared.Save();
            }

            var (fetchOk, newBooks, fetchMsg) = await FetchReaderRecordAsync(newToken, gen);
            if (gen != System.Threading.Volatile.Read(ref _generation))
                return (false, "账号已切换，已取消同步");
            if (fetchOk && newBooks != null)
            {
                if (UpdateBooks(newBooks, gen))
                {
                    _ = FetchLibraryStatsAsync(newToken, gen);
                    return (true, $"成功同步 {newBooks.Count} 条借阅记录");
                }
                return (false, "账号已切换，已取消同步");
            }

            return (false, fetchMsg ?? "借阅记录拉取失败");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            if (System.Threading.Interlocked.CompareExchange(ref _activeSyncId, 0, mySyncId) == mySyncId)
            {
                IsSyncing = false;
            }
        }
    }

    private bool UpdateBooks(List<CampusBorrowedBook> newBooks, int expectedGeneration)
    {
        lock (_lock)
        {
            if (expectedGeneration != System.Threading.Volatile.Read(ref _generation))
                return false;
            Books = newBooks;
            LastSyncTime = CourseCalendarHelper.BeijingNow;
            SaveToStorage();
        }
        AppEvents.InvokeOnUI(() =>
        {
            OnDataChanged?.Invoke();
            AppEvents.RaiseLibraryDataUpdated();
        });
        return true;
    }

    private async Task<(bool Success, string? Token, string? Message)> LoginViaCasTgcAsync()
    {
        var tgc = SettingsManager.Shared.CasTgcCookie?.Trim();
        if (string.IsNullOrWhiteSpace(tgc))
        {
            return (false, null, "尚未登录统一身份认证 (CAS)，请先在一键登录中完成认证");
        }

        try
        {
            var cookieContainer = new CookieContainer();
            cookieContainer.Add(new Uri("https://cas.hfut.edu.cn"), new Cookie("CASTGC", tgc, "/", "cas.hfut.edu.cn"));
            cookieContainer.Add(new Uri("https://cas.hfut.edu.cn"), new Cookie("TGC", tgc, "/cas", "cas.hfut.edu.cn"));

            var handler = new HttpClientHandler
            {
                CookieContainer = cookieContainer,
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
            };

            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            var ssoUrl = "https://cas.hfut.edu.cn/cas/login?service=https%3A%2F%2Flib.hfut.edu.cn%2Fsvc%2Fsso%2Flogin%2Fcallback%2Fportal%2Fhfut";
            var currentUrl = ssoUrl;
            string? capturedToken = null;

            for (int hop = 0; hop < 6; hop++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, currentUrl);
                using var resp = await client.SendAsync(req);

                // 检查响应头是否有 Set-Cookie: Authorization=ey...
                if (resp.Headers.TryGetValues("Set-Cookie", out var cookies))
                {
                    foreach (var c in cookies)
                    {
                        if (c.Contains("Authorization="))
                        {
                            var parts = c.Split(';');
                            foreach (var p in parts)
                            {
                                var kv = p.Trim();
                                if (kv.StartsWith("Authorization=", StringComparison.OrdinalIgnoreCase))
                                {
                                    var val = kv.Substring("Authorization=".Length).Trim();
                                    if (val.StartsWith("ey", StringComparison.OrdinalIgnoreCase))
                                    {
                                        capturedToken = val;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }

                if (!string.IsNullOrEmpty(capturedToken)) break;

                if (resp.StatusCode == HttpStatusCode.Redirect || resp.StatusCode == HttpStatusCode.MovedPermanently || resp.StatusCode == HttpStatusCode.Found)
                {
                    var location = resp.Headers.Location;
                    if (location == null) break;
                    currentUrl = location.IsAbsoluteUri ? location.AbsoluteUri : new Uri(new Uri(currentUrl), location).AbsoluteUri;
                }
                else
                {
                    break;
                }
            }

            if (!string.IsNullOrEmpty(capturedToken))
            {
                return (true, capturedToken, null);
            }

            return (false, null, "统一身份认证登录图书馆未返回凭证，可能登录状态已过期");
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    private async Task<(bool Success, List<CampusBorrowedBook>? Books, string? Message)> FetchReaderRecordAsync(string token, int expectedGeneration)
    {
        const int pageSize = 100;
        const int maxPages = 100;
        try
        {
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
            };
            using var client = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(15) };
            var authHeader = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
            client.DefaultRequestHeaders.TryAddWithoutValidation("authorization", authHeader);
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

            var books = new List<CampusBorrowedBook>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);

            for (int page = 1; page <= maxPages; page++)
            {
                if (expectedGeneration != System.Threading.Volatile.Read(ref _generation))
                {
                    return (false, null, "账号已切换，已取消同步");
                }

                var url = $"https://lib.hfut.edu.cn/svc/circulate/readerRecord?page={page}&status=&limit={pageSize}";
                using var resp = await client.GetAsync(url);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    return (false, null, "借阅凭证已失效");
                }
                if (!resp.IsSuccessStatusCode)
                {
                    return (false, null, $"借阅记录请求失败 (HTTP {(int)resp.StatusCode})");
                }

                var text = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return (false, null, "借阅数据格式异常");
                }
                if (root.TryGetProperty("code", out var codeProp) && codeProp.ValueKind == JsonValueKind.String && codeProp.GetString() != "0")
                {
                    var msg = ReadJsonString(root, "message") ?? "请求失败";
                    return (false, null, msg);
                }

                if (!root.TryGetProperty("data", out var dataProp) ||
                    dataProp.ValueKind != JsonValueKind.Object ||
                    !dataProp.TryGetProperty("list", out var listProp) ||
                    listProp.ValueKind != JsonValueKind.Array)
                {
                    return (false, null, "无借阅数据字段");
                }

                int rawCount = 0;
                foreach (var item in listProp.EnumerateArray())
                {
                    rawCount++;
                    if (item.ValueKind != JsonValueKind.Object) continue;

                    JsonElement? detailElem = null;
                    if (item.TryGetProperty("libraryDetail", out var ld) &&
                        ld.ValueKind == JsonValueKind.Object &&
                        ld.TryGetProperty("detail", out var dt) &&
                        dt.ValueKind == JsonValueKind.Object)
                    {
                        detailElem = dt;
                    }

                    var itemId = ReadJsonString(item, "id") ?? string.Empty;
                    if (string.IsNullOrEmpty(itemId)) itemId = Guid.NewGuid().ToString();
                    if (!seenIds.Add(itemId)) continue;

                    var title = detailElem.HasValue ? ReadJsonString(detailElem.Value, "title") ?? "" : "";
                    if (string.IsNullOrEmpty(title)) title = ReadJsonString(item, "title") ?? "";
                    if (string.IsNullOrEmpty(title)) title = "未知书名";

                    var author = detailElem.HasValue ? ReadJsonString(detailElem.Value, "authors") ?? "" : "";
                    if (string.IsNullOrEmpty(author) && detailElem.HasValue) author = ReadJsonString(detailElem.Value, "author") ?? "";

                    var publisher = detailElem.HasValue ? ReadJsonString(detailElem.Value, "publishers") ?? "" : "";
                    var year = detailElem.HasValue ? ReadJsonString(detailElem.Value, "cbrq") ?? "" : "";
                    var isbn = detailElem.HasValue ? ReadJsonString(detailElem.Value, "isbn") ?? "" : "";
                    var callNo = ReadJsonString(item, "callNo") ?? "";
                    if (string.IsNullOrEmpty(callNo) && detailElem.HasValue) callNo = ReadJsonString(detailElem.Value, "classno") ?? "";
                    var barcode = ReadJsonString(item, "barCode") ?? "";
                    var location = ReadJsonString(item, "location") ?? "";
                    if (string.IsNullOrEmpty(location) &&
                        item.TryGetProperty("libraryDetail", out var ldLoc) &&
                        ldLoc.ValueKind == JsonValueKind.Object)
                    {
                        location = ReadJsonString(ldLoc, "locationLibrary") ?? "";
                    }
                    if (string.IsNullOrEmpty(location)) location = "合工大图书馆";
                    var borrowDate = ReadJsonString(item, "createdTime") ?? "";
                    var dueDate = ReadJsonString(item, "returnTime") ?? "";
                    var realReturnDate = ReadJsonString(item, "realReturnTime");
                    var statusRaw = ReadJsonString(item, "status") ?? "";
                    if (string.IsNullOrEmpty(statusRaw)) statusRaw = "0";

                    books.Add(new CampusBorrowedBook
                    {
                        Id = itemId,
                        Title = title,
                        Author = author,
                        Publisher = publisher,
                        Year = year,
                        Isbn = isbn,
                        CallNumber = callNo,
                        Barcode = barcode,
                        Location = location,
                        BorrowDate = borrowDate,
                        DueDate = dueDate,
                        StatusRaw = statusRaw,
                        RealReturnDate = realReturnDate
                    });
                }

                if (rawCount < pageSize)
                {
                    break;
                }
            }

            return (true, books, null);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    public async Task FetchLibraryStatsAsync(string token, int? expectedGeneration = null)
    {
        int gen = expectedGeneration ?? System.Threading.Volatile.Read(ref _generation);
        try
        {
            var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate };
            using var client = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(10) };
            var authHeader = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
            client.DefaultRequestHeaders.TryAddWithoutValidation("authorization", authHeader);

            var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync("https://lib.hfut.edu.cn/svc/circulate/myLibCall/listMyLibStatis", content);
            if (!resp.IsSuccessStatusCode) return;

            var text = await resp.Content.ReadAsStringAsync();
            if (gen != System.Threading.Volatile.Read(ref _generation)) return;

            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("data", out var dataArr) &&
                dataArr.ValueKind == JsonValueKind.Array)
            {
                lock (_lock)
                {
                    if (gen != System.Threading.Volatile.Read(ref _generation)) return;
                    foreach (var item in dataArr.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object) continue;
                        var code = ReadJsonString(item, "code") ?? "";
                        var count = item.TryGetProperty("count", out var ct) && ct.ValueKind == JsonValueKind.Number && ct.TryGetInt32(out var cv) ? cv : 0;
                        if (code == "myborrow")
                        {
                            TotalBorrowStatsCount = count;
                            SettingsManager.Shared.LibraryBorrowCount = count;
                        }
                        else if (code == "mybookshelf")
                        {
                            TotalBookshelfStatsCount = count;
                        }
                    }
                    SettingsManager.Shared.Save();
                }
                AppEvents.InvokeOnUI(() => OnDataChanged?.Invoke());
            }
        }
        catch { }
    }

    private void SaveToStorage()
    {
        try
        {
            var json = JsonSerializer.Serialize(Books, JsonOptions);
            AtomicFile.WriteAllText(_storageFile, json, Encoding.UTF8);
            AccountScope.Stamp(_storageFile);
        }
        catch { }
    }

    private void LoadFromStorage()
    {
        try
        {
            // 归属校验：切号后不得展示上一账号的借阅记录
            if (AccountScope.IsOwnedByCurrentAccount(_storageFile))
            {
                var json = File.ReadAllText(_storageFile, Encoding.UTF8);
                var items = JsonSerializer.Deserialize<List<CampusBorrowedBook>>(json, JsonOptions);
                if (items != null)
                {
                    // 与 macOS 端一致：清理历史遗留的虚构种子数据
                    items.RemoveAll(b => b.Id.StartsWith("seed-", StringComparison.OrdinalIgnoreCase));
                    Books = items;
                    var fi = new FileInfo(_storageFile);
                    LastSyncTime = fi.LastWriteTime;
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// 清空本地借阅缓存（切换学号账号时调用，避免上一账号的借阅数据残留）。
    /// </summary>
    public void ClearAllRecords()
    {
        System.Threading.Interlocked.Increment(ref _generation);
        System.Threading.Interlocked.Exchange(ref _activeSyncId, 0);
        IsSyncing = false;
        lock (_lock)
        {
            Books = new List<CampusBorrowedBook>();
            TotalBorrowStatsCount = 0;
            TotalBookshelfStatsCount = 0;
            LastSyncTime = null;
            AccountScope.Clear(_storageFile);
        }
        SettingsManager.Shared.LibraryBorrowCount = 0;
        AppEvents.InvokeOnUI(() =>
        {
            OnDataChanged?.Invoke();
            AppEvents.RaiseLibraryDataUpdated();
        });
    }
}

/// <summary>
/// 校内图书检索服务（调用合工大 OPAC 原生 API，返回结构化图书与馆藏物理分布）
/// </summary>
public sealed class LibrarySearchService
{
    public static LibrarySearchService Shared { get; } = new();

    private readonly HttpClient _httpClient;
    private readonly object _generationLock = new();
    private int _requestGeneration;

    private LibrarySearchService()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _httpClient = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(15) };
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
    }

    /// <summary>无原始行数据时的基础文献字段（与 macOS 端 rawRow 缺失时的兜底结构一致）。</summary>
    private static Dictionary<string, object?> FallbackLiteraturePayload(CampusBookItem item) => new()
    {
        ["id"] = item.Id,
        ["title"] = item.Title,
        ["authors"] = item.Authors,
        ["publishers"] = item.Publishers,
        ["isbn"] = item.Isbn,
        ["classNo"] = item.ClassNo
    };

    public async Task<(List<CampusBookItem> Items, string? ErrorMessage)> SearchAsync(string keyword, int page = 1, int size = 20)
    {
        int generation = BeginRequestGeneration();
        var (items, err) = await SearchCoreAsync(keyword, page, size);
        if (!IsCurrentGeneration(generation))
        {
            // 检索在途期间已切号：丢弃结果，避免展示上一账号的检索结果
            return (new List<CampusBookItem>(), null);
        }
        return (items, err);
    }

    /// <summary>
    /// 账号切换时调用：让在途的检索请求结果失效
    /// </summary>
    public void CancelPendingRequests()
    {
        lock (_generationLock)
        {
            _requestGeneration++;
        }
    }

    private int BeginRequestGeneration()
    {
        lock (_generationLock)
        {
            return _requestGeneration;
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_generationLock)
        {
            return generation == _requestGeneration;
        }
    }

    private async Task<(List<CampusBookItem> Items, string? ErrorMessage)> SearchCoreAsync(string keyword, int page, int size)
    {
        var cleanKw = keyword?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(cleanKw))
        {
            return (new List<CampusBookItem>(), null);
        }

        try
        {
            var url = "https://lib.hfut.edu.cn/svc/circulate/collectionSearch/getCollectionSearch";
            var bodyObj = new
            {
                page,
                size,
                sort = "-11",
                key = cleanKw,
                stats = true,
                unitId = "hfut"
            };

            var jsonContent = JsonSerializer.Serialize(bodyObj);
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(jsonContent, Encoding.UTF8, "application/json")
            };
            req.Headers.TryAddWithoutValidation("Accept", "application/json");

            using var resp = await _httpClient.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                return (new List<CampusBookItem>(), $"检索请求失败 (HTTP {(int)resp.StatusCode})");
            }
            var text = await resp.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("data", out var dataElem) ||
                dataElem.ValueKind != JsonValueKind.Object ||
                !dataElem.TryGetProperty("data", out var innerDataElem) ||
                innerDataElem.ValueKind != JsonValueKind.Object ||
                !innerDataElem.TryGetProperty("rows", out var rowsElem) ||
                rowsElem.ValueKind != JsonValueKind.Array)
            {
                return (new List<CampusBookItem>(), null);
            }

            static string Str(JsonElement obj, string prop, string fallback = "") =>
                obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? fallback : fallback;

            var items = new List<CampusBookItem>();
            foreach (var row in rowsElem.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object) continue;
                var rawTitle = Str(row, "title");
                rawTitle = rawTitle.Replace("<span class='keywords'>", "").Replace("</span>", "").Trim();
                if (string.IsNullOrWhiteSpace(rawTitle)) continue;

                var authors = Str(row, "authors");
                var publishers = Str(row, "publishers");
                var isbn = Str(row, "isbn");
                var classNo = Str(row, "classNo");
                var id = Str(row, "id");
                if (string.IsNullOrEmpty(id)) id = Guid.NewGuid().ToString();

                string year = "";
                if (row.TryGetProperty("year", out var yProp))
                {
                    if (yProp.ValueKind == JsonValueKind.Number && yProp.TryGetInt32(out var yi)) year = yi.ToString();
                    else if (yProp.ValueKind == JsonValueKind.String) year = yProp.GetString() ?? "";
                }

                var holdings = new List<CampusBookHolding>();
                if (row.TryGetProperty("gc", out var gcElem) && gcElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var g in gcElem.EnumerateArray())
                    {
                        if (g.ValueKind != JsonValueKind.Object) continue;
                        var campus = Str(g, "c1", "合肥校区");
                        var loc = Str(g, "c2");
                        var call = Str(g, "in", classNo);
                        var status = Str(g, "js", "在馆");
                        var barcode = Str(g, "po");

                        holdings.Add(new CampusBookHolding
                        {
                            Campus = campus,
                            Location = loc,
                            CallNumber = call,
                            Status = status,
                            Barcode = barcode
                        });
                    }
                }

                items.Add(new CampusBookItem
                {
                    Id = id,
                    Title = rawTitle,
                    Authors = authors,
                    Publishers = publishers,
                    Year = year,
                    Isbn = isbn,
                    ClassNo = classNo,
                    Holdings = holdings,
                    // RawRow 需在 JsonDocument 释放前 Clone，供后续收藏/加书架回传原始字段
                    RawRow = row.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone())
                });
            }

            return (items, null);
        }
        catch (Exception ex)
        {
            return (new List<CampusBookItem>(), ex.Message);
        }
    }

    public async Task<(bool Success, string Message)> CollectBookAsync(CampusBookItem item)
    {
        var token = SettingsManager.Shared.LibraryToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            return (false, "尚未完成统一身份认证，请先点击「同步借阅」");
        }
        var user = (SettingsManager.Shared.PortalUsername ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(user))
        {
            return (false, "请先在设置中填写学号");
        }
        int generation = BeginRequestGeneration();

        try
        {
            var url = "https://lib.hfut.edu.cn/svc/circulate/myCollect/insertMyCollect";
            // 与 macOS 端一致：优先回传 OPAC 原始行数据，缺失时退化为基础字段
            object literature = item.RawRow != null && item.RawRow.Count > 0
                ? item.RawRow
                : FallbackLiteraturePayload(item);
            var payload = new Dictionary<string, object?> { ["literature"] = literature };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            var authHeader = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
            req.Headers.TryAddWithoutValidation("authorization", authHeader);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var resp = await _httpClient.SendAsync(req);
            if (!IsCurrentGeneration(generation))
            {
                return (false, "账号已切换，已取消操作");
            }
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"收藏请求失败 (HTTP {(int)resp.StatusCode})");
            }
            var text = await resp.Content.ReadAsStringAsync();
            if (!IsCurrentGeneration(generation))
            {
                return (false, "账号已切换，已取消操作");
            }
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (false, "收藏响应格式异常");
            }
            bool success = doc.RootElement.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
            if (success)
            {
                return (true, $"已将《{item.Title}》加入您的个人收藏！");
            }
            var msg = doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : "收藏失败";
            return (false, msg ?? "收藏失败");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string Message)> AddBookToShelfAsync(CampusBookItem item)
    {
        var token = SettingsManager.Shared.LibraryToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            return (false, "尚未完成统一身份认证，请先点击「同步借阅」");
        }
        var user = (SettingsManager.Shared.PortalUsername ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(user))
        {
            return (false, "请先在设置中填写学号");
        }
        int generation = BeginRequestGeneration();

        try
        {
            var url = "https://lib.hfut.edu.cn/svc/circulate/readerBook/insert";
            object book = item.RawRow != null && item.RawRow.Count > 0
                ? item.RawRow
                : FallbackLiteraturePayload(item);
            var payload = new Dictionary<string, object?>
            {
                ["book"] = book,
                ["sourceType"] = "1",
                ["tenantId"] = "hfut",
                ["tenantName"] = "合肥工业大学",
                ["userId"] = user,
                ["userName"] = SettingsManager.Shared.LibraryUserName ?? "合工大读者"
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            var authHeader = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
            req.Headers.TryAddWithoutValidation("authorization", authHeader);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var resp = await _httpClient.SendAsync(req);
            if (!IsCurrentGeneration(generation))
            {
                return (false, "账号已切换，已取消操作");
            }
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"加入书架请求失败 (HTTP {(int)resp.StatusCode})");
            }
            var text = await resp.Content.ReadAsStringAsync();
            if (!IsCurrentGeneration(generation))
            {
                return (false, "账号已切换，已取消操作");
            }
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (false, "加入书架响应格式异常");
            }
            var code = doc.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : "";
            bool success = (doc.RootElement.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True) || code == "0";
            if (success)
            {
                return (true, $"已将《{item.Title}》加入您的图书馆书架！");
            }
            var msg = doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : "加入书架失败";
            return (false, msg ?? "加入书架失败");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string Message)> ReserveBookAsync(string barcode)
    {
        var token = SettingsManager.Shared.LibraryToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            return (false, "尚未完成统一身份认证，请先点击「同步借阅」");
        }
        var user = (SettingsManager.Shared.PortalUsername ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(user))
        {
            return (false, "请先在设置中填写学号");
        }
        int generation = BeginRequestGeneration();

        try
        {
            var url = "https://lib.hfut.edu.cn/svc/circulate/readerBooking/insert";
            var payload = new { barCode = barcode };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            var authHeader = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
            req.Headers.TryAddWithoutValidation("authorization", authHeader);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var resp = await _httpClient.SendAsync(req);
            if (!IsCurrentGeneration(generation))
            {
                return (false, "账号已切换，已取消操作");
            }
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"预约请求失败 (HTTP {(int)resp.StatusCode})");
            }
            var text = await resp.Content.ReadAsStringAsync();
            if (!IsCurrentGeneration(generation))
            {
                return (false, "账号已切换，已取消操作");
            }
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (false, "预约响应格式异常");
            }
            var code = doc.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : "";
            bool success = (doc.RootElement.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True) || code == "0";
            if (success)
            {
                return (true, "图书预约申请已成功提交！到馆后将为您保留。");
            }
            var msg = doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : "当前图书暂不可预约（可能在架可直接外借或已被他人预约）";
            return (false, msg ?? "当前图书暂不可预约");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
