using System.Security.Cryptography;
using System.Text;

namespace Identity.API.Services;

/// <summary>
/// Tiện ích băm và kiểm tra mật khẩu an toàn theo chuẩn OWASP sử dụng PBKDF2-HMAC-SHA256 kèm Salt ngẫu nhiên.
/// Hỗ trợ tương thích ngược để xác thực các mật khẩu cũ từng băm bằng SHA-256 thuần.
/// </summary>
public static class PasswordHasher
{
    private const string Prefix = "pbkdf2-sha256";
    private const int SaltSize = 16;          // 128-bit salt chống tấn công Rainbow Table
    private const int KeySize = 32;           // 256-bit hash output
    private const int Iterations = 100_000;   // Số vòng lặp theo khuyến nghị bảo mật hiện đại

    /// <summary>
    /// Băm mật khẩu thô bằng PBKDF2-HMAC-SHA256 với Salt ngẫu nhiên duy nhất cho mỗi tài khoản.
    /// Định dạng lưu trữ: pbkdf2-sha256${iterations}${saltBase64}${hashBase64}
    /// </summary>
    public static string Hash(string password)
    {
        if (string.IsNullOrWhiteSpace(password)) return string.Empty;

        // Sinh muối ngẫu nhiên mật mã học an toàn
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    /// <summary>
    /// So khớp mật khẩu nhập vào với chuỗi băm trong Database theo cơ chế hằng thời gian (chống Timing Attack).
    /// </summary>
    public static bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(passwordHash))
            return false;

        // 1. Xác thực theo chuẩn mới PBKDF2-HMAC-SHA256
        if (passwordHash.StartsWith($"{Prefix}$", StringComparison.Ordinal))
        {
            var parts = passwordHash.Split('$');
            if (parts.Length != 4 || !int.TryParse(parts[1], out var iterations))
                return false;

            var salt = Convert.FromBase64String(parts[2]);
            var expectedHash = Convert.FromBase64String(parts[3]);
            var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            // FixedTimeEquals ngăn chặn kẻ tấn công suy đoán mật khẩu dựa trên thời gian so sánh chuỗi
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }

        // 2. Tương thích ngược với tài khoản cũ đã băm bằng SHA-256 trước khi nâng cấp
        var legacyBytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        var legacyHash = Convert.ToBase64String(legacyBytes);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(legacyHash),
            Encoding.UTF8.GetBytes(passwordHash));
    }
}
