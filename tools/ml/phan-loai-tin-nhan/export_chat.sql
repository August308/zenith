-- Xuất câu hỏi THẬT người dùng đã gửi vào ô chat, để gán nhãn (xem nhan.md).
-- Chạy trong SSMS trên CẢ CSDL máy (ZenithDB) lẫn Somee. Bấm vào ô góc trái lưới kết quả (chọn hết) → chuột phải
-- "Copy with Headers" → dán vào Excel → điền cột nhan → File › Save As › "CSV UTF-8 (Comma delimited)" thành
-- du-lieu/that.csv. (Đừng dùng "Save Results As" của SSMS: tệp ra không có tiêu đề cột và hay hỏng dấu tiếng Việt.)
-- ⚠️ Tệp này là dữ liệu cá nhân của người dùng: .gitignore đã chặn du-lieu/that*.csv — đừng gửi đi đâu khác.
-- Role = 0 là tin của người dùng (MessageRole.User). Bỏ câu thay thế của tin bị chặn và câu trùng nguyên văn.
SELECT DISTINCT LTRIM(RTRIM(m.Content)) AS text, '' AS nhan
FROM dbo.ChatMessages AS m
WHERE m.Role = 0
  AND m.Content NOT LIKE N'[[]Tin nhắn đã bị chặn%'
  AND LEN(LTRIM(RTRIM(m.Content))) > 0
ORDER BY text;
