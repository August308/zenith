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
| [Barlow Condensed](https://github.com/jpt/barlow) qua @fontsource | 5.0.13 | SIL OFL 1.1 | 🆕 (đợt 34) Phông chính của lớp giao diện điện ảnh — `fonts/barlow-condensed-*.woff2` (400–700) |
| [three.js](https://threejs.org) | r128 (0.128.0) | MIT | 🆕 (đợt 34) `lib/three/three.min.js` — quả cầu 3D ở trang chủ. Chỉ `Views/Home/Index.cshtml` nạp |
| [Lenis](https://github.com/darkroomengineering/lenis) | 1.1.13 | MIT | 🆕 (đợt 34) `lib/lenis/lenis.min.js` — cuộn mượt ở trang chủ. Chỉ `Views/Home/Index.cshtml` nạp |

Cập nhật một thành phần: tải gói mới bằng npm ở một thư mục tạm, chép đúng các tệp đã liệt kê, đổi số
phiên bản trong bảng này và đổi `CACHE_VERSION` trong `wwwroot/sw.js` để người dùng nhận bản mới.
