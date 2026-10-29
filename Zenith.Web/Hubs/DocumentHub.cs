// ══════════════════════════════════════════════════════════════════════════════════════
// TỆP NÀY ĐÃ ĐƯỢC LÀM RỖNG CÓ CHỦ Ý (2026-10-04, đợt 22) — XOÁ ĐƯỢC, và NÊN xoá.
//
// Từng chứa một lớp DocumentHub TRÙNG TÊN với lớp ở Zenith.Infrastructure, sót lại từ lần chuyển
// hub sang tầng Infrastructure (25/08). Không ai gọi nó; nó chỉ chờ một dòng `using Zenith.Web.Hubs;`
// để gây lỗi mơ hồ tên — xem chú thích chỗ MapHub trong Program.cs.
//
// Vì sao là tệp rỗng chứ không phải đã xoá: công cụ soạn mã của đợt 22 ghi đè được tệp trên máy
// nhưng không xoá được. Một tệp .cs chỉ có chú thích thì không đóng góp gì vào bản dựng, nên
// làm rỗng là cách chắc chắn để lớp bên trong biến mất NGAY, không phụ thuộc vào việc có ai nhớ
// đi xoá hay không. Bàn giao đợt 18 đã ghi "đã xoá" cho thư mục Zenith.Web/Hubs trong khi tệp vẫn
// còn nguyên — lần này tài liệu nói đúng điều đang có trên đĩa.
// ══════════════════════════════════════════════════════════════════════════════════════
