using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Cad.Contracts.Common
{
    public sealed class SupabaseSessionInfo
    {
        public string Email { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public string AccessToken { get; set; } = string.Empty;
        public string RefreshToken { get; set; } = string.Empty;
        public long AccessTokenExpiresAtUnix { get; set; }
        public string DeviceId { get; set; } = string.Empty;
        public string LicenseExpiresAt { get; set; } = string.Empty;
        public DateTime LastOnlineVerifiedAtUtc { get; set; }
        public string OfflineCookieSignature { get; set; } = string.Empty;
    }

    public sealed record SupabaseLicenseStatus(bool IsValid, string Email, string ExpiryDisplay, string Message, bool IsOfflineMode = false);

    /// <summary>
    /// Đăng nhập Google OAuth (PKCE) qua Supabase, khóa phiên 1 thiết bị và lưu cookie offline tối đa 3 ngày.
    /// </summary>
    public static class SupabaseLicenseClient
    {
        public const int MaxOfflineGraceDays = 3;
        public const string SupabaseUrl = "https://cgabicufiomerlziheec.supabase.co";
        public const string SupabasePublishableKey = "sb_publishable_HscKTwjklJCelQ1Ih90hGQ_7fhFK9qR";
        private static readonly byte[] CookieSecret =
            Encoding.UTF8.GetBytes("MCAD-OFFLINE-COOKIE-3DAY-KEY-7B2E9A41");

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

        public static string SessionFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MasterCAD", "supabase-session.json");

        public static string PortalUrlConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MasterCAD", "portal-url.txt");

        public static string GetWebPortalUrl()
        {
            try
            {
                if (File.Exists(PortalUrlConfigPath))
                {
                    string custom = File.ReadAllText(PortalUrlConfigPath).Trim();
                    if (Uri.TryCreate(custom, UriKind.Absolute, out _)) return custom;
                }
            }
            catch { }
            return "http://localhost:3000";
        }

        public static void OpenWebPortal()
        {
            Process.Start(new ProcessStartInfo(GetWebPortalUrl()) { UseShellExecute = true });
        }

        public static string GetHardwareDeviceId()
        {
            string raw = Environment.MachineName;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                string? guid = key?.GetValue("MachineGuid")?.ToString();
                if (!string.IsNullOrWhiteSpace(guid))
                    raw = $"{guid}|{Environment.MachineName}";
            }
            catch
            {
                // Fallback dùng MachineName + UserName nếu bị hạn chế đọc HKLM
                raw = $"{Environment.MachineName}|{Environment.UserName}";
            }

            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(hash, 0, 16);
        }

        public static SupabaseSessionInfo? LoadSession()
        {
            try
            {
                if (!File.Exists(SessionFilePath)) return null;
                return JsonSerializer.Deserialize<SupabaseSessionInfo>(File.ReadAllText(SessionFilePath));
            }
            catch
            {
                return null;
            }
        }

        public static void SaveSession(SupabaseSessionInfo session)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SessionFilePath)!);
            File.WriteAllText(SessionFilePath, JsonSerializer.Serialize(session, new JsonSerializerOptions { WriteIndented = true }));
        }

        public static void ClearLocalSession()
        {
            try { if (File.Exists(SessionFilePath)) File.Delete(SessionFilePath); } catch { }
        }

        public static async Task<SupabaseLicenseStatus> SignInWithPasswordAsync(string email, string password, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
                return new SupabaseLicenseStatus(false, "", "", "Vui lòng nhập đầy đủ Email và Mật khẩu.");

            string body = JsonSerializer.Serialize(new { email = email.Trim(), password });
            using var req = CreateSupabaseRequest(HttpMethod.Post, $"{SupabaseUrl}/auth/v1/token?grant_type=password", body);
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return new SupabaseLicenseStatus(false, email.Trim(), "", $"Sai email/mật khẩu hoặc chưa xác nhận tài khoản: {json}");

            var session = ParseTokenResponse(json);
            if (session == null || string.IsNullOrEmpty(session.AccessToken))
                return new SupabaseLicenseStatus(false, email.Trim(), "", "Không đọc được phiên đăng nhập từ Supabase.");

            var claim = await CallRpcAsync("claim_device_session", session.AccessToken,
                new { p_device_id = session.DeviceId, p_device_name = Environment.MachineName }, ct).ConfigureAwait(false);

            if (!claim.Allowed)
                return new SupabaseLicenseStatus(false, session.Email, "", claim.Message);

            session.LicenseExpiresAt = claim.ExpiryDisplay;
            StampOfflineCookie(session);
            SaveSession(session);
            return new SupabaseLicenseStatus(true, session.Email, claim.ExpiryDisplay, "Đăng nhập & kích hoạt thành công.");
        }

        public static async Task<SupabaseLicenseStatus> SignInWithGoogleAsync(CancellationToken ct = default)
        {
            int port = FindFreePort();
            string redirectUri = $"http://127.0.0.1:{port}/callback/";
            string verifier = CreateCodeVerifier();
            string challenge = CreateCodeChallenge(verifier);

            using var listener = new HttpListener();
            listener.Prefixes.Add(redirectUri);
            listener.Start();

            string authUrl =
                $"{SupabaseUrl}/auth/v1/authorize?provider=google" +
                $"&redirect_to={Uri.EscapeDataString(redirectUri)}" +
                $"&code_challenge={Uri.EscapeDataString(challenge)}" +
                $"&code_challenge_method=s256";

            Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

            using var reg = ct.Register(() => { try { listener.Stop(); } catch { } });
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return new SupabaseLicenseStatus(false, "", "", "Đã hủy đăng nhập Google.");
            }

            string? code = ctx.Request.QueryString["code"];
            string? errDesc = ctx.Request.QueryString["error_description"] ?? ctx.Request.QueryString["error"];

            string html = string.IsNullOrEmpty(code)
                ? "<html><body style='background:#13171F;color:#E06C75;font-family:Segoe UI;padding:40px;text-align:center'><h2>Đăng nhập thất bại</h2><p>Vui lòng quay lại Master CAD Suite.</p></body></html>"
                : "<html><body style='background:#13171F;color:#4EC9B0;font-family:Segoe UI;padding:40px;text-align:center'><h2>Đăng nhập Google thành công!</h2><p style='color:#E6EDF3'>Bạn có thể đóng tab này và quay lại cửa sổ Master CAD Suite.</p></body></html>";

            byte[] buf = Encoding.UTF8.GetBytes(html);
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.ContentLength64 = buf.Length;
            await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);
            ctx.Response.Close();
            listener.Stop();

            if (!string.IsNullOrEmpty(errDesc))
                return new SupabaseLicenseStatus(false, "", "", $"Google Auth lỗi: {errDesc}");
            if (string.IsNullOrEmpty(code))
                return new SupabaseLicenseStatus(false, "", "", "Không nhận được mã xác thực từ Google.");

            // Đổi PKCE code lấy Access Token + Refresh Token
            var tokenPayload = JsonSerializer.Serialize(new { auth_code = code, code_verifier = verifier });
            using var tokenReq = CreateSupabaseRequest(HttpMethod.Post, $"{SupabaseUrl}/auth/v1/token?grant_type=pkce", tokenPayload);
            using var tokenResp = await Http.SendAsync(tokenReq, ct).ConfigureAwait(false);
            string tokenJson = await tokenResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!tokenResp.IsSuccessStatusCode)
                return new SupabaseLicenseStatus(false, "", "", $"Lỗi xác thực Supabase: {tokenJson}");

            var session = ParseTokenResponse(tokenJson);
            if (session == null || string.IsNullOrEmpty(session.AccessToken))
                return new SupabaseLicenseStatus(false, "", "", "Không đọc được phiên đăng nhập từ Supabase.");

            // Chiếm quyền đăng nhập 1 thiết bị duy nhất
            var claim = await CallRpcAsync("claim_device_session", session.AccessToken,
                new { p_device_id = session.DeviceId, p_device_name = Environment.MachineName }, ct).ConfigureAwait(false);

            if (!claim.Allowed)
                return new SupabaseLicenseStatus(false, session.Email, "", claim.Message);

            session.LicenseExpiresAt = claim.ExpiryDisplay;
            StampOfflineCookie(session);
            SaveSession(session);
            return new SupabaseLicenseStatus(true, session.Email, claim.ExpiryDisplay, "Đăng nhập Google & kích hoạt thành công.");
        }

        public static async Task<SupabaseLicenseStatus> VerifySessionAsync(CancellationToken ct = default)
        {
            var session = LoadSession();
            if (session == null || string.IsNullOrEmpty(session.AccessToken))
                return new SupabaseLicenseStatus(false, "", "", "Chưa đăng nhập tài khoản Google.");

            string currentDevice = GetHardwareDeviceId();
            if (!string.Equals(session.DeviceId, currentDevice, StringComparison.Ordinal))
                return new SupabaseLicenseStatus(false, session.Email, "", "Tệp phiên không thuộc thiết bị này.");

            try
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (session.AccessTokenExpiresAtUnix > 0 && nowUnix >= session.AccessTokenExpiresAtUnix - 120)
                {
                    var refreshed = await RefreshTokenAsync(session.RefreshToken, currentDevice, ct).ConfigureAwait(false);
                    if (refreshed != null)
                    {
                        refreshed.LastOnlineVerifiedAtUtc = session.LastOnlineVerifiedAtUtc;
                        refreshed.OfflineCookieSignature = session.OfflineCookieSignature;
                        refreshed.LicenseExpiresAt = session.LicenseExpiresAt;
                        session = refreshed;
                        SaveSession(session);
                    }
                }

                var verify = await CallRpcAsync("verify_device_session", session.AccessToken,
                    new { p_device_id = currentDevice }, ct).ConfigureAwait(false);

                if (!verify.Allowed)
                    return new SupabaseLicenseStatus(false, session.Email, "", verify.Message);

                session.LicenseExpiresAt = verify.ExpiryDisplay;
                StampOfflineCookie(session);
                SaveSession(session);
                return new SupabaseLicenseStatus(true, session.Email, verify.ExpiryDisplay, "Hợp lệ.");
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                return ValidateOfflineCookie(session, currentDevice);
            }
        }

        private static void StampOfflineCookie(SupabaseSessionInfo session)
        {
            session.LastOnlineVerifiedAtUtc = DateTime.UtcNow;
            session.OfflineCookieSignature = ComputeCookieSig(session);
        }

        private static string ComputeCookieSig(SupabaseSessionInfo s)
        {
            string payload = $"{s.Email}|{s.DeviceId}|{s.LastOnlineVerifiedAtUtc.Ticks}|{s.LicenseExpiresAt}";
            using var hmac = new HMACSHA256(CookieSecret);
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }

        private static SupabaseLicenseStatus ValidateOfflineCookie(SupabaseSessionInfo session, string currentDevice)
        {
            if (session.LastOnlineVerifiedAtUtc == default || string.IsNullOrEmpty(session.OfflineCookieSignature))
                return new SupabaseLicenseStatus(false, session.Email, "", "Không có mạng và chưa có cookie xác thực offline.");

            string expected = ComputeCookieSig(session);
            byte[] a = Encoding.ASCII.GetBytes(session.OfflineCookieSignature);
            byte[] b = Encoding.ASCII.GetBytes(expected);
            if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
                return new SupabaseLicenseStatus(false, session.Email, "", "Cookie offline đã bị chỉnh sửa hoặc không hợp lệ.");

            if (!string.Equals(session.DeviceId, currentDevice, StringComparison.Ordinal))
                return new SupabaseLicenseStatus(false, session.Email, "", "Cookie không khớp với thiết bị hiện tại.");

            TimeSpan elapsed = DateTime.UtcNow - session.LastOnlineVerifiedAtUtc;
            if (elapsed < TimeSpan.Zero || elapsed > TimeSpan.FromDays(MaxOfflineGraceDays))
                return new SupabaseLicenseStatus(false, session.Email, "", $"Đã quá {MaxOfflineGraceDays} ngày dùng offline. Vui lòng kết nối mạng để xác thực lại.");

            double daysLeft = Math.Max(0, MaxOfflineGraceDays - elapsed.TotalDays);
            string exp = string.IsNullOrEmpty(session.LicenseExpiresAt) ? "Vĩnh viễn" : session.LicenseExpiresAt;
            return new SupabaseLicenseStatus(true, session.Email, exp,
                $"Chế độ Offline (còn {daysLeft:0.#} ngày trước khi cần mạng).", IsOfflineMode: true);
        }

        public const int LocalBridgePort = 47825;

        public static async Task<SupabaseLicenseStatus> AcceptWebSessionAsync(
            string email, string userId, string accessToken, string refreshToken, long expiresAtUnix, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(accessToken))
                return new SupabaseLicenseStatus(false, email, "", "Thiếu access_token từ Web.");

            string deviceId = GetHardwareDeviceId();
            var claim = await CallRpcAsync("claim_device_session", accessToken,
                new { p_device_id = deviceId, p_device_name = Environment.MachineName }, ct).ConfigureAwait(false);

            if (!claim.Allowed)
                return new SupabaseLicenseStatus(false, email, "", claim.Message);

            var session = new SupabaseSessionInfo
            {
                Email = email,
                UserId = userId,
                AccessToken = accessToken,
                RefreshToken = refreshToken,
                AccessTokenExpiresAtUnix = expiresAtUnix > 0 ? expiresAtUnix : DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600,
                DeviceId = deviceId,
                LicenseExpiresAt = claim.ExpiryDisplay
            };
            StampOfflineCookie(session);
            SaveSession(session);
            return new SupabaseLicenseStatus(true, email, claim.ExpiryDisplay, "Đã đồng bộ phiên từ Web thành công.");
        }

        /// <summary>
        /// Mở cổng cục bộ http://127.0.0.1:47825/activate/ để Web Portal gửi thẳng phiên đã đăng nhập sang App Desktop.
        /// </summary>
        public static void StartLocalWebBridge(Action<SupabaseLicenseStatus> onActivated, CancellationToken ct)
        {
            _ = Task.Run(async () =>
            {
                using var listener = new HttpListener();
                try
                {
                    listener.Prefixes.Add($"http://127.0.0.1:{LocalBridgePort}/activate/");
                    listener.Start();
                }
                catch
                {
                    return; // Cổng đang bận bởi tiến trình khác
                }

                using var reg = ct.Register(() => { try { listener.Stop(); } catch { } });
                while (!ct.IsCancellationRequested)
                {
                    HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                    catch { break; }

                    ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
                    ctx.Response.Headers["Access-Control-Allow-Methods"] = "POST, OPTIONS";
                    ctx.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type";

                    if (ctx.Request.HttpMethod == "OPTIONS")
                    {
                        ctx.Response.StatusCode = 204;
                        ctx.Response.Close();
                        continue;
                    }

                    string respJson;
                    try
                    {
                        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                        string raw = await reader.ReadToEndAsync().ConfigureAwait(false);
                        using var doc = JsonDocument.Parse(raw);
                        var r = doc.RootElement;
                        string email = r.TryGetProperty("email", out var em) ? (em.GetString() ?? "") : "";
                        string uid = r.TryGetProperty("user_id", out var u) ? (u.GetString() ?? "") : "";
                        string at = r.TryGetProperty("access_token", out var a) ? (a.GetString() ?? "") : "";
                        string rt = r.TryGetProperty("refresh_token", out var rtp) ? (rtp.GetString() ?? "") : "";
                        long exp = r.TryGetProperty("expires_at", out var ex) && ex.TryGetInt64(out long v) ? v : 0;

                        var status = await AcceptWebSessionAsync(email, uid, at, rt, exp, ct).ConfigureAwait(false);
                        respJson = JsonSerializer.Serialize(new { ok = status.IsValid, message = status.Message, email = status.Email, expiry = status.ExpiryDisplay });
                        if (status.IsValid) onActivated(status);
                    }
                    catch (Exception ex)
                    {
                        respJson = JsonSerializer.Serialize(new { ok = false, message = ex.Message });
                    }

                    byte[] buf = Encoding.UTF8.GetBytes(respJson);
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.ContentLength64 = buf.Length;
                    await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length).ConfigureAwait(false);
                    ctx.Response.Close();
                }
            }, ct);
        }

        public static SupabaseLicenseStatus VerifySessionBlocking()
        {
            try
            {
                return VerifySessionAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                return new SupabaseLicenseStatus(false, "", "", $"Không kết nối được máy chủ bản quyền: {ex.Message}");
            }
        }

        public static async Task<bool> LogoutAndReleaseAsync(CancellationToken ct = default)
        {
            var session = LoadSession();
            if (session != null && !string.IsNullOrEmpty(session.AccessToken))
            {
                try
                {
                    await CallRpcAsync("release_device_session", session.AccessToken,
                        new { p_device_id = GetHardwareDeviceId() }, ct).ConfigureAwait(false);
                }
                catch { /* bỏ qua lỗi mạng khi dọn phiên cục bộ */ }
            }
            ClearLocalSession();
            return true;
        }

        private static async Task<SupabaseSessionInfo?> RefreshTokenAsync(string refreshToken, string deviceId, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(refreshToken)) return null;
            string body = JsonSerializer.Serialize(new { refresh_token = refreshToken });
            using var req = CreateSupabaseRequest(HttpMethod.Post, $"{SupabaseUrl}/auth/v1/token?grant_type=refresh_token", body);
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var parsed = ParseTokenResponse(json);
            if (parsed != null) parsed.DeviceId = deviceId;
            return parsed;
        }

        private static async Task<(bool Allowed, string ExpiryDisplay, string Message)> CallRpcAsync(
            string rpcName, string accessToken, object payload, CancellationToken ct)
        {
            string body = JsonSerializer.Serialize(payload);
            using var req = CreateSupabaseRequest(HttpMethod.Post, $"{SupabaseUrl}/rest/v1/rpc/{rpcName}", body);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return (false, "", $"Lỗi kiểm tra bản quyền ({(int)resp.StatusCode}): {json}");

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool allowed = root.TryGetProperty("allowed", out var a) && a.GetBoolean();
            string reason = root.TryGetProperty("reason", out var r) ? (r.GetString() ?? "") : "";
            string expiryDisplay = "Vĩnh viễn";
            if (root.TryGetProperty("expires_at", out var ex) && ex.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(ex.GetString(), out var dto))
            {
                expiryDisplay = dto.ToLocalTime().ToString("dd/MM/yyyy");
            }
            return (allowed, expiryDisplay, reason);
        }

        private static HttpRequestMessage CreateSupabaseRequest(HttpMethod method, string url, string jsonBody)
        {
            var req = new HttpRequestMessage(method, url);
            req.Headers.Add("apikey", SupabasePublishableKey);
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            return req;
        }

        private static SupabaseSessionInfo? ParseTokenResponse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("access_token", out var at)) return null;
            string accessToken = at.GetString() ?? "";
            string refreshToken = root.TryGetProperty("refresh_token", out var rt) ? (rt.GetString() ?? "") : "";
            long expiresIn = root.TryGetProperty("expires_in", out var ei) && ei.TryGetInt64(out long sec) ? sec : 3600;
            string email = "";
            string userId = "";
            if (root.TryGetProperty("user", out var u))
            {
                if (u.TryGetProperty("email", out var em)) email = em.GetString() ?? "";
                if (u.TryGetProperty("id", out var uid)) userId = uid.GetString() ?? "";
            }
            return new SupabaseSessionInfo
            {
                Email = email,
                UserId = userId,
                AccessToken = accessToken,
                RefreshToken = refreshToken,
                AccessTokenExpiresAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expiresIn,
                DeviceId = GetHardwareDeviceId()
            };
        }

        private static int FindFreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        private static string CreateCodeVerifier()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(32);
            return Base64Url(bytes);
        }

        private static string CreateCodeChallenge(string verifier)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.ASCII.GetBytes(verifier));
            return Base64Url(hash);
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
