using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) SƠ ĐỒ TƯ DUY tự sinh cho một tài liệu.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mục lục (DocumentOutline) chỉ dựng được khi tài liệu có tiêu đề đánh số "1.", "2.1"… — slide bài
/// giảng và PDF scan văn bản thường không có. Sơ đồ tư duy cho người học cái nhìn TOÀN CẢNH: chủ đề
/// lớn nào, mỗi chủ đề gồm ý gì, trước khi đi vào từng trang. Mỗi nhánh còn là một lối vào học:
/// hỏi AI, làm quiz hoặc tạo thẻ đúng nhánh đó.
///
/// ━━ HAI NGUỒN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • AI (BuildPrompt + Parse): đọc mẫu nội dung, gom thành 4–7 nhánh, mỗi nhánh 2–5 ý con.
///   • MỤC LỤC (FromOutline): khi AI hỏng hoặc hết lượt mà tài liệu có mục lục đánh số, dựng sơ đồ
///     từ chính mục lục — không tốn lượt AI nào, và không bao giờ bịa.
///
/// Toàn bộ lớp là thuần (không I/O), nên kiểm được bằng test: đầu vào xấu từ AI (thiếu trường, quá
/// nhiều nhánh, nhãn dài, JSON bọc trong ``` …) đều phải ra một sơ đồ hợp lệ hoặc "không dùng được".
/// </summary>
public static class MindMap
{
    // ── Giới hạn — chặn đầu vào bất thường và giữ sơ đồ còn ĐỌC ĐƯỢC ──────────────────────────────
    public const int MaxBranches = 7;          // quá 7 nhánh thì mỗi bên 4 cột nhánh dài, sơ đồ hết "nhìn một lượt"
    public const int MaxChildren = 5;          // mỗi nhánh tối đa 5 ý con trên sơ đồ
    public const int MaxGrandChildren = 4;     // tầng 3 chỉ hiện ở danh sách bên cạnh, không vẽ
    public const int MinUsableBranches = 3;    // ít hơn 3 nhánh thì không gọi là sơ đồ được
    public const int MaxLabelChars = 60;
    public const int MaxNoteChars = 180;
    public const int ShortLabelChars = 26;     // nhãn ý con trên hình vẽ — đủ ngắn để hình không quá bề ngang

    /// <summary>Một nút của sơ đồ. <see cref="Note"/> là một câu giải thích ngắn (có thể rỗng).</summary>
    public sealed record Node(string Label, string Note, IReadOnlyList<Node> Children);

    /// <summary>Cả sơ đồ: nút gốc (thường là tên tài liệu/chủ đề chính) và các nhánh cấp 1.</summary>
    public sealed record Map(string Root, IReadOnlyList<Node> Branches, string Source)
    {
        /// <summary>Đủ nhánh để hiển thị như một sơ đồ.</summary>
        public bool IsUsable => Branches != null && Branches.Count >= MinUsableBranches;

        /// <summary>Tổng số nút (không kể gốc) — dùng cho dòng mô tả "… ý trong … nhánh".</summary>
        public int NodeCount => Branches?.Sum(b => 1 + b.Children.Count + b.Children.Sum(c => c.Children.Count)) ?? 0;
    }

    public const string SourceAi = "ai";
    public const string SourceOutline = "outline";

    // ── 1. AI ──────────────────────────────────────────────────────────────────────────────────

    public const string SystemPrompt =
        "Bạn là trợ giảng dựng sơ đồ tư duy giúp sinh viên nắm toàn cảnh một tài liệu. Chỉ dùng thông tin CÓ TRONG nội dung được cung cấp. " +
        "Chỉ trả về JSON hợp lệ, không thêm lời dẫn, không dùng khối ```.";

    /// <summary>Lời nhắc gửi AI. Nội dung đã được lấy mẫu (DocumentSampler) để vừa ngữ cảnh mô hình.</summary>
    public static string BuildPrompt(string title, string sampledContent)
    {
        var sb = new StringBuilder();
        sb.Append("Tài liệu: \"").Append((title ?? "").Trim()).AppendLine("\"");
        sb.AppendLine();
        sb.AppendLine("Dựng SƠ ĐỒ TƯ DUY cho nội dung bên dưới:");
        sb.AppendLine("- \"goc\": chủ đề trung tâm, tối đa 6 từ.");
        sb.Append("- \"nhanh\": từ 4 đến ").Append(MaxBranches).AppendLine(" nhánh lớn, gom theo khái niệm chứ không theo thứ tự trang.");
        sb.Append("- Mỗi nhánh có \"nhan\" (tối đa 6 từ), \"giai_thich\" (một câu, tối đa 20 từ) và \"con\": 2 đến ").Append(MaxChildren).AppendLine(" ý con cùng cấu trúc.");
        sb.AppendLine("- Ý con có thể có \"con\" riêng (tối đa 3 ý) nếu thật sự cần, không sâu hơn nữa.");
        sb.AppendLine("- Nhãn là CỤM DANH TỪ cụ thể (\"Bắt tay ba bước\", \"Độ phức tạp O(log n)\"), không viết \"Giới thiệu\", \"Phần 1\", \"Kết luận\".");
        sb.AppendLine("Viết cùng ngôn ngữ với tài liệu. Không bịa thông tin ngoài nội dung.");
        sb.AppendLine();
        sb.AppendLine("Trả về đúng một đối tượng JSON: {\"goc\": \"…\", \"nhanh\": [{\"nhan\": \"…\", \"giai_thich\": \"…\", \"con\": [{\"nhan\": \"…\", \"giai_thich\": \"…\", \"con\": []}]}]}");
        sb.AppendLine();
        sb.AppendLine("=== NỘI DUNG ===");
        sb.AppendLine(sampledContent ?? "");
        return sb.ToString();
    }

    /// <summary>
    /// Đọc JSON AI trả về thành sơ đồ, khoan dung với đầu vào xấu: cắt bỏ phần ngoài cặp ngoặc
    /// nhọn, bỏ nhánh không có nhãn, gộp nhãn trùng, kẹp số nhánh/ý con, cắt nhãn và lời giải thích
    /// quá dài. Không đọc được thì trả sơ đồ rỗng (IsUsable = false) — KHÔNG ném.
    /// </summary>
    public static Map Parse(string? raw, string fallbackRoot)
    {
        var rong = new Map(CatNhan(fallbackRoot), Array.Empty<Node>(), SourceAi);
        if (string.IsNullOrWhiteSpace(raw)) return rong;
        var dau = raw.IndexOf('{');
        var cuoi = raw.LastIndexOf('}');
        if (dau < 0 || cuoi <= dau) return rong;

        try
        {
            using var doc = JsonDocument.Parse(raw.Substring(dau, cuoi - dau + 1));
            var goc = doc.RootElement;
            if (goc.ValueKind != JsonValueKind.Object) return rong;

            var tenGoc = CatNhan(Chu(goc, "goc"));
            if (tenGoc.Length == 0) tenGoc = CatNhan(fallbackRoot);

            var nhanh = DocCacNut(goc, "nhanh", MaxBranches, tang: 1);
            return new Map(tenGoc, nhanh, SourceAi);
        }
        catch (JsonException)
        {
            return rong;
        }
    }

    /// <summary>Đọc danh sách nút ở khoá <paramref name="khoa"/>; đệ quy tới tầng 3.</summary>
    private static List<Node> DocCacNut(JsonElement cha, string khoa, int toiDa, int tang)
    {
        var ketQua = new List<Node>();
        if (!cha.TryGetProperty(khoa, out var mang) || mang.ValueKind != JsonValueKind.Array) return ketQua;

        var daCo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var muc in mang.EnumerateArray())
        {
            // Chấp nhận cả dạng rút gọn ["Nhãn A", "Nhãn B"] mà mô hình đôi khi trả cho tầng lá.
            string nhan, ghiChu;
            List<Node> con;
            if (muc.ValueKind == JsonValueKind.String)
            {
                nhan = CatNhan(muc.GetString());
                ghiChu = string.Empty;
                con = new List<Node>();
            }
            else if (muc.ValueKind == JsonValueKind.Object)
            {
                nhan = CatNhan(Chu(muc, "nhan"));
                ghiChu = CatGhiChu(Chu(muc, "giai_thich"));
                con = tang >= 3
                    ? new List<Node>()
                    : DocCacNut(muc, "con", tang == 1 ? MaxChildren : MaxGrandChildren, tang + 1);
            }
            else continue;

            if (nhan.Length == 0 || !daCo.Add(nhan)) continue;
            ketQua.Add(new Node(nhan, ghiChu, con));
            if (ketQua.Count >= toiDa) break;
        }
        return ketQua;
    }

    // ── 2. MỤC LỤC ─────────────────────────────────────────────────────────────────────────────

    /// <summary>Một mục của mục lục — tách khỏi DocumentOutline.OutlineNode để test dựng tay được.</summary>
    public readonly record struct OutlineItem(string Label, int Depth);

    /// <summary>
    /// Dựng sơ đồ từ mục lục: mục độ sâu nhỏ nhất làm nhánh, mục sâu hơn ngay sau nó làm ý con.
    /// Dùng khi AI không dùng được. Mục lục quá ít mục (dưới <see cref="MinUsableBranches"/> nhánh)
    /// sẽ cho sơ đồ IsUsable = false và trang hiện lời mời thử lại bằng AI.
    /// </summary>
    public static Map FromOutline(string title, IReadOnlyList<OutlineItem> items)
    {
        var goc = CatNhan(title);
        if (items == null || items.Count == 0) return new Map(goc, Array.Empty<Node>(), SourceOutline);

        var nong = items.Min(i => i.Depth);
        var nhanh = new List<(string Nhan, List<Node> Con)>();
        foreach (var muc in items)
        {
            var nhan = CatNhan(muc.Label);
            if (nhan.Length == 0) continue;
            if (muc.Depth == nong || nhanh.Count == 0)
            {
                if (nhanh.Count >= MaxBranches) break;
                nhanh.Add((nhan, new List<Node>()));
            }
            else if (nhanh[^1].Con.Count < MaxChildren)
            {
                nhanh[^1].Con.Add(new Node(nhan, string.Empty, Array.Empty<Node>()));
            }
        }
        var cacNhanh = nhanh.Select(n => new Node(n.Nhan, string.Empty, n.Con)).ToList();
        return new Map(goc, cacNhanh, SourceOutline);
    }

    // ── 3. LƯU / ĐỌC ───────────────────────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Serialize(Map map) => JsonSerializer.Serialize(map, _json);

    /// <summary>Đọc sơ đồ đã lưu; hỏng hoặc không dùng được thì trả null để trang sinh lại.</summary>
    public static Map? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var m = JsonSerializer.Deserialize<Map>(json, _json);
            return m is { IsUsable: true } ? m : null;
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    // ── 4. BỐ CỤC HÌNH VẼ ──────────────────────────────────────────────────────────────────────
    //
    // Bố cục CÂN HAI BÊN (kiểu XMind/MindNode): gốc ở giữa, nửa số nhánh bên phải, nửa bên trái, ý con
    // xếp thành cột dọc cạnh nhánh của nó. Đã thử bố cục hướng tâm (nhánh chia đều vòng tròn) và bỏ:
    // ý con của nhánh ở hướng 12 giờ / 6 giờ nằm gần như cùng một dòng nên chữ đè lên nhau, còn xoay
    // chữ theo bán kính thì nhánh trên cùng thành chữ dọc — sinh viên phải nghiêng đầu mới đọc được.
    // Hai cột thì mọi nhãn đều nằm ngang và không bao giờ chồng nhau, vì mỗi ý con có một hàng riêng.
    //
    // Máy chủ không đo được chữ, nên bề rộng nhãn là ƯỚC LƯỢNG theo số ký tự (hằng Char*). Các hằng
    // cố tình nhỉnh hơn bề rộng thật của Be Vietnam Pro một chút: ước thừa chỉ làm khung rộng hơn vài
    // điểm ảnh, ước thiếu thì chữ tràn ra ngoài khung viên thuốc.

    public const double RowHeight = 34;      // chiều cao một hàng ý con
    public const double BranchGap = 26;      // khe dọc giữa hai nhánh cùng phía
    public const double LevelGap = 60;       // khoảng ngang giữa hai tầng (gốc → nhánh → ý con)
    public const double LineHeight = 17;     // chiều cao một dòng chữ trong khung gốc / khung nhánh
    public const double Padding = 28;        // lề quanh toàn bộ hình
    public const double CharRoot = 8.8;      // bề rộng ước lượng 1 ký tự: gốc (15px đậm)
    public const double CharBranch = 7.7;    // nhánh (13px nửa đậm)
    public const double CharChild = 7.0;     // ý con (12.5px thường)
    public const int RootLineChars = 16;     // gốc: tối đa 3 dòng × 16 ký tự
    public const int BranchLineChars = 16;   // nhánh: tối đa 2 dòng × 16 ký tự

    /// <summary>
    /// Một nút đã có toạ độ. Gốc (0,0) ở giữa hình.
    ///   • Gốc và nhánh: (X, Y) là TÂM khung chữ nhật bo tròn rộng <see cref="Width"/> cao <see cref="Height"/>;
    ///     <see cref="Lines"/> là nhãn đã ngắt dòng.
    ///   • Ý con: (X, Y) là tâm chấm tròn; nhãn một dòng chạy RA NGOÀI theo <see cref="Anchor"/>
    ///     ("start" bên phải, "end" bên trái) để không bao giờ đâm vào nhánh.
    /// <see cref="Label"/> và <see cref="Note"/> là bản đầy đủ — dùng cho chú giải khi rê chuột.
    /// </summary>
    public sealed record PlacedNode(
        string Id, string? ParentId, int Depth, int Branch, int Side,
        double X, double Y, double Width, double Height, string Anchor,
        string Label, IReadOnlyList<string> Lines, string Note);

    /// <summary>Một nét nối cha → con, đã dựng sẵn thành thuộc tính d của &lt;path&gt; SVG.</summary>
    public sealed record Edge(string FromId, string ToId, int Branch, int Depth, string Path);

    /// <summary>Toàn bộ hình: nút, nét nối và viewBox vừa khít.</summary>
    public sealed record Drawing(IReadOnlyList<PlacedNode> Nodes, IReadOnlyList<Edge> Edges, string ViewBox)
    {
        public static readonly Drawing Empty = new(Array.Empty<PlacedNode>(), Array.Empty<Edge>(), "0 0 0 0");
    }

    /// <summary>
    /// Tính toạ độ cho cả sơ đồ. Thứ tự nhánh đi theo CHIỀU KIM ĐỒNG HỒ bắt đầu từ góc trên bên phải —
    /// đúng cách đọc sơ đồ tư duy vẽ tay: bên phải đọc từ trên xuống, bên trái đọc từ dưới lên.
    /// Tất định: cùng sơ đồ luôn ra cùng hình (không ngẫu nhiên, không phụ thuộc văn hoá máy chủ).
    /// </summary>
    public static Drawing Layout(Map map)
    {
        if (map == null) return Drawing.Empty;
        var nodes = new List<PlacedNode>();
        var edges = new List<Edge>();

        var dongGoc = NgatDong(map.Root, RootLineChars, 3);
        var rongGoc = Math.Max(140, DaiNhat(dongGoc) * CharRoot + 44);
        var caoGoc = dongGoc.Count * LineHeight + 30;
        nodes.Add(new PlacedNode("root", null, 0, -1, 0, 0, 0, rongGoc, caoGoc, "middle", map.Root, dongGoc, string.Empty));

        var n = map.Branches.Count;
        var soBenPhai = (n + 1) / 2;
        // Bên phải: nhánh 0..k-1 từ trên xuống. Bên trái: nhánh n-1..k từ trên xuống (tức k..n-1 đi từ dưới lên).
        var benPhai = Enumerable.Range(0, soBenPhai).ToList();
        var benTrai = Enumerable.Range(soBenPhai, n - soBenPhai).Reverse().ToList();

        double xaNhatPhai = rongGoc / 2, xaNhatTrai = rongGoc / 2, caoNhat = caoGoc;
        foreach (var (phia, cacNhanh) in new[] { (1, benPhai), (-1, benTrai) })
        {
            if (cacNhanh.Count == 0) continue;

            // Đo trước từng nhánh: khung chữ và chiều cao khối (khung hoặc cột ý con, cái nào cao hơn).
            var doTruoc = cacNhanh.Select(i =>
            {
                var b = map.Branches[i];
                var dong = NgatDong(b.Label, BranchLineChars, 2);
                var rong = DaiNhat(dong) * CharBranch + 32;
                var cao = dong.Count * LineHeight + 16;
                var khoi = Math.Max(cao, b.Children.Count * RowHeight);
                return (Index: i, Node: b, Lines: dong, Width: rong, Height: cao, Block: khoi);
            }).ToList();

            var tongCao = doTruoc.Sum(d => d.Block) + BranchGap * (doTruoc.Count - 1);
            caoNhat = Math.Max(caoNhat, tongCao);
            // Mọi khung nhánh cùng phía canh mép trong thẳng một đường; ý con thẳng một cột ngoài khung
            // RỘNG NHẤT — hai cột thẳng hàng đọc dễ hơn nhiều so với mỗi nhánh lệch một kiểu.
            var mepTrongNhanh = rongGoc / 2 + LevelGap;
            var cotYCon = mepTrongNhanh + doTruoc.Max(d => d.Width) + LevelGap;
            var xaNhat = mepTrongNhanh + doTruoc.Max(d => d.Width);

            var y = -tongCao / 2;
            foreach (var d in doTruoc)
            {
                var tamY = y + d.Block / 2;
                var maNhanh = "b" + d.Index.ToString(CultureInfo.InvariantCulture);
                nodes.Add(new PlacedNode(maNhanh, "root", 1, d.Index, phia,
                    phia * (mepTrongNhanh + d.Width / 2), tamY, d.Width, d.Height, "middle",
                    d.Node.Label, d.Lines, d.Node.Note));
                edges.Add(new Edge("root", maNhanh, d.Index, 1,
                    DuongCong(phia * rongGoc / 2, 0, phia * mepTrongNhanh, tamY)));

                var soCon = d.Node.Children.Count;
                for (var j = 0; j < soCon; j++)
                {
                    var c = d.Node.Children[j];
                    var cy = tamY - (soCon - 1) * RowHeight / 2 + j * RowHeight;
                    var nhan = RutGon(c.Label, ShortLabelChars);
                    var maCon = maNhanh + "c" + j.ToString(CultureInfo.InvariantCulture);
                    var neo = phia > 0 ? "start" : "end";
                    nodes.Add(new PlacedNode(maCon, maNhanh, 2, d.Index, phia,
                        phia * cotYCon, cy, nhan.Length * CharChild, RowHeight, neo,
                        c.Label, new[] { nhan }, c.Note));
                    edges.Add(new Edge(maNhanh, maCon, d.Index, 2,
                        DuongCong(phia * (mepTrongNhanh + d.Width), tamY, phia * (cotYCon - 6), cy)));
                    xaNhat = Math.Max(xaNhat, cotYCon + 12 + nhan.Length * CharChild);
                }
                y += d.Block + BranchGap;
            }
            if (phia > 0) xaNhatPhai = xaNhat; else xaNhatTrai = xaNhat;
        }

        var minX = -xaNhatTrai - Padding;
        var minY = -caoNhat / 2 - Padding;
        var viewBox = string.Join(' ', Num(minX), Num(minY), Num(xaNhatPhai + xaNhatTrai + 2 * Padding), Num(caoNhat + 2 * Padding));
        return new Drawing(nodes, edges, viewBox);
    }

    /// <summary>
    /// Số cho thuộc tính SVG — LUÔN dấu chấm thập phân. Razor in số double theo văn hoá của luồng,
    /// mà vi-VN dùng dấu phẩy: "190,5" trong toạ độ SVG là HAI số, cả hình vẽ lệch mà không báo lỗi.
    /// </summary>
    public static string Num(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Đường cong Bézier bậc ba tiếp tuyến NẰM NGANG ở hai đầu — nét nối mềm kiểu sơ đồ vẽ tay.</summary>
    private static string DuongCong(double x0, double y0, double x1, double y1)
    {
        var giua = (x0 + x1) / 2;
        return $"M{Num(x0)} {Num(y0)} C{Num(giua)} {Num(y0)} {Num(giua)} {Num(y1)} {Num(x1)} {Num(y1)}";
    }

    private static int DaiNhat(IReadOnlyList<string> dong) => dong.Count == 0 ? 0 : dong.Max(d => d.Length);

    /// <summary>
    /// Ngắt nhãn thành tối đa <paramref name="soDong"/> dòng, mỗi dòng tối đa <paramref name="moiDong"/>
    /// ký tự, ngắt ở khoảng trắng. Một từ dài hơn cả dòng thì cắt cứng. Còn thừa chữ thì dòng cuối kết
    /// bằng "…" — nhãn đầy đủ vẫn có trong chú giải và danh sách bên cạnh.
    /// </summary>
    public static IReadOnlyList<string> NgatDong(string? s, int moiDong, int soDong)
    {
        var tu = (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var dong = new List<string>();
        var hienTai = new StringBuilder();
        var conThua = false;
        foreach (var t0 in tu)
        {
            var t = t0.Length > moiDong ? t0[..(moiDong - 1)] + "…" : t0;
            if (hienTai.Length == 0) { hienTai.Append(t); continue; }
            if (hienTai.Length + 1 + t.Length <= moiDong) { hienTai.Append(' ').Append(t); continue; }
            dong.Add(hienTai.ToString());
            hienTai.Clear().Append(t);
            if (dong.Count == soDong) { conThua = true; break; }
        }
        if (!conThua && hienTai.Length > 0) dong.Add(hienTai.ToString());
        if (conThua)
        {
            var cuoi = dong[^1];
            dong[^1] = (cuoi.Length >= moiDong ? cuoi[..(moiDong - 1)] : cuoi).TrimEnd() + "…";
        }
        return dong;
    }

    // ── tiện ích chữ ───────────────────────────────────────────────────────────────────────────

    private static string Chu(JsonElement muc, string ten)
        => muc.TryGetProperty(ten, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

    /// <summary>Gom khoảng trắng, bỏ dấu đầu dòng/số thứ tự mô hình hay thêm, cắt cho vừa.</summary>
    private static string CatNhan(string? s)
    {
        var gon = string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('-', '*', '•', ' ', '.', ':');
        return gon.Length <= MaxLabelChars ? gon : gon[..MaxLabelChars].TrimEnd() + "…";
    }

    private static string CatGhiChu(string? s)
    {
        var gon = string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return gon.Length <= MaxNoteChars ? gon : gon[..MaxNoteChars].TrimEnd() + "…";
    }

    /// <summary>Nhãn rút gọn cho hình vẽ. Cắt ở ranh giới từ nếu được, để không cụt giữa một chữ.</summary>
    public static string RutGon(string? s, int max)
    {
        var chu = (s ?? "").Trim();
        if (chu.Length <= max) return chu;
        var cat = chu[..max];
        var khoang = cat.LastIndexOf(' ');
        if (khoang > max / 2) cat = cat[..khoang];
        return cat.TrimEnd() + "…";
    }
}
