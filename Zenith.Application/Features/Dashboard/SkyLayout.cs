using System.Globalization;

namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-10-25, đợt 29) BỐ CỤC BẢN ĐỒ SAO: chia chòm thành TRANG, tô màu theo MỨC YẾU, chống chồng chữ.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// August gửi ảnh: mới 3 chòm · 18 sao mà tên chủ đề đã đè lên dòng "67% · đang mờ" của sao bên cạnh. Bản cũ
/// chia 640px cho MỌI chòm (W / số chòm) và in hai dòng chữ dưới MỌI sao — thêm tài liệu là cột hẹp lại, chữ
/// chồng nhiều hơn, không có trần. Bố cục trước đây nằm trong .cshtml nên không test được; nay là lớp thuần.
///
/// ━━ AUGUST CHỐT (25/10) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///  • Mỗi trang tối đa <see cref="PerPage"/> chòm.
///  • Thứ tự trang: CHÍNH (các chòm nhiều chủ đề nhất) → HƠI YẾU (vàng) → YẾU VỪA (cam) → CỰC YẾU (đỏ).
///  • Trên bản đồ chỉ in tên sao ĐANG MỜ; sao khác rê chuột/chạm mới hiện tên. Bỏ dòng "%" (xem khi bấm sao).
///
/// ━━ MỨC CỦA MỘT CHÒM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Điểm chòm = trung bình ĐỘ SÁNG (×100) của các sao ĐỦ DỮ LIỆU — cùng đại lượng làm sao sáng/mờ, nên màu
/// chòm không bao giờ nói ngược với các ngôi sao trong nó. Chòm chỉ toàn sao chưa đủ dữ liệu ⇒ "Chưa rõ",
/// không bị xếp nhầm vào "cực yếu" (thiếu dữ liệu không phải là yếu). Cùng ngưỡng áp cho từng ngôi sao.
/// Ngưỡng 30/50/70: sao "đang mờ" của SkyMap là độ sáng &lt; 45 — rơi vào cam/đỏ, đúng cảm giác "cần ôn".
/// </summary>
public static class SkyLayout
{
    public enum Band { Vung, HoiYeu, YeuVua, CucYeu, ChuaRo }

    public const int PerPage = 3;
    public const int MaxStarsPerConstellation = 8;
    public const double Width = 640, Height = 380;
    public const double TopY = 96, BottomY = 318;

    /// <summary>Bề rộng ước tính của một ký tự nhãn (phông 12.5px, chữ Việt có dấu) — dùng để cắt tên và chống chồng.</summary>
    public const double CharWidth = 6.8;
    public const double LabelHeight = 16;

    public static Band BandOf(double score) =>
        score >= 70 ? Band.Vung : score >= 50 ? Band.HoiYeu : score >= 30 ? Band.YeuVua : Band.CucYeu;

    public static Band BandOf(SkyMap.Star s) => s.Tentative ? Band.ChuaRo : BandOf(s.Brightness * 100);

    public static string Label(Band b) => b switch
    {
        Band.Vung => "Vững", Band.HoiYeu => "Hơi yếu", Band.YeuVua => "Yếu vừa",
        Band.CucYeu => "Cực yếu", _ => "Chưa rõ",
    };

    /// <summary>Tên lớp CSS (.is-vung …) — dùng chung cho sao, đường nối, chip trang.</summary>
    public static string Css(Band b) => b switch
    {
        Band.Vung => "is-vung", Band.HoiYeu => "is-hoiyeu", Band.YeuVua => "is-yeuvua",
        Band.CucYeu => "is-cucyeu", _ => "is-chuaro",
    };

    public sealed record Constellation(string Name, Band Band, double Score, IReadOnlyList<SkyMap.Star> Stars, int Hidden, int DimCount);

    /// <summary>Một trang của bản đồ. <see cref="Group"/> là nhóm (Chính / Hơi yếu…), <see cref="Index"/> là
    /// số thứ tự trang TRONG nhóm (1, 2…), <see cref="Of"/> là số trang của nhóm.</summary>
    public sealed record Page(string Group, Band? Band, int Index, int Of, IReadOnlyList<Constellation> Items);

    public sealed record Placed(SkyMap.Star Star, Band Band, double X, double Y, double R, bool ShowLabel, string ShortLabel, double LabelY);

    public static List<Constellation> Summarize(IReadOnlyList<SkyMap.Star>? stars)
    {
        if (stars is null || stars.Count == 0) return new List<Constellation>();
        return stars
            .GroupBy(s => s.Constellation, StringComparer.Ordinal)
            .Select(g =>
            {
                var duDuLieu = g.Where(s => !s.Tentative).ToList();
                var diem = duDuLieu.Count > 0 ? Math.Round(duDuLieu.Average(s => s.Brightness) * 100, 1) : 0;
                var muc = duDuLieu.Count > 0 ? BandOf(diem) : Band.ChuaRo;
                // Chòm đông quá thì giữ sao ĐÁNG XEM nhất: sao mờ trước (việc cần làm), rồi nhiều câu hỏi hơn.
                var giu = g.OrderByDescending(s => s.IsDim).ThenByDescending(s => s.Total).ThenBy(s => s.Topic, StringComparer.Ordinal)
                           .Take(MaxStarsPerConstellation)
                           .OrderBy(s => s.Topic, StringComparer.Ordinal).ToList();
                return new Constellation(g.Key, muc, diem, giu, g.Count() - giu.Count, g.Count(s => s.IsDim));
            })
            .ToList();
    }

    /// <summary>Chia chòm thành trang theo thứ tự August chốt. Một chòm có thể xuất hiện ở trang CHÍNH và ở
    /// trang nhóm mức của nó — người mở "Cực yếu" phải thấy ĐỦ mọi chòm cực yếu, kể cả chòm lớn.</summary>
    public static List<Page> Paginate(IReadOnlyList<Constellation> all)
    {
        var trang = new List<Page>();
        if (all.Count == 0) return trang;

        var chinh = all.OrderByDescending(c => c.Stars.Count + c.Hidden).ThenBy(c => c.Name, StringComparer.Ordinal)
                       .Take(PerPage).ToList();
        trang.Add(new Page("Chính", null, 1, 1, chinh));

        // Đủ ít chòm để trang Chính đã chứa hết ⇒ không lặp lại thành các trang mức (chỉ gây rối).
        if (all.Count <= PerPage) return trang;

        foreach (var (muc, ten) in new[] { (Band.HoiYeu, "Hơi yếu"), (Band.YeuVua, "Yếu vừa"), (Band.CucYeu, "Cực yếu"), (Band.Vung, "Vững"), (Band.ChuaRo, "Chưa rõ") })
        {
            // Trong một nhóm: chòm yếu hơn trước (điểm thấp), cùng điểm thì nhiều sao mờ hơn trước.
            var nhom = all.Where(c => c.Band == muc)
                          .OrderBy(c => c.Score).ThenByDescending(c => c.DimCount).ThenBy(c => c.Name, StringComparer.Ordinal)
                          .ToList();
            var soTrang = (int)Math.Ceiling(nhom.Count / (double)PerPage);
            for (var i = 0; i < soTrang; i++)
                trang.Add(new Page(ten, muc, i + 1, soTrang, nhom.Skip(i * PerPage).Take(PerPage).ToList()));
        }
        return trang;
    }

    /// <summary>Toạ độ từng sao trong một trang (viewBox <see cref="Width"/>×<see cref="Height"/>) + nhãn nào được in.
    /// Tất định: cùng dữ liệu luôn ra cùng hình.</summary>
    public static List<Placed> Place(IReadOnlyList<Constellation> items)
    {
        var ketQua = new List<Placed>();
        if (items.Count == 0) return ketQua;
        var cot = Width / items.Count;
        var toiDaKyTu = Math.Max(8, (int)((cot - 16) / CharWidth));

        for (var ci = 0; ci < items.Count; ci++)
        {
            var tam = cot * (ci + 0.5);
            var ds = items[ci].Stars;
            // Lưới so le: 1 làn khi ≤ 3 sao, 2 làn khi nhiều hơn. Ba làn trong cột ~210px là nhãn đụng nhau.
            var soLan = ds.Count <= 3 ? 1 : 2;
            var soHang = (int)Math.Ceiling(ds.Count / (double)soLan);
            var buocY = soHang > 1 ? (BottomY - TopY) / (soHang - 1 + (soLan > 1 ? 0.5 : 0)) : 0;
            for (var j = 0; j < ds.Count; j++)
            {
                var lan = j % soLan;
                var hang = j / soLan;
                var x = soLan == 1 ? tam : tam + (lan == 0 ? -1 : 1) * cot * 0.22;
                var y = soHang == 1 ? (TopY + BottomY) / 2 : TopY + hang * buocY + (lan == 1 ? buocY / 2 : 0);
                var s = ds[j];
                var r = 4 + s.MasteryPercent / 14.0;
                ketQua.Add(new Placed(s, BandOf(s), Math.Round(Math.Clamp(x, 40, Width - 40), 1), Math.Round(Math.Clamp(y, TopY, BottomY), 1),
                    Math.Round(r, 2), false, Shorten(s.Topic, toiDaKyTu), Math.Round(y - r - 10, 1)));
            }
        }

        // Chống chồng: chỉ sao ĐANG MỜ được in tên sẵn (August chốt). Xét sao mờ nhất trước — nếu khung chữ của
        // nó đè lên khung đã in (hoặc lên lõi một sao khác) thì bỏ, người dùng rê chuột vẫn thấy tên.
        var daIn = new List<(double L, double T, double R, double B)>();
        var loi = ketQua.Select(p => (L: p.X - p.R - 2, T: p.Y - p.R - 2, R: p.X + p.R + 2, B: p.Y + p.R + 2)).ToList();
        var thuTu = ketQua.Select((p, i) => (p, i)).Where(t => t.p.Star.IsDim)
                          .OrderBy(t => t.p.Star.Brightness).ThenBy(t => t.p.Star.Topic, StringComparer.Ordinal).ToList();
        foreach (var (p, i) in thuTu)
        {
            var w = p.ShortLabel.Length * CharWidth;
            var khung = (L: p.X - w / 2, T: p.LabelY - LabelHeight + 4, R: p.X + w / 2, B: p.LabelY + 4);
            bool Dung((double L, double T, double R, double B) a) => a.L < khung.R && khung.L < a.R && a.T < khung.B && khung.T < a.B;
            if (daIn.Any(Dung) || loi.Where((_, k) => k != i).Any(Dung)) continue;
            daIn.Add(khung);
            ketQua[i] = p with { ShowLabel = true };
        }
        return ketQua;
    }

    /// <summary>Cắt tên dài theo bề rộng cột, thêm "…". Đếm theo phần tử văn bản (grapheme) để không cắt đôi một chữ có dấu.</summary>
    public static string Shorten(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text) || maxChars < 2) return text ?? string.Empty;
        var si = new StringInfo(text.Normalize(System.Text.NormalizationForm.FormC));
        if (si.LengthInTextElements <= maxChars) return si.String;
        return si.SubstringByTextElements(0, maxChars - 1).TrimEnd() + "…";
    }
}
