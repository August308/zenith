using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Một người dùng đang đăng nhập: gửi request kèm JWT cookie (đúng cách trình duyệt
/// làm, cookie <c>zenith_access</c>) và token chống CSRF lấy từ một trang thật — để test đi đúng đường
/// người dùng đi, không vòng qua bộ lọc nào.
/// </summary>
public sealed class PhienDangNhap
{
    private readonly HttpClient _client;
    private readonly string _jwt;
    private string? _cookieChongCsrf;
    private string? _tokenChongCsrf;

    public Guid UserId { get; }

    public PhienDangNhap(HttpClient client, Guid userId, string jwt)
    {
        _client = client;
        UserId = userId;
        _jwt = jwt;
    }

    public async Task<HttpResponseMessage> GuiAsync(HttpRequestMessage req)
    {
        req.Headers.Add("Cookie", "zenith_access=" + _jwt + (_cookieChongCsrf is { Length: > 0 } ? "; " + _cookieChongCsrf : ""));
        if (!req.Headers.Accept.Any()) req.Headers.Accept.ParseAdd("text/html, application/json");
        return await _client.SendAsync(req);
    }

    public Task<HttpResponseMessage> GetAsync(string url) => GuiAsync(new HttpRequestMessage(HttpMethod.Get, url));

    public async Task<(int Ma, string Than)> GetTextAsync(string url)
    {
        var res = await GetAsync(url);
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    public async Task<HttpResponseMessage> PostFormAsync(string url, IEnumerable<KeyValuePair<string, string>>? form = null, bool kemToken = true)
    {
        var duLieu = (form ?? Array.Empty<KeyValuePair<string, string>>()).ToList();
        var req = new HttpRequestMessage(HttpMethod.Post, url);
        if (kemToken)
        {
            await DamBaoTokenAsync();
            duLieu.Add(new("__RequestVerificationToken", _tokenChongCsrf!));
        }
        req.Content = new FormUrlEncodedContent(duLieu);
        return await GuiAsync(req);
    }

    public async Task<HttpResponseMessage> PostJsonAsync(string url, object? than, bool kemToken = true)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(than is string s ? s : JsonSerializer.Serialize(than), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("X-Requested-With", "fetch");
        if (kemToken)
        {
            await DamBaoTokenAsync();
            req.Headers.Add("RequestVerificationToken", _tokenChongCsrf);
        }
        return await GuiAsync(req);
    }

    /// <summary>Lấy cặp cookie + token chống CSRF từ một trang có form, giống trình duyệt khi mở trang.</summary>
    public async Task DamBaoTokenAsync()
    {
        if (_tokenChongCsrf != null) return;
        foreach (var trang in new[] { "/support", "/dashboard", "/profile" })
        {
            var req = new HttpRequestMessage(HttpMethod.Get, trang);
            req.Headers.Add("Cookie", "zenith_access=" + _jwt);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            var res = await _client.SendAsync(req);
            var html = await res.Content.ReadAsStringAsync();
            var m = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"");
            if (!m.Success) m = Regex.Match(html, "<meta name=\"RequestVerificationToken\" content=\"([^\"]+)\"");
            if (!m.Success) continue;
            _tokenChongCsrf = m.Groups[1].Value;
            _cookieChongCsrf = string.Join("; ", res.Headers.TryGetValues("Set-Cookie", out var cs)
                ? cs.Where(x => x.Contains("Antiforgery")).Select(x => x.Split(';')[0])
                : Array.Empty<string>());
            return;
        }
        throw new InvalidOperationException("Không lấy được token chống CSRF từ trang nào — layout đổi cách phát token?");
    }
}
