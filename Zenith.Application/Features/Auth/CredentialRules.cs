using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Zenith.Application.Features.Auth;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Luật cho email và mật khẩu lúc ĐĂNG KÝ và ĐẶT LẠI MẬT KHẨU (không áp cho đăng nhập: tài khoản cũ vẫn vào
/// được). Trước đây email chỉ cần có một dấu @ (a@b@c.vn lọt) và mật khẩu chỉ cần đủ 8 ký tự (12345678 lọt).
/// </summary>
public static class CredentialRules
{
    public const string EmailSai = "Email không hợp lệ";
    public const string MatKhauDeDoan = "Mật khẩu này quá dễ đoán — hãy chọn mật khẩu khác, ví dụ ghép vài từ không liên quan với nhau.";

    // Phần tên: các cụm ký tự ngăn bằng một dấu chấm. Tên miền: ít nhất hai nhãn, nhãn không mở/kết bằng dấu gạch, đuôi từ hai chữ.
    // NonBacktracking: chuỗi do người lạ gửi, không để một chuỗi dựng sẵn làm phép so khớp chạy lâu.
    private static readonly Regex MauEmail = new(
        @"^[a-z0-9!#$%&'*+/=?^_`{|}~-]+(\.[a-z0-9!#$%&'*+/=?^_`{|}~-]+)*@([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]([a-z0-9-]*[a-z0-9])$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool LaEmail(string? email)
        => email is { Length: > 0 and <= 256 } && email.IndexOf('@') <= 64 && MauEmail.IsMatch(email);

    /// <summary>Phần lõi (đã bỏ dấu, bỏ số và ký hiệu ở hai đầu) của các mật khẩu bị dùng nhiều nhất: "Password1", "matkhau123"…</summary>
    private static readonly HashSet<string> LoiPhoBien = new(StringComparer.Ordinal)
    {
        "password", "passw0rd", "matkhau", "qwerty", "qwertyuiop", "asdfghjkl", "admin", "administrator", "welcome", "iloveyou", "letmein",
        "abc", "abcd", "abcdef", "abcxyz", "test", "testtest", "user", "sinhvien", "hocsinh", "anhyeuem", "emyeuanh", "vietnam", "hanoi", "saigon", "hutech",
    };

    /// <summary>
    /// Lời báo nếu mật khẩu nằm trong nhóm ai cũng thử đầu tiên; null nếu dùng được. Theo hướng dẫn NIST SP 800-63B: chặn mật khẩu phổ
    /// biến thay vì bắt buộc chữ hoa, số, ký hiệu — luật kiểu đó chỉ đẩy người dùng tới "Password1!".
    /// </summary>
    public static string? KiemMatKhau(string matKhau, string? email = null)
    {
        var p = matKhau.Trim().ToLowerInvariant();
        if (p.Distinct().Count() <= 2) return MatKhauDeDoan;                                   // 11111111, abababab
        if (LaChuoiLap(p) || LaDayLienTiep(p)) return MatKhauDeDoan;                            // 12341234 · 12345678, hgfedcba
        if (LoiPhoBien.Contains(BoDau(p).Trim("0123456789!@#$%^&*._- ".ToCharArray()))) return MatKhauDeDoan;
        if (email is { Length: > 0 })
        {
            var e = email.Trim().ToLowerInvariant();
            if (p == e || p == e.Split('@')[0]) return MatKhauDeDoan;
        }
        return null;
    }

    private static bool LaChuoiLap(string p)
    {
        for (var dai = 1; dai <= 4; dai++)
            if (p.Length % dai == 0 && p.Length / dai >= 2 && Enumerable.Range(0, p.Length).All(i => p[i] == p[i % dai])) return true;
        return false;
    }

    private static bool LaDayLienTiep(string p)
    {
        static int Buoc(char a, char b) => a == '9' && b == '0' ? 1 : a == '0' && b == '9' ? -1 : b - a;   // 1234567890 cũng là một dãy
        return Enumerable.Range(1, p.Length - 1).All(i => Buoc(p[i - 1], p[i]) == 1)
            || Enumerable.Range(1, p.Length - 1).All(i => Buoc(p[i - 1], p[i]) == -1);
    }

    private static string BoDau(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Replace('đ', 'd');
}
