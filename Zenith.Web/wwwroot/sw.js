/* ═══════════════════════════════════════════════════════════════════════════
   ZENITH SERVICE WORKER — 🆕 (2026-08-27)
   ───────────────────────────────────────────────────────────────────────────
   Mục tiêu: cài được như app + mở lại được khi mất mạng, mà TUYỆT ĐỐI KHÔNG
   làm hỏng dữ liệu hay rò rỉ thông tin giữa các tài khoản.

   NGUYÊN TẮC AN TOÀN (đọc kỹ trước khi sửa file này):
   1. CHỈ cache tài nguyên TĨNH (CSS/JS/icon/font). KHÔNG cache HTML của trang
      đăng nhập được, vì trang đó chứa dữ liệu riêng của từng user — nếu 2 người
      cùng dùng chung 1 máy, người sau có thể thấy nội dung của người trước.
   2. KHÔNG BAO GIỜ đụng vào request không phải GET. POST/PUT/DELETE (gửi tin
      nhắn, nộp quiz, upload) phải đi thẳng ra mạng, không qua cache.
   3. KHÔNG đụng vào /chat/stream (SSE), /hubs/* (SignalR) — đây là kết nối
      luồng dài, cache hay can thiệp vào là hỏng ngay.
   4. Đổi CACHE_VERSION mỗi lần sửa CSS/JS để người dùng nhận bản mới, không bị
      kẹt ở bản cũ đã cache.
   ═══════════════════════════════════════════════════════════════════════════ */

// 🔧 (2026-09-11, đợt 9) Nâng phiên bản cache. Lớp giao diện Thiên đỉnh sửa token trong
// zenith.css; giữ tên cũ thì service worker trả zenith.css BẢN CŨ từ cache trước (chiến
// lược stale-while-revalidate ở dưới) và giao diện mới hiện ra lẫn màu cũ ở lần tải đầu.
const CACHE_VERSION = 'zenith-v49-2026-12-24-dot63';   // 🔧 v49: đợt 63 — zenith-ui.css (số trong ô số liệu nằm cùng hàng) + zenith.js (câu trả lời bị ngắt, tên ô đếm token, khung cuộn)
// v45:  đợt 54 — zenith.js: bảng lệnh ⌘K bỏ ba lệnh của nhóm game khi <body data-game="0">
// v44:  đợt 50 — zenith-ui.css: chừa lề phải cho nút Sao chép ⧉ để nó không đè số trích dẫn ở dòng đầu câu trả lời
// v43:  đợt 49 — zenith-ui.css: bỏ .cz-auth-eyebrow, khoảng dưới tiêu đề Đăng nhập/Đăng ký chuyển từ dòng phụ sang .auth-title
// v42:  đợt 48 — landing.css: ô KPI của hình minh hoạ xếp dọc, chữ 11px (trước 9.5px, gãy dòng)
// v41:  đợt 47 (dùng thật) — zenith.js: trích dẫn dạng [Đoạn 1] cũng thành nút bấm; dòng trích tóm tắt ở danh sách Tài liệu không còn dính chữ giữa hai đoạn; study.js: phân cấp tiêu đề (tên tài liệu / chương / mục) + in đậm câu dẫn ở màn Đọc + hỏi; tutor.js + CSS Gia sư: bài kiểm tra và phần xem lại có bố cục; zenith-ui.css: câu hỏi quiz dài không còn bó 22ch
// v38: đợt 45 — gộp cinema.css vào zenith-ui.css, màu biểu đồ theo token, vùng chạm link; zenith.js (gợi ý chat đổi sang POST)
// v37: đợt 43 — CSS (cỡ chạm, thang chữ, phông dự phòng, vòng tiêu điểm), fonts.css, zenith.js (nút khoá aria-disabled)
// v35: đợt 41 — zenith-ui.css (ô Phạm vi không tràn ở màn hẹp), landing.css (hành tinh hiện dần)
// v34: đợt 40 — rà giao diện: zenith-ui/cinema/landing.css, zenith.js, zenith-motion.js, cinema.js
// v33 (đợt 39): zenith-ui.css bỏ .icon-tile* và @keyframes spin (không ai dùng)
// v32: đợt 38 — zenith-ui.css: tiêu đề màn học là h1 (.td-study-title :is(b, h1))
// v31: đợt 37 — dọn CSS chết (zenith-ui/cinema/landing), trả lại màu sơ đồ tư duy + tổng quan âm thanh, zenith.js bỏ formatDate
// v30: đợt 36 — cinema.css mục 8 (chữ đọc, màn đang học, trang đăng nhập), emoji → icon SVG (zenith.js, sprite)
// v29: đợt 34 — lớp giao diện điện ảnh (cinema.css/js), phông Barlow Condensed, trang chủ Three.js + Lenis
// 🔧 v28: đợt 32 — giao diện Aurora (zenith-ui.css), nền sao CSS (thien-dinh.js bỏ canvas), zenith-motion.js tối ưu   // 🔧 v28: đợt 32 — giao diện Aurora (zenith-ui.css), nền sao CSS (thien-dinh.js bỏ canvas), zenith-motion.js tối ưu
// 🔧 v27: đợt 31 — hệ chuyển động: zenith-motion.js mới, zenith-ui.css mục 7.30, zenith.js (showToast)
// 🔧 v26: đợt 30 — giao diện Zenith UI: MỘT tệp zenith-ui.css thay 4 tệp cũ; thien-dinh.js, study.js, zenith.js đổi
const OFFLINE_URL = '/offline.html';

// Chỉ những thứ chắc chắn là tĩnh và dùng chung cho mọi người
const PRECACHE_URLS = [
  OFFLINE_URL,
  '/css/zenith-ui.css',          // 🔧 (2026-10-26, đợt 30) MỘT tệp giao diện thay zenith.css + thien-dinh.css + thien-dinh-moi.css + hien-dai.css
  '/js/zenith.js',
  '/js/thien-dinh.js',
  '/js/zenith-motion.js',        // 🆕 (2026-10-27, đợt 31) hệ chuyển động
  // 🔧 (2026-11-25, đợt 45) BỎ '/css/cinema.css' — đã gộp vào zenith-ui.css. Để lại trong danh sách là mỗi lần cài
  // service worker lại tải một tệp không trang nào dùng (và khi tệp bị xoá: 404 làm hỏng cả bước precache).
  '/js/cinema.js',
  '/fonts/barlow-condensed-latin-600-normal.woff2',       // bốn tệp được preload trong _HeadCommon
  '/fonts/barlow-condensed-vietnamese-600-normal.woff2',
  '/fonts/barlow-condensed-latin-700-normal.woff2',       // 🆕 (đợt 43) độ đậm 700 của tiêu đề lớn
  '/fonts/barlow-condensed-vietnamese-700-normal.woff2',
  '/js/support.js',
  '/js/duel.js',
  '/js/word-shooter-engine.js', // 🆕 (2026-09-30, đợt 21) bộ máy vẽ dùng chung — phải nạp TRƯỚC hai tệp dưới
  '/js/word-shooter.js',       // 🆕 (2026-09-29, đợt 20) game Bắn Chữ
  '/js/word-shooter-duel.js',
  '/js/study.js',              // 🆕 (2026-10-07, đợt 23) màn chia đôi đọc + hỏi
  '/js/exam.js',               // 🆕 (2026-10-08, đợt 24) hệ thống ra đề
  '/js/mindmap.js',            // 🆕 (đợt 26) sơ đồ tư duy
  '/js/tutor.js',              // 🆕 (đợt 26) gia sư AI
  // 🆕 (2026-10-22, đợt 27) Phông tự lưu: chỉ đệm sẵn hai tệp được preload (Be Vietnam Pro 400 latin + vietnamese) —
  // các độ đậm còn lại vào bộ đệm ở lần đầu trang dùng tới (nhánh stale-while-revalidate bên dưới). Đệm sẵn
  // cả 24 tệp là bắt người dùng tải ~460 KB ngay lần cài đầu cho những độ đậm có khi không bao giờ hiện.
  '/css/fonts.css',
  '/fonts/be-vietnam-pro-latin-400-normal.woff2',
  '/fonts/be-vietnam-pro-vietnamese-400-normal.woff2',
  '/js/audio-overview.js',     // 🆕 (đợt 27) máy phát Tổng quan âm thanh
  '/manifest.webmanifest',
  '/icons/icon-192.png',
  '/icons/icon-512.png'
];

// ── CÀI ĐẶT ────────────────────────────────────────────────────────────────
self.addEventListener('install', event => {
  event.waitUntil(
    caches.open(CACHE_VERSION)
      .then(cache =>
        // addAll() sẽ hỏng TOÀN BỘ nếu chỉ 1 file lỗi 404 ⇒ thêm từng file riêng và
        // bỏ qua file lỗi, để service worker vẫn cài được.
        Promise.all(PRECACHE_URLS.map(url =>
          cache.add(url).catch(err => console.warn('[SW] Bỏ qua, không cache được:', url, err))
        ))
      )
      // Kích hoạt bản mới ngay, không đợi tab cũ đóng hết
      .then(() => self.skipWaiting())
  );
});

// ── KÍCH HOẠT: dọn cache của phiên bản cũ ──────────────────────────────────
self.addEventListener('activate', event => {
  event.waitUntil(
    caches.keys()
      .then(keys => Promise.all(
        keys.filter(k => k !== CACHE_VERSION).map(k => caches.delete(k))
      ))
      .then(() => self.clients.claim())
  );
});

// ── CHẶN REQUEST ───────────────────────────────────────────────────────────
self.addEventListener('fetch', event => {
  const req = event.request;

  // (2) Không phải GET ⇒ để nguyên, không can thiệp
  if (req.method !== 'GET') return;

  const url = new URL(req.url);

  // Khác origin (ảnh Cloudinary — từ đợt 42 SignalR/Chart.js đã tự lưu, không còn CDN nào) ⇒ để trình duyệt tự lo
  if (url.origin !== self.location.origin) return;

  // (3) Luồng dài & realtime & API động ⇒ luôn đi thẳng ra mạng
  if (url.pathname.startsWith('/chat/stream') ||
      url.pathname.startsWith('/hubs/') ||
      url.pathname.startsWith('/search/') ||
      url.pathname.startsWith('/health')) {
    return;
  }

  const isStaticAsset =
    url.pathname.startsWith('/css/') ||
    url.pathname.startsWith('/js/') ||
    url.pathname.startsWith('/icons/') ||
    url.pathname.startsWith('/fonts/') ||   // 🆕 (đợt 27) phông tự lưu
    url.pathname.startsWith('/lib/') ||     // 🆕 (đợt 27) thư viện tự lưu (canvas-confetti; đợt 34 three/lenis; đợt 42 signalr, chart.js)
    url.pathname === '/manifest.webmanifest' ||
    url.pathname === '/favicon.ico';

  if (isStaticAsset) {
    // Stale-while-revalidate: trả bản cache ngay (nhanh), đồng thời tải bản mới về
    // cho lần sau. Cân bằng tốt giữa tốc độ và độ tươi của tài nguyên tĩnh.
    event.respondWith(
      caches.open(CACHE_VERSION).then(async cache => {
        const cached = await cache.match(req);
        const network = fetch(req)
          .then(res => {
            if (res && res.ok) cache.put(req, res.clone());
            return res;
          })
          .catch(() => null);
        return cached || (await network) || new Response('', { status: 504, statusText: 'Offline' });
      })
    );
    return;
  }

  // (1) Điều hướng trang (HTML): CHỈ đi mạng. Mất mạng thì hiện trang offline tĩnh —
  // KHÔNG trả HTML đã cache, vì HTML có dữ liệu riêng của từng tài khoản.
  if (req.mode === 'navigate') {
    event.respondWith(
      fetch(req).catch(async () => {
        const cache = await caches.open(CACHE_VERSION);
        const offline = await cache.match(OFFLINE_URL);
        return offline || new Response('Bạn đang ngoại tuyến.', {
          status: 503,
          headers: { 'Content-Type': 'text/plain; charset=utf-8' }
        });
      })
    );
  }

  // Mọi thứ còn lại: không can thiệp, để mặc định
});
