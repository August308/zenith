// ══════════════════════════════════════════════════════════════════════════════════════
// TỆP NÀY ĐÃ ĐƯỢC LÀM RỖNG CÓ CHỦ Ý (2026-10-04, đợt 22) — XOÁ ĐƯỢC, và NÊN xoá.
//
// DocumentHub đã GỘP vào NotificationHub (cùng thư mục). Hai lớp giống nhau từng dòng — đều chỉ đưa
// kết nối vào nhóm "user-{id}" — nên mỗi trang phải mở hai WebSocket cho việc của một. Hai sự kiện
// DocumentReady / DocumentFailed nay đi qua /hubs/notification; xem zenith.js mục 3 và
// SignalRNotificationService.
//
// Vì sao là tệp rỗng chứ không phải đã xoá: công cụ soạn mã của đợt 22 ghi đè được tệp trên máy
// nhưng không xoá được. Một tệp .cs chỉ có chú thích thì không đóng góp gì vào bản dựng, nên
// làm rỗng là cách chắc chắn để lớp bên trong biến mất NGAY, không phụ thuộc vào việc có ai nhớ
// đi xoá hay không. Bàn giao đợt 18 đã ghi "đã xoá" cho thư mục Zenith.Web/Hubs trong khi tệp vẫn
// còn nguyên — lần này tài liệu nói đúng điều đang có trên đĩa.
// ══════════════════════════════════════════════════════════════════════════════════════
