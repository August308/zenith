using System.Text.Json;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) CHẤM BÀI THI — thuần.
///
/// Bài làm lưu câu trả lời theo ĐỀ GỐC: với trắc nghiệm là CHỈ SỐ phương án trong đề gốc (không phải
/// chữ cái người thi nhìn thấy), với điền khuyết là chữ đã gõ. Vì thế hàm chấm không cần biết người
/// đó làm mã đề nào — và không thể chấm nhầm vì tra sai bảng đáp án của mã khác.
///
/// Điểm quy về THANG 10: tổng điểm các câu đúng / tổng điểm của đề × 10, làm tròn 2 chữ số.
/// </summary>
public static class ExamGrading
{
    public const double Scale = 10.0;

    /// <summary>Chữ điền khuyết dài tối đa — cùng trần với quiz (chống nhồi lời nhắc, chống phình CSDL).</summary>
    public const int MaxFreeTextChars = 300;

    public sealed record KeyItem(Guid Id, QuestionType Type, IReadOnlyList<string> Options, string CorrectAnswer, double Points);

    public sealed record ItemResult(Guid Id, bool Answered, bool Correct, int? ChosenIndex, string? ChosenText, double Earned);

    public sealed record Graded(double Score, int Correct, int Total, int Answered, List<ItemResult> Items);

    /// <summary>Đọc AnswersJson; hỏng thì coi như chưa trả lời câu nào.</summary>
    public static Dictionary<Guid, string> ParseAnswers(string? json)
    {
        var ketQua = new Dictionary<Guid, string>();
        if (string.IsNullOrWhiteSpace(json)) return ketQua;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return ketQua;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (!Guid.TryParse(p.Name, out var ma)) continue;
                var giaTri = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString(),
                    JsonValueKind.Number => p.Value.GetRawText(),
                    _ => null
                };
                if (giaTri != null) ketQua[ma] = giaTri;
            }
        }
        catch (JsonException) { /* bài làm hỏng định dạng = chưa trả lời */ }
        return ketQua;
    }

    public static string SerializeAnswers(IReadOnlyDictionary<Guid, string> answers)
        => JsonSerializer.Serialize(answers.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value));

    /// <summary>
    /// Lọc câu trả lời gửi lên TRƯỚC khi lưu: bỏ mã câu không thuộc đề, bỏ chỉ số phương án ngoài
    /// khoảng, cắt chữ điền khuyết. Cái được lưu xuống luôn là thứ hàm chấm hiểu được — không có
    /// đường nào cho một chuỗi lạ nằm trong AnswersJson rồi nổ ở trang phân tích ba ngày sau.
    /// </summary>
    public static Dictionary<Guid, string> Sanitize(IReadOnlyDictionary<Guid, string>? raw, IReadOnlyList<KeyItem> key)
    {
        var sach = new Dictionary<Guid, string>();
        if (raw == null) return sach;

        foreach (var cau in key)
        {
            if (!raw.TryGetValue(cau.Id, out var giaTri) || giaTri == null) continue;

            if (cau.Type == QuestionType.FillInBlank)
            {
                var chu = giaTri.Trim();
                if (chu.Length == 0) continue;
                sach[cau.Id] = chu.Length <= MaxFreeTextChars ? chu : chu[..MaxFreeTextChars];
            }
            else if (int.TryParse(giaTri, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var chiSo)
                     && chiSo >= 0 && chiSo < cau.Options.Count)
            {
                sach[cau.Id] = chiSo.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return sach;
    }

    /// <summary>
    /// Gộp câu trả lời vừa gửi lên vào bản đã lưu: khoá có trong bản gửi thì ĐÈ, giá trị rỗng thì XOÁ
    /// (người thi xoá trắng ô điền khuyết), khoá KHÔNG có trong bản gửi thì GIỮ bản đã lưu.
    ///
    /// Vì sao gộp mà không thay hẳn: bản gửi lên do JavaScript của trang gom lại. Nếu vì bất kỳ lý do
    /// gì nó gom thiếu (script lỗi giữa chừng, trình duyệt cũ, một tiện ích chặn) thì thay hẳn sẽ
    /// xoá sạch những câu đã lưu tự động — người thi mất bài mà không biết. Gộp thì trường hợp xấu
    /// nhất là giữ nguyên bản đã lưu.
    /// </summary>
    public static Dictionary<Guid, string> Merge(IReadOnlyDictionary<Guid, string>? stored, IReadOnlyDictionary<Guid, string>? incoming)
    {
        var ketQua = new Dictionary<Guid, string>();
        if (stored != null)
            foreach (var kv in stored) ketQua[kv.Key] = kv.Value;
        if (incoming != null)
            foreach (var kv in incoming)
            {
                if (string.IsNullOrWhiteSpace(kv.Value)) ketQua.Remove(kv.Key);
                else ketQua[kv.Key] = kv.Value;
            }
        return ketQua;
    }

    /// <summary>
    /// 🆕 (2026-10-08, đợt 24 — soát lỗi) ĐỔI HỆ QUY CHIẾU: trang làm bài gửi lên VỊ TRÍ HIỂN THỊ của
    /// phương án (0 = ô A người thi nhìn thấy trong MÃ ĐỀ của họ); hàm này đổi nó về CHỈ SỐ GỐC để lưu.
    ///
    /// Vì sao trang không gửi thẳng chỉ số gốc (bản đầu làm thế): chỉ số gốc nằm ngay trong mã nguồn
    /// trang (value="0"). Giảng viên quen gõ đáp án đúng vào ô đầu tiên rồi trông vào phép trộn — khi
    /// đó "0" CHÍNH LÀ đáp án, đọc được bằng F12. Hai người khác mã đề cũng dóng được phương án với
    /// nhau qua con số ấy, tức là phép trộn phương án mất tác dụng. Vị trí hiển thị thì không nói gì
    /// ngoài điều người thi đã thấy trên màn hình.
    ///
    /// Tiện thể làm luôn việc lọc bản GỬI LÊN trước khi gộp: giá trị không đọc được (chỉ số ngoài
    /// khoảng, "2.0", chữ lạ) bị BỎ — không được phép đè lên một câu trả lời hợp lệ đã lưu rồi bị
    /// Sanitize xoá mất. Giá trị RỖNG được giữ lại vì nó có nghĩa "xoá câu trả lời này" (xem Merge).
    /// </summary>
    /// <param name="optionOrder">Mã câu → OptionOrder của mã đề người đó làm (xem ExamShuffler.VersionItem).</param>
    public static Dictionary<Guid, string> FromDisplayed(IReadOnlyDictionary<Guid, string>? incoming, IReadOnlyList<KeyItem> key, IReadOnlyDictionary<Guid, int[]> optionOrder)
    {
        var ketQua = new Dictionary<Guid, string>();
        if (incoming == null) return ketQua;

        foreach (var cau in key)
        {
            if (!incoming.TryGetValue(cau.Id, out var giaTri) || giaTri == null) continue;
            if (string.IsNullOrWhiteSpace(giaTri)) { ketQua[cau.Id] = string.Empty; continue; }

            if (cau.Type == QuestionType.FillInBlank) { ketQua[cau.Id] = giaTri; continue; }

            if (!optionOrder.TryGetValue(cau.Id, out var thuTu)) continue;
            if (int.TryParse(giaTri, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var viTri)
                && viTri >= 0 && viTri < thuTu.Length && thuTu[viTri] >= 0 && thuTu[viTri] < cau.Options.Count)
            {
                ketQua[cau.Id] = thuTu[viTri].ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return ketQua;
    }

    /// <summary>Điểm của một câu khi chấm VÀ khi in: số không dương / không hữu hạn coi là 1. Một chỗ duy nhất, để tổng điểm in trên đề không lệch với tổng điểm lúc chấm.</summary>
    public static double EffectivePoints(double points) => points > 0 && double.IsFinite(points) ? points : 1;

    public static Graded Grade(IReadOnlyList<KeyItem> key, IReadOnlyDictionary<Guid, string>? answers)
    {
        var chiTiet = new List<ItemResult>(key.Count);
        double tongDiem = 0, datDuoc = 0;
        int dung = 0, daTraLoi = 0;

        foreach (var cau in key)
        {
            var diemCau = EffectivePoints(cau.Points);
            tongDiem += diemCau;

            string? giaTri = null;
            answers?.TryGetValue(cau.Id, out giaTri);

            if (cau.Type == QuestionType.FillInBlank)
            {
                var coTraLoi = !string.IsNullOrWhiteSpace(giaTri);
                var laDung = coTraLoi && AnswerMatcher.IsCorrect(QuestionType.FillInBlank, giaTri, cau.CorrectAnswer);
                if (coTraLoi) daTraLoi++;
                if (laDung) { dung++; datDuoc += diemCau; }
                chiTiet.Add(new ItemResult(cau.Id, coTraLoi, laDung, null, coTraLoi ? giaTri!.Trim() : null, laDung ? diemCau : 0));
                continue;
            }

            int? chon = null;
            if (int.TryParse(giaTri, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var chiSo)
                && chiSo >= 0 && chiSo < cau.Options.Count)
                chon = chiSo;

            var viTriDung = BankRules.CorrectIndex(cau.Options, cau.CorrectAnswer);
            var trung = chon.HasValue && viTriDung >= 0 && chon.Value == viTriDung;
            if (chon.HasValue) daTraLoi++;
            if (trung) { dung++; datDuoc += diemCau; }
            chiTiet.Add(new ItemResult(cau.Id, chon.HasValue, trung, chon, chon.HasValue ? cau.Options[chon.Value] : null, trung ? diemCau : 0));
        }

        var diem = tongDiem <= 0 ? 0 : Math.Round(datDuoc / tongDiem * Scale, 2, MidpointRounding.AwayFromZero);
        return new Graded(diem, dung, key.Count, daTraLoi, chiTiet);
    }
}
