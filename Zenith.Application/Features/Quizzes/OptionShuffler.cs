using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-12-02, đợt 47) XÁO VỊ TRÍ PHƯƠNG ÁN của câu trắc nghiệm do AI sinh.
///
/// ━━ VÌ SAO CÓ LỚP NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chạy thử trên web thật (02/12): bài quiz 10 câu sinh từ tài liệu CSDL có đáp án đúng ở A
/// CẢ MƯỜI CÂU. Không phải ngẫu nhiên — mẫu JSON trong prompt ghi <c>"correctAnswer":"A. ..."</c>
/// và <c>"misconceptions":[null,...]</c> (phần tử đầu là đáp án đúng), mô hình bắt chước đúng
/// mẫu đó. Hệ quả: người học bấm A cả bài là được 100%, điểm số và mọi phân tích điểm yếu dựng
/// trên đó (mức nắm, đoán bừa, hiểu nhầm) đều vô nghĩa — và giảng viên làm thử một bài là thấy.
///
/// Sửa trong prompt ("hãy đặt đáp án ở vị trí ngẫu nhiên") không đủ: mô hình ngôn ngữ rất kém
/// trong việc tự tạo ngẫu nhiên. Xáo ở phía máy chủ thì chắc chắn, và kiểm thử được.
///
/// ━━ QUY TẮC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// • Chỉ đổi THỨ TỰ, không đổi nội dung: bỏ nhãn "A. " cũ, xáo, gắn lại nhãn theo vị trí mới,
///   và đáp án đúng được viết lại đúng bằng phương án (đã gắn nhãn mới) chứa nội dung cũ.
/// • KHÔNG xáo khi có phương án nói về VỊ TRÍ của phương án khác ("Cả A và B", "Tất cả các đáp
///   án trên") — xáo là làm câu hỏi sai nghĩa. Dùng đúng danh sách nhận diện của DistractorNotes.
/// • KHÔNG xáo khi không xác định chắc được phương án nào là đáp án (không khớp, hoặc khớp hai
///   phương án) — thà để nguyên thứ tự còn hơn chấm sai.
/// • Phương án không mang nhãn chữ cái thì xáo mà không gắn nhãn.
/// Nhãn hiểu nhầm (DistractorNotes) tra theo nội dung đã bỏ nhãn chữ cái (TagFor ⇒ Key), nên
/// vẫn đúng sau khi đổi nhãn — không phải viết lại.
/// </summary>
public static class OptionShuffler
{
    public sealed record Ket(List<string> Options, string CorrectAnswer, bool DaXao);

    public static Ket Shuffle(IReadOnlyList<string> options, string correctAnswer, Random rng)
    {
        var giuNguyen = new Ket(options.ToList(), correctAnswer, false);
        if (options.Count < 2 || string.IsNullOrWhiteSpace(correctAnswer)) return giuNguyen;
        if (options.Any(DistractorNotes.IsGeneric)) return giuNguyen;

        var noiDung = options.Select(DistractorNotes.StripLetter).ToList();
        var khoaDung = DistractorNotes.Key(correctAnswer);
        var viTriDung = Enumerable.Range(0, options.Count).Where(i => DistractorNotes.Key(noiDung[i]) == khoaDung).ToList();
        if (viTriDung.Count != 1) return giuNguyen;

        // Chỉ gắn lại nhãn khi MỌI phương án vốn có nhãn — tránh biến "Đúng/Sai" hay cụm tự do thành "A. Đúng".
        var coNhan = options.All(o => !string.Equals(DistractorNotes.StripLetter(o), o.Trim(), StringComparison.Ordinal));

        var thuTu = Enumerable.Range(0, options.Count).ToArray();
        for (var i = thuTu.Length - 1; i > 0; i--)   // Fisher–Yates
        {
            var j = rng.Next(i + 1);
            (thuTu[i], thuTu[j]) = (thuTu[j], thuTu[i]);
        }

        var moi = new List<string>(options.Count);
        string dapAnMoi = correctAnswer;
        for (var k = 0; k < thuTu.Length; k++)
        {
            var goc = thuTu[k];
            var chu = coNhan ? $"{(char)('A' + k)}. {noiDung[goc]}" : options[goc];
            moi.Add(chu);
            if (goc == viTriDung[0]) dapAnMoi = chu;
        }
        return new Ket(moi, dapAnMoi, true);
    }
}
