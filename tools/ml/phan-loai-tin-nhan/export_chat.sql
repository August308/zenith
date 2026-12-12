-- Xuất câu hỏi THẬT người dùng đã gửi vào ô chat, để gán nhãn (xem nhan.md). Chạy trên CSDL Somee (bản đang chạy thật).
-- ⚠️ Kết quả là dữ liệu cá nhân của người dùng: .gitignore đã chặn du-lieu/that*.* — đừng gửi đi đâu khác.
-- Role = 0 là tin của người dùng (MessageRole.User). Bỏ câu thay thế của tin bị chặn và câu trùng nguyên văn.

-- ① Đếm trước: bao nhiêu tin, của bao nhiêu người — biết ngay có cần nhờ thêm người chat hay không.
SELECT COUNT(DISTINCT LTRIM(RTRIM(m.Content))) AS so_tin_khac_nhau,
       COUNT(DISTINCT s.UserId)                AS so_nguoi
FROM dbo.ChatMessages AS m
JOIN dbo.ChatSessions AS s ON s.Id = m.SessionId
WHERE m.Role = 0
  AND m.Content NOT LIKE N'[[]Tin nhắn đã bị chặn%'
  AND LEN(LTRIM(RTRIM(m.Content))) > 0;

-- ② Danh sách tin. Xuống dòng / tab trong tin được thay bằng dấu cách: không thì khi dán ra Notepad/Excel một tin nhiều
--    dòng sẽ vỡ thành nhiều hàng và lệch cột.
--    Cách lưu (tránh hỏng dấu tiếng Việt): bấm ô góc trái lưới kết quả thứ hai (chọn hết) → chuột phải "Copy with
--    Headers" → dán vào Notepad → File › Save As, Encoding = UTF-8, tên du-lieu\that.txt. Claude đổi sang that.csv và
--    làm tệp Excel có ô chọn nhãn để gán. (Đừng dùng "Save Results As" của SSMS: tệp ra không có tiêu đề cột và hay
--    hỏng dấu.)
SELECT DISTINCT
       LTRIM(RTRIM(REPLACE(REPLACE(REPLACE(m.Content, CHAR(13), N' '), CHAR(10), N' '), CHAR(9), N' '))) AS text,
       '' AS nhan
FROM dbo.ChatMessages AS m
WHERE m.Role = 0
  AND m.Content NOT LIKE N'[[]Tin nhắn đã bị chặn%'
  AND LEN(LTRIM(RTRIM(m.Content))) > 0
ORDER BY text;
