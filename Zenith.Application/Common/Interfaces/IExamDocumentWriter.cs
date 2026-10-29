using Zenith.Application.Features.Exams;

namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) Xuất đề thi ra tệp Word (.docx). Giao diện nằm ở tầng Application, cài đặt
/// (dùng DocumentFormat.OpenXml) nằm ở Infrastructure — cùng cách với IDocumentTextExtractor.
/// </summary>
public interface IExamDocumentWriter
{
    /// <summary>Một tệp chứa các mã đề nối tiếp nhau, mỗi mã bắt đầu ở trang mới; cuối tệp là bảng đáp án nếu <paramref name="includeKey"/>.</summary>
    byte[] WritePapers(IReadOnlyList<ExamPrintModel.PrintPaper> papers, bool includeKey);
}
