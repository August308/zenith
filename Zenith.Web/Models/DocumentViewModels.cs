using Zenith.Application.Common.DTOs.Document;
using Zenith.Application.Features.Documents;

namespace Zenith.Web.Models;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Trang chi tiết một tài liệu (Views/Document/Detail.cshtml) — nay là
/// "trang chủ" của tài liệu: bản tóm lược để học + mọi việc làm được với nó.
/// </summary>
public class DocumentDetailViewModel
{
    public DocumentDto Doc { get; set; } = null!;

    /// <summary>null = chưa soạn (hoặc bản lưu hỏng) ⇒ trang hiện nút "Soạn bản tóm lược".</summary>
    public StudyBrief.Brief? BriefData { get; set; }

    /// <summary>Chỉ chủ tài liệu thấy nút xoá. Sinh viên đọc tài liệu khoá học thì không.</summary>
    public bool IsOwner { get; set; }

    public int NoteCount { get; set; }
    public int QuizCount { get; set; }
    public int FlashcardCount { get; set; }

    public bool IsReady => Doc.Status == Zenith.Domain.Enums.DocumentStatus.Ready;
}

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Màn CHIA ĐÔI "đọc + hỏi" (Views/Document/Study.cshtml): tài liệu bên
/// trái, khung hỏi đáp bên phải, bấm vào nguồn của câu trả lời là cuộn tới đúng đoạn đó.
/// </summary>
public class DocumentStudyViewModel
{
    public Guid DocumentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int TotalChunks { get; set; }
    public int TotalPages { get; set; }
    public int ChunksPerPage { get; set; }

    /// <summary>Đoạn cần cuộn tới ngay khi mở (từ tham số ?chunk=). null = mở từ đầu.</summary>
    public int? FocusChunk { get; set; }

    public Guid SessionId { get; set; }
    public ChatPanelViewModel Panel { get; set; } = new();

    /// <summary>🆕 (2026-10-26, đợt 30) Mục lục cả tài liệu cho cột trái của màn Đọc + hỏi (bố cục 3 cột kiểu
    /// NotebookLM: mục lục | đọc | hỏi). Dùng lại ReaderFormat.BuildToc của trình đọc — một luật, hai nơi hiển thị.</summary>
    public List<Zenith.Application.Features.Documents.ReaderFormat.TocItem> Toc { get; set; } = new();
}

/// <summary>
/// 🆕 (2026-10-21, đợt 26) Trang sơ đồ tư duy (Views/Document/MindMap.cshtml).
/// <see cref="Drawing"/> là bố cục đã tính sẵn ở máy chủ (MindMap.Layout) — view chỉ việc vẽ, không
/// tính toán hình học trong Razor.
/// </summary>
/// <summary>🆕 (2026-10-22, đợt 27) Trang "Tổng quan âm thanh" (Views/Document/AudioOverview.cshtml).</summary>
public class AudioOverviewViewModel
{
    public Guid DocumentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsReady { get; set; }
    /// <summary>null = chưa có kịch bản (hoặc bản lưu hỏng) ⇒ trang hiện biểu mẫu tạo.</summary>
    public AudioOverview.Script? Script { get; set; }
    /// <summary>Số đoạn mỗi trang của trình đọc — để dựng liên kết "Đoạn 12" tới đúng trang.</summary>
    public int ChunksPerPage { get; set; } = 5;

    /// <summary>Đường dẫn tới đoạn nguồn trong trình đọc. Dựng bằng C# — xem chú thích "địa chỉ email" ở MindMap.cshtml.</summary>
    public string SourceHref(int chunkIndex)
        => "/document/read/" + DocumentId + "?page=" + (chunkIndex / Math.Max(1, ChunksPerPage)) + "#chunk-" + chunkIndex;
}

public class MindMapViewModel
{
    public Guid DocumentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsReady { get; set; }
    public bool IsOwner { get; set; }
    public MindMap.Map? Map { get; set; }
    public MindMap.Drawing Drawing { get; set; } = MindMap.Drawing.Empty;
}
