using Google.Protobuf.Collections;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.AI;

/// <summary>
/// Implementation của IVectorService dùng Qdrant.Client C# (gRPC).
/// 🆕 Zenith: EduRAG dùng Python để quản lý Qdrant — Zenith dùng C# client trực tiếp.
/// Collection: "zenith_documents", vector size: 1024 (Cohere Embed v4.0 — xem
/// GeminiAiService.GenerateEmbeddingAsync, KHÔNG phải 768 như bản SRS gốc), distance: Cosine.
/// ⚠️ QdrantClient nói chuyện qua gRPC (mặc định port 6334), KHÁC với port REST 6333 mà
/// Qdrant dashboard dùng — appsettings.json:Qdrant:Port phải là 6334 khi tự chạy Docker local.
/// 🔧 (2026-08-25) Thêm hỗ trợ Qdrant Cloud (https://cloud.qdrant.io) — dùng khi máy không bật
/// được ảo hóa nên không chạy được Docker Desktop. Qdrant Cloud cần: Host là domain cluster
/// (dạng "xxx-xxx.aws.cloud.qdrant.io", KHÔNG kèm "https://" hay port), Port vẫn 6334, Https=true,
/// và ApiKey lấy từ trang quản lý cluster. Đọc config qua Qdrant:ApiKey/Qdrant:Https — để trống/false
/// (mặc định) thì vẫn kết nối local Docker như cũ, không ảnh hưởng gì nếu không set.
/// </summary>
public class QdrantVectorService : IVectorService
{
    private readonly ILogger<QdrantVectorService> _logger;
    private readonly QdrantClient _client;

    private const string CollectionName = "zenith_documents";
    private const int VectorSize = 1024; // Cohere embed-v4.0, output_dimension=1024 (768 không được Cohere hỗ trợ)

    // 🔧 (2026-08-25) Cờ static (dùng chung mọi instance/request) — chỉ cần tạo payload index
    // "documentId" MỘT LẦN cho cả vòng đời process, tránh gọi CreatePayloadIndexAsync lặp lại ở
    // mỗi lần Upsert (rất tốn nếu gọi lại cho từng chunk khi xử lý tài liệu).
    private static bool _documentIdIndexEnsured = false;
    private static readonly SemaphoreSlim _indexLock = new(1, 1);

    /// <summary>
    /// 🔧 (2026-09-03) NHẬN QdrantClient QUA DI thay vì tự `new` trong constructor.
    ///
    /// QdrantClient là IDisposable và overload (host, port, https, apiKey) TỰ TẠO VÀ SỞ HỮU
    /// một GrpcChannel — tức là một SocketsHttpHandler kèm kết nối HTTP/2 giữ mở. Lớp này
    /// đăng ký Scoped, nên bản cũ dựng một channel mới cho MỖI lượt chat, mỗi lần tìm kiếm và
    /// mỗi lần health check gọi tới; lại không cài IDisposable nên không channel nào được
    /// đóng. Chạy vài giờ là phình bộ nhớ và cạn socket.
    ///
    /// QdrantClient an toàn đa luồng, nên vòng đời đúng của nó là Singleton — đăng ký ở
    /// Program.cs. Việc cờ _documentIdIndexEnsured vốn đã là `static` cho thấy ngay từ đầu ý
    /// định vẫn là dùng chung một client cho cả tiến trình; bản cũ chỉ là cài đặt chưa khớp
    /// với ý định đó.
    ///
    /// Service này KHÔNG dispose _client: nó không sở hữu client nữa, container DI mới là bên
    /// sở hữu và sẽ dispose lúc tắt ứng dụng. Dispose ở đây sẽ giết channel dùng chung ngay
    /// sau request đầu tiên.
    /// </summary>
    public QdrantVectorService(QdrantClient client, ILogger<QdrantVectorService> logger)
    {
        _logger = logger;
        _client = client;
    }

    /// <summary>
    /// Tạo collection "zenith_documents" nếu chưa tồn tại (size=1024, distance=Cosine).
    /// Gọi ở đầu UpsertAsync — CollectionExistsAsync rẻ nên không cần cache riêng.
    /// </summary>
    private async Task EnsureCollectionExistsAsync(CancellationToken ct = default)
    {
        var exists = await _client.CollectionExistsAsync(CollectionName, ct);
        if (!exists)
        {
            _logger.LogInformation("Qdrant collection '{Collection}' chưa tồn tại — tạo mới (size={Size}, Cosine)", CollectionName, VectorSize);
            await _client.CreateCollectionAsync(
                collectionName: CollectionName,
                vectorsConfig: new VectorParams { Size = VectorSize, Distance = Distance.Cosine },
                cancellationToken: ct);
        }

        await EnsureDocumentIdIndexAsync(ct);
    }

    /// <summary>
    /// 🆕 (2026-08-25) FIX BUG: SearchAsync lọc theo "documentId" (Filter/Match.Keyword) nhưng
    /// Qdrant Cloud (và Qdrant bản mới nói chung) từ chối filter theo field CHƯA CÓ payload index,
    /// trả lỗi "Index required but not found for documentId" — khiến SearchAsync luôn fail/rỗng,
    /// RAG chat luôn rơi vào nhánh fallback dù chunk đã có sẵn (điểm số không liên quan gì ở đây,
    /// lỗi xảy ra TRƯỚC khi kịp tính điểm). Field lưu dạng string (Guid.ToString(), xem
    /// ToQdrantValue) nên dùng Keyword — đúng loại Qdrant liệt kê trong thông báo lỗi
    /// ([keyword, uuid]). Áp dụng cho collection CŨ đã tồn tại từ trước (không chỉ collection mới
    /// tạo) — gọi ở cả 2 nhánh của EnsureCollectionExistsAsync. Bọc try/catch vì nếu index đã tồn
    /// tại sẵn (ví dụ do lần chạy trước đã tạo) Qdrant có thể báo lỗi "already exists" — không phải
    /// lỗi thật, bỏ qua.
    /// </summary>
    private async Task EnsureDocumentIdIndexAsync(CancellationToken ct)
    {
        if (_documentIdIndexEnsured) return;

        await _indexLock.WaitAsync(ct);
        try
        {
            if (_documentIdIndexEnsured) return;

            // 🆕 (2026-09-01) Tạo index cho CẢ "userId" nữa. Lý do: SearchAsync nay lọc theo
            // userId để không lẫn tài liệu giữa các người dùng (xem chú thích tham số userId
            // trong IVectorService) — mà Qdrant từ chối lọc theo field chưa có payload index,
            // đúng như lỗi từng gặp với documentId hồi 2026-08-25.
            foreach (var field in new[] { "documentId", "userId" })
            {
                try
                {
                    await _client.CreatePayloadIndexAsync(CollectionName, field, PayloadSchemaType.Keyword, cancellationToken: ct);
                    _logger.LogInformation("Đã tạo payload index '{Field}' (Keyword) trên collection '{Collection}'", field, CollectionName);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "CreatePayloadIndexAsync('{Field}') — có thể index đã tồn tại sẵn, bỏ qua lỗi này", field);
                }
            }

            _documentIdIndexEnsured = true;
        }
        finally
        {
            _indexLock.Release();
        }
    }

    /// <summary>Upsert vector vào collection. Payload: {documentId, chunkIndex, content, userId}</summary>
    public async Task UpsertAsync(string pointId, float[] vector, Dictionary<string, object> payload, CancellationToken ct = default)
    {
        await EnsureCollectionExistsAsync(ct);

        var point = new PointStruct
        {
            Id = ParsePointId(pointId),
            Vectors = vector
        };
        foreach (var kv in payload)
            point.Payload[kv.Key] = ToQdrantValue(kv.Value);

        await _client.UpsertAsync(CollectionName, new List<PointStruct> { point }, cancellationToken: ct);
    }

    /// <summary>
    /// Search top-K vectors gần nhất theo cosine similarity. Filter theo documentId nếu có.
    /// KHÔNG tự áp ngưỡng score ở đây — caller (RAG chat handler) tự quyết định ngưỡng
    /// relevance (0.6 theo SRS) vì đó là business rule của use case, không phải hạ tầng vector DB.
    /// </summary>
    public async Task<IReadOnlyList<VectorSearchResult>> SearchAsync(float[] queryVector, int topK = 5, Guid? documentId = null, Guid? userId = null, CancellationToken ct = default)
    {
        // 🆕 (2026-08-29) NF-P-05 — SRS đặt mốc 200ms cho tìm kiếm vector top-5
        using var _perf = Zenith.Application.Common.PerfTimer.Start(_logger, "NF-P-05 QdrantSearch", 200);

        try
        {
            var exists = await _client.CollectionExistsAsync(CollectionName, ct);
            if (!exists) return Array.Empty<VectorSearchResult>();

            // Đảm bảo có payload index "documentId" trước khi filter — xem chi tiết bug ở
            // EnsureDocumentIdIndexAsync. Áp dụng ngay cho tài liệu đã upload từ trước, không cần
            // upload tài liệu mới mới kích hoạt được fix.
            await EnsureDocumentIdIndexAsync(ct);

            // 🔧 (2026-09-01) Gộp nhiều điều kiện vào cùng một Filter.Must (quan hệ VÀ).
            // documentId thu hẹp về đúng tài liệu đang chat; userId là hàng rào bảo mật, cần
            // thiết nhất đúng ở trường hợp documentId = null (chat không gắn tài liệu) — khi đó
            // trước đây truy vấn quét cả collection của mọi người dùng.
            Filter? filter = null;
            if (documentId.HasValue || userId.HasValue)
            {
                filter = new Filter();

                if (documentId.HasValue)
                    filter.Must.Add(new Condition
                    {
                        Field = new FieldCondition
                        {
                            Key = "documentId",
                            Match = new Match { Keyword = documentId.Value.ToString() }
                        }
                    });

                if (userId.HasValue)
                    filter.Must.Add(new Condition
                    {
                        Field = new FieldCondition
                        {
                            Key = "userId",
                            Match = new Match { Keyword = userId.Value.ToString() }
                        }
                    });
            }

            var results = await _client.SearchAsync(
                collectionName: CollectionName,
                vector: queryVector,
                filter: filter,
                limit: (ulong)Math.Max(1, topK),
                cancellationToken: ct);

            return results.Select(r => new VectorSearchResult(
                PointId: PointIdToString(r.Id),
                Score: r.Score,
                Content: GetPayloadString(r.Payload, "content"),
                DocumentId: GetPayloadGuid(r.Payload, "documentId"),
                ChunkIndex: GetPayloadInt(r.Payload, "chunkIndex")
            )).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Qdrant SearchAsync thất bại — trả về danh sách rỗng (RAG chat sẽ fallback)");
            return Array.Empty<VectorSearchResult>();
        }
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Tìm trong một nhóm tài liệu (hỏi đáp trên cả khoá học) — xem hợp
    /// đồng trong IVectorService.
    ///
    /// Bộ lọc dùng <c>Should</c>: trong Qdrant, một Filter chỉ có Should nghĩa là "khớp ÍT NHẤT
    /// MỘT điều kiện" — tức là documentId thuộc danh sách. Không dùng Match.Keywords (khớp-bất-kỳ
    /// trong một điều kiện) dù gọn hơn: Should có mặt ở mọi phiên bản thư viện, còn kiểu
    /// RepeatedStrings đổi tên giữa các bản — và dự án này không biên dịch thử được ở mọi nơi.
    /// </summary>
    public async Task<IReadOnlyList<VectorSearchResult>> SearchInDocumentsAsync(
        float[] queryVector, int topK, IReadOnlyCollection<Guid> documentIds, CancellationToken ct = default)
    {
        // Rỗng ⇒ rỗng. Xem cảnh báo trong IVectorService: tuyệt đối không để rơi xuống một truy
        // vấn không có bộ lọc.
        if (documentIds == null || documentIds.Count == 0) return Array.Empty<VectorSearchResult>();

        using var _perf = Zenith.Application.Common.PerfTimer.Start(_logger, "NF-P-05 QdrantSearch", 200);

        try
        {
            var exists = await _client.CollectionExistsAsync(CollectionName, ct);
            if (!exists) return Array.Empty<VectorSearchResult>();

            await EnsureDocumentIdIndexAsync(ct);

            var filter = new Filter();
            foreach (var id in documentIds.Distinct())
                filter.Should.Add(new Condition
                {
                    Field = new FieldCondition
                    {
                        Key = "documentId",
                        Match = new Match { Keyword = id.ToString() }
                    }
                });

            var results = await _client.SearchAsync(
                collectionName: CollectionName,
                vector: queryVector,
                filter: filter,
                limit: (ulong)Math.Max(1, topK),
                cancellationToken: ct);

            return results.Select(r => new VectorSearchResult(
                PointId: PointIdToString(r.Id),
                Score: r.Score,
                Content: GetPayloadString(r.Payload, "content"),
                DocumentId: GetPayloadGuid(r.Payload, "documentId"),
                ChunkIndex: GetPayloadInt(r.Payload, "chunkIndex")
            )).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Qdrant SearchInDocumentsAsync thất bại — trả về danh sách rỗng (RAG chat sẽ fallback)");
            return Array.Empty<VectorSearchResult>();
        }
    }

    /// <summary>
    /// Xóa vectors theo danh sách pointIds — gọi khi Document bị xóa.
    /// 🔧 (2026-08-25) Qdrant.Client 1.12.0 (bản đang dùng, xem .csproj) CHỈ có overload
    /// DeleteAsync(string, IReadOnlyList&lt;Guid&gt;, ...) / IReadOnlyList&lt;ulong&gt; / Filter — KHÔNG có
    /// overload nhận IReadOnlyList&lt;PointId&gt; (chỉ xuất hiện ở bản mới hơn trên GitHub main, chưa
    /// release). Trước đây gọi nhầm với List&lt;PointId&gt; nên build lỗi CS1503. Toàn bộ point ID trong
    /// hệ thống đều là GUID (xem DocumentProcessingJob: pointId = Guid.NewGuid()) nên parse thẳng
    /// sang Guid rồi dùng overload IReadOnlyList&lt;Guid&gt; là đúng và đơn giản hơn ParsePointId (vốn
    /// chỉ cần cho UpsertAsync/SearchAsync — 2 chỗ đó vẫn dùng PointStruct.Id kiểu PointId bình
    /// thường, không đổi gì).
    /// </summary>
    public async Task DeleteAsync(IEnumerable<string> pointIds, CancellationToken ct = default)
    {
        var ids = pointIds.Select(id => Guid.TryParse(id, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue).Select(g => g!.Value).ToList();
        if (ids.Count == 0) return;

        try
        {
            await _client.DeleteAsync(CollectionName, ids, cancellationToken: ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Qdrant DeleteAsync thất bại cho {Count} point(s)", ids.Count);
        }
    }

    /// <summary>Ping Qdrant — dùng cho health check endpoint (/health).</summary>
    public async Task<bool> IsHealthyAsync(CancellationToken ct = default)
    {
        try
        {
            await _client.ListCollectionsAsync(ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Qdrant health check thất bại");
            return false;
        }
    }

    // ── Helpers ──────────────────────────────────────────────────

    private static PointId ParsePointId(string pointId)
        => Guid.TryParse(pointId, out var g) ? new PointId { Uuid = g.ToString() } : new PointId { Uuid = pointId };

    private static string PointIdToString(PointId id)
        => id.HasUuid ? id.Uuid : id.HasNum ? id.Num.ToString() : id.ToString();

    private static Value ToQdrantValue(object? o) => o switch
    {
        null => new Value { NullValue = 0 },
        string s => s,
        bool b => b,
        int i => (long)i,
        long l => l,
        float f => (double)f,
        double d => d,
        Guid g => g.ToString(),
        _ => o.ToString() ?? ""
    };

    private static string GetPayloadString(MapField<string, Value> payload, string key)
        => payload.TryGetValue(key, out var v) ? (v.KindCase == Value.KindOneofCase.StringValue ? v.StringValue : v.ToString()) : "";

    private static Guid GetPayloadGuid(MapField<string, Value> payload, string key)
        => Guid.TryParse(GetPayloadString(payload, key), out var g) ? g : Guid.Empty;

    private static int GetPayloadInt(MapField<string, Value> payload, string key)
    {
        if (payload.TryGetValue(key, out var v) && v.KindCase == Value.KindOneofCase.IntegerValue)
            return (int)v.IntegerValue;
        return 0;
    }
}
