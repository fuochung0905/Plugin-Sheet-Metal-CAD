using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cad.Contracts.Common
{
    public sealed class AccountLicenseInfo
    {
        public string Username { get; set; } = string.Empty;
        public string LicenseKey { get; set; } = string.Empty;
        public string Expiry { get; set; } = string.Empty;
        public DateTime ActivatedAtUtc { get; set; }
    }

    public sealed record LicenseValidationResult(bool IsValid, string Username, string ExpiryDisplay, string Message);

    /// <summary>
    /// Xác thực tài khoản & mã kích hoạt ngoại tuyến bằng HMAC-SHA256.
    /// Định dạng mã: MCAD-&lt;USER&gt;-&lt;YYYYMMDD|LIFETIME&gt;-&lt;SIG8&gt;
    /// </summary>
    public static class AccountLicenseService
    {
        private static readonly byte[] SigningSecret =
            Encoding.UTF8.GetBytes("MCAD-2025-SHEETMETAL-MECH-SECRET-9F4A2C7E");

        public static string LicenseFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MasterCAD", "license.json");

        public static string NormalizeUsername(string? username)
        {
            if (string.IsNullOrWhiteSpace(username)) return string.Empty;
            var sb = new StringBuilder();
            foreach (char ch in username.Trim().ToUpperInvariant())
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            }
            return sb.ToString();
        }

        public static string ComputeSignature(string normalizedUser, string expiryToken)
        {
            string payload = $"{normalizedUser}|{expiryToken}";
            using var hmac = new HMACSHA256(SigningSecret);
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(hash, 0, 4); // 8 ký tự hex in hoa
        }

        public static string GenerateKey(string username, string expiryToken = "LIFETIME")
        {
            string user = NormalizeUsername(username);
            if (string.IsNullOrEmpty(user))
                throw new ArgumentException("Tên tài khoản không hợp lệ.", nameof(username));
            string exp = string.IsNullOrWhiteSpace(expiryToken) ? "LIFETIME" : expiryToken.Trim().ToUpperInvariant();
            string sig = ComputeSignature(user, exp);
            return $"MCAD-{user}-{exp}-{sig}";
        }

        public static LicenseValidationResult ValidateKey(string? username, string? licenseKey, DateTime? utcNow = null)
        {
            string user = NormalizeUsername(username);
            if (string.IsNullOrEmpty(user))
                return new LicenseValidationResult(false, "", "", "Vui lòng nhập Tên tài khoản.");

            if (string.IsNullOrWhiteSpace(licenseKey))
                return new LicenseValidationResult(false, user, "", "Vui lòng nhập Mã kích hoạt.");

            var parts = licenseKey.Trim().ToUpperInvariant().Split('-');
            if (parts.Length != 4 || parts[0] != "MCAD")
                return new LicenseValidationResult(false, user, "", "Định dạng mã phải là MCAD-TAIKHOAN-HSD-MA.");

            string keyUser = parts[1];
            string expiryToken = parts[2];
            string keySig = parts[3];

            if (!string.Equals(keyUser, user, StringComparison.Ordinal))
                return new LicenseValidationResult(false, user, "", "Mã kích hoạt không khớp với Tên tài khoản.");

            string expectedSig = ComputeSignature(user, expiryToken);
            byte[] actualBytes = Encoding.ASCII.GetBytes(keySig);
            byte[] expectedBytes = Encoding.ASCII.GetBytes(expectedSig);
            if (actualBytes.Length != expectedBytes.Length ||
                !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
            {
                return new LicenseValidationResult(false, user, "", "Mã kích hoạt không hợp lệ.");
            }

            string expiryDisplay = "Vĩnh viễn";
            if (expiryToken != "LIFETIME")
            {
                if (!DateTime.TryParseExact(expiryToken, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expDate))
                    return new LicenseValidationResult(false, user, "", "Ngày hết hạn trong mã không hợp lệ.");

                var nowDate = (utcNow ?? DateTime.UtcNow).Date;
                if (nowDate > expDate.Date)
                    return new LicenseValidationResult(false, user, expDate.ToString("dd/MM/yyyy"), $"Tài khoản đã hết hạn ngày {expDate:dd/MM/yyyy}.");

                expiryDisplay = expDate.ToString("dd/MM/yyyy");
            }

            return new LicenseValidationResult(true, user, expiryDisplay, "Kích hoạt hợp lệ.");
        }

        public static void SaveLocalLicense(string username, string licenseKey)
        {
            var check = ValidateKey(username, licenseKey);
            if (!check.IsValid) throw new InvalidOperationException(check.Message);

            var info = new AccountLicenseInfo
            {
                Username = check.Username,
                LicenseKey = licenseKey.Trim().ToUpperInvariant(),
                Expiry = check.ExpiryDisplay,
                ActivatedAtUtc = DateTime.UtcNow
            };
            Directory.CreateDirectory(Path.GetDirectoryName(LicenseFilePath)!);
            File.WriteAllText(LicenseFilePath, JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));
        }

        public static AccountLicenseInfo? LoadLocalLicense()
        {
            try
            {
                if (!File.Exists(LicenseFilePath)) return null;
                return JsonSerializer.Deserialize<AccountLicenseInfo>(File.ReadAllText(LicenseFilePath));
            }
            catch
            {
                return null;
            }
        }

        public static LicenseValidationResult LoadAndValidate(DateTime? utcNow = null)
        {
            var info = LoadLocalLicense();
            if (info == null)
                return new LicenseValidationResult(false, "", "", "Chưa có tài khoản kích hoạt trên máy này.");
            return ValidateKey(info.Username, info.LicenseKey, utcNow);
        }
    }
}
