# Thành phần của bên thứ ba

🆕 (2026-10-22, đợt 27). Mọi thành phần dưới đây được **tự lưu trữ** trong `wwwroot` (không tải từ CDN),
nên CSP `'self'` vẫn đủ và trang chạy được khi không có mạng. Toàn văn giấy phép nằm trong `lib/licenses/`.

| Thành phần | Phiên bản | Giấy phép | Dùng ở đâu |
|---|---|---|---|
| [Lucide](https://lucide.dev) (lucide-static) | 1.61.0 | ISC | Nét vẽ icon trong `Views/Shared/_IconSprite.cshtml` (trừ icon `mindmap`, tự vẽ) |
| [canvas-confetti](https://github.com/catdad/canvas-confetti) | 1.9.4 | ISC | `lib/canvas-confetti/confetti.browser.js` — pháo giấy khi đạt điểm cao / xong phiên ôn (`fireConfetti` trong `js/zenith.js`) |
| [Be Vietnam Pro](https://github.com/bettergui/BeVietnamPro) qua @fontsource | 5.3.0 | SIL OFL 1.1 | Phông chữ chính — `fonts/be-vietnam-pro-*.woff2`, khai báo ở `css/fonts.css` |
| [Playfair Display](https://github.com/clauseggers/Playfair) qua @fontsource-variable | 5.3.0 | SIL OFL 1.1 | Phông tiêu đề — `fonts/playfair-display-*.woff2` |
| [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) qua @fontsource-variable | 5.3.0 | SIL OFL 1.1 | Phông số liệu / mã — `fonts/jetbrains-mono-*.woff2` |

Cập nhật một thành phần: tải gói mới bằng npm ở một thư mục tạm, chép đúng các tệp đã liệt kê, đổi số
phiên bản trong bảng này và đổi `CACHE_VERSION` trong `wwwroot/sw.js` để người dùng nhận bản mới.
