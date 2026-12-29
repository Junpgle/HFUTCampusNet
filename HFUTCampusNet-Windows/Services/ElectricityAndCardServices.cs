using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace HFUTCampusNet;

public sealed class ElectricityService
{
    public static ElectricityService Shared { get; } = new ElectricityService();

    public ElectricityData? LatestData { get; private set; }

    private readonly string _cacheFilePath;
    private readonly HttpClient _httpClient;
    private readonly object _generationLock = new();
    private int _requestGeneration;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private sealed class HuiXinSecureKeyboard
    {
        public string? Uuid { get; set; }
        public string? NumberKeyboard { get; set; }
    }

    private sealed class HuiXinSecureKeyboardResponse
    {
        public HuiXinSecureKeyboard? Data { get; set; }
    }

    private ElectricityService()
    {
        var appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _cacheFilePath = Path.Combine(appData, "dorm_electricity.json");

        var handler = new HttpClientHandler
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _httpClient = new HttpClient(new WebVPNQueryHandler(handler))
        {
            Timeout = TimeSpan.FromSeconds(12)
        };

        LoadCachedData();
    }

    private void LoadCachedData()
    {
        try
        {
            if (!SettingsManager.Shared.IsDormConfigured || !File.Exists(_cacheFilePath))
                return;

            var json = File.ReadAllText(_cacheFilePath, Encoding.UTF8);
            var cached = JsonSerializer.Deserialize<ElectricityData>(json, JsonOptions);
            if (cached == null)
                return;

            if (cached.Campus != SettingsManager.Shared.DormCampus ||
                cached.Building != SettingsManager.Shared.DormBuilding ||
                cached.Room != SettingsManager.Shared.DormRoom ||
                cached.EndNumber != SettingsManager.Shared.DormEndNumber)
            {
                return;
            }

            LatestData = cached;
        }
        catch
        {
            // Ignore malformed cache
        }
    }

    private void SaveCachedData(ElectricityData data)
    {
        // 归属校验：配置已变更时不得把旧宿舍（或旧账号）的数据写回缓存
        if (SettingsManager.Shared.IsDormConfigured &&
            (data.Campus != SettingsManager.Shared.DormCampus ||
             data.Building != SettingsManager.Shared.DormBuilding ||
             data.Room != SettingsManager.Shared.DormRoom ||
             data.EndNumber != SettingsManager.Shared.DormEndNumber))
        {
            return;
        }

        LatestData = data;
        try
        {
            var json = JsonSerializer.Serialize(data, JsonOptions);
            AtomicFile.WriteAllText(_cacheFilePath, json, Encoding.UTF8);
            AccountScope.Stamp(_cacheFilePath);
        }
        catch
        {
            // Ignore IO errors
        }
    }

    /// <summary>
    /// 账号切换或宿舍配置变更时调用：让所有在途请求的结果失效，
    /// 避免旧账号（或旧宿舍）的响应迟到后写入新账号的缓存与历史。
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

    /// <summary>
    /// 当用户在偏好设置中修改了宿舍校区/楼栋/房间号/端口时，清理不匹配的旧宿舍缓存与旧宿舍历史记录
    /// </summary>
    public void InvalidateCacheIfDormChanged()
    {
        if (LatestData is { } cached &&
            SettingsManager.Shared.IsDormConfigured &&
            cached.Campus == SettingsManager.Shared.DormCampus &&
            cached.Building == SettingsManager.Shared.DormBuilding &&
            cached.Room == SettingsManager.Shared.DormRoom &&
            cached.EndNumber == SettingsManager.Shared.DormEndNumber)
        {
            return;
        }

        bool hadDataOrCache = LatestData != null || File.Exists(_cacheFilePath);
        CancelPendingRequests();
        LatestData = null;
        AccountScope.Clear(_cacheFilePath);

        CampusHistoryManager.Shared.ActivateElectricityHistory();
        if (hadDataOrCache)
        {
            AppEvents.InvokeOnUI(AppEvents.RaiseDormElectricityUpdated);
        }
    }

    public void FetchData(Action<ElectricityData?, string?>? completion = null)
    {
        _ = Task.Run(async () =>
        {
            var (data, err) = await FetchDataAsync();
            if (completion != null)
            {
                AppEvents.InvokeOnUI(() => completion(data, err));
            }
        });
    }

    /// <summary>
    /// 查询宿舍电费信息（支持静默自动登录）
    /// </summary>
    public async Task<(ElectricityData? Data, string? ErrorMessage)> FetchDataAsync()
    {
        int generation = BeginRequestGeneration();
        var (data, err) = await FetchDataCoreAsync(generation);
        if (!IsCurrentGeneration(generation))
        {
            // 请求在途期间已切号/改宿舍配置，丢弃结果
            return (null, null);
        }
        return (data, err);
    }

    private async Task<(ElectricityData? Data, string? ErrorMessage)> FetchDataCoreAsync(int generation)
    {
        if (!SettingsManager.Shared.IsDormConfigured)
        {
            return (null, "尚未配置宿舍楼栋与房间号，请在「设置」中填写您的宿舍信息");
        }

        var token = SettingsManager.Shared.HuixinAuthToken;
        if (!string.IsNullOrWhiteSpace(token))
        {
            var (firstData, firstErr, isConfigErr) = await ExecuteFeeQueryAsync(token!, generation);
            if (!IsCurrentGeneration(generation)) return (null, null);
            if (firstData != null)
            {
                return (firstData, null);
            }

            // Token 可能失效，尝试通过已保存学号密码静默重新登录
            var (newToken, loginErr) = await ObtainHuiXinTokenAsync();
            if (!IsCurrentGeneration(generation)) return (null, null);
            if (!string.IsNullOrWhiteSpace(newToken))
            {
                var (retryData, retryErr, _) = await ExecuteFeeQueryAsync(newToken!, generation);
                if (retryData != null)
                    return (retryData, null);
                return (null, isConfigErr && !string.IsNullOrEmpty(firstErr) ? firstErr : retryErr);
            }

            return (null, isConfigErr && !string.IsNullOrEmpty(firstErr) ? firstErr : (loginErr ?? firstErr));
        }
        else
        {
            var (newToken, loginErr) = await ObtainHuiXinTokenAsync();
            if (!IsCurrentGeneration(generation)) return (null, null);
            if (string.IsNullOrWhiteSpace(newToken))
            {
                return (null, loginErr ?? "慧新易校授权失败，请核对学号与密码");
            }
            var (data, err, _) = await ExecuteFeeQueryAsync(newToken!, generation);
            return (data, err);
        }
    }

    public void ObtainHuiXinToken(Action<string?, string?>? completion)
    {
        _ = Task.Run(async () =>
        {
            var (token, err) = await ObtainHuiXinTokenAsync();
            if (completion != null)
            {
                AppEvents.InvokeOnUI(() => completion(token, err));
            }
        });
    }

    /// <summary>新版慧新易校通过服务端安全键盘接收 6 位校园卡密码。</summary>
    public async Task<(string? Token, string? ErrorMessage)> ObtainHuiXinTokenAsync()
    {
        var username = (SettingsManager.Shared.PortalUsername ?? string.Empty).Trim();
        var portalPwd = (SettingsManager.Shared.PortalPassword ?? string.Empty).Trim();
        var casPwd = (SettingsManager.Shared.CasPassword ?? string.Empty).Trim();

        var candidates = new List<string>();
        if (IsHuiXinCardPassword(portalPwd))
            candidates.Add(portalPwd);
        if (IsHuiXinCardPassword(casPwd) && !candidates.Contains(casPwd))
            candidates.Add(casPwd);

        if (string.IsNullOrEmpty(username))
            return (null, "尚未配置慧新易校学号");
        if (candidates.Count == 0)
            return (null, "慧新易校已改为安全键盘登录，需要 6 位数字的校园卡密码；请在设置中填写该密码");

        for (int index = 0; index < candidates.Count; index++)
        {
            var password = candidates[index];
            var (keyboard, keyboardError) = await FetchHuiXinSecureKeyboardAsync();
            if (keyboard == null)
                return (null, keyboardError);

            var mappedPassword = MapHuiXinCardPassword(password, keyboard);
            if (mappedPassword == null)
                return (null, "慧新易校安全键盘数据无效");

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "http://121.251.19.62/berserker-auth/oauth/token");
                var oauthClientCredentials = "mobile_service_platform:mobile_service_platform_secret";
                var basicAuthorization = Convert.ToBase64String(Encoding.UTF8.GetBytes(oauthClientCredentials));
                req.Headers.TryAddWithoutValidation(
                    "Authorization",
                    $"Basic {basicAuthorization}");
                var body = $"username={EncodeFormField(username)}&password={EncodeFormField(mappedPassword)}&grant_type=password&logintype=snoNew";
                req.Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");

                using var resp = await _httpClient.SendAsync(req);
                var respText = await resp.Content.ReadAsStringAsync();

                if (resp.IsSuccessStatusCode)
                {
                    string? accessToken = null;
                    try
                    {
                        using var doc = JsonDocument.Parse(respText);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                            doc.RootElement.TryGetProperty("access_token", out var tokenElem) &&
                            tokenElem.ValueKind == JsonValueKind.String)
                        {
                            accessToken = tokenElem.GetString();
                        }
                    }
                    catch (JsonException) { }

                    if (!string.IsNullOrWhiteSpace(accessToken))
                    {
                        var normalizedToken = NormalizeSynjonesAuthHeader(accessToken);
                        if (string.Equals((SettingsManager.Shared.PortalUsername ?? string.Empty).Trim(), username, StringComparison.Ordinal))
                        {
                            SettingsManager.Shared.HuixinAuthToken = normalizedToken;
                            SettingsManager.Shared.Save();
                            return (normalizedToken, null);
                        }
                        return (null, "账号已切换，已丢弃过期慧新易校令牌");
                    }

                    return (null, "慧新易校授权失败，请核对学号与 6 位数字校园卡密码");
                }

                var (errorCode, serverMessage) = ReadHuiXinOAuthError(respText);
                if (!string.IsNullOrEmpty(serverMessage))
                {
                    serverMessage = serverMessage
                        .Replace(username, "[账号]", StringComparison.Ordinal)
                        .Replace(password, "[密码]", StringComparison.Ordinal);
                    if (serverMessage.Length > 120)
                        serverMessage = serverMessage[..120];
                }

                var errorMessage = FormatHuiXinOAuthError((int)resp.StatusCode, errorCode, serverMessage);
                if (index + 1 < candidates.Count &&
                    (string.IsNullOrEmpty(errorCode) || errorCode == "invalid_grant"))
                {
                    continue;
                }
                return (null, errorMessage);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        return (null, "慧新易校授权失败，请核对学号与 6 位数字校园卡密码");
    }

    public static string NormalizeSynjonesAuthHeader(string token)
    {
        var trimmed = (token ?? string.Empty).Trim();
        return trimmed.StartsWith("bearer ", StringComparison.OrdinalIgnoreCase)
            ? trimmed[7..].Trim()
            : trimmed;
    }

    private static bool IsHuiXinCardPassword(string password)
    {
        return password.Length == 6 && password.All(c => c >= '0' && c <= '9');
    }

    private async Task<(HuiXinSecureKeyboard? Keyboard, string? ErrorMessage)> FetchHuiXinSecureKeyboardAsync()
    {
        try
        {
            using var response = await _httpClient.GetAsync("http://121.251.19.62/berserker-secure/keyboard?order=0");
            var responseText = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                return (null, $"获取慧新易校安全键盘失败 (HTTP {(int)response.StatusCode})");

            var parsed = JsonSerializer.Deserialize<HuiXinSecureKeyboardResponse>(responseText, JsonOptions);
            if (parsed?.Data == null ||
                string.IsNullOrWhiteSpace(parsed.Data.Uuid) ||
                string.IsNullOrEmpty(parsed.Data.NumberKeyboard) ||
                new StringInfo(parsed.Data.NumberKeyboard).LengthInTextElements < 10)
            {
                return (null, "慧新易校安全键盘响应无效");
            }

            return (parsed.Data, null);
        }
        catch (Exception ex)
        {
            return (null, $"获取慧新易校安全键盘失败：{ex.Message}");
        }
    }

    private static string? MapHuiXinCardPassword(string password, HuiXinSecureKeyboard keyboard)
    {
        if (!IsHuiXinCardPassword(password) || string.IsNullOrWhiteSpace(keyboard.Uuid) ||
            string.IsNullOrEmpty(keyboard.NumberKeyboard))
        {
            return null;
        }

        var keys = new List<string>();
        var enumerator = StringInfo.GetTextElementEnumerator(keyboard.NumberKeyboard);
        while (enumerator.MoveNext())
            keys.Add(enumerator.GetTextElement());
        if (keys.Count < 10)
            return null;

        var mapped = string.Concat(password.Select(digit => keys[digit - '0']));
        return mapped + "$1$" + keyboard.Uuid;
    }

    private static (string? ErrorCode, string? ServerMessage) ReadHuiXinOAuthError(string responseText)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseText);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return (null, null);

            var root = doc.RootElement;
            string? errorCode = root.TryGetProperty("error", out var errorElem) && errorElem.ValueKind == JsonValueKind.String
                ? errorElem.GetString()
                : null;
            foreach (var key in new[] { "error_description", "message", "msg" })
            {
                if (root.TryGetProperty(key, out var messageElem) && messageElem.ValueKind == JsonValueKind.String)
                {
                    var message = messageElem.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(message))
                        return (errorCode, message);
                }
            }
            return (errorCode, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string FormatHuiXinOAuthError(int statusCode, string? errorCode, string? serverMessage)
    {
        var detail = string.IsNullOrWhiteSpace(serverMessage) ? string.Empty : $"：{serverMessage}";
        return errorCode switch
        {
            "invalid_grant" => $"慧新易校拒绝了学号或校园卡密码 (invalid_grant){detail}",
            "invalid_client" => $"慧新易校拒绝了应用认证 (invalid_client)，授权配置可能已变更{detail}",
            "unauthorized_client" => $"慧新易校不允许当前应用使用此授权方式 (unauthorized_client){detail}",
            "unsupported_grant_type" => $"慧新易校不再接受当前密码授权方式 (unsupported_grant_type){detail}",
            "invalid_request" => $"慧新易校拒绝了授权请求参数 (invalid_request){detail}",
            not null => $"慧新易校授权请求失败 (HTTP {statusCode}, {errorCode}){detail}",
            _ => $"慧新易校授权请求失败 (HTTP {statusCode}){detail}"
        };
    }

    private async Task<(ElectricityData? Data, string? ErrorMessage, bool IsRoomConfigError)> ExecuteFeeQueryAsync(string token, int generation)
    {
        var campus = SettingsManager.Shared.DormCampus ?? "宣城校区";
        var building = SettingsManager.Shared.DormBuilding ?? string.Empty;
        var room = SettingsManager.Shared.DormRoom ?? string.Empty;
        var endNumber = SettingsManager.Shared.DormEndNumber ?? "11";

        var authHeader = NormalizeSynjonesAuthHeader(token);

        var formParams = new Dictionary<string, string>();
        bool isXuancheng = campus.Contains("宣城") || campus.Equals("xuancheng", StringComparison.OrdinalIgnoreCase);
        if (isXuancheng)
        {
            formParams["feeitemid"] = "414";
            formParams["type"] = "IEC";
            var cleanBuilding = new string(building.Where(char.IsDigit).ToArray());
            var cleanRoom = new string(room.Where(char.IsDigit).ToArray());
            var cleanEnd = new string(endNumber.Where(char.IsDigit).ToArray());

            string roomCode;
            if (cleanRoom.StartsWith("30") && cleanRoom.Length == 9)
            {
                roomCode = cleanRoom;
            }
            else
            {
                int bNum = int.TryParse(cleanBuilding, out var bParsed) ? bParsed : 0;
                string bStr = bNum.ToString("D2", CultureInfo.InvariantCulture);
                int rNum = int.TryParse(cleanRoom, out var rParsed) ? rParsed : 0;
                string rStr = cleanRoom.Length >= 3 ? cleanRoom : rNum.ToString("D3", CultureInfo.InvariantCulture);
                string suffix = string.IsNullOrEmpty(cleanEnd) ? "11" : cleanEnd;
                roomCode = $"30{bStr}{rStr}{suffix}";
            }
            formParams["room"] = roomCode;
        }
        else
        {
            formParams["feeitemid"] = "408";
            formParams["type"] = "IEC";
            formParams["campus"] = "1sh";
            formParams["level"] = "1";
            formParams["building"] = building;
            formParams["room"] = room;
        }

        var bodyString = string.Join("&", formParams.Select(kv => $"{kv.Key}={EncodeFormField(kv.Value)}"));

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "http://121.251.19.62/charge/feeitem/getThirdData");
            req.Headers.TryAddWithoutValidation("synjones-auth", authHeader);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15");
            req.Content = new StringContent(bodyString, Encoding.UTF8, "application/x-www-form-urlencoded");

            using var resp = await _httpClient.SendAsync(req);
            int statusCode = (int)resp.StatusCode;
            if (statusCode == 401 || statusCode == 403)
            {
                if (IsCurrentGeneration(generation) &&
                    string.Equals(NormalizeSynjonesAuthHeader(SettingsManager.Shared.HuixinAuthToken ?? string.Empty), authHeader, StringComparison.Ordinal))
                {
                    SettingsManager.Shared.HuixinAuthToken = null;
                    SettingsManager.Shared.Save();
                }
                return (null, "登录凭据已过期", false);
            }

            var respBytes = await resp.Content.ReadAsByteArrayAsync();
            var respText = Encoding.UTF8.GetString(respBytes);

            using var doc = JsonDocument.Parse(respText);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, "服务器响应格式非 JSON", false);
            }

            if (root.TryGetProperty("code", out var codeElem) &&
                codeElem.ValueKind == JsonValueKind.Number &&
                codeElem.TryGetInt32(out int jsonCode) &&
                (jsonCode == 401 || jsonCode == 403))
            {
                if (IsCurrentGeneration(generation) &&
                    string.Equals(NormalizeSynjonesAuthHeader(SettingsManager.Shared.HuixinAuthToken ?? string.Empty), authHeader, StringComparison.Ordinal))
                {
                    SettingsManager.Shared.HuixinAuthToken = null;
                    SettingsManager.Shared.Save();
                }
                return (null, "登录凭据已过期", false);
            }

            string? defaultMsg = root.TryGetProperty("msg", out var msgElem) && msgElem.ValueKind == JsonValueKind.String
                ? msgElem.GetString()
                : null;

            if (statusCode < 200 || statusCode >= 300)
                return (null, defaultMsg ?? $"电费服务请求失败 (HTTP {statusCode})", false);

            if (!TryGetFeeShowData(root, out var showDataElem))
            {
                return (null, defaultMsg ?? "未能获取到电费详情，请核对楼栋与寝室号配置", true);
            }

            var stringMap = new Dictionary<string, string>();
            double? parsedBalance = null;
            double? parsedKWh = null;

            foreach (var prop in showDataElem.EnumerateObject())
            {
                var k = prop.Name;
                var vStr = JsonElementToString(prop.Value);
                stringMap[k] = vStr;

                // 精准提取剩余金额：必须截取 "剩余金额" 后方的子字符串进行正则数字匹配，严防把房间号 (300731511) 误识别为金额
                if (vStr.Contains("剩余金额"))
                {
                    var parts = vStr.Split(new[] { "剩余金额" }, StringSplitOptions.None);
                    var afterKeyword = parts.LastOrDefault() ?? string.Empty;
                    if (TryExtractDouble(afterKeyword, out double val))
                    {
                        parsedBalance = Math.Round(val * 100.0) / 100.0;
                    }
                }
                else if (k.Contains("剩余金额") || k.Contains("余额"))
                {
                    if (TryExtractDouble(vStr, out double val))
                    {
                        parsedBalance = Math.Round(val * 100.0) / 100.0;
                    }
                }

                // 精准提取剩余电量
                if (vStr.Contains("剩余电量"))
                {
                    var parts = vStr.Split(new[] { "剩余电量" }, StringSplitOptions.None);
                    var afterKeyword = parts.LastOrDefault() ?? string.Empty;
                    if (TryExtractDouble(afterKeyword, out double val))
                    {
                        parsedKWh = val;
                    }
                }
                else if (k.Contains("剩余电量") || k.Contains("度"))
                {
                    if (TryExtractDouble(vStr, out double val))
                    {
                        parsedKWh = val;
                    }
                }
            }

            if (parsedBalance == null && parsedKWh == null)
            {
                var detailHint = stringMap.Values.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
                var msg = detailHint ?? defaultMsg ?? "未能解析到有效电费数据，请核对楼栋、房间号及端口配置";
                return (null, msg, true);
            }

            if (parsedKWh == null && parsedBalance.HasValue)
            {
                parsedKWh = Math.Round((parsedBalance.Value / 0.58) * 10.0) / 10.0;
            }

            var elecData = new ElectricityData
            {
                Campus = campus,
                Building = building,
                Room = room,
                EndNumber = endNumber,
                BalanceRMB = parsedBalance,
                RemainingKWh = parsedKWh,
                LastUpdated = CourseCalendarHelper.BeijingNow,
                RawDetails = stringMap
            };

            AppEvents.InvokeOnUI(() =>
            {
                // 迟到响应保护：切号/改配置后不再落库、不再写历史
                if (!IsCurrentGeneration(generation))
                {
                    return;
                }

                SaveCachedData(elecData);
                if (elecData.BalanceRMB.HasValue)
                {
                    CampusHistoryManager.Shared.RecordElectricity(elecData.BalanceRMB.Value, elecData.RemainingKWh);
                }
                CheckLowBalanceWarning(elecData);
                AppEvents.RaiseDormElectricityUpdated();
            });

            return (elecData, null, false);
        }
        catch (Exception ex)
        {
            return (null, ex.Message, false);
        }
    }

    private void CheckLowBalanceWarning(ElectricityData data)
    {
        if (!data.BalanceRMB.HasValue)
            return;

        double bal = data.BalanceRMB.Value;
        double threshold = SettingsManager.Shared.ElectricityLowWarningThreshold;
        if (bal < threshold)
        {
            string today = CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow);
            if (SettingsManager.Shared.LastNotifiedLowElectricityDate != today)
            {
                SettingsManager.Shared.LastNotifiedLowElectricityDate = today;
                SettingsManager.Shared.Save();
                var roomLabel = string.IsNullOrWhiteSpace(SettingsManager.Shared.DormRoomName)
                    ? data.FormattedRoom
                    : SettingsManager.Shared.DormRoomName;
                NotificationHelper.Send(
                    "⚠️ 宿舍电费不足预警",
                    $"{roomLabel} 电费仅剩 {data.DisplayBalance}，低于预警线 ({threshold:F0}元)，请及时充值以免断电！",
                    "electricity_low_warning");
            }
        }
    }

    public void FetchSchoolNetInfoFromHuiXin(Action<string?, string?>? completion)
    {
        _ = Task.Run(async () =>
        {
            var (flow, balance) = await FetchSchoolNetInfoFromHuiXinAsync();
            if (completion != null)
            {
                AppEvents.InvokeOnUI(() => completion(flow, balance));
            }
        });
    }

    /// <summary>
    /// 离线/校外模式下通过慧新易校查询校园网流量与余额 (feeitemid=417)
    /// </summary>
    public async Task<(string? Flow, string? Balance)> FetchSchoolNetInfoFromHuiXinAsync()
    {
        var token = SettingsManager.Shared.HuixinAuthToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            var (newToken, _) = await ObtainHuiXinTokenAsync();
            if (string.IsNullOrWhiteSpace(newToken))
                return (null, null);
            return await QuerySchoolNetHuiXinInternalAsync(newToken!, allowRetry: false);
        }

        return await QuerySchoolNetHuiXinInternalAsync(token!, allowRetry: true);
    }

    private async Task<(string? Flow, string? Balance)> QuerySchoolNetHuiXinInternalAsync(string token, bool allowRetry)
    {
        try
        {
            var authHeader = NormalizeSynjonesAuthHeader(token);

            using var req = new HttpRequestMessage(HttpMethod.Post, "http://121.251.19.62/charge/feeitem/getThirdData");
            req.Headers.TryAddWithoutValidation("synjones-auth", authHeader);
            req.Content = new StringContent("feeitemid=417&type=IEC&level=0", Encoding.UTF8, "application/x-www-form-urlencoded");

            using var resp = await _httpClient.SendAsync(req);
            int httpStatus = (int)resp.StatusCode;
            var respText = await resp.Content.ReadAsStringAsync();

            JsonDocument? doc = null;
            int? jsonCode = null;
            try
            {
                doc = JsonDocument.Parse(respText);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("code", out var cElem) &&
                    cElem.ValueKind == JsonValueKind.Number &&
                    cElem.TryGetInt32(out int cVal))
                {
                    jsonCode = cVal;
                }
            }
            catch { }

            using (doc)
            {
                if (httpStatus == 401 || httpStatus == 403 || jsonCode == 401 || jsonCode == 403)
                {
                    if (string.Equals(NormalizeSynjonesAuthHeader(SettingsManager.Shared.HuixinAuthToken ?? string.Empty), authHeader, StringComparison.Ordinal))
                    {
                        SettingsManager.Shared.HuixinAuthToken = null;
                        SettingsManager.Shared.Save();
                    }
                    if (allowRetry)
                    {
                        var (newToken, _) = await ObtainHuiXinTokenAsync();
                        if (!string.IsNullOrWhiteSpace(newToken))
                            return await QuerySchoolNetHuiXinInternalAsync(newToken!, allowRetry: false);
                    }
                    return (null, null);
                }

                if (httpStatus < 200 || httpStatus >= 300)
                    return (null, null);

                if (doc == null ||
                    doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !TryGetFeeShowData(doc.RootElement, out var showDataElem))
                {
                    return (null, null);
                }

                string? rawFlow = TryGetShowDataString(showDataElem, "本期已使用流量")
                    ?? TryGetShowDataString(showDataElem, "已使用流量")
                    ?? TryGetShowDataString(showDataElem, "已用流量");
                string? rawFee = TryGetShowDataString(showDataElem, "储值余额")
                    ?? TryGetShowDataString(showDataElem, "账户余额")
                    ?? TryGetShowDataString(showDataElem, "余额");

                if (rawFlow == null || rawFee == null)
                {
                    foreach (var prop in showDataElem.EnumerateObject())
                    {
                        if (rawFlow == null && (prop.Name.Contains("已使用流量") || prop.Name.Contains("已用流量")))
                            rawFlow = JsonElementToString(prop.Value);
                        else if (rawFee == null && prop.Name.Contains("余额"))
                            rawFee = JsonElementToString(prop.Value);
                    }
                }

                string? cleanFlow = rawFlow?.Split('（', '(').FirstOrDefault()?.Trim();
                if (!string.IsNullOrEmpty(cleanFlow) &&
                    double.TryParse(cleanFlow, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
                {
                    cleanFlow = $"{cleanFlow} M";
                }

                string? cleanFee = rawFee?.Split('（', '(').FirstOrDefault()?.Trim();
                if (!string.IsNullOrEmpty(cleanFee))
                {
                    var numPart = cleanFee.Replace("元", "").Trim();
                    if (double.TryParse(numPart, NumberStyles.Any, CultureInfo.InvariantCulture, out double feeVal))
                    {
                        cleanFee = $"{feeVal:F2} 元";
                    }
                }

                return (cleanFlow, cleanFee);
            }
        }
        catch
        {
            return (null, null);
        }
    }

    private static string? TryGetShowDataString(JsonElement showData, string key)
    {
        if (showData.TryGetProperty(key, out var elem))
            return JsonElementToString(elem);
        return null;
    }

    private static bool TryGetFeeShowData(JsonElement root, out JsonElement showData)
    {
        showData = default;
        if (root.ValueKind != JsonValueKind.Object)
            return false;

        if (root.TryGetProperty("map", out var map) &&
            map.ValueKind == JsonValueKind.Object &&
            map.TryGetProperty("showData", out showData) &&
            showData.ValueKind == JsonValueKind.Object)
        {
            return true;
        }

        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            if (data.TryGetProperty("showData", out showData) && showData.ValueKind == JsonValueKind.Object)
                return true;
            showData = data;
            return true;
        }

        return false;
    }

    internal static string JsonElementToString(JsonElement elem)
    {
        return elem.ValueKind switch
        {
            JsonValueKind.String => elem.GetString() ?? string.Empty,
            JsonValueKind.Number => elem.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => elem.GetRawText()
        };
    }

    private static bool TryExtractDouble(string text, out double value)
    {
        var m = Regex.Match(text, @"-?[0-9]+(?:\.[0-9]+)?");
        if (m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return true;
        value = 0;
        return false;
    }

    internal static string EncodeFormField(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;
        return Uri.EscapeDataString(input);
    }
}

public sealed class CampusCardService
{
    public static CampusCardService Shared { get; } = new CampusCardService();

    public CampusCardData? LatestData { get; private set; }

    private readonly string _cacheFilePath;
    private readonly HttpClient _httpClient;
    private readonly object _generationLock = new();
    private int _requestGeneration;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private CampusCardService()
    {
        var appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _cacheFilePath = Path.Combine(appData, "campus_card_cache.json");

        var handler = new HttpClientHandler
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _httpClient = new HttpClient(new WebVPNQueryHandler(handler))
        {
            Timeout = TimeSpan.FromSeconds(12)
        };

        LoadCachedData();
    }

    private void LoadCachedData()
    {
        try
        {
            // 归属校验：切号后不得读取上一账号的卡余额与流水
            if (!AccountScope.IsOwnedByCurrentAccount(_cacheFilePath))
                return;

            var json = File.ReadAllText(_cacheFilePath, Encoding.UTF8);
            var cached = JsonSerializer.Deserialize<CampusCardData>(json, JsonOptions);
            if (cached != null)
            {
                LatestData = cached;
            }
        }
        catch
        {
            // Ignore malformed cache
        }
    }

    private void SaveCachedData(CampusCardData data)
    {
        LatestData = data;
        try
        {
            var json = JsonSerializer.Serialize(data, JsonOptions);
            AtomicFile.WriteAllText(_cacheFilePath, json, Encoding.UTF8);
            AccountScope.Stamp(_cacheFilePath);
        }
        catch
        {
            // Ignore IO errors
        }
    }

    public void ClearCache()
    {
        CancelPendingRequests();
        LatestData = null;
        AccountScope.Clear(_cacheFilePath);

        AppEvents.InvokeOnUI(AppEvents.RaiseCampusCardUpdated);
    }

    /// <summary>
    /// 账号切换时调用：让所有在途请求失效，避免旧账号的余额与流水被写入新账号缓存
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

    public void FetchData(Action<CampusCardData?, string?>? completion = null)
    {
        _ = Task.Run(async () =>
        {
            var (data, err) = await FetchDataAsync();
            if (completion != null)
            {
                AppEvents.InvokeOnUI(() => completion(data, err));
            }
        });
    }

    /// <summary>
    /// 拉取校园卡余额与近期消费账单（自动复用或静默获取慧新易校 Token）
    /// </summary>
    public async Task<(CampusCardData? Data, string? ErrorMessage)> FetchDataAsync()
    {
        int generation = BeginRequestGeneration();
        var (data, err) = await FetchDataCoreAsync(generation);
        if (!IsCurrentGeneration(generation))
        {
            return (null, null);
        }
        return (data, err);
    }

    private async Task<(CampusCardData? Data, string? ErrorMessage)> FetchDataCoreAsync(int generation)
    {
        var token = SettingsManager.Shared.HuixinAuthToken;
        if (!string.IsNullOrWhiteSpace(token))
        {
            return await ExecuteCardQueryAsync(token!, allowRetry: true, generation: generation);
        }

        var (newToken, loginErr) = await ElectricityService.Shared.ObtainHuiXinTokenAsync();
        if (!IsCurrentGeneration(generation)) return (null, null);
        if (string.IsNullOrWhiteSpace(newToken))
        {
            return (null, loginErr ?? "慧新易校授权失败，请核对学号与密码");
        }

        return await ExecuteCardQueryAsync(newToken!, allowRetry: false, generation: generation);
    }

    private async Task<(CampusCardData? Data, string? ErrorMessage)> ExecuteCardQueryAsync(string token, bool allowRetry, int generation)
    {
        var authHeader = ElectricityService.NormalizeSynjonesAuthHeader(token);

        try
        {
            using var cardReq = new HttpRequestMessage(HttpMethod.Get, "http://121.251.19.62/berserker-app/ykt/tsm/queryCard");
            cardReq.Headers.TryAddWithoutValidation("synjones-auth", authHeader);
            cardReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15");

            using var resp = await _httpClient.SendAsync(cardReq);
            int httpStatus = (int)resp.StatusCode;
            var respText = await resp.Content.ReadAsStringAsync();

            JsonDocument? doc = null;
            int jsonCode = httpStatus;
            try
            {
                doc = JsonDocument.Parse(respText);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("code", out var cElem) &&
                    cElem.ValueKind == JsonValueKind.Number &&
                    cElem.TryGetInt32(out int cVal))
                {
                    jsonCode = cVal;
                }
            }
            catch { }

            using (doc)
            {
                if (httpStatus == 401 || httpStatus == 403 || jsonCode == 401 || jsonCode == 403)
                {
                    if (IsCurrentGeneration(generation) &&
                        string.Equals(ElectricityService.NormalizeSynjonesAuthHeader(SettingsManager.Shared.HuixinAuthToken ?? string.Empty), authHeader, StringComparison.Ordinal))
                    {
                        SettingsManager.Shared.HuixinAuthToken = null;
                        SettingsManager.Shared.Save();
                    }
                    if (!IsCurrentGeneration(generation)) return (null, null);
                    if (allowRetry)
                    {
                        var (newToken, retryErr) = await ElectricityService.Shared.ObtainHuiXinTokenAsync();
                        if (!IsCurrentGeneration(generation)) return (null, null);
                        if (!string.IsNullOrWhiteSpace(newToken))
                        {
                            return await ExecuteCardQueryAsync(newToken!, allowRetry: false, generation: generation);
                        }
                        return (null, retryErr ?? "慧新易校授权已过期，请核对学号与密码");
                    }
                    return (null, "慧新易校授权已过期，请核对学号与密码");
                }

                if (doc == null ||
                    doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("data", out var dataElem) ||
                    dataElem.ValueKind != JsonValueKind.Object ||
                    !dataElem.TryGetProperty("card", out var cardArrElem) ||
                    cardArrElem.ValueKind != JsonValueKind.Array ||
                    cardArrElem.GetArrayLength() == 0)
                {
                    return (null, "未能解析到校园一卡通账户信息");
                }

                var firstCard = cardArrElem[0];
                var account = GetJsonString(firstCard, "account") ?? string.Empty;
                var holderName = (GetJsonString(firstCard, "name") ?? string.Empty).Trim();
                var deptName = GetJsonString(firstCard, "department_name")?.Trim();
                int dbBalanceFen = GetJsonInt(firstCard, "db_balance") ?? 0;
                int unsettleFen = GetJsonInt(firstCard, "unsettle_amount") ?? 0;
                int lostFlag = GetJsonInt(firstCard, "lostflag") ?? 0;
                int freezeFlag = GetJsonInt(firstCard, "freezeflag") ?? 0;

                string statusText = lostFlag != 0 ? "已挂失" : (freezeFlag != 0 ? "已冻结" : "正常");
                double balanceRMB = dbBalanceFen / 100.0;
                double unsettleRMB = unsettleFen / 100.0;

                // 分页同步历史流水并与本地归档合并（对齐 macOS 端），避免接口分页上限或短暂失败缩短已有历史
                var fetchedTransactions = await FetchTransactionsAsync(authHeader, size: 150);
                var previousTransactions = LatestData != null && LatestData.CardAccount == account
                    ? (LatestData.Transactions ?? new List<CampusCardTransaction>())
                    : new List<CampusCardTransaction>();
                var transactions = MergeTransactions(previousTransactions.Concat(fetchedTransactions));

                var cardData = new CampusCardData
                {
                    CardAccount = account,
                    HolderName = holderName,
                    DepartmentName = deptName ?? string.Empty,
                    BalanceRMB = balanceRMB,
                    UnsettleAmountRMB = unsettleRMB,
                    CardStatusText = statusText,
                    IsFrozenOrLost = lostFlag != 0 || freezeFlag != 0,
                    Transactions = transactions,
                    LastUpdated = CourseCalendarHelper.BeijingNow
                };

                AppEvents.InvokeOnUI(() =>
                {
                    if (!IsCurrentGeneration(generation))
                    {
                        return;
                    }

                    SaveCachedData(cardData);
                    CheckLowBalanceAndBudgetWarning(cardData);
                    _ = CountDownTodoSyncService.Shared.AutoSyncIfEnabledAsync(cardData);
                    AppEvents.RaiseCampusCardUpdated();
                });

                return (cardData, null);
            }
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// 分页拉取全部消费流水（对齐 macOS 端：最多 100 页，按接口总页数/总量提前结束）。
    /// </summary>
    private async Task<List<CampusCardTransaction>> FetchTransactionsAsync(string authHeader, int size)
    {
        const int maximumPages = 100;
        var accumulated = new List<CampusCardTransaction>();
        for (int page = 1; page <= maximumPages; page++)
        {
            var (records, reachedEnd) = await FetchTransactionPageAsync(authHeader, page, size, accumulated.Count);
            accumulated.AddRange(records);
            if (reachedEnd) break;
        }
        return MergeTransactions(accumulated);
    }

    private async Task<(List<CampusCardTransaction> Records, bool ReachedEnd)> FetchTransactionPageAsync(
        string authHeader, int page, int size, int alreadyFetched)
    {
        var list = new List<CampusCardTransaction>();
        try
        {
            var url = $"http://121.251.19.62/berserker-search/search/personal/turnover?current={page}&size={size}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("synjones-auth", authHeader);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15");

            using var resp = await _httpClient.SendAsync(req);
            var respText = await resp.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(respText) || (!respText.TrimStart().StartsWith("{") && !respText.TrimStart().StartsWith("[")))
            {
                // 后续页失败：保留已取到的记录
                return (list, true);
            }

            JsonDocument? doc = null;
            try
            {
                doc = JsonDocument.Parse(respText);
            }
            catch (JsonException)
            {
                return (list, true);
            }

            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("data", out var dataElem) ||
                    dataElem.ValueKind != JsonValueKind.Object)
                {
                    return (list, true);
                }

                bool hasRecords = dataElem.TryGetProperty("records", out var recordsElem)
                                  && recordsElem.ValueKind == JsonValueKind.Array;
                if (!hasRecords)
                {
                    return (list, true);
                }

                int pageRecordCount = 0;
                foreach (var rec in recordsElem.EnumerateArray())
                {
                    var resume = GetJsonString(rec, "resume") ?? "校园卡交易";
                    var turnoverType = GetJsonString(rec, "turnoverType") ?? "消费";
                    var jnTimeStr = GetJsonString(rec, "jndatetimeStr")
                        ?? GetJsonString(rec, "effectdateStr")
                        ?? string.Empty;
                    int tranAmtFen = GetJsonInt(rec, "tranamt") ?? 0;
                    int? cardBalFen = GetJsonInt(rec, "cardBalance");

                    // orderId 可能为数字、空串或缺失，退化用稳定复合键，避免跨页去重时错配
                    var rawOrderId = GetJsonString(rec, "orderId")?.Trim();
                    var orderId = !string.IsNullOrEmpty(rawOrderId)
                        ? rawOrderId!
                        : $"tx-{jnTimeStr}|{resume}|{turnoverType}|{tranAmtFen}|{cardBalFen ?? -1}";

                    double amountRMB = Math.Abs(tranAmtFen) / 100.0;
                    double? balAfterRMB = cardBalFen.HasValue ? cardBalFen.Value / 100.0 : null;

                    list.Add(new CampusCardTransaction
                    {
                        Id = orderId,
                        MerchantName = resume,
                        AmountRMB = amountRMB,
                        BalanceAfterRMB = balAfterRMB,
                        TurnoverType = turnoverType,
                        DateTimeString = jnTimeStr
                    });
                    pageRecordCount++;
                }

                int? total = GetJsonInt(dataElem, "total");
                int? totalPages = GetJsonInt(dataElem, "pages");
                bool reachedTotal = total.HasValue && alreadyFetched + pageRecordCount >= total.Value;
                bool reachedPageCount = totalPages.HasValue && page >= totalPages.Value;
                bool reachedEnd = pageRecordCount == 0 || pageRecordCount < size || reachedTotal || reachedPageCount;

                return (list, reachedEnd);
            }
        }
        catch
        {
            // Ignore transaction fetch errors so card balance still succeeds
            return (list, true);
        }
    }

    /// <summary>
    /// 按稳定 ID 去重并按时间倒序合并流水（对齐 macOS 端 mergeTransactions）。
    /// </summary>
    private static List<CampusCardTransaction> MergeTransactions(IEnumerable<CampusCardTransaction> transactions)
    {
        var byId = new Dictionary<string, CampusCardTransaction>();
        int index = 0;
        foreach (var tx in transactions)
        {
            var stableId = string.IsNullOrEmpty(tx.Id)
                ? $"{tx.DateTimeString}|{tx.MerchantName}|{tx.AmountRMB}|{index}"
                : tx.Id;
            byId[stableId] = tx;
            index++;
        }

        return byId.Values
            .OrderByDescending(t => t.DateTimeString, StringComparer.Ordinal)
            .ThenByDescending(t => t.Id, StringComparer.Ordinal)
            .ToList();
    }

    private void CheckLowBalanceAndBudgetWarning(CampusCardData data)
    {
        double threshold = SettingsManager.Shared.CampusCardLowWarningThreshold;
        string todayStr = CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow);

        if (data.BalanceRMB < threshold && SettingsManager.Shared.LastNotifiedLowCardBalanceDate != todayStr)
        {
            SettingsManager.Shared.LastNotifiedLowCardBalanceDate = todayStr;
            SettingsManager.Shared.Save();
            NotificationHelper.Send(
                "💳 校园一卡通余额不足预警",
                $"当前卡内余额仅剩 {data.DisplayBalance}，已低于预警线 ({threshold:F0}元)，去食堂或超市前请记得在慧新易校或支付宝充值！",
                "campus_card_low_warning");
        }
    }

    private static string? GetJsonString(JsonElement obj, string propName)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(propName, out var val))
        {
            if (val.ValueKind == JsonValueKind.String)
                return val.GetString();
            if (val.ValueKind == JsonValueKind.Number)
                return val.GetRawText();
        }
        return null;
    }

    private static int? GetJsonInt(JsonElement obj, string propName)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(propName, out var val))
        {
            if (val.ValueKind == JsonValueKind.Number)
            {
                if (val.TryGetInt32(out int i))
                    return i;
                if (val.TryGetDouble(out double d))
                    return (int)d;
            }
            else if (val.ValueKind == JsonValueKind.String &&
                     double.TryParse(val.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double ds))
            {
                return (int)ds;
            }
        }
        return null;
    }
}
