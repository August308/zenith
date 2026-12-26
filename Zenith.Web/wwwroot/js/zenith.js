
// ─────────────────────────────────────────────────────────────
// 🆕 (2026-09-07, đợt 7) zenithFetch — MỘT cửa duy nhất để gọi máy chủ
//
// Gom ba việc mà trước đây mỗi nơi gọi tự lo (và lo không giống nhau):
//
//  ① GỬI TOKEN CHỐNG CSRF. Bốn endpoint POST trả JSON không có <form> nào để đặt
//     trường ẩn, nên trước đây chúng buộc phải bỏ [ValidateAntiForgeryToken]. Nay
//     Program.cs đặt HeaderName nên gửi qua tiêu đề là đủ.
//
//  ② ĐÁNH DẤU "ĐÂY LÀ LỜI GỌI NỀN" bằng X-Requested-With. Máy chủ dựa vào đó để trả
//     401 thay vì chuyển hướng 302 về trang đăng nhập — xem OnChallenge trong
//     Program.cs để biết vì sao chuyện đó từng làm hỏng mọi thông báo lỗi.
//
//  ③ XỬ LÝ HẾT PHIÊN Ở MỘT CHỖ. Trước đây token hết hạn khiến fetch nhận về trang
//     HTML đăng nhập kèm mã 200; response.json() ném, và mọi nơi gọi đều hiện
//     "Không thể kết nối. Thử lại sau." Người dùng bị đăng xuất mà được báo là lỗi
//     mạng, và bấm thử lại bao nhiêu lần cũng vô ích. Nay 401 được nhận ra và người
//     dùng được đưa về trang đăng nhập, GIỮ NGUYÊN đường dẫn đang xem.
//
// Trả về đúng đối tượng Response như fetch, nên nơi gọi không phải đổi cách dùng.
// ─────────────────────────────────────────────────────────────
function layTokenChongCsrf() {
    return document.querySelector('#antiforgery-holder input[name="__RequestVerificationToken"]')?.value
        || document.querySelector('input[name="__RequestVerificationToken"]')?.value
        || '';
}

async function zenithFetch(url, options = {}) {
    const headers = Object.assign({}, options.headers, {
        'X-Requested-With': 'fetch'
    });

    // Chỉ gửi token cho các động từ CÓ THAY ĐỔI DỮ LIỆU. Gửi kèm cho GET cũng vô hại
    // nhưng làm người đọc tưởng GET cũng được bảo vệ, mà nó thì không.
    const method = (options.method || 'GET').toUpperCase();
    if (method !== 'GET' && method !== 'HEAD') {
        headers['RequestVerificationToken'] = layTokenChongCsrf();
    }

    const res = await fetch(url, Object.assign({}, options, { headers }));

    if (res.status === 401) {
        // Giữ nguyên trang đang xem để đăng nhập xong quay lại đúng chỗ.
        const quayLai = encodeURIComponent(window.location.pathname + window.location.search);
        window.location.href = '/auth/login?returnUrl=' + quayLai;
        // Ném để nơi gọi dừng lại thay vì đọc tiếp một phản hồi rỗng trong lúc trang
        // đang chuyển hướng.
        throw new Error('Phiên đăng nhập đã hết hạn');
    }

    // 🆕 (2026-12-17, đợt 55) Báo cho ô đếm token (mục F) sau mỗi lời gọi CÓ THAY ĐỔI: lượt AI vừa chạy thì số token đã
    // đổi; bị chặn vì hết token (tiêu đề X-Zenith-Tokens) thì ô tự mở ra chỉ đường nạp. Một chỗ này phủ mọi màn hình gọi
    // AI bằng zenithFetch — không phải sửa từng nơi gọi. Bỏ qua chính các lời gọi của /token để không tự gọi vòng.
    if (method !== 'GET' && method !== 'HEAD' && !String(url).startsWith('/token')) {
        try {
            document.dispatchEvent(new CustomEvent('zenith:after-post', {
                detail: { blocked: res.headers.get('X-Zenith-Tokens') === 'blocked' }
            }));
        } catch (e) { /* trình duyệt quá cũ không có CustomEvent — ô đếm vẫn tự làm mới mỗi phút */ }
    }

    return res;
}

/* ═══════════════════════════════════════════════════════
   ZENITH MAIN JS
   Dark/Light toggle | SignalR client | Chat AJAX | Quiz timer
   ═══════════════════════════════════════════════════════ */

// ─────────────────────────────────────────────────────────────
// 1. DARK / LIGHT MODE TOGGLE
// ─────────────────────────────────────────────────────────────
const THEME_KEY = 'zenith_theme';

/**
 * 🔧 (2026-09-02, đợt 3) BỌC TRY/CATCH QUANH MỌI TRUY CẬP localStorage.
 *
 * Lỗi này do Playwright đo layout phát hiện ra, và nó nghiêm trọng hơn vẻ ngoài rất nhiều:
 * trong Chrome, chỉ cần người dùng CHẶN DỮ LIỆU TRANG WEB (hoặc mở ở chế độ ẩn danh với cài
 * đặt chặn cookie bên thứ ba nghiêm ngặt) thì đọc localStorage NÉM LỖI chứ không trả về null.
 * Lời gọi đó nằm ở một hàm chạy ngay đầu file, ngoài mọi try/catch — nên lỗi làm DỪNG HẲN
 * việc thực thi toàn bộ zenith.js. Hậu quả không phải là "mất chức năng nhớ giao diện" mà là
 * MỌI hàm khai báo sau đó không bao giờ tồn tại: chat không gửi được, bảng lệnh ⌘K không mở,
 * flashcard không chấm được, Markdown không render. Cả ứng dụng chết vì một dòng lưu tuỳ chọn
 * màu giao diện.
 *
 * Nhớ được thì tốt, không nhớ được thì thôi — chuyện đó không bao giờ được phép làm hỏng
 * phần còn lại.
 */
function luuTuyChon(key, value) {
    try { localStorage.setItem(key, value); } catch { /* trình duyệt chặn lưu — bỏ qua */ }
}

function docTuyChon(key) {
    try { return localStorage.getItem(key); } catch { return null; }
}

/* Bản cho sessionStorage — cùng lý do, cùng cách xử lý. Trang Ôn flashcard dùng nó để nhớ
   mốc đầu phiên (thanh tiến trình) và số thẻ "quên rồi". Mất mốc thì thanh tiến trình hiển
   thị chưa chuẩn; ném lỗi thì người học bấm đánh giá xong màn hình đứng im ở trạng thái
   "đang lưu" — hỏng hẳn việc ôn tập. Hai hậu quả không cùng hạng. */
function luuPhien(key, value) {
    try { sessionStorage.setItem(key, value); } catch { /* trình duyệt chặn — bỏ qua */ }
}

function docPhien(key) {
    try { return sessionStorage.getItem(key); } catch { return null; }
}

function xoaPhien(key) {
    try { sessionStorage.removeItem(key); } catch { /* không xoá được cũng không sao */ }
}

function setTheme(theme) {
    document.documentElement.setAttribute('data-theme', theme);
    luuTuyChon(THEME_KEY, theme);
    // 🔧 (2026-09-02, đợt 3) Đổi tham chiếu <use> thay vì gán textContent emoji.
    // Nút này giờ chứa một <svg><use href="#i-moon"></svg>; gán textContent sẽ XOÁ SẠCH phần
    // tử svg bên trong và thay bằng chữ, nên sau lần bấm đầu tiên nút mất icon vĩnh viễn —
    // đúng loại lỗi chỉ lộ ra khi bấm chứ không thấy lúc tải trang.
    const iconUse = document.querySelector('#theme-icon use');
    if (iconUse) iconUse.setAttribute('href', theme === 'dark' ? '#i-sun' : '#i-moon');
}

/**
 * 🔧 (2026-10-26, đợt 30) Đổi sáng/tối bằng một lần CHUYỂN MỜ NGẮN (180ms, View Transitions API). Đợt 27 dùng
 * vòng tròn lan từ nút bấm (560ms) — đẹp nhưng là hiệu ứng trang trí, đúng loại August muốn bỏ. Vẫn giữ việc
 * không đổi tức thì: trên máy chiếu, cả trang đổi màu trong một khung hình là một cú chớp chói.
 * Không hỗ trợ / bật "giảm chuyển động" ⇒ đổi tức thì. Thời lượng đặt ở zenith-ui.css (html.td-vt-theme).
 * 🔧 (2026-10-27, đợt 31) Quay lại VÒNG TRÒN LAN từ chính nút bấm (August muốn hiệu ứng đẹp cho mọi chức năng).
 * Hàm này không đổi: zenith-motion.js ghi toạ độ nút vào --z-vt-x/y/r ở pha capture trước khi hàm chạy, còn hình
 * vòng tròn nằm ở zenith-ui.css mục 7.30.1.
 */
function toggleTheme() {
    const current = document.documentElement.getAttribute('data-theme') || 'light';
    const next = current === 'dark' ? 'light' : 'dark';
    const giam = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (typeof document.startViewTransition !== 'function' || giam) { setTheme(next); return; }
    const goc = document.documentElement;
    goc.classList.add('td-vt-theme');
    let vt;
    try { vt = document.startViewTransition(() => setTheme(next)); }
    catch (e) { goc.classList.remove('td-vt-theme'); setTheme(next); return; }
    vt.finished.finally(function () { goc.classList.remove('td-vt-theme'); });
}

// Init theme on load
// 🆕 (2026-08-27) DARK-FIRST: khi user chưa từng chọn theme, mặc định là 'dark' (không còn dò
// prefers-color-scheme nữa) — bảng màu neon/glass mới được thiết kế cho nền tối, mở lần đầu ở
// light sẽ không thể hiện đúng bản sắc sản phẩm. User vẫn đổi được và lựa chọn đó vẫn được nhớ.
(function() {
    const saved = docTuyChon(THEME_KEY) || 'dark';
    setTheme(saved);
})();

// ─────────────────────────────────────────────────────────────
// 🆕 (2026-11-04, đợt 36) ICON SVG DỰNG TỪ JS — thay cho emoji trong thông báo, bảng lệnh, chuông, nút.
// ─────────────────────────────────────────────────────────────
// Cùng sprite với @Icon.Show phía máy chủ (Views/Shared/_IconSprite.cshtml). Dựng bằng createElementNS chứ không
// ghép chuỗi vào innerHTML: tên icon có khi đi từ dữ liệu máy chủ (zIconOf), và một đường innerHTML là một đường
// chèn HTML phải canh. zIconHtml chỉ dùng cho chỗ ĐÃ dựng chuỗi HTML sẵn (bảng lệnh) — tên bị lọc còn [a-z0-9-].
function zIcon(name, cls) {
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    svg.setAttribute('class', 'icon' + (cls ? ' ' + cls : ''));
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('aria-hidden', 'true');
    svg.setAttribute('focusable', 'false');
    const use = document.createElementNS(ns, 'use');
    use.setAttribute('href', '#i-' + String(name).replace(/[^a-z0-9-]/g, ''));
    svg.appendChild(use);
    return svg;
}
function zIconHtml(name) {
    return '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true" focusable="false"><use href="#i-'
        + String(name).replace(/[^a-z0-9-]/g, '') + '"></use></svg>';
}
// Emoji → tên icon. Bản C# là Icon.FromEmoji (Zenith.Web/Helpers/Icon.cs) — thêm emoji mới thì thêm cả hai nơi.
// Emoji trong dữ liệu (thông báo, kết quả tìm kiếm) vẫn do tầng Application sinh, đổi ở tầng trình bày là đủ.
const Z_EMOJI_ICON = {
    '📄': 'doc', '📃': 'doc', '📘': 'book', '📕': 'book', '📙': 'book', '📖': 'book', '📚': 'book', '📝': 'note',
    '✏️': 'pencil', '✍️': 'pencil', '🗂': 'cards', '🗂️': 'cards', '🃏': 'cards', '🧠': 'quiz', '❓': 'help', '🎯': 'target',
    '📊': 'chart', '📈': 'trend-up', '📉': 'trend-down', '⚡': 'bolt', '🔥': 'flame', '⏰': 'clock', '⏳': 'hourglass',
    '🗓': 'calendar', '🗓️': 'calendar', '📅': 'calendar', '🎓': 'graduation', '🏆': 'trophy', '🥇': 'medal', '🏅': 'medal',
    '🎖': 'medal', '⭐': 'star', '✨': 'sparkle', '🎉': 'party', '🌱': 'sprout', '💬': 'chat', '✉️': 'mail', '📬': 'inbox',
    '📥': 'inbox', '🛟': 'lifebuoy', '💡': 'lightbulb', '⚠️': 'alert', '🚨': 'alert', '❌': 'x', '✅': 'check',
    '👋': 'user', '👤': 'user', '👥': 'users', '⚔️': 'swords', '🔑': 'key', '🔒': 'lock', '🔍': 'search', '🔎': 'search',
    '📌': 'pin', '📣': 'megaphone', '🧭': 'compass', '🧪': 'flask', '🔁': 'repeat', '🎧': 'headphones', '🔔': 'bell'
};
function zIconOf(emoji) {
    return Z_EMOJI_ICON[String(emoji == null ? '' : emoji).trim()] || 'sparkle';
}

// ─────────────────────────────────────────────────────────────
// 2. TOAST NOTIFICATIONS
// ─────────────────────────────────────────────────────────────
function showToast(message, type = 'info', duration = 4000) {
    let container = document.getElementById('toast-container');
    if (!container) {
        container = document.createElement('div');
        container.id = 'toast-container';
        container.className = 'toast-container';
        document.body.appendChild(container);
    }

    const toast = document.createElement('div');
    toast.className = `toast ${type}`;

    // 🔧 (2026-09-18) DỰNG BẰNG textContent, KHÔNG innerHTML.
    //
    // Bản cũ nhồi thẳng `message` vào innerHTML. Mà message đến từ đâu? support.js truyền vào
    // TÊN và NỘI DUNG TIN NHẮN do sinh viên tự gõ (xem showToast ở support.js). Một sinh viên
    // đặt tên hồ sơ là <img src=x onerror=...> rồi mở một thread hỗ trợ là MỌI ADMIN đang mở
    // bất kỳ trang nào đều chạy mã đó — support.js nạp ở mọi trang, không riêng hộp thư.
    //
    // 🔧 (2026-09-20, đợt 17) Cập nhật lại câu này cho đúng chính sách hiện hành: từ đợt 17
    // script-src-attr đã là 'none', nên thuộc tính onerror= chèn vào KHÔNG còn chạy được nữa.
    // Nhưng chỗ chặn ở đây VẪN PHẢI GIỮ, vì hai lý do độc lập:
    //   ① CSP là lớp phòng thủ thứ hai, không phải lớp duy nhất. Nới chính sách một lần trong
    //      tương lai là lỗ hổng này sống lại ngay, và lúc đó không ai nhớ rằng nó từng tồn tại.
    //   ② innerHTML còn dựng được cả <script>, <iframe>, <svg onload> — nhiều thứ trong số đó
    //      không do script-src-attr chi phối.
    // 🔧 (2026-11-04, đợt 36) icon nét mảnh thay emoji ✅ ❌ ℹ️ ⚠️ — màu lấy theo loại thông báo (cinema.css mục 8).
    const icons = { success: 'check', error: 'x', info: 'info', warning: 'alert' };
    const spanIcon = document.createElement('span');
    spanIcon.className = 'toast-ic';
    spanIcon.appendChild(zIcon(icons[type] || 'info'));
    const spanMsg = document.createElement('span');
    spanMsg.textContent = message == null ? '' : String(message);
    toast.appendChild(spanIcon);
    toast.appendChild(spanMsg);

    // 🆕 (2026-10-27, đợt 31) Vạch "thời gian còn lại" dưới đáy thông báo chạy đúng bằng thời lượng hiển thị.
    toast.style.setProperty('--z-toast-dur', duration + 'ms');
    container.appendChild(toast);
    setTimeout(() => {
        toast.style.opacity = '0';
        toast.style.transform = 'translateX(100%)';
        toast.style.transition = 'all .3s';
        setTimeout(() => toast.remove(), 300);
    }, duration);
}

// ─────────────────────────────────────────────────────────────
// 3. SIGNALR — MỘT kết nối cho mọi thông báo đẩy về người dùng
// ─────────────────────────────────────────────────────────────
// 🔧 (2026-10-04, đợt 22) GỘP DocumentHub VÀO NotificationHub — còn một kết nối thay vì hai.
//
// Trước đợt này mỗi trang mở HAI WebSocket tới hai hub mà mã phía máy chủ giống nhau từng dòng:
// cả hai chỉ làm đúng một việc là đưa kết nối vào nhóm "user-{id}". Chú thích đợt 17 biện minh
// cho việc tách bằng câu "hai hub là hai nhóm khác nhau ở phía máy chủ" — đúng về cơ chế, nhưng
// đó là hệ quả của việc CÓ hai hub chứ không phải lý do để có. Một hub, một nhóm, ba sự kiện là
// đủ, và bớt được: một lượt negotiate + một WebSocket ở mỗi lần chuyển trang, một lớp hub, một
// dòng MapHub, một tham số tiêm vào SignalRNotificationService.
//
// SupportHub KHÔNG gộp vào đây: nó có thêm nhóm "admins" và phải tra CSDL lúc nối để biết ai là
// Admin — gộp vào thì mọi trang của mọi người đều trả thêm lượt truy vấn đó.
//
// Ba sự kiện:
//   DocumentReady / DocumentFailed — tài liệu xử lý xong hoặc hỏng (♻️ EduRAG: giữ nguyên tên)
//   NotificationChanged            — CHỈ là tín hiệu "có thay đổi", không mang nội dung. Nội dung
//                                    lấy qua /notification/list, nơi đã kiểm quyền — xem chú
//                                    thích ở AdminController.SendAlert.
//
// Hầu hết thông báo khác (đến giờ học, thẻ tới hạn) do máy chủ TÍNH TỪ THỜI GIAN mỗi lần hỏi,
// không phải sự kiện, nên lượt hỏi định kỳ 2 phút trong thien-dinh.js vẫn giữ nguyên.
let notificationHub = null;

async function initSignalR() {
    if (typeof signalR === 'undefined') return;

    try {
        // Không cần accessTokenFactory: cookie HttpOnly tự đi kèm request negotiate, và
        // JwtCookieMiddleware chép nó vào tiêu đề Authorization ở phía máy chủ.
        notificationHub = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/notification')
            .withAutomaticReconnect([0, 2000, 5000, 10000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        notificationHub.on('DocumentReady', (data) => {
            showToast(`Tài liệu "${data.title}" đã xử lý xong (${data.totalChunks} đoạn)`, 'success');
            // 🆕 (2026-09-11, đợt 9) Cập nhật chuông ngay, không đợi lượt hỏi định kỳ 2 phút.
            window.zenithRefreshNotifications?.();
            // Đổi nhãn trạng thái từ "Đang xử lý" → "Sẵn sàng" ngay trên trang Tài liệu.
            updateDocumentStatus(data.documentId, 'ready');
            ketThucTienDoTaiLieu(data.documentId);
        });

        notificationHub.on('DocumentFailed', (data) => {
            showToast(`Lỗi xử lý tài liệu: ${data.errorMessage}`, 'error', 8000);
            window.zenithRefreshNotifications?.();
            updateDocumentStatus(data.documentId, 'failed');
            ketThucTienDoTaiLieu(data.documentId);
        });

        // 🔧 (2026-09-15) Không có trình nghe 'DocumentProcessing': máy chủ KHÔNG phát sự kiện
        // này (SignalRNotificationService chỉ gửi DocumentReady và DocumentFailed).

        // 🆕 (2026-10-07, đợt 23) 'DocumentProgress': quy trình xử lý báo đang ở bước nào
        // (DocumentProcessingJob.BaoTienDoAsync) — vẽ thanh tiến trình trên thẻ tài liệu.
        notificationHub.on('DocumentProgress', (data) => {
            capNhatTienDoTaiLieu(data.documentId, data.step, data.total, data.label);
        });

        notificationHub.on('NotificationChanged', () => {
            // Dùng optional call: thien-dinh.js chỉ gán hàm này khi trang CÓ chuông. Thiếu dấu
            // ?. là mọi trang không chuông sẽ ném lỗi mỗi lần máy chủ đẩy tin.
            window.zenithRefreshNotifications?.();
        });

        await notificationHub.start();
    } catch (err) {
        // Nối hỏng KHÔNG làm mất thông báo: lượt hỏi định kỳ vẫn chạy, chỉ là chậm hơn; trạng
        // thái tài liệu thì hiện đúng ở lần tải trang kế tiếp.
        console.warn('Không nối được kênh thông báo SignalR:', err);
    }
}

/**
 * 🆕 (2026-10-07, đợt 23) Vẽ tiến độ xử lý của một tài liệu.
 *
 * Tìm mọi phần tử mang data-doc-progress="{mã}" (thẻ trong danh sách Tài liệu, khối ở trang chi
 * tiết) rồi đặt bề rộng thanh và dòng mô tả bước. Phần tử không có trên trang thì thôi — sự kiện
 * này được đẩy tới mọi trang người dùng đang mở, và hầu hết các trang không hiện tài liệu nào.
 *
 * Bề rộng tính theo bước/tổng nhưng chừa lại một quãng cuối: bước cuối (viết tóm tắt) là một
 * lượt gọi mô hình vài giây, để thanh chạm 100% ngay lúc bắt đầu bước đó sẽ trông như bị treo.
 */
function capNhatTienDoTaiLieu(documentId, step, total, label) {
    const ma = String(documentId || '').toLowerCase();
    if (!ma) return;
    const phanTram = total > 0 ? Math.max(6, Math.min(94, Math.round(100 * step / (total + 0.5)))) : 6;

    document.querySelectorAll('[data-doc-progress]').forEach(khoi => {
        if (String(khoi.dataset.docProgress).toLowerCase() !== ma) return;
        khoi.hidden = false;
        const thanh = khoi.querySelector('.td-doc-progress-bar');
        const chu = khoi.querySelector('.td-doc-progress-label');
        if (thanh) thanh.style.width = phanTram + '%';
        if (chu) chu.textContent = (label || 'Đang xử lý') + ' · bước ' + step + '/' + total;
    });
}

/**
 * Xử lý xong (hoặc hỏng): ẩn thanh tiến trình, hoặc tải lại trang nếu khối đó yêu cầu.
 */
function ketThucTienDoTaiLieu(documentId) {
    const ma = String(documentId || '').toLowerCase();
    let canTaiLai = false;
    document.querySelectorAll('[data-doc-progress]').forEach(khoi => {
        if (String(khoi.dataset.docProgress).toLowerCase() !== ma) return;
        // data-reload="1": nội dung quanh khối này phụ thuộc trạng thái (các nút học, bản tóm
        // lược, lời báo lỗi) ⇒ tải lại để máy chủ vẽ đúng, thay vì chép lại view bằng JavaScript.
        if (khoi.dataset.reload === '1') canTaiLai = true;
        else khoi.hidden = true;
    });
    if (canTaiLai) setTimeout(() => window.location.reload(), 1400);   // để toast kịp hiện và đọc được
}

function updateDocumentStatus(documentId, status) {
    // Tìm status dot + badge trong DOM và cập nhật
    const statusEl = document.querySelector(`[data-doc-id="${documentId}"] .status-dot`);
    if (statusEl) {
        statusEl.className = `status-dot ${status}`;
    }
    const badgeEl = document.querySelector(`[data-doc-id="${documentId}"] .doc-status-badge`);
    if (badgeEl) {
        const labels = { ready: 'Sẵn sàng', failed: 'Lỗi', processing: 'Đang xử lý' };
        badgeEl.textContent = labels[status] || status;
        badgeEl.className = `badge badge-${status === 'ready' ? 'green' : status === 'failed' ? 'red' : 'yellow'} doc-status-badge`;
    }
}

// ─────────────────────────────────────────────────────────────
// 4. RAG CHAT AJAX
// ─────────────────────────────────────────────────────────────
let chatSessionId = null;
let chatDocumentId = null;

function initChat(sessionId, documentId) {
    chatSessionId = sessionId;
    chatDocumentId = documentId || null;

    const input = document.getElementById('chat-input');
    const sendBtn = document.getElementById('chat-send');

    if (input) {
        // Auto-resize textarea
        input.addEventListener('input', function() {
            this.style.height = 'auto';
            this.style.height = Math.min(this.scrollHeight, 120) + 'px';
        });

        // Enter to send (Shift+Enter = newline)
        input.addEventListener('keydown', function(e) {
            if (e.key === 'Enter' && !e.shiftKey) {
                e.preventDefault();
                sendMessage();
            }
        });
    }

    if (sendBtn) sendBtn.addEventListener('click', sendMessage);

    // 🆕 (2026-08-25) Nút copy trên bubble AI — dùng event delegation (1 listener cho cả
    // container) thay vì onclick="..." gắn trực tiếp với nội dung tin nhắn chèn vào, để tránh
    // lặp lại đúng lỗi escape dấu nháy đơn đã gặp ở Chat/Index.cshtml trước đây.
    initChatCopyButtons();

    // 🆕 (2026-09-01, đợt 2) Chip nguồn bấm được — cùng cơ chế uỷ quyền sự kiện, vì chip được
    // sinh liên tục trong lúc chat nên listener gắn từng chip lúc tải trang sẽ bỏ sót chip mới.
    initSourceChips();

    // 🆕 (2026-09-02, đợt 4) Chip câu hỏi gợi ý — cùng cơ chế uỷ quyền sự kiện.
    initFollowUps();

    // 🆕 (2026-09-02, đợt 4) Câu hỏi đã dựng sẵn từ trình đọc tài liệu (bôi đen → Hỏi AI).
    applyPendingQuestion();

    // 🆕 (2026-09-02, đợt 3) Render Markdown cho những tin nhắn đã lưu mà Razor vừa đổ ra
    // dưới dạng chữ thường. Phải gọi TRƯỚC scrollChatToBottom() vì việc render làm đổi chiều
    // cao thật của danh sách (bảng và khối mã cao hơn hẳn chữ thường) — cuộn trước rồi mới
    // render thì màn hình dừng lơ lửng ở giữa thay vì ở tin nhắn mới nhất.
    hydrateMarkdownBubbles();

    // Scroll to bottom
    scrollChatToBottom();
    // 🔧 (2026-09-11, đợt 9) CUỘN THÊM HAI LẦN NỮA, sau khi bố cục thật sự ổn định.
    // Lần cuộn ở trên chạy khi phông chữ web (Be Vietnam Pro) có thể chưa tải xong: phông về
    // muộn làm mọi dòng cao lên, tổng chiều cao tăng, và vị trí "đáy" vừa cuộn tới giờ nằm
    // giữa danh sách — người dùng mở một hội thoại cũ thấy tin nhắn giữa chừng thay vì tin
    // mới nhất (August báo lỗi này 11/09). Chờ khung vẽ kế tiếp + chờ phông là đủ bắt cả hai.
    requestAnimationFrame(scrollChatToBottom);
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(scrollChatToBottom);
    window.addEventListener('load', scrollChatToBottom, { once: true });
}

function initChatCopyButtons() {
    const container = document.getElementById('chat-messages');
    if (!container || container.dataset.copyWired) return;
    container.dataset.copyWired = '1';
    container.addEventListener('click', function(e) {
        const btn = e.target.closest('.copy-btn');
        if (!btn) return;
        const bubble = btn.closest('.bubble');
        if (!bubble) return;
        const clone = bubble.cloneNode(true);
        clone.querySelectorAll('.copy-btn, .bubble-sources').forEach(el => el.remove());
        const text = clone.innerText.trim();
        navigator.clipboard.writeText(text).then(() => {
            btn.classList.add('copied');
            btn.textContent = '✓';
            setTimeout(() => { btn.classList.remove('copied'); btn.textContent = '⧉'; }, 1500);
        }).catch(() => showToast('Không thể sao chép — trình duyệt chặn quyền clipboard', 'error'));
    });
}

// 🆕 (2026-09-11, đợt 9) Cờ "đang chờ trả lời". Không có nó, bấm Enter hai lần nhanh sẽ gửi
// hai câu hỏi song song — hai luồng stream cùng đổ chữ, và câu trả lời thứ hai tốn thêm một
// lượt gọi mô hình mà người học không hề muốn.
let chatDangCho = false;

async function sendMessage() {
    const input = document.getElementById('chat-input');
    const content = input?.value?.trim();
    if (!content || !chatSessionId || chatDangCho) return;
    chatDangCho = true;
    const nutGui = document.getElementById('chat-send');
    nutGui?.classList.add('is-busy');
    try { await guiTinNhan(input, content); }
    finally { chatDangCho = false; nutGui?.classList.remove('is-busy'); }
}

async function guiTinNhan(input, content) {

    // Gợi ý của lượt TRƯỚC phải biến mất ngay khi người học gửi câu mới — để lại thì chúng
    // trôi lên giữa hai câu hỏi và trông như thuộc về câu trả lời sắp tới.
    clearFollowUps();

    // Hiển thị ngay tin nhắn user (optimistic UI)
    appendBubble('user', content, new Date().toISOString(), []);
    input.value = '';
    input.style.height = 'auto';

    // 🆕 (2026-08-27) Ưu tiên đường STREAMING (chữ hiện dần). sendMessageStreaming() chỉ trả
    // false khi hỏng mà CHƯA vẽ được chữ nào lên màn hình — lúc đó mới an toàn để gửi lại
    // bằng đường cũ. Nếu nó đã vẽ dở rồi thì trả true, tránh hỏi AI lần 2 khiến người dùng
    // thấy câu trả lời bị lặp.
    const streamed = await sendMessageStreaming(content);
    if (streamed) { scrollChatToBottom(); loadFollowUps(); return; }

    // ── Đường dự phòng: /chat/send (trả nguyên cục, y như trước đây) ────────────
    const typingId = showTypingIndicator();

    try {
        const response = await zenithFetch('/chat/send', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                sessionId: chatSessionId,
                documentId: chatDocumentId,
                content: content
            })
        });

        removeTypingIndicator(typingId);

        // 🆕 (2026-10-07, đợt 23) 429 KHÔNG phải lỗi mạng — đó là hạn mức (theo phút hoặc theo
        // ngày) và máy chủ gửi kèm lời giải thích. Trước đây nó rơi xuống khối catch và hiện
        // "Không thể kết nối. Thử lại sau." — người dùng bấm thử lại mãi mà không biết phải chờ.
        if (response.status === 429) {
            appendBubble('assistant', await docThongBaoHanMuc(response), new Date().toISOString(), []);
            scrollChatToBottom();
            return;
        }

        if (!response.ok) throw new Error('Network error');

        const data = await response.json();
        if (data.success) {
            appendBubble('assistant', data.content, data.createdAt, data.sourceChunks || []);
            loadFollowUps();   // gọi cả ở đường dự phòng, để hai lối gửi tin không lệch nhau
        } else {
            appendBubble('assistant', 'Lỗi: ' + data.message, new Date().toISOString(), []);
        }
    } catch (err) {
        removeTypingIndicator(typingId);
        appendBubble('assistant', 'Không thể kết nối. Thử lại sau.', new Date().toISOString(), []);
    }

    scrollChatToBottom();
}

/**
 * 🆕 (2026-10-07, đợt 23) Đọc lời giải thích trong một phản hồi 429.
 * Hai nơi sinh ra 429 và chúng nói bằng hai định dạng: hạn mức theo NGÀY (ZenithControllerBase)
 * trả JSON có trường message; hạn mức theo PHÚT (rate limiter trong Program.cs) trả văn bản trần.
 * Đọc thành chữ trước rồi mới thử phân tích JSON thì xử lý được cả hai mà không ném.
 */
async function docThongBaoHanMuc(response) {
    const macDinh = 'Bạn thao tác hơi nhanh — vui lòng chờ khoảng một phút rồi thử lại.';
    try {
        const chu = (await response.text() || '').trim();
        if (!chu) return macDinh;
        if (chu.charAt(0) === '{') {
            try { return JSON.parse(chu).message || macDinh; } catch (e) { return macDinh; }
        }
        // Phòng trường hợp một proxy trả cả trang HTML: không đổ nguyên trang vào bong bóng chat.
        return chu.charAt(0) === '<' || chu.length > 300 ? macDinh : chu;
    } catch (e) {
        return macDinh;
    }
}

function appendBubble(role, content, createdAt, sourceChunks) {
    const container = document.getElementById('chat-messages');
    if (!container) return;

    const time = new Date(createdAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' });

    // 🔧 (2026-09-01, đợt 2) Dùng chung renderSourceChips() với đường streaming, để chip nguồn
    // ở hai lối gửi tin nhắn không bao giờ khác nhau.
    const sourcesHtml = renderSourceChips(sourceChunks);

    // 🆕 (2026-08-25) Nút copy chỉ thêm cho bubble AI — content đã qua escapeHtml() nên an
    // toàn để chèn text tĩnh "⧉" cạnh nó (không lặp lỗi escape dấu nháy đơn cũ).
    const copyBtnHtml = role === 'assistant' ? '<button class="copy-btn" type="button" title="Sao chép">⧉</button>' : '';

    // 🔧 (2026-09-02, đợt 3) CHỈ câu trả lời của AI mới được render Markdown.
    // Tin nhắn người dùng giữ nguyên văn có chủ ý: họ gõ "3 * 4 * 5" thì phải thấy đúng như
    // vậy, không phải một đoạn chữ nghiêng. Ngoài ra nội dung của AI là thứ có cấu trúc
    // Markdown thật, còn câu hỏi người dùng thì gần như không bao giờ.
    const bodyHtml = role === 'assistant'
        ? '<span class="md-body">' + renderMarkdown(content, sourceChunks) + '</span>'
        : escapeHtml(content).replace(/\n/g, '<br>');

    // Danh sách nguồn đi kèm bong bóng để trích dẫn [1] tra ngược được sau khi tải lại trang.
    const sourcesAttr = (role === 'assistant' && sourceChunks && sourceChunks.length)
        ? ' data-sources="' + escapeHtml(sourceChunks.join('|')) + '"'
        : '';

    const html = `
        <div class="message-group ${role}">
            <div class="bubble ${role}"${sourcesAttr} ${role === 'assistant' ? 'data-md-done="1"' : ''}>${copyBtnHtml}${bodyHtml}${sourcesHtml}</div>
            <span class="bubble-time">${time}</span>
        </div>`;

    container.insertAdjacentHTML('beforeend', html);
}

let typingCounter = 0;
function showTypingIndicator() {
    const id = 'typing-' + (++typingCounter);
    const container = document.getElementById('chat-messages');
    if (container) {
        container.insertAdjacentHTML('beforeend', `
            <div id="${id}" class="message-group assistant">
                <div class="bubble assistant">
                    <span class="td-think-orb" aria-hidden="true"></span>
                    <span class="td-think-dots" aria-hidden="true"><i></i><i></i><i></i></span>
                    <span class="td-think-text">Đang soạn câu trả lời…</span>
                </div>
            </div>`);
        scrollChatToBottom();
    }
    return id;
}

function removeTypingIndicator(id) {
    document.getElementById(id)?.remove();
}

function scrollChatToBottom() {
    const container = document.getElementById('chat-messages');
    if (container) container.scrollTop = container.scrollHeight;
}

// ─────────────────────────────────────────────────────────────
// 5. QUIZ TIMER — CRITICAL for WeaknessEngine IsSuspectedGuessing
// ─────────────────────────────────────────────────────────────
let quizStartTime = null;
let quizTimerInterval = null;

/**
 * 🆕 (2026-09-03, đợt 5) Giới hạn thời gian, tính bằng giây. null = không giới hạn (mọi quiz
 * thường). Chỉ đề THI THỬ mới đặt giá trị này — xem MockExamRules.
 */
let quizTimeLimit = null;

/**
 * @param {number|null} timeLimitSeconds Giới hạn thời gian; null = không giới hạn.
 * @param {number|null} startedAt Mốc BẮT ĐẦU CẢ BÀI (epoch ms). Bắt buộc phải truyền vào ở
 *        trang làm bài, vì mỗi câu hỏi là một lần tải trang riêng.
 */
function startQuizTimer(timeLimitSeconds, startedAt) {
    // 🔧 (2026-09-03) BA LỖI ĐÃ SỬA Ở HÀM NÀY — cả ba cùng làm hỏng đề thi thử.
    //
    // ① Bản trước gán thẳng `quizStartTime = Date.now()` ở dòng đầu, GHI ĐÈ giá trị mà
    //    Take.cshtml vừa khôi phục từ sessionStorage ngay trước lời gọi. Vì mỗi câu là một
    //    lần tải trang, đồng hồ đếm lại từ đầu ở MỖI CÂU: đề 30 câu/45 phút cho người làm 45
    //    phút cho từng câu. Đồng thời TimeTakenSeconds gửi lên máy chủ chỉ là thời gian của
    //    riêng trang cuối — mà đó đúng là con số WeaknessEngine.IsSuspectedGuessing dựa vào.
    //    Nay mốc bắt đầu TRUYỀN VÀO qua tham số, không ai ghi đè được từ bên ngoài.
    //
    // ② Hàm bị gọi HAI LẦN trên cùng một trang: một lần từ script nội tuyến của Take.cshtml
    //    (có giới hạn giờ), một lần nữa từ handler DOMContentLoaded trong chính tệp này
    //    (KHÔNG có tham số). Lần hai đặt quizTimeLimit = null, mà đây là biến toàn cục dùng
    //    chung, nên nhánh "hết giờ" của interval thứ nhất KHÔNG BAO GIỜ đúng — tự nộp bài
    //    thành mã chết. Lần hai cũng ghi đè quizTimerInterval, làm interval thứ nhất mồ côi:
    //    rò rỉ, chạy tiếp sau khi nộp bài, và hai interval cùng ghi vào #quiz-timer.
    //    Nay dọn interval cũ ngay đầu hàm nên khởi động lại bao nhiêu lần cũng an toàn.
    //
    // ③ Giữ lại giới hạn giờ khi bị gọi lại không tham số, thay vì âm thầm xoá nó.
    if (quizTimerInterval) { clearInterval(quizTimerInterval); quizTimerInterval = null; }

    // 🔧 (2026-09-04) ĐẶT LẠI cờ hết giờ mỗi lần khởi động đồng hồ.
    //
    // Bản hôm qua chỉ BẬT cờ, không có đường nào tắt. Trang được khôi phục từ bfcache (người
    // dùng bấm Back sau khi nộp) giữ nguyên biến window, nên lượt nộp thủ công tiếp theo sẽ
    // báo sai là "hết giờ" và người học nhận lời khuyên về TỐC ĐỘ cho một bài họ làm thong thả.
    window.quizRanOutOfTime = false;

    quizStartTime = startedAt || quizStartTime || Date.now();

    if (typeof timeLimitSeconds === 'number' && timeLimitSeconds > 0) {
        quizTimeLimit = timeLimitSeconds;
    } else if (timeLimitSeconds === null) {
        quizTimeLimit = null;          // nói RÕ là không giới hạn
    }
    // timeLimitSeconds === undefined ⇒ giữ nguyên giá trị đang có (lời gọi không tham số).

    quizTimerInterval = setInterval(() => {
        const elapsed = Math.floor((Date.now() - quizStartTime) / 1000);
        const timerEl = document.getElementById('quiz-timer');

        if (timerEl) {
            // ĐẾM NGƯỢC cho đề thi thử, đếm xuôi cho quiz thường.
            //
            // Vì sao khác nhau: quiz ôn tập không có áp lực thời gian nên đồng hồ chỉ để ghi
            // nhận (WeaknessEngine dùng nó để phát hiện làm bừa). Còn đề thi thử thì cảm giác
            // thời gian ĐANG CẠN chính là thứ cần mô phỏng — đó là toàn bộ lý do tính năng
            // này tồn tại, và một con số đếm lên không tạo ra cảm giác đó.
            const shown = quizTimeLimit !== null
                ? Math.max(0, quizTimeLimit - elapsed)
                : elapsed;

            const mins = Math.floor(shown / 60);
            const secs = shown % 60;
            timerEl.textContent = `${mins}:${secs.toString().padStart(2, '0')}`;

            // Cảnh báo trực quan khi còn dưới một phút.
            if (quizTimeLimit !== null) {
                timerEl.classList.toggle('is-urgent', shown <= 60);
            }
        }

        // Update hidden input TimeTakenSeconds — LUÔN là thời gian ĐÃ TRÔI QUA, kể cả khi
        // màn hình đang đếm ngược. Máy chủ và WeaknessEngine cần con số thật, không phải con
        // số hiển thị.
        const hiddenEl = document.getElementById('time-taken-seconds');
        if (hiddenEl) hiddenEl.value = elapsed;

        // ── HẾT GIỜ ───────────────────────────────────────────────────────────────────
        // Tự nộp bài. Đánh dấu vào một cờ toàn cục để trang Kết quả biết bài này hết giờ chứ
        // không phải người học chủ động nộp — hai tình huống cần hai lời khuyên khác hẳn nhau
        // (xem MockExamRules.BuildVerdict).
        if (quizTimeLimit !== null && elapsed >= quizTimeLimit) {
            clearInterval(quizTimerInterval);
            quizTimerInterval = null;

            // 🔧 (2026-09-03) ĐẶT CỜ THẬT. Bản trước chỉ có chú thích nói là "đánh dấu vào một
            // cờ toàn cục" nhưng KHÔNG đặt cờ nào, và submitQuiz() cũng không gửi trường nào
            // lên — nên MockExamRules.BuildVerdict trở thành mã chết, và trang Kết quả của đề
            // thi thử hiện y hệt một quiz thường. Mất đúng giá trị riêng của chế độ thi thử:
            // phân biệt "sai vì không biết" với "sai vì không kịp".
            window.quizRanOutOfTime = true;

            showToast('Hết giờ! Bài của bạn đang được nộp tự động.', 'warning');
            if (typeof submitQuiz === 'function') submitQuiz();
        }
    }, 1000);
}

function stopQuizTimer() {
    if (quizTimerInterval) {
        clearInterval(quizTimerInterval);
        quizTimerInterval = null;
    }
    return quizStartTime ? Math.floor((Date.now() - quizStartTime) / 1000) : 0;
}

// ─────────────────────────────────────────────────────────────
// 6. QUIZ FOCUS MODE — 1 câu 1 trang
// ─────────────────────────────────────────────────────────────
let selectedAnswers = {};  // {questionId: selectedAnswer}

function selectOption(btn, questionId, value) {
    // Remove selection từ cùng nhóm
    document.querySelectorAll(`[data-question-id="${questionId}"]`).forEach(el => {
        el.classList.remove('selected');
    });

    // Mark selected
    btn.classList.add('selected');
    selectedAnswers[questionId] = value;

    // Update hidden field
    const hidden = document.getElementById(`answer-${questionId}`);
    if (hidden) hidden.value = value;

    // Enable next button
    const nextBtn = document.getElementById('next-btn');
    if (nextBtn) nextBtn.disabled = false;
}

// ─────────────────────────────────────────────────────────────
// 7. (ĐÃ XOÁ) FLASHCARD FLIP
//
// 🔧 (2026-09-07, đợt 7) Xoá hai hàm flipCard() và rateFlashcard() ở đây.
//
// Chúng là bản CHẾT và HỎNG, trùng tên với hai hàm thật trong Views/Flashcard/Review.cshtml:
//   • rateFlashcard() đọc document.getElementById('next-card-id') — KHÔNG phần tử nào
//     trong toàn bộ dự án mang id đó, nên nhánh "thẻ tiếp theo" không bao giờ chạy và
//     người học bị đá về danh sách sau đúng MỘT thẻ.
//   • Nó cũng dựng "/flashcard/review?id=..." trong khi FlashcardController.Review()
//     không nhận tham số nào — tham số bị model binding vứt đi im lặng.
//
// Vô hại tới giờ CHỈ nhờ thứ tự nạp script: khối nội tuyến của Review.cshtml nằm SAU
// zenith.js nên định nghĩa của nó đè lên. Đảo hai thẻ <script> là flashcard lật thẻ
// hỏng ngay, không lỗi, không log. Một quả mìn hẹn giờ dạng thuần tuý.
// Phát hiện bằng js_route_check.py (URL) và bởi rà soát thủ công (id).
// ─────────────────────────────────────────────────────────────

// ─────────────────────────────────────────────────────────────
// 8. UTILITIES
// ─────────────────────────────────────────────────────────────
function escapeHtml(str) {
    const div = document.createElement('div');
    div.textContent = str;
    return div.innerHTML;
}

// 🆕 (2026-08-25) Hiện/ẩn mật khẩu — dùng cho Login/Register/ResetPassword. `btn` là nút
// đứng ngay sau input trong .password-field-wrap (xem CSS .password-toggle-btn).
function togglePasswordVisibility(btn) {
    const input = btn.previousElementSibling;
    if (!input) return;
    input.type = input.type === 'password' ? 'text' : 'password';
    // 🔧 (2026-11-04, đợt 36) mắt mở / mắt gạch (SVG) thay 👁 🙈. Gán textContent sẽ xoá thẻ <svg> nên thay cả nút con.
    btn.replaceChildren(zIcon(input.type === 'password' ? 'eye' : 'eye-off'));
    btn.setAttribute('aria-label', input.type === 'password' ? 'Hiện mật khẩu' : 'Ẩn mật khẩu');
    // 🔧 (2026-11-23, đợt 43) Nút bật/tắt ⇒ báo trạng thái cho trình đọc màn hình. Nút nay nhận được Tab (bỏ tabindex="-1"):
    // người chỉ dùng bàn phím trước đây không có cách nào xem lại mật khẩu mình vừa gõ.
    btn.setAttribute('aria-pressed', input.type === 'password' ? 'false' : 'true');
}

// 🆕 (2026-08-25) Confetti nhẹ (canvas thuần, không thư viện ngoài) — ăn mừng khi đạt điểm
// cao. Tự dọn canvas sau khi hiệu ứng kết thúc, tôn trọng prefers-reduced-motion.
//
// 🔧 (2026-10-22, đợt 27) Nâng lên canvas-confetti (ISC, tự lưu ở /lib — không CDN, CSP 'self' vẫn đủ):
// hạt có trọng lực, lực cản, lật mặt và bắn thành chùm từ hai góc dưới — trông như pháo giấy thật thay vì
// mưa hình chữ nhật. Màu lấy từ token chủ đề (--accent, --accent-2, --success, --warning) nên ăn theo
// sáng/tối. Thư viện chỉ được tải KHI cần (trang kết quả ≥ 80%, hoàn thành phiên ôn), không đè lên mọi trang.
// Ba chốt an toàn:
//   • useWorker: false — bản worker của thư viện dựng Worker từ blob:, CSP của dự án (đúng ra) chặn blob:.
//   • tải hỏng / trình duyệt quá cũ ⇒ rơi về bản canvas tự viết bên dưới (fireConfettiCu), không mất hiệu ứng.
//   • disableForReducedMotion và phép kiểm reduced-motion đầu hàm vẫn giữ.
function fireConfetti() {
    if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const mau = (function () {
        const cs = getComputedStyle(document.documentElement);
        const lay = (ten, du) => (cs.getPropertyValue(ten) || '').trim() || du;
        return [lay('--accent', '#5CC4FF'), lay('--accent-2', '#A9B2FF'), lay('--success', '#58DDB0'), lay('--warning', '#F6B65A'), '#FFFFFF'];
    })();
    const ban = function (confetti) {
        const canvas = document.createElement('canvas');
        canvas.className = 'td-confetti-canvas';
        document.body.appendChild(canvas);
        const phao = confetti.create(canvas, { resize: true, useWorker: false, disableForReducedMotion: true });
        const chung = { colors: mau, ticks: 260, gravity: 0.9, scalar: 1.05, disableForReducedMotion: true };
        const chum = (goc, x) => phao(Object.assign({}, chung, { particleCount: 70, angle: goc, spread: 62, startVelocity: 58, origin: { x: x, y: 0.92 } }));
        Promise.all([
            chum(60, 0), chum(120, 1),
            new Promise(r => setTimeout(r, 260)).then(() => phao(Object.assign({}, chung, { particleCount: 110, spread: 100, startVelocity: 42, origin: { x: 0.5, y: 0.35 }, shapes: ['square', 'circle', 'star'] })))
        ]).then(() => canvas.remove(), () => canvas.remove());
    };
    if (window.confetti && typeof window.confetti.create === 'function') { ban(window.confetti); return; }
    const the = document.createElement('script');
    the.src = '/lib/canvas-confetti/confetti.browser.js';
    the.async = true;
    the.onload = () => (window.confetti && typeof window.confetti.create === 'function') ? ban(window.confetti) : fireConfettiCu();
    the.onerror = fireConfettiCu;
    document.head.appendChild(the);
}

/** Bản canvas tự viết từ đợt đầu — giữ làm phương án lùi khi không tải được canvas-confetti. */
function fireConfettiCu() {

    const canvas = document.createElement('canvas');
    canvas.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;pointer-events:none;z-index:9999;';
    canvas.width = window.innerWidth;
    canvas.height = window.innerHeight;
    document.body.appendChild(canvas);
    const ctx = canvas.getContext('2d');

    const colors = ['#2563EB', '#7C3AED', '#22C55E', '#F59E0B', '#EF4444'];
    const pieces = Array.from({ length: 140 }, () => ({
        x: Math.random() * canvas.width,
        y: -20 - Math.random() * canvas.height * 0.5,
        w: 6 + Math.random() * 6,
        h: 8 + Math.random() * 8,
        color: colors[Math.floor(Math.random() * colors.length)],
        speedY: 2 + Math.random() * 3,
        speedX: (Math.random() - 0.5) * 2,
        rotation: Math.random() * 360,
        rotSpeed: (Math.random() - 0.5) * 10
    }));

    let frame = 0;
    const maxFrames = 220;
    function tick() {
        ctx.clearRect(0, 0, canvas.width, canvas.height);
        pieces.forEach(p => {
            p.x += p.speedX;
            p.y += p.speedY;
            p.rotation += p.rotSpeed;
            ctx.save();
            ctx.translate(p.x, p.y);
            ctx.rotate((p.rotation * Math.PI) / 180);
            ctx.fillStyle = p.color;
            ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h);
            ctx.restore();
        });
        frame++;
        if (frame < maxFrames) {
            requestAnimationFrame(tick);
        } else {
            canvas.remove();
        }
    }
    requestAnimationFrame(tick);
}

// ─────────────────────────────────────────────────────────────
// 9. DOM READY
// ─────────────────────────────────────────────────────────────
// 🆕 (2026-12-24, đợt 62) Màn hẹp: thanh tab Quản trị là một hàng cuộn ngang — mở trang là thấy ngay tab đang đứng.
document.addEventListener('DOMContentLoaded', function () {
    document.querySelectorAll('.td-admin-tabs').forEach(thanh => {
        const dangMo = thanh.querySelector('.is-on');
        if (dangMo) thanh.scrollLeft = dangMo.offsetLeft - (thanh.clientWidth - dangMo.offsetWidth) / 2;
    });
});

document.addEventListener('DOMContentLoaded', function() {
    // 🔧 (2026-10-04, đợt 22) Đã bỏ đoạn bật/tắt #sidebar-toggle: thanh bên bị thay bằng thanh
    // trên từ đợt 9, không view nào còn phần tử đó.

    // Tô mục điều hướng đang đứng trên thanh trên.
    // 🔧 (2026-11-11, đợt 40) Bỏ phần menu "Thêm" (.td-more-item, #td-more): menu đó đã gỡ khỏi _Layout. Trang phụ (không có trên
    // thanh trên) nay được đánh dấu ở nút MENU — xem cinema.js, nơi đã tô các mục của trình đơn toàn màn hình.
    const currentPath = window.location.pathname.split('/')[1] || 'home';
    document.querySelectorAll('.nav-item').forEach(item => {
        if (item.dataset.page === currentPath) item.classList.add('active');
    });

    // 🆕 (2026-11-11, đợt 40) Văn bản Markdown do máy chủ in ra dạng chữ thường (bản tóm tắt tài liệu…) — xem hydrateMarkdownBlocks.
    hydrateMarkdownBlocks();

    // Init SignalR if logged in
    const isLoggedIn = document.body.dataset.userId;
    if (isLoggedIn) initSignalR();

    // 🆕 (2026-10-07, đợt 23) Thông báo một lần từ máy chủ (TempData) — xem khối #td-flash trong
    // _Layout.cshtml để biết vì sao phải làm ở đây. Chỉ hiện toast khi trang CHƯA tự in câu đó:
    // mười lăm view có khối thông báo riêng, hiện thêm toast ở đó là nói một câu hai lần.
    const flash = document.getElementById('td-flash');
    if (flash) {
        const noiDungTrang = (document.querySelector('.main-content')?.textContent || '').replace(/\s+/g, ' ');
        const daIn = cau => noiDungTrang.includes(cau.replace(/\s+/g, ' ').trim());
        const loi = (flash.dataset.err || '').trim();
        const ok = (flash.dataset.ok || '').trim();
        // Lỗi ở lại lâu hơn: người dùng cần đọc hết để biết làm gì tiếp.
        if (loi && !daIn(loi)) showToast(loi, 'error', 9000);
        if (ok && !daIn(ok)) showToast(ok, 'success', 5000);
    }

    // 🔧 (2026-10-04, đợt 22) ĐÃ BỎ startTokenAutoRefresh() — bộ hẹn giờ 50 phút gọi
    // /auth/refreshtoken.
    //
    // Nó không bao giờ chạy với người đang học thật: Zenith là ứng dụng nhiều trang, mỗi lần
    // chuyển trang là setInterval đếm lại từ 0, nên chỉ ai để NGUYÊN một trang 50 phút mới
    // được làm mới. Người còn lại bị đá về đăng nhập đúng phút 60 — và nếu cú bấm đó là nộp
    // bài thì mất luôn đáp án. Việc làm mới nay do máy chủ làm ở MỌI request
    // (JwtCookieMiddleware), kể cả request nộp bài, nên phía trình duyệt không cần làm gì.

    // 🔧 (2026-09-04) ĐÃ XOÁ lời gọi startQuizTimer() dự phòng ở đây.
    //
    // Chú thích cũ biện minh là "giữ vì các trang khác có #quiz-timer nhưng không tự khởi
    // động". Sai sự thật: grep toàn bộ Views/ cho thấy #quiz-timer CHỈ tồn tại trong
    // Take.cshtml, và trang đó tự khởi động trong script nội tuyến của nó.
    //
    // Giữ lại còn nguy hiểm: nếu script nội tuyến của Take.cshtml ném lỗi trước dòng khởi
    // động, lời gọi này chạy với timeLimitSeconds === undefined ⇒ đề thi thử chạy KHÔNG có
    // đếm ngược, không tự nộp bài, và không có gì báo lỗi.
});

/* ═══════════════════════════════════════════════════════════════════════════
   🆕 (2026-08-27) ZENITH v2 — COMMAND PALETTE · PWA · GIỌNG NÓI · STREAMING
   ═══════════════════════════════════════════════════════════════════════════ */

// ─────────────────────────────────────────────────────────────
// A. TIỆN ÍCH: so khớp không dấu
// ─────────────────────────────────────────────────────────────
/**
 * Bỏ dấu tiếng Việt + hạ chữ thường, để gõ "tai lieu" vẫn tìm ra "Tài liệu".
 * NFD tách chữ và dấu thành 2 ký tự rời, rồi xoá dải dấu thanh U+0300–U+036F.
 * Riêng đ/Đ KHÔNG tách được bằng NFD (nó là một ký tự độc lập, không phải d + dấu)
 * nên phải thay tay — đây là lỗi hay bị bỏ sót khi làm tìm kiếm tiếng Việt.
 */
function zNormalize(str) {
    return (str || '')
        .toString()
        .normalize('NFD')
        .replace(/[\u0300-\u036f]/g, '')
        .replace(/đ/g, 'd')
        .replace(/Đ/g, 'D')
        .toLowerCase()
        .trim();
}

// ─────────────────────────────────────────────────────────────
// B. COMMAND PALETTE (Ctrl / ⌘ + K)
// ─────────────────────────────────────────────────────────────

/**
 * Danh sách lệnh tĩnh. `keywords` là các từ khoá phụ (viết KHÔNG dấu) giúp tìm ra
 * lệnh kể cả khi người dùng gõ từ khác với nhãn hiển thị.
 * Mỗi mục có HOẶC `url` (điều hướng) HOẶC `run` (chạy hàm) — không có cả hai.
 */
const CMDK_COMMANDS = [
    // 🔧 (2026-10-04, đợt 22) TÊN Ở ĐÂY PHẢI TRÙNG với nhãn trên thanh điều hướng (_Layout).
    // Trước đợt này bảng lệnh gọi "Dashboard", "RAG Chat", "Flashcard" trong khi thanh trên ghi
    // "Tổng quan", "Hỏi tài liệu", "Ôn thẻ" — người dùng gõ đúng chữ họ vừa nhìn thấy trên menu
    // mà kết quả hiện ra một cái tên khác, phải đoán xem có phải cùng một trang không. Tên cũ
    // vẫn nằm trong `keywords` nên ai quen gõ "dashboard", "rag" vẫn tìm ra.
    // Danh sách cũng thiếu bốn trang thêm từ đợt 10–20 (Khoá học, Lịch học, Thi đấu, Bắn Chữ)
    // và trang Nhắn Admin: bảng lệnh là nơi người ta tìm thứ KHÔNG thấy trên menu, nên thiếu
    // đúng những trang đó là thiếu ở chỗ cần nhất.
    { group: 'Điều hướng', icon: 'bolt', title: 'Tổng quan',          sub: 'Tiến độ học tập và việc cho hôm nay', url: '/dashboard',  keywords: 'dashboard tong quan trang chu home bang dieu khien' },
    { group: 'Điều hướng', icon: 'doc', title: 'Tài liệu',           sub: 'Danh sách PDF / DOCX / PPTX đã tải lên', url: '/document', keywords: 'tai lieu document pdf docx file' },
    { group: 'Điều hướng', icon: 'chat', title: 'Hỏi tài liệu',       sub: 'Hỏi AI về tài liệu của bạn', url: '/chat',      keywords: 'chat hoi dap ai rag tro chuyen hoi tai lieu' },
    { group: 'Điều hướng', icon: 'quiz', title: 'Quiz',               sub: 'Danh sách bài kiểm tra', url: '/quiz',          keywords: 'quiz trac nghiem kiem tra bai tap' },
    { group: 'Điều hướng', icon: 'cards', title: 'Ôn thẻ',             sub: 'Thẻ ghi nhớ, ôn theo lịch lặp lại ngắt quãng', url: '/flashcard', keywords: 'flashcard the ghi nho on tap on the' },
    { group: 'Điều hướng', icon: 'chart', title: 'Điểm yếu',           sub: 'Chủ đề cần cải thiện + gợi ý', url: '/analysis', keywords: 'phan tich diem yeu weakness thong ke bao cao' },
    // 🆕 (2026-10-21, đợt 26) Hai trang mới.
    { group: 'Điều hướng', icon: 'tutor', title: 'Gia sư',             sub: 'Gia sư AI kèm từng bước: giảng → kiểm tra → tạo thẻ', url: '/tutor', keywords: 'gia su ai tutor hoc kem day giang bai', extra: true },
    { group: 'Điều hướng', icon: 'report', title: 'Báo cáo tuần',       sub: 'Tiến bộ tuần này so với tuần trước, in ra PDF', url: '/report', keywords: 'bao cao tuan tien bo weekly report pdf in', extra: true },
    { group: 'Điều hướng', icon: 'book', title: 'Khoá học',           sub: 'Khoá do Admin soạn sẵn tài liệu và quiz', url: '/course', keywords: 'khoa hoc course lop mon hoc ghi danh' },
    { group: 'Điều hướng', icon: 'clock', title: 'Lịch học',           sub: 'Nhắc giờ học và lịch ôn ngược từ ngày thi', url: '/reminder', keywords: 'lich hoc nhac nho reminder lich on thi ngay thi', extra: true },
    // 🔧 (2026-12-13, đợt 54) Ba mục mang `game: true` thuộc nhóm game/động lực — chỉ hiện khi <body data-game="1">
    // (công tắc Features:Gamification). Tắt thì trang trả 404, để mục trong bảng lệnh là dẫn người dùng vào ngõ cụt.
    { group: 'Điều hướng', icon: 'swords', title: 'Thi đấu',            sub: 'Đấu quiz 1-1 với bạn', url: '/duel', keywords: 'thi dau duel dau 1-1 doi khang', game: true },
    { group: 'Điều hướng', icon: 'target', title: 'Bắn Chữ',            sub: 'Gõ đúng đáp án để bắn vỡ thuyền', url: '/wordshooter', keywords: 'ban chu game tro choi go phim word shooter', game: true },
    { group: 'Điều hướng', icon: 'trophy', title: 'Xếp hạng',           sub: 'So sánh với người học khác', url: '/leaderboard', keywords: 'bang xep hang leaderboard rank thu hang', game: true },
    { group: 'Điều hướng', icon: 'mail', title: 'Nhắn Admin',         sub: 'Hỗ trợ và góp ý', url: '/support', keywords: 'nhan admin ho tro gop y support hop thu' },

    { group: 'Hành động',  icon: 'sparkle', title: 'Tạo quiz mới',       sub: 'AI sinh câu hỏi từ tài liệu', url: '/quiz/create', keywords: 'tao quiz moi sinh cau hoi generate them' },
    { group: 'Hành động',  icon: '▶️', title: 'Bắt đầu ôn thẻ',     sub: 'Ôn các thẻ đến hạn hôm nay', url: '/flashcard/review', keywords: 'on tap flashcard review bat dau hoc on the' },
    { group: 'Hành động',  icon: 'sun', title: 'Đổi giao diện sáng / tối', sub: 'Chuyển dark ⇄ light', keywords: 'doi giao dien theme sang toi dark light mau',
      run: () => { toggleTheme(); showToast('Đã đổi giao diện', 'info', 1800); } },
    { group: 'Hành động',  icon: 'logout', title: 'Đăng xuất',          sub: 'Thoát khỏi tài khoản hiện tại', keywords: 'dang xuat logout thoat roi di',
      run: () => {
          // Gửi form POST thật (kèm anti-forgery token có sẵn trong menu user) thay vì
          // điều hướng GET — endpoint /auth/logout chỉ nhận POST.
          const form = document.querySelector('form[action="/auth/logout"]');
          if (form) form.submit();
          else showToast('Không tìm thấy nút đăng xuất trên trang này', 'error');
      } }
];

let _cmdkWired = false;      // chống gắn sự kiện 2 lần nếu vô tình gọi lại
let _cmdkItems = [];         // danh sách phẳng đang hiển thị (để ↑/↓ chạy trên đó)
let _cmdkActive = 0;         // chỉ số mục đang được chọn
let _cmdkDebounce = null;
let _cmdkSeq = 0;            // chống race: chỉ nhận kết quả của request MỚI NHẤT

function initCommandPalette() {
    if (_cmdkWired) return;
    const modal = document.getElementById('cmdk');
    const input = document.getElementById('cmdk-input');
    if (!modal || !input) return;   // trang không dùng _Layout (auth, quiz focus mode)
    _cmdkWired = true;

    input.addEventListener('input', () => cmdkRender(input.value));

    // Bấm ra ngoài panel để đóng
    modal.addEventListener('click', e => { if (e.target === modal) closeSearch(); });

    // Điều hướng bằng bàn phím trong ô lệnh
    input.addEventListener('keydown', e => {
        if (e.key === 'ArrowDown')      { e.preventDefault(); cmdkMove(1); }
        else if (e.key === 'ArrowUp')   { e.preventDefault(); cmdkMove(-1); }
        else if (e.key === 'Enter')     { e.preventDefault(); cmdkRunActive(); }
        else if (e.key === 'Escape')    { e.preventDefault(); closeSearch(); }
    });

    // Click chuột vào 1 mục
    document.getElementById('cmdk-list')?.addEventListener('click', e => {
        const el = e.target.closest('.cmdk-item');
        if (!el) return;
        _cmdkActive = parseInt(el.dataset.index, 10) || 0;
        cmdkRunActive();
    });

    // Phím tắt toàn cục mở bảng lệnh
    document.addEventListener('keydown', e => {
        if ((e.metaKey || e.ctrlKey) && (e.key === 'k' || e.key === 'K')) {
            e.preventDefault();
            openSearch();
        }
    });
}

/** Giữ nguyên tên hàm cũ — topbar và code cũ đang gọi openSearch()/closeSearch(). */
function openSearch() {
    const modal = document.getElementById('cmdk');
    if (!modal) return;
    modal.classList.add('is-open');
    const input = document.getElementById('cmdk-input');
    if (input) { input.value = ''; setTimeout(() => input.focus(), 40); }
    cmdkRender('');
}

function closeSearch() {
    document.getElementById('cmdk')?.classList.remove('is-open');
    const loading = document.getElementById('cmdk-loading');
    if (loading) loading.style.display = 'none';
    clearTimeout(_cmdkDebounce);
    _cmdkSeq++;   // vô hiệu hoá mọi kết quả tìm kiếm đang bay về
}

function cmdkMove(delta) {
    if (_cmdkItems.length === 0) return;
    // Cộng thêm length trước khi lấy dư để không ra số âm khi bấm ↑ ở mục đầu
    _cmdkActive = (_cmdkActive + delta + _cmdkItems.length) % _cmdkItems.length;
    cmdkPaint();
}

function cmdkRunActive() {
    const item = _cmdkItems[_cmdkActive];
    if (!item) return;
    closeSearch();
    if (typeof item.run === 'function') item.run();
    else if (item.url) window.location.href = item.url;
}

/** Vẽ lại trạng thái "đang chọn" + cuộn mục đó vào tầm nhìn. */
function cmdkPaint() {
    document.querySelectorAll('.cmdk-item').forEach(el => {
        const isActive = parseInt(el.dataset.index, 10) === _cmdkActive;
        el.classList.toggle('is-active', isActive);
        // Bọc điều kiện: scrollIntoView chỉ là tiện ích cuộn cho dễ nhìn. Nếu môi trường không
        // có hàm này, để nó ném lỗi sẽ làm ĐỨT vòng forEach giữa chừng ⇒ các mục phía sau
        // không được gỡ class is-active ⇒ nhìn như có 2 mục cùng được chọn.
        if (isActive && typeof el.scrollIntoView === 'function') {
            el.scrollIntoView({ block: 'nearest' });
        }
    });
}

function cmdkRender(query) {
    const list = document.getElementById('cmdk-list');
    if (!list) return;

    const q = zNormalize(query);

    // Khớp cả tiêu đề, mô tả và từ khoá phụ — nhưng XẾP HẠNG theo mức độ khớp, nếu không
    // gõ "tai lieu" sẽ ra cả "Tạo quiz mới" (mô tả có chữ "tài liệu") nằm lẫn với mục
    // "Tài liệu" thật, người dùng phải đọc dò. Điểm càng NHỎ càng ưu tiên:
    //   0 = tiêu đề bắt đầu bằng từ đang gõ   1 = tiêu đề có chứa
    //   2 = trùng từ khoá phụ                  3 = chỉ mô tả có chứa
    const score = c => {
        const title = zNormalize(c.title);
        if (title.startsWith(q)) return 0;
        if (title.includes(q)) return 1;
        if (zNormalize(c.keywords || '').includes(q)) return 2;
        if (zNormalize(c.sub || '').includes(q)) return 3;
        return -1;   // không khớp
    };

    // 🔧 (2026-12-13, đợt 54) Bỏ các lệnh của nhóm game khi nhóm đó tắt (xem chú thích ở CMDK_COMMANDS).
    const coGame = document.body.dataset.game === '1';
    // 🔧 (2026-12-24, đợt 61) `extra: true` = nhóm mục phụ (công tắc Features:Extras) — cùng cách.
    const coMucPhu = document.body.dataset.extras === '1';
    const lenhCoSan = CMDK_COMMANDS.filter(c => (!c.game || coGame) && (!c.extra || coMucPhu));
    const matched = q === ''
        ? lenhCoSan
        : lenhCoSan
            .map((c, i) => ({ c, s: score(c), i }))
            .filter(x => x.s >= 0)
            // Cùng điểm thì giữ nguyên thứ tự khai báo (sort của JS ổn định, nhưng so sánh
            // thêm chỉ số gốc cho chắc chắn và dễ hiểu)
            .sort((a, b) => a.s - b.s || a.i - b.i)
            .map(x => x.c);

    _cmdkItems = matched.slice();
    _cmdkActive = 0;
    cmdkPaintList(list, _cmdkItems, q === '' ? null : query);

    // Tìm dữ liệu thật (tài liệu/quiz/flashcard) — chỉ khi gõ ≥2 ký tự, khớp với
    // GlobalSearchQueryHandler phía server (nó cũng bỏ qua query <2 ký tự).
    clearTimeout(_cmdkDebounce);
    const loading = document.getElementById('cmdk-loading');
    if (query.trim().length < 2) { if (loading) loading.style.display = 'none'; return; }

    if (loading) loading.style.display = 'block';
    const seq = ++_cmdkSeq;
    _cmdkDebounce = setTimeout(async () => {
        try {
            const res = await zenithFetch(`/search/query?q=${encodeURIComponent(query)}`);
            if (seq !== _cmdkSeq) return;                 // đã có lần gõ mới hơn
            const data = await res.json();
            if (seq !== _cmdkSeq) return;

            const found = (data && data.results) ? data.results.map(r => ({
                group: 'Kết quả tìm kiếm',
                icon: zIconOf(r.icon || '🔎'),   // 🔧 đợt 36: emoji từ máy chủ → tên icon
                title: r.title,
                sub: r.subtitle,
                url: r.url
            })) : [];

            _cmdkItems = matched.concat(found);
            _cmdkActive = 0;
            cmdkPaintList(list, _cmdkItems, query);
        } catch (err) {
            if (seq !== _cmdkSeq) return;
            // Lỗi tìm kiếm KHÔNG được xoá mất các lệnh tĩnh đang hiện — chỉ báo nhẹ ở cuối.
            console.warn('Command palette: tìm kiếm lỗi', err);
        } finally {
            if (seq === _cmdkSeq && loading) loading.style.display = 'none';
        }
    }, 260);
}

/** Dựng HTML danh sách, có nhóm tiêu đề, và gán data-index chạy liên tục qua các nhóm. */
function cmdkPaintList(list, items, query) {
    if (items.length === 0) {
        list.innerHTML = `<div class="cmdk-empty">Không có lệnh hoặc kết quả nào khớp${query ? ` với "${escapeHtml(query)}"` : ''}</div>`;
        return;
    }

    let html = '';
    let lastGroup = null;
    items.forEach((item, i) => {
        if (item.group !== lastGroup) {
            html += `<div class="cmdk-group-label">${escapeHtml(item.group)}</div>`;
            lastGroup = item.group;
        }
        html += `
            <div class="cmdk-item${i === _cmdkActive ? ' is-active' : ''}" data-index="${i}" role="option">
                <span class="cmdk-item-icon">${zIconHtml(item.icon || 'sparkle')}</span>
                <div class="cmdk-item-body">
                    <div class="cmdk-item-title">${escapeHtml(item.title)}</div>
                    ${item.sub ? `<div class="cmdk-item-sub">${escapeHtml(item.sub)}</div>` : ''}
                </div>
                <span class="cmdk-item-kbd">${item.run ? 'chạy' : '↵'}</span>
            </div>`;
    });
    list.innerHTML = html;
}

// ─────────────────────────────────────────────────────────────
// C. PWA — service worker, nút cài app, trạng thái ngoại tuyến
// ─────────────────────────────────────────────────────────────
let _deferredInstallPrompt = null;

function initPwa() {
    // 1. Đăng ký service worker (chỉ chạy trên HTTPS hoặc localhost — đúng chuẩn bảo mật)
    if ('serviceWorker' in navigator) {
        window.addEventListener('load', () => {
            navigator.serviceWorker.register('/sw.js')
                .then(reg => console.log('✅ Service worker đã đăng ký, scope:', reg.scope))
                .catch(err => console.warn('Service worker không đăng ký được:', err));
        });
    }

    // 2. Nút "Cài app" — chỉ hiện khi trình duyệt xác nhận app đủ điều kiện cài.
    //    Chrome/Edge bắn beforeinstallprompt; Safari iOS KHÔNG có sự kiện này (người dùng
    //    phải tự dùng "Thêm vào MH chính") nên nút sẽ ở yên trạng thái ẩn — đúng như mong đợi.
    window.addEventListener('beforeinstallprompt', e => {
        e.preventDefault();                 // chặn thanh gợi ý mặc định để tự đặt nút vào topbar
        _deferredInstallPrompt = e;
        document.getElementById('install-btn')?.classList.add('is-available');
    });

    window.addEventListener('appinstalled', () => {
        _deferredInstallPrompt = null;
        document.getElementById('install-btn')?.classList.remove('is-available');
        showToast('Đã cài Zenith vào thiết bị của bạn', 'success');
    });

    // 3. Biểu ngữ ngoại tuyến
    const syncOnlineState = () => {
        const banner = document.getElementById('offline-banner');
        if (banner) banner.classList.toggle('is-visible', !navigator.onLine);
    };
    window.addEventListener('offline', syncOnlineState);
    window.addEventListener('online', () => {
        syncOnlineState();
        showToast('Đã kết nối mạng trở lại', 'success', 2500);
    });
    syncOnlineState();
}

async function promptInstall() {
    if (!_deferredInstallPrompt) {
        showToast('Trình duyệt này chưa cho cài trực tiếp. Trên iPhone: bấm Chia sẻ → "Thêm vào MH chính".', 'info', 6000);
        return;
    }
    _deferredInstallPrompt.prompt();
    const { outcome } = await _deferredInstallPrompt.userChoice;
    // Theo chuẩn, một prompt đã dùng thì KHÔNG dùng lại được — phải bỏ đi.
    _deferredInstallPrompt = null;
    if (outcome !== 'accepted') {
        document.getElementById('install-btn')?.classList.remove('is-available');
    }
}

// ─────────────────────────────────────────────────────────────
// D. NHẬP LIỆU BẰNG GIỌNG NÓI (Web Speech API)
// ─────────────────────────────────────────────────────────────
let _recognition = null;
let _isRecording = false;

/**
 * Gắn nút micro vào một ô nhập. Chạy hoàn toàn trong trình duyệt, không gửi gì lên server
 * của Zenith (Chrome có thể gửi audio tới dịch vụ nhận dạng của Google — đây là hành vi của
 * trình duyệt, không phải của app).
 * Chrome/Edge hỗ trợ; Firefox hiện chưa ⇒ nút sẽ được đánh dấu "không hỗ trợ" thay vì im lặng
 * không phản hồi.
 */
function initVoiceInput(btnId, inputId) {
    const btn = document.getElementById(btnId);
    const input = document.getElementById(inputId);
    if (!btn || !input) return;

    const SpeechRecognition = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (!SpeechRecognition) {
        btn.classList.add('is-unsupported');
        btn.title = 'Trình duyệt này chưa hỗ trợ nhập bằng giọng nói (hãy thử Chrome hoặc Edge)';
        btn.addEventListener('click', () =>
            showToast('Trình duyệt này chưa hỗ trợ nhập bằng giọng nói. Thử Chrome hoặc Edge nhé.', 'warning', 5000));
        return;
    }

    _recognition = new SpeechRecognition();
    _recognition.lang = 'vi-VN';
    _recognition.continuous = false;
    _recognition.interimResults = true;   // hiện chữ tạm trong lúc nói, không phải đợi nói xong

    // Ghi lại nội dung đã có TRƯỚC khi bấm mic, để nối thêm chứ không ghi đè những gì đã gõ
    let baseText = '';

    _recognition.addEventListener('result', e => {
        let transcript = '';
        for (let i = e.resultIndex; i < e.results.length; i++) {
            transcript += e.results[i][0].transcript;
        }
        input.value = (baseText ? baseText + ' ' : '') + transcript;
        // Kích hoạt auto-resize của textarea chat (nó lắng nghe sự kiện 'input')
        input.dispatchEvent(new Event('input', { bubbles: true }));
    });

    _recognition.addEventListener('error', e => {
        stopVoiceUi(btn);
        const messages = {
            'no-speech':    'Không nghe thấy gì — thử nói to và rõ hơn nhé',
            'audio-capture':'Không tìm thấy micro trên thiết bị này',
            'not-allowed':  'Bạn cần cho phép trang này dùng micro trong cài đặt trình duyệt'
        };
        showToast(messages[e.error] || ('Lỗi nhận dạng giọng nói: ' + e.error), 'error', 5000);
    });

    _recognition.addEventListener('end', () => stopVoiceUi(btn));

    btn.addEventListener('click', () => {
        if (_isRecording) {
            _recognition.stop();
            return;
        }
        baseText = input.value.trim();
        try {
            _recognition.start();
            _isRecording = true;
            btn.classList.add('is-recording');
            btn.replaceChildren(zIcon('stop'));   // 🔧 đợt 36: SVG thay ⏹
            btn.title = 'Bấm để dừng ghi';
        } catch (err) {
            // start() ném lỗi nếu gọi khi đang chạy — trạng thái UI lệch, đồng bộ lại
            stopVoiceUi(btn);
        }
    });
}

function stopVoiceUi(btn) {
    _isRecording = false;
    if (!btn) return;
    btn.classList.remove('is-recording');
    btn.replaceChildren(zIcon('mic'));   // 🔧 đợt 36: SVG thay 🎙
    btn.title = 'Nhập bằng giọng nói';
}

// ─────────────────────────────────────────────────────────────
// E. CHAT STREAMING — đọc SSE từ /chat/stream
// ─────────────────────────────────────────────────────────────

/**
 * Thử gửi qua đường streaming. Trả về:
 *   true  — đã xử lý xong (dù thành công hay đã báo lỗi trên màn hình)
 *   false — hỏng TRƯỚC khi hiện được chữ nào ⇒ người gọi nên lùi về /chat/send
 *
 * Quy tắc quan trọng: một khi đã vẽ chữ đầu tiên lên màn hình thì KHÔNG bao giờ trả false
 * nữa — nếu không, đường dự phòng sẽ gửi lại câu hỏi và người dùng thấy câu trả lời bị lặp.
 */
async function sendMessageStreaming(content) {
    let group = null, bodyEl = null, cursorEl = null;
    let acc = '';
    let sources = [];
    // 🆕 (2026-09-03, đợt 5) Kết quả kiểm chứng bám nguồn, đến trong khung 'done'.
    // Khai báo ở đây (ngoài vòng lặp đọc luồng) vì khối catch bên dưới cũng cần thấy nó.
    let groundedness = null;
    let explain = null;
    let renderedSomething = false;

    // 🆕 (2026-09-11, đợt 9) Hiện ngay một bong bóng "đang suy nghĩ" TRƯỚC khi gọi mạng.
    // Từ lúc bấm gửi tới mẩu chữ đầu tiên là cả chuỗi truy hồi (viết lại câu hỏi → nhúng →
    // Qdrant + BM25 → xếp hạng lại) — thường 2–6 giây màn hình đứng im, người dùng tưởng hỏng
    // và bấm gửi lại. Bong bóng này nói RÕ đang ở bước nào, và biến mất đúng lúc chữ đầu tiên
    // tới (hoặc khi phải chuyển sang đường dự phòng — nó có chỉ báo riêng).
    const suyNghi = hienSuyNghi();

    try {
        const response = await zenithFetch('/chat/stream', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ sessionId: chatSessionId, documentId: chatDocumentId, content })
        });

        // Không hỗ trợ đọc luồng (trình duyệt cũ / proxy chuyển thành phản hồi thường)
        if (!response.ok || !response.body || !response.body.getReader) { suyNghi.xoa(); return false; }

        const reader = response.body.getReader();
        const decoder = new TextDecoder('utf-8');
        let buffer = '';
        let finished = false;

        while (!finished) {
            const { done, value } = await reader.read();
            if (done) break;

            buffer += decoder.decode(value, { stream: true });

            // Khung SSE ngăn cách bằng dòng trống. Phần tử cuối có thể còn dở ⇒ giữ lại buffer.
            const frames = buffer.split('\n\n');
            buffer = frames.pop() || '';

            for (const frame of frames) {
                for (const line of frame.split('\n')) {
                    if (!line.startsWith('data:')) continue;
                    const raw = line.slice(5).trim();
                    if (!raw) continue;

                    let evt;
                    try { evt = JSON.parse(raw); } catch { continue; }

                    if (evt.type === 'sources') {
                        sources = evt.chunks || [];
                        suyNghi.buoc(sources.length > 0
                            ? `Đã tìm thấy ${sources.length} đoạn liên quan · đang viết câu trả lời…`
                            : 'Không thấy đoạn nào khớp · đang soạn câu trả lời…');
                    } else if (evt.type === 'delta' && evt.text) {
                        if (!group) {
                            suyNghi.xoa();
                            ({ group, bodyEl, cursorEl } = createStreamingBubble());
                            renderedSomething = true;
                        }
                        acc += evt.text;
                        // 🔧 (2026-09-02, đợt 3) Render Markdown thay vì đổ chữ thô.
                        // Vẽ lại TOÀN BỘ nội dung tích luỹ ở mỗi mẩu chứ không nối thêm: cú
                        // pháp Markdown chỉ hiểu được khi nhìn cả khối (một mẩu có thể cắt
                        // ngay giữa "**", giữa một hàng bảng, hay giữa hàng rào ```).
                        bodyEl.innerHTML = renderMarkdown(acc, sources);
                        // Đặt lại con trỏ nhấp nháy về cuối sau mỗi lần vẽ
                        bodyEl.appendChild(cursorEl);
                        scrollChatToBottom();
                    } else if (evt.type === 'error') {
                        if (!renderedSomething) { suyNghi.xoa(); return false; }   // chưa hiện gì ⇒ để fallback lo
                        showToast(evt.message || 'Lỗi khi trả lời', 'error');
                        // Phần đã viết vẫn bị trừ token ⇒ làm mới ô đếm, giống lúc trả lời xong.
                        document.dispatchEvent(new Event('zenith:tokens-changed'));
                        finished = true;
                    } else if (evt.type === 'done') {
                        // 🆕 (đợt 55) Luồng trả lời trừ token ở CUỐI luồng (khung usage tới sau cùng) — làm mới ô đếm lúc này,
                        // không phải lúc gửi câu hỏi.
                        document.dispatchEvent(new Event('zenith:tokens-changed'));
                        if (evt.saved === false) {
                            showToast('Câu trả lời đã hiện nhưng có thể chưa lưu vào lịch sử', 'warning', 5000);
                        }
                        // 🆕 (2026-09-03, đợt 5) Kết quả kiểm chứng bám nguồn. Có thể null —
                        // nghĩa là KHÔNG kiểm được, khi đó không hiện gì (xem
                        // renderGroundingBlock).
                        groundedness = evt.groundedness || null;
                        // 🆕 (2026-09-15, đợt 14) Dấu vết truy hồi — xem renderExplainBlock.
                        explain = evt.explain || null;
                        finished = true;
                    }
                }
                if (finished) break;
            }
        }

        suyNghi.xoa();
        if (!renderedSomething) return false;   // luồng kết thúc mà không có chữ nào

        finalizeStreamingBubble(group, bodyEl, cursorEl, acc, sources, groundedness, explain);
        return true;

    } catch (err) {
        console.warn('Chat streaming lỗi:', err);
        suyNghi.xoa();
        if (!renderedSomething) return false;   // an toàn để thử lại bằng đường thường
        // Đã hiện chữ dở dang ⇒ giữ nguyên phần đã có, chỉ dọn con trỏ và báo cho người dùng
        // Luồng đứt giữa chừng ⇒ chưa nhận được khung 'done' ⇒ không có kết quả kiểm chứng.
        // Truyền null tường minh: câu trả lời dở dang thì không có gì để kiểm chứng cả.
        finalizeStreamingBubble(group, bodyEl, cursorEl, acc, sources, null, null);
        showToast('Kết nối bị ngắt giữa chừng — câu trả lời có thể chưa đầy đủ', 'warning', 5000);
        return true;
    }
}

/**
 * 🆕 (2026-09-11, đợt 9) Bong bóng "đang suy nghĩ": quả cầu sáng + ba chấm + dòng trạng thái.
 *
 * Trạng thái tự đổi theo thời gian (tìm → xếp hạng → viết) cho tới khi máy chủ gửi khung
 * 'sources' — lúc đó mới có con số THẬT để nói ("đã tìm thấy 4 đoạn"). Các câu tự đổi chỉ là
 * ước lượng thứ tự các bước của RagRetrievalService, không bịa ra kết quả nào.
 * Trả về { buoc(text), xoa() }; gọi xoa() nhiều lần vẫn an toàn.
 */
function hienSuyNghi() {
    const container = document.getElementById('chat-messages');
    if (!container) return { buoc() {}, xoa() {} };
    const el = document.createElement('div');
    el.className = 'message-group assistant td-thinking';
    el.setAttribute('role', 'status');
    el.innerHTML = `
        <div class="bubble assistant">
            <span class="td-think-orb" aria-hidden="true"></span>
            <span class="td-think-dots" aria-hidden="true"><i></i><i></i><i></i></span>
            <span class="td-think-text">Đang đọc câu hỏi…</span>
        </div>`;
    container.appendChild(el);
    scrollChatToBottom();

    const text = el.querySelector('.td-think-text');
    const CAC_BUOC = ['Đang tìm trong tài liệu…', 'Đang so khớp các đoạn liên quan…', 'Đang sắp xếp nguồn đáng tin nhất…'];
    let i = 0, coThat = false;
    const hen = setInterval(() => { if (!coThat && i < CAC_BUOC.length) text.textContent = CAC_BUOC[i++]; }, 1400);
    let conSong = true;
    return {
        buoc(t) { if (!conSong) return; coThat = true; text.textContent = t; },
        xoa() { if (!conSong) return; conSong = false; clearInterval(hen); el.remove(); }
    };
}

/** Tạo bong bóng rỗng có con trỏ nhấp nháy để đổ chữ dần vào. */
function createStreamingBubble() {
    const container = document.getElementById('chat-messages');
    const group = document.createElement('div');
    group.className = 'message-group assistant';
    group.innerHTML = `
        <div class="bubble assistant">
            <button class="copy-btn" type="button" title="Sao chép">⧉</button>
            <span class="stream-body"></span>
        </div>
        <span class="bubble-time">${new Date().toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })}</span>`;
    container.appendChild(group);

    const bodyEl = group.querySelector('.stream-body');
    const cursorEl = document.createElement('span');
    cursorEl.className = 'stream-cursor';
    bodyEl.appendChild(cursorEl);

    scrollChatToBottom();
    return { group, bodyEl, cursorEl };
}

/** Bỏ con trỏ nhấp nháy và gắn danh sách nguồn khi đã nhận xong. */
/**
 * 🆕 (2026-09-03, đợt 5) Dựng khối kiểm chứng bám nguồn cho một bong bóng vừa stream xong.
 *
 * Cấu trúc phải TRÙNG với phần Razor dựng ở Views/Chat/Index.cshtml — nếu không, khối này sẽ
 * đổi hình dạng ngay khi người dùng tải lại trang, đúng kiểu "nhảy" mà finalizeStreamingBubble
 * vốn được viết ra để tránh.
 *
 * `null` nghĩa là KHÔNG KIỂM ĐƯỢC (đệm ngữ nghĩa, dịch vụ xếp hạng hỏng, hoặc quá 3 giây) —
 * khi đó không hiện gì cả. Hiện "0% bám nguồn" cho một câu chưa hề được kiểm là buộc tội sai.
 */
function renderGroundingBlock(g) {
    if (!g || !g.claims || g.claims.length === 0) return null;

    const muc = g.percent >= 80 ? 'ground-high' : (g.percent >= 50 ? 'ground-mid' : 'ground-low');

    const details = document.createElement('details');
    details.className = 'grounding ' + muc;

    const summary = document.createElement('summary');
    // textContent chứ không innerHTML: g.summary do máy chủ dựng nhưng đi qua JSON, và mọi
    // chuỗi từ mạng đều phải coi là không tin được — đây là quy ước chung của cả tệp này.
    const span = document.createElement('span');
    span.textContent = g.summary || '';
    summary.appendChild(span);
    details.appendChild(summary);

    const ul = document.createElement('ul');
    ul.className = 'grounding-list';
    g.claims.forEach(c => {
        const li = document.createElement('li');
        li.className = c.css || 'ground-inferred';

        const tag = document.createElement('span');
        tag.className = 'grounding-tag';
        tag.textContent = c.label || '';

        const txt = document.createElement('span');
        txt.className = 'grounding-text';
        txt.textContent = c.text || '';

        li.appendChild(tag);
        li.appendChild(txt);
        ul.appendChild(li);
    });
    details.appendChild(ul);
    return details;
}

function finalizeStreamingBubble(group, bodyEl, cursorEl, fullText, sources, groundedness, explain) {
    if (cursorEl) cursorEl.remove();
    // 🔧 (2026-09-02, đợt 3) Cùng bộ render Markdown với lúc đang stream, nên khoảnh khắc
    // nhận xong không làm nội dung "nhảy" sang một cách trình bày khác.
    if (bodyEl) bodyEl.innerHTML = renderMarkdown(fullText, sources);

    if (group && sources && sources.length > 0) {
        const bubble = group.querySelector('.bubble');
        // 🆕 (2026-09-02, đợt 4) Ghi danh sách nguồn lên chính bong bóng. Cần cho việc tải
        // lại trang: lúc đó Razor đổ ra chữ thường và hydrateMarkdownBubbles phải biết [1]
        // trỏ vào đoạn nào — thông tin ấy chỉ còn ở đây.
        if (bubble) bubble.dataset.sources = sources.join('|');
        if (bubble && !bubble.querySelector('.bubble-sources')) {
            // 🔧 (2026-09-01, đợt 2) Dùng chung renderSourceChips() với appendBubble().
            const wrapper = document.createElement('div');
            wrapper.innerHTML = renderSourceChips(sources);
            const el = wrapper.firstElementChild;
            if (el) bubble.appendChild(el);
        }
    }

    // 🆕 (2026-09-03, đợt 5) Bảng kiểm chứng bám nguồn, gắn NGAY trong phiên chat thay vì
    // phải tải lại trang mới thấy.
    if (group && groundedness) {
        const bubble = group.querySelector('.bubble');
        if (bubble && !bubble.querySelector('.grounding')) {
            const block = renderGroundingBlock(groundedness);
            if (block) bubble.appendChild(block);
        }
    }

    // 🆕 (2026-09-15, đợt 14) Bảng "vì sao AI trả lời vậy", đặt SAU khối bám nguồn: bám nguồn
    // trả lời "câu này có đúng theo tài liệu không", còn bảng này trả lời "tài liệu đó ở đâu ra".
    if (group && explain) {
        const bubble = group.querySelector('.bubble');
        if (bubble && !bubble.querySelector('.rag-explain')) {
            const block = renderExplainBlock(explain);
            if (block) bubble.appendChild(block);
        }
    }

    scrollChatToBottom();
}

/* ══════════════════════════════════════════════════════════════════════════════
   🆕 (2026-09-15, đợt 14) BẢNG "VÌ SAO AI TRẢ LỜI NHƯ VẬY"

   Toàn bộ đường tìm kiếm lai tính ra một loạt con số rồi vứt: câu hỏi đã viết lại,
   từ khoá tách được, điểm cosine, điểm BM25, điểm trộn RRF, điểm xếp hạng lại.
   Người học nhìn vào chỉ thấy một đoạn văn và không có cách nào biết nó dựa vào đâu.

   Bảng này bày hết ra, kể cả những đoạn ĐÃ BỊ LOẠI ở bước xếp hạng lại — phần bị
   loại mới là phần cho thấy hệ thống có chọn lọc, chứ không phải nhồi tất cả vào prompt.

   Mọi chuỗi đều qua textContent: dữ liệu đi qua mạng thì luôn coi là không tin được.
   ══════════════════════════════════════════════════════════════════════════════ */
function renderExplainBlock(x) {
    if (!x) return null;

    const details = document.createElement('details');
    details.className = 'rag-explain';

    const summary = document.createElement('summary');
    // 🔧 (2026-11-04, đợt 36) kính lúp SVG thay emoji 🔍; chữ vẫn qua textContent.
    summary.appendChild(zIcon('search'));
    summary.appendChild(document.createTextNode(x.fromCache
        ? ' Vì sao AI trả lời vậy — trả lời lấy từ bộ nhớ đệm'
        : ` Vì sao AI trả lời vậy — ${x.finalCount || 0}/${x.fusedCount || 0} đoạn được chọn`));
    details.appendChild(summary);

    const themDong = (nhan, giaTri) => {
        if (giaTri === null || giaTri === undefined || giaTri === '') return;
        const row = document.createElement('div');
        row.className = 'rx-row';
        const k = document.createElement('span');
        k.className = 'rx-key';
        k.textContent = nhan;
        const v = document.createElement('span');
        v.className = 'rx-val';
        v.textContent = String(giaTri);
        row.appendChild(k); row.appendChild(v);
        details.appendChild(row);
    };

    themDong('Câu hỏi gốc', x.question);
    // Chỉ hiện dòng "câu đi tìm" khi nó KHÁC câu gốc — bằng nhau thì dòng này chỉ là nhiễu.
    if (x.rewritten) themDong('Viết lại thành', x.searchQuery);
    if (x.keywords && x.keywords.length) themDong('Từ khoá tách được', x.keywords.join(' · '));

    if (x.fromCache) {
        themDong('Ghi chú', 'Câu hỏi này đã được hỏi trước đó nên hệ thống dùng lại câu trả lời cũ — không chạy bước tìm kiếm nào.');
        return details;
    }

    themDong('Ứng viên', `${x.vectorCount || 0} đoạn theo ngữ nghĩa · ${x.keywordCount || 0} đoạn theo từ khoá · ${x.fusedCount || 0} sau khi trộn`);
    themDong('Xếp hạng lại', x.reranked ? 'Có (cross-encoder Cohere)' : 'Không chạy — lùi về lọc theo ngưỡng điểm');

    if (!x.chunks || !x.chunks.length) return details;

    const wrap = document.createElement('div');
    wrap.className = 'rx-table-wrap';
    wrap.tabIndex = 0;   // 🔧 (đợt 63) khung cuộn chỉ có chữ: phải tự nhận tiêu điểm thì bàn phím mới cuộn được
    wrap.setAttribute('role', 'region');
    wrap.setAttribute('aria-label', 'Các đoạn đã xét');
    const table = document.createElement('table');
    table.className = 'rx-table';

    const thead = document.createElement('thead');
    const htr = document.createElement('tr');
    ['Đoạn', 'Ngữ nghĩa', 'Từ khoá', 'Trộn RRF', 'Xếp lại', 'Nội dung'].forEach(t => {
        const th = document.createElement('th');
        th.textContent = t;
        htr.appendChild(th);
    });
    thead.appendChild(htr);
    table.appendChild(thead);

    const tbody = document.createElement('tbody');
    const soChon = x.finalCount || 0;
    x.chunks.forEach((c, i) => {
        const tr = document.createElement('tr');
        // Hàng được chọn tô đậm; hàng còn lại là ứng viên bị loại, để mờ đi.
        tr.className = i < soChon ? 'rx-keep' : 'rx-drop';

        const o = (v, hang) => {
            const td = document.createElement('td');
            // "—" thay cho số 0 khi nhánh đó KHÔNG chấm đoạn này: 0 là một điểm hợp lệ, viết 0
            // vào ô của một nhánh chưa chạy là nói sai sự thật về thuật toán.
            td.textContent = (v === null || v === undefined) ? '—'
                : (hang ? `#${hang} · ${v}` : String(v));
            return td;
        };

        const tdD = document.createElement('td');
        tdD.textContent = c.label || '';
        tr.appendChild(tdD);
        tr.appendChild(o(c.vscore, c.vrank));
        tr.appendChild(o(c.kscore, c.krank));
        tr.appendChild(o(c.fused));
        tr.appendChild(o(c.rerank));
        const tdP = document.createElement('td');
        tdP.className = 'rx-prev';
        tdP.textContent = c.preview || '';
        tr.appendChild(tdP);

        tbody.appendChild(tr);
    });
    table.appendChild(tbody);
    wrap.appendChild(table);
    details.appendChild(wrap);

    const ghi = document.createElement('p');
    ghi.className = 'rx-note';
    ghi.textContent = 'Dòng đậm là những đoạn thật sự được đưa vào prompt; dòng mờ là ứng viên đã bị loại ở bước xếp hạng lại.';
    details.appendChild(ghi);

    return details;
}

/* ══════════════════════════════════════════════════════════════════════════════
   🆕 (2026-09-01, đợt 2) CHIP NGUỒN BẤM ĐƯỢC
   ──────────────────────────────────────────────────────────────────────────────
   Trước đây dưới mỗi câu trả lời của AI có mấy chip "Đoạn #3, Đoạn #7" nhưng bấm
   vào không ra gì — người học không có cách nào kiểm chứng câu trả lời, trong khi
   CHỐNG BỊA ĐẶT chính là lý do tồn tại của RAG.

   Máy chủ nay lưu nguồn theo dạng "{documentId}:{chunkIndex}" (xem ChatSourceRef.cs)
   nên tra ngược được nội dung. Chuỗi dạng CŨ ("3") vẫn hiện chip, chỉ là không bấm
   được — lịch sử chat cũ không bị vỡ và không cần migration.
   ══════════════════════════════════════════════════════════════════════════════ */

/** Tách "{documentId}:{chunkIndex}" (hoặc "3" của bản cũ) — đối xứng với ChatSourceRef.Parse. */
function parseSourceRef(raw) {
    const text = String(raw == null ? '' : raw).trim();
    const sep = text.lastIndexOf(':');
    if (sep <= 0) return { documentId: null, chunkIndex: text };
    return { documentId: text.slice(0, sep), chunkIndex: text.slice(sep + 1) };
}

/**
 * 🆕 (2026-10-07, đợt 23) Nhãn của một chip nguồn — đối xứng với ChatPanelViewModel.SourceLabel.
 *
 * Khi phạm vi hỏi gồm NHIỀU tài liệu (mọi tài liệu của tôi / cả khoá học), "Đoạn #12" không nói
 * được là đoạn 12 của tài liệu nào — ba chip cùng số từ ba tài liệu trông y hệt nhau. Lúc đó
 * khung chat mang data-show-doc-names="1" và data-doc-titles (JSON mã → tên đã rút gọn), và chip
 * ghi "Tên tài liệu · #12". Hỏi trên một tài liệu thì giữ nhãn cũ cho gọn.
 */
let _tenTaiLieuChoChip = null;
function nhanNguon(ref) {
    const macDinh = 'Đoạn #' + ref.chunkIndex;
    if (!ref.documentId) return macDinh;

    if (_tenTaiLieuChoChip === null) {
        _tenTaiLieuChoChip = {};
        const khung = document.getElementById('chat-messages');
        if (khung && khung.dataset.showDocNames === '1' && khung.dataset.docTitles) {
            try { _tenTaiLieuChoChip = JSON.parse(khung.dataset.docTitles) || {}; }
            catch (e) { _tenTaiLieuChoChip = {}; }   // JSON hỏng ⇒ lùi về nhãn cũ, không làm chết khung chat
        }
    }

    // Mã tài liệu trong nguồn và trong bảng tên có thể khác kiểu chữ hoa/thường.
    const ten = _tenTaiLieuChoChip[String(ref.documentId).toLowerCase()];
    return ten ? ten + ' · #' + ref.chunkIndex : macDinh;
}

/**
 * 🆕 (2026-10-07, đợt 23) Đổi PHẠM VI hỏi đáp từ ô chọn ở đầu khung chat (data-act-change).
 * Giá trị do máy chủ dựng: "all", "doc:{id}", "course:{id}". Chỉ chấp nhận đúng ba dạng đó và
 * mã phải là GUID — giá trị lạ thì bỏ qua, không ghép thẳng vào URL.
 */
function chatDoiPhamVi(el) {
    const giaTri = String(el && el.value || '');
    if (giaTri === 'all') { window.location.assign('/chat'); return; }

    const khop = /^(doc|course):([0-9a-fA-F-]{36})$/.exec(giaTri);
    if (!khop) return;
    window.location.assign('/chat?' + (khop[1] === 'doc' ? 'documentId=' : 'courseId=') + khop[2]);
}

/** Dựng HTML khối nguồn. Trả chuỗi rỗng nếu không có nguồn nào. */
function renderSourceChips(sources) {
    if (!sources || sources.length === 0) return '';

    const chips = sources.slice(0, 3).map(raw => {
        const ref = parseSourceRef(raw);
        const label = escapeHtml(nhanNguon(ref));
        if (!ref.documentId) {
            return `<span class="source-chip" title="Tin nhắn cũ — không lưu kèm mã tài liệu nên không mở được">${label}</span>`;
        }
        return `<button type="button" class="source-chip source-chip-btn"`
             + ` data-doc="${escapeHtml(ref.documentId)}" data-chunk="${escapeHtml(ref.chunkIndex)}"`
             + ` title="Bấm để xem nguyên văn đoạn này trong tài liệu">${label}</button>`;
    }).join('');

    return `<div class="bubble-sources"><span>Nguồn:</span>${chips}</div>`;
}

/* 🆕 (2026-10-21, đợt 26) ── BẰNG CHỨNG CHO TRÍCH DẪN ─────────────────────────────────────────
   Ba hàm dùng chung cho trang Hỏi tài liệu (ô trích dẫn trong bong bóng) và màn Đọc + hỏi
   (study.js tô sáng ngay trong trình đọc). Máy chủ chọn câu (EvidenceFinder), trình duyệt chỉ
   việc tìm đúng chuỗi đó trong đoạn văn và bọc thẻ <mark>. */

/** Khoá sessionStorage mang chữ câu trả lời từ trang chat sang trình đọc khi bấm "Mở trong trình đọc". */
const BANG_CHUNG_KEY = 'zenith-evidence';

/**
 * Chữ của câu trả lời trong một bong bóng, BỎ các phần không phải câu trả lời (khối nguồn, ô
 * trích dẫn đang mở, nút sao chép, bảng kiểm chứng…). Không bỏ thì chính chữ "Nguồn: Đoạn #3"
 * cũng được đem đi so khớp.
 */
function chuCuaBongBong(bubble) {
    if (!bubble) return '';
    const banSao = bubble.cloneNode(true);
    banSao.querySelectorAll('.bubble-sources, .source-panel, button, .grounding, .rag-explain, .follow-ups-label, .follow-up-chip, .stream-cursor')
        .forEach(x => x.remove());
    return (banSao.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 8000);
}

/** Gọi /chat/evidence. Ném lỗi kèm lời nhắn dễ hiểu nếu máy chủ từ chối. */
async function layBangChung(maTaiLieu, chiSo, traLoi) {
    const res = await zenithFetch('/chat/evidence', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ documentId: maTaiLieu, chunkIndex: parseInt(chiSo, 10), answer: traLoi || '' })
    });
    if (!res.ok) throw new Error('Không tải được đoạn tài liệu');
    const data = await res.json();
    if (!data.success) throw new Error(data.message || 'Không tải được đoạn tài liệu');
    return data;
}

/**
 * Đặt chữ <paramref name="text"/> vào phần tử <paramref name="el"/>, bọc các câu trong cacCau bằng
 * <mark class="td-evidence">. Chỉ dùng textContent và createElement — nội dung tài liệu là văn bản
 * người dùng tải lên, đưa qua innerHTML là mở cửa cho XSS.
 */
function dungDoanVanCoToSang(el, text, cacCau) {
    el.textContent = '';
    const chu = String(text || '');
    // Gom các khoảng cần tô, bỏ khoảng chồng lên khoảng trước (hai câu trùng nhau một phần).
    const khoang = [];
    (cacCau || []).forEach(cau => {
        const viTri = cau ? chu.indexOf(cau) : -1;
        if (viTri >= 0) khoang.push([viTri, viTri + cau.length]);
    });
    khoang.sort((a, b) => a[0] - b[0]);
    let con = 0;
    khoang.forEach(([dau, cuoi]) => {
        if (dau < con) return;
        if (dau > con) el.appendChild(document.createTextNode(chu.slice(con, dau)));
        const m = document.createElement('mark');
        m.className = 'td-evidence';
        m.textContent = chu.slice(dau, cuoi);
        el.appendChild(m);
        con = cuoi;
    });
    if (con < chu.length) el.appendChild(document.createTextNode(chu.slice(con)));
}

/**
 * Gắn MỘT listener duy nhất ở cấp container (uỷ quyền sự kiện) thay vì gắn cho từng chip.
 * Bắt buộc phải làm vậy: chip được sinh ra liên tục trong lúc chat (appendBubble,
 * finalizeStreamingBubble), nên listener gắn lúc tải trang sẽ không bao giờ thấy chip mới.
 */
function initSourceChips() {
    const container = document.getElementById('chat-messages');
    if (!container || container.dataset.sourceChipsReady === '1') return;
    container.dataset.sourceChipsReady = '1';

    container.addEventListener('click', async e => {
        const chip = e.target.closest('.source-chip-btn');
        if (!chip) return;

        // 🆕 (2026-10-07, đợt 23) Màn chia đôi "đọc + hỏi" đăng ký hàm này để bấm nguồn là CUỘN
        // TỚI đoạn đó trong trình đọc ngay bên cạnh, thay vì mở một ô trích dẫn trong bong bóng.
        // Hàm trả true nghĩa là "tôi lo rồi"; trả false (nguồn thuộc tài liệu khác với tài liệu
        // đang mở) thì rơi xuống cách hiển thị thường bên dưới.
        if (typeof window.zenithSourceChipHook === 'function'
            && window.zenithSourceChipHook(chip.dataset.doc, parseInt(chip.dataset.chunk, 10), chip) === true) return;

        const bubble = chip.closest('.bubble');
        if (!bubble) return;

        // Bấm lần nữa vào đúng chip đang mở ⇒ đóng lại.
        const existing = bubble.querySelector('.source-panel');
        if (existing && existing.dataset.chunk === chip.dataset.chunk
                     && existing.dataset.doc === chip.dataset.doc) {
            existing.remove();
            chip.classList.remove('is-open');
            return;
        }
        if (existing) existing.remove();
        bubble.querySelectorAll('.source-chip-btn.is-open').forEach(c => c.classList.remove('is-open'));

        const panel = document.createElement('div');
        panel.className = 'source-panel';
        panel.dataset.doc = chip.dataset.doc;
        panel.dataset.chunk = chip.dataset.chunk;
        panel.innerHTML = '<div class="source-panel-body">Đang tải đoạn tài liệu…</div>';
        bubble.appendChild(panel);
        chip.classList.add('is-open');

        // 🔧 (2026-10-21, đợt 26) Gọi /chat/evidence thay cho /chat/source: ngoài nguyên văn đoạn,
        // máy chủ còn chỉ ra 1–3 câu mà câu trả lời dựa vào (EvidenceFinder) để TÔ SÁNG. Trước đây
        // người học nhận nguyên một khối vài trăm chữ và phải tự dò xem câu nào khớp.
        try {
            const traLoi = chuCuaBongBong(bubble);
            const data = await layBangChung(chip.dataset.doc, chip.dataset.chunk, traLoi);

            const viTri = data.totalChunks > 0
                ? `Đoạn ${data.chunkIndex + 1} / ${data.totalChunks}`
                : `Đoạn #${data.chunkIndex}`;

            // Dựng bằng DOM + textContent (không innerHTML) vì nội dung là văn bản người dùng tải lên.
            panel.textContent = '';
            const dau = document.createElement('div');
            dau.className = 'source-panel-head';
            dau.appendChild(zIcon('doc'));   // 🔧 đợt 36: SVG thay 📄
            dau.appendChild(document.createTextNode(' ' + (data.title || '') + ' · ' + viTri));
            panel.appendChild(dau);

            const than = document.createElement('div');
            than.className = 'source-panel-body';
            than.tabIndex = 0;   // 🔧 (đợt 63) đoạn dài thì khung này cuộn; không có tiêu điểm thì bàn phím không cuộn được
            than.setAttribute('role', 'region');
            than.setAttribute('aria-label', 'Đoạn tài liệu nguồn');
            (data.paragraphs || []).forEach((doanVan, i) => {
                const p = document.createElement('p');
                dungDoanVanCoToSang(p, doanVan, (data.evidence || []).filter(e => e.paragraph === i).map(e => e.text));
                than.appendChild(p);
            });
            panel.appendChild(than);

            const chan = document.createElement('div');
            chan.className = 'source-panel-foot';
            const soCau = (data.evidence || []).length;
            chan.textContent = soCau > 0
                ? 'Phần tô sáng là ' + soCau + ' câu trong tài liệu mà câu trả lời dựa vào. '
                : 'Không tìm thấy câu nào khớp rõ với câu trả lời — hãy tự đối chiếu nguyên văn bên trên. ';
            const moDoc = document.createElement('a');
            moDoc.href = '/document/study/' + encodeURIComponent(chip.dataset.doc) + '?chunk=' + encodeURIComponent(chip.dataset.chunk);
            moDoc.textContent = 'Mở trong trình đọc →';
            // Mang chữ câu trả lời sang trang đọc để tô sáng lại đúng các câu ấy ở đó.
            moDoc.addEventListener('click', () => luuPhien(BANG_CHUNG_KEY, JSON.stringify({ doc: String(chip.dataset.doc).toLowerCase(), chunk: String(chip.dataset.chunk), answer: traLoi })));
            chan.appendChild(moDoc);
            panel.appendChild(chan);
        } catch (err) {
            panel.textContent = '';
            const loi = document.createElement('div');
            loi.className = 'source-panel-body source-panel-error';
            loi.textContent = (err && err.message) || 'Lỗi kết nối khi tải đoạn tài liệu';
            panel.appendChild(loi);
        }
    });
}

/* ══════════════════════════════════════════════════════════════════════════════
   🆕 (2026-09-02, đợt 3) RENDER MARKDOWN CHO CÂU TRẢ LỜI CỦA AI
   ──────────────────────────────────────────────────────────────────────────────
   ━━ VÌ SAO PHẢI CÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Mô hình ngôn ngữ LUÔN trả lời bằng Markdown — đó là định dạng nó được huấn
   luyện để viết. Trước đợt này, cả ba lối hiển thị tin nhắn đều làm đúng một
   việc: escapeHtml(text).replace(/\n/g,'<br>'). Nghĩa là người học nhìn thấy
   nguyên xi dấu sao, dấu thăng và dấu gạch đầu dòng:

       **TCP** là giao thức...          →  **TCP** là giao thức...
       1. Thiết lập kết nối             →  1. Thiết lập kết nối
       ```csharp ... ```                →  ```csharp ... ```

   Một bảng so sánh TCP/UDP — thứ mô hình rất hay dùng và cũng là thứ hữu ích
   nhất để học — hiện ra thành một đống ký tự gạch dọc không đọc nổi. Đây là
   khoảng cách chất lượng cảm nhận lớn nhất của toàn ứng dụng, và nó không nằm
   ở chỗ AI trả lời kém.

   ━━ VÌ SAO TỰ VIẾT CHỨ KHÔNG NẠP THƯ VIỆN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Nạp marked.js + DOMPurify từ CDN là thêm ~45KB và thêm hai nhà cung cấp bên
   thứ ba vào đường đi của MỌI câu trả lời; (🔧 đợt 42: Chart.js và SignalR nay
   cũng đã tự lưu, CSP chỉ còn 'self' — đừng mở lại.) Phạm vi cần dùng cũng hẹp: đúng những gì
   một câu trả lời học thuật cần. Tự viết thì kiểm soát được hoàn toàn thứ tự
   thoát ký tự — vốn là chỗ duy nhất có thể sinh lỗ hổng XSS.

   ━━ AN TOÀN: THOÁT KÝ TỰ TRƯỚC, ĐỊNH DẠNG SAU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Nguyên tắc bất di bất dịch của cả khối này: văn bản gốc được escapeHtml()
   TRƯỚC, mọi thẻ HTML chỉ được sinh ra SAU đó từ chính mã ở đây. Nhờ vậy không
   có đường nào để nội dung mô hình trả về (hoặc nội dung tài liệu người dùng
   tải lên, vốn đi thẳng vào ngữ cảnh của mô hình) chèn được thẻ script.
   Đường dẫn trong [chữ](link) còn bị lọc lược đồ riêng — xem safeUrl().
   ══════════════════════════════════════════════════════════════════════════════ */

/** Ký tự giữ chỗ cho khối mã. Ký tự NUL không bao giờ có trong văn bản thật và
    không bị escapeHtml() đụng tới, nên dùng làm mốc là an toàn tuyệt đối. */
const MD_CODE_MARK = '\u0000';

/**
 * Chỉ cho phép đường dẫn thực sự vô hại. Bỏ sót chỗ này là mở đúng lỗ hổng
 * `[bấm vào đây](javascript:...)` — trông như một liên kết bình thường.
 */
function safeUrl(raw) {
    const url = String(raw || '').trim();
    if (/^https?:\/\//i.test(url)) return url;
    if (/^mailto:/i.test(url)) return url;
    if (url.startsWith('/') && !url.startsWith('//')) return url;   // nội bộ; '//' là giao thức tương đối
    return null;
}

/**
 * 🆕 (2026-09-02, đợt 4) Chạy một phép biến đổi trên văn bản NHƯNG BỎ QUA phần nằm trong
 * <code>. Cần thiết vì bước đánh dấu trích dẫn ở dưới tìm chuỗi dạng [1] — mà [1] trong một
 * đoạn mã (ví dụ `arr[1]`) là chỉ số mảng, không phải trích dẫn tài liệu. Biến nó thành nút
 * bấm là vừa sai nghĩa vừa làm hỏng đoạn mã người học đang đọc.
 */
function replaceOutsideCode(html, transform) {
    const parts = html.split(/(<code class="md-code">[\s\S]*?<\/code>)/g);
    return parts
        .map(part => part.startsWith('<code class="md-code">') ? part : transform(part))
        .join('');
}

/**
 * 🆕 (2026-09-02, đợt 4) Biến [1], [2] trong câu trả lời thành nút bấm mở đúng đoạn nguồn.
 *
 * Mô hình được yêu cầu đánh số nguồn ngay sau mỗi ý (xem RagPromptBuilder.SystemPrompt).
 * Con số đó là VỊ TRÍ trong danh sách đoạn đã đưa vào ngữ cảnh, nên tra ngược sang
 * "{documentId}:{chunkIndex}" là việc đối chiếu chỉ số đơn thuần.
 *
 * Số nằm ngoài phạm vi (mô hình bịa ra [7] trong khi chỉ có 5 đoạn) được GIỮ NGUYÊN dưới
 * dạng chữ — thà để lộ ra rằng mô hình ghi sai còn hơn âm thầm trỏ vào một đoạn tuỳ tiện,
 * vì cả tính năng này tồn tại để người học KIỂM CHỨNG được câu trả lời.
 */
function linkifyCitations(escaped, sources) {
    if (!sources || sources.length === 0) return escaped;

    // 🔧 (2026-12-02, đợt 47) Nhận cả dạng mô hình hay chép theo nhãn ngữ cảnh: "[Đoạn 1]", "[Đoạn 1, 2]", "[1, 2]".
    // Chạy thử trên web thật: câu trả lời ghi "[Đoạn 1]" — bản cũ chỉ bắt "[1]" nên trích dẫn nằm trơ ra thành chữ, không
    // bấm được, và con số "1" còn dễ bị đọc nhầm thành đoạn số 1 của trình đọc bên trái (thật ra là nguồn thứ nhất = đoạn #3).
    // Biến thành nút thì bấm vào là cuộn tới đúng đoạn, ô tooltip ghi rõ "đoạn #3".
    const mau = /\[(?:[Đđ]oạn\s*)?(\d{1,2}(?:\s*[,;]\s*(?:[Đđ]oạn\s*)?\d{1,2})*)\]/g;
    return replaceOutsideCode(escaped, part => part.replace(mau, (whole, danhSach) => {
        const nut = danhSach.match(/\d{1,2}/g).map(so => {
            const idx = parseInt(so, 10) - 1;
            if (idx < 0 || idx >= sources.length) return null;

            const ref = parseSourceRef(sources[idx]);
            if (!ref.documentId) return null;   // tin nhắn cũ không lưu mã tài liệu ⇒ không mở được

            return `<button type="button" class="cite source-chip-btn"`
                 + ` data-doc="${escapeHtml(ref.documentId)}" data-chunk="${escapeHtml(ref.chunkIndex)}"`
                 + ` title="Nguồn: đoạn #${escapeHtml(ref.chunkIndex)} — bấm để xem nguyên văn">${so}</button>`;
        });
        // Có số nằm ngoài phạm vi ⇒ GIỮ NGUYÊN cả cụm dưới dạng chữ (xem chú thích đầu hàm): không trỏ tuỳ tiện.
        return nut.every(Boolean) ? nut.join('') : whole;
    }));
}

/** Định dạng trong DÒNG. Văn bản truyền vào PHẢI đã được thoát ký tự HTML. */
function renderMdInline(escaped, sources) {
    let s = escaped;

    // Mã trong dòng đứng TRƯỚC mọi thứ khác: nội dung bên trong dấu huyền không
    // được hiểu là đậm/nghiêng nữa (`**` trong mã phải hiện ra đúng là `**`).
    s = s.replace(/`([^`\n]+)`/g, (_, code) => '<code class="md-code">' + code + '</code>');

    // Liên kết. Dấu &quot; đã là dạng đã thoát nên nhồi vào href an toàn.
    s = s.replace(/\[([^\]\n]*)\]\(([^)\s]+)\)/g, (whole, text, url) => {
        const safe = safeUrl(url.replace(/&amp;/g, '&'));
        if (!safe) return whole;   // lược đồ lạ ⇒ để nguyên chữ, không tạo thẻ <a>
        return '<a href="' + safe.replace(/"/g, '&quot;') + '" class="md-link" target="_blank" rel="noopener noreferrer">' + text + '</a>';
    });

    s = s.replace(/\*\*\*([^*\n]+)\*\*\*/g, '<strong><em>$1</em></strong>');
    s = s.replace(/\*\*([^*\n]+)\*\*/g, '<strong>$1</strong>');
    s = s.replace(/~~([^~\n]+)~~/g, '<del>$1</del>');

    // Nghiêng bằng một dấu sao — đòi hỏi hai bên KHÔNG phải dấu sao, nếu không
    // phần còn sót của cú pháp đậm chưa đóng sẽ bị hiểu nhầm thành nghiêng.
    s = s.replace(/(^|[^*])\*([^*\n]+)\*(?!\*)/g, '$1<em>$2</em>');

    // Gạch dưới chỉ tính khi đứng ở ranh giới từ — tên biến kiểu TCP_NO_DELAY
    // hay snake_case rất hay xuất hiện trong tài liệu kỹ thuật và KHÔNG phải là
    // chữ nghiêng.
    s = s.replace(/(^|\s)_([^_\n]+)_(?=\s|$|[.,;:!?)])/g, '$1<em>$2</em>');

    // Đánh dấu trích dẫn CUỐI CÙNG: trước đó dấu ngoặc vuông vẫn còn nguyên vẹn để cú pháp
    // liên kết [chữ](đường-dẫn) được xử lý đúng, và tới đây thì mọi [1] còn sót lại chắc
    // chắn là số hiệu nguồn chứ không phải phần của một liên kết.
    s = linkifyCitations(s, sources);

    return s;
}

/** Một hàng bảng "| a | b |" → mảng ô. */
function splitMdRow(line) {
    return line.replace(/^\s*\|/, '').replace(/\|\s*$/, '').split('|').map(c => c.trim());
}

/** Dòng phân cách tiêu đề bảng: |---|:--:|---| */
function isMdTableDivider(line) {
    return /^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$/.test(line) && line.includes('-');
}

/** Dòng này có phải chỗ giữ chỗ của một khối mã không. */
function isMdCodeMark(line) {
    return new RegExp('^' + MD_CODE_MARK + '\\d+' + MD_CODE_MARK + '$').test(line.trim());
}

/**
 * Chuyển Markdown thành HTML an toàn.
 *
 * Gọi được cả trên văn bản CHƯA HOÀN CHỈNH (mỗi mẩu nhận về khi đang stream):
 * cú pháp chưa đóng chỉ đơn giản hiện ra dưới dạng chữ thường, và riêng khối mã
 * chưa đóng ``` vẫn được mở ra thành khung mã — nếu không thì đúng lúc AI đang
 * viết mã, màn hình sẽ nhấp nháy giữa "chữ thường" và "khung mã" ở mỗi mẩu.
 */
function renderMarkdown(text, sources) {
    const raw = String(text == null ? '' : text).replace(/\r\n/g, '\n');

    // ── Bước 1: rút khối mã ra khỏi dòng chảy trước khi làm bất cứ gì khác ────
    const codeBlocks = [];
    let work = raw.replace(/```([^\n`]*)\n?([\s\S]*?)```/g, (_, lang, code) => {
        codeBlocks.push({ lang: lang.trim(), code: code, open: false });
        return MD_CODE_MARK + (codeBlocks.length - 1) + MD_CODE_MARK;
    });

    // Khối mã CHƯA ĐÓNG (đang stream dở) — phần còn lại tính là mã.
    work = work.replace(/```([^\n`]*)\n?([\s\S]*)$/, (_, lang, code) => {
        codeBlocks.push({ lang: lang.trim(), code: code, open: true });
        return MD_CODE_MARK + (codeBlocks.length - 1) + MD_CODE_MARK;
    });

    // ── Bước 2: THOÁT KÝ TỰ. Từ đây trở đi mọi thẻ đều do mã bên dưới sinh ra ──
    const lines = escapeHtml(work).split('\n');

    const html = [];
    let i = 0;

    while (i < lines.length) {
        const line = lines[i];
        const trimmed = line.trim();

        if (trimmed === '') { i++; continue; }

        // Giữ chỗ khối mã — nhả nguyên vẹn, không đụng tới.
        if (isMdCodeMark(trimmed)) { html.push(trimmed); i++; continue; }

        // Đường kẻ ngang
        if (/^(-{3,}|\*{3,}|_{3,})$/.test(trimmed)) { html.push('<hr class="md-hr">'); i++; continue; }

        // Tiêu đề. Chỉ nhận tới h4 rồi ánh xạ xuống cỡ chữ nhỏ: đây là nội dung
        // nằm TRONG một bong bóng chat, h1 to bằng tiêu đề trang thì lạc lõng.
        const heading = /^(#{1,6})\s+(.*)$/.exec(trimmed);
        if (heading) {
            const level = Math.min(heading[1].length, 4);
            html.push('<div class="md-h md-h' + level + '">' + renderMdInline(heading[2], sources) + '</div>');
            i++; continue;
        }

        // Bảng — cần ít nhất hàng tiêu đề + dòng phân cách mới coi là bảng.
        if (trimmed.includes('|') && i + 1 < lines.length && isMdTableDivider(lines[i + 1])) {
            const header = splitMdRow(trimmed);
            i += 2;
            const body = [];
            while (i < lines.length && lines[i].includes('|') && lines[i].trim() !== '') {
                body.push(splitMdRow(lines[i]));
                i++;
            }
            const th = header.map(c => '<th>' + renderMdInline(c, sources) + '</th>').join('');
            const tb = body.map(r => '<tr>' + r.map(c => '<td>' + renderMdInline(c, sources) + '</td>').join('') + '</tr>').join('');
            // Bọc trong khối cuộn ngang riêng: bảng rộng KHÔNG được phép đẩy cả
            // trang trượt ngang (đúng bài học từ lỗi tràn ngang ở 1366px).
            html.push('<div class="md-table-wrap" tabindex="0" role="region" aria-label="Bảng trong câu trả lời"><table class="md-table"><thead><tr>' + th + '</tr></thead><tbody>' + tb + '</tbody></table></div>');
            continue;
        }

        // Trích dẫn
        if (/^&gt;\s?/.test(trimmed)) {
            const quote = [];
            while (i < lines.length && /^\s*&gt;\s?/.test(lines[i])) {
                quote.push(lines[i].trim().replace(/^&gt;\s?/, ''));
                i++;
            }
            html.push('<blockquote class="md-quote">' + renderMdInline(quote.join(' '), sources) + '</blockquote>');
            continue;
        }

        // Danh sách có thứ tự
        if (/^\d+[.)]\s+/.test(trimmed)) {
            const items = [];
            while (i < lines.length && /^\s*\d+[.)]\s+/.test(lines[i])) {
                items.push(lines[i].trim().replace(/^\d+[.)]\s+/, ''));
                i++;
            }
            html.push('<ol class="md-list">' + items.map(t => '<li>' + renderMdInline(t, sources) + '</li>').join('') + '</ol>');
            continue;
        }

        // Danh sách không thứ tự
        if (/^[-*+]\s+/.test(trimmed)) {
            const items = [];
            while (i < lines.length && /^\s*[-*+]\s+/.test(lines[i])) {
                items.push(lines[i].trim().replace(/^[-*+]\s+/, ''));
                i++;
            }
            html.push('<ul class="md-list">' + items.map(t => '<li>' + renderMdInline(t, sources) + '</li>').join('') + '</ul>');
            continue;
        }

        // Đoạn văn — gom các dòng liền nhau, ngắt khi gặp dòng trống hoặc một
        // cấu trúc khác bắt đầu.
        const para = [];
        while (i < lines.length) {
            const t = lines[i].trim();
            if (t === '' || isMdCodeMark(t)) break;
            if (/^(#{1,6}\s|&gt;\s?|[-*+]\s|\d+[.)]\s)/.test(t)) break;
            if (/^(-{3,}|\*{3,}|_{3,})$/.test(t)) break;
            para.push(t);
            i++;
        }
        if (para.length) html.push('<p class="md-p">' + renderMdInline(para.join('<br>'), sources) + '</p>');
    }

    // ── Bước 3: trả khối mã về chỗ cũ (nội dung được thoát ký tự riêng) ───────
    let out = html.join('');
    codeBlocks.forEach((block, idx) => {
        const nhan = block.lang ? '<div class="md-code-lang">' + escapeHtml(block.lang) + '</div>' : '';
        const noiDung = escapeHtml(block.code.replace(/\n$/, ''));
        // 🔧 (2026-10-04, đợt 22) Truyền HÀM làm đối số thay thế, không truyền chuỗi.
        //
        // String.replace(mẫu, CHUỖI) coi các cụm $$, $&, $` và $' trong chuỗi thay thế là ký hiệu
        // đặc biệt: $$ thành một dấu $, $& chèn lại chính dấu neo, $' chèn TOÀN BỘ phần văn bản
        // phía sau. Mà nội dung khối mã là thứ dễ chứa đúng mấy cụm đó nhất: shell (echo $$,
        // $'\n'), sed (s/a/$&/), công thức LaTeX ($$x^2$$). Triệu chứng: khối mã hiện thiếu ký
        // tự, hoặc tệ hơn là cả đoạn trả lời phía sau bị chép lồng vào giữa khối mã.
        // Khi đối số là hàm thì giá trị trả về được chèn nguyên văn, không diễn giải gì.
        const khoiHtml = '<div class="md-pre' + (block.open ? ' is-streaming' : '') + '">' + nhan + '<pre tabindex="0"><code>' + noiDung + '</code></pre></div>';
        out = out.replace(MD_CODE_MARK + idx + MD_CODE_MARK, () => khoiHtml);
    });

    return out;
}

/**
 * Hiển thị nội dung tin nhắn ĐÃ LƯU (do Razor render sẵn dưới dạng chữ thường).
 *
 * Không làm phần này ở phía máy chủ có chủ ý: thêm một thư viện Markdown cho C#
 * nghĩa là có HAI bộ luật render, và chúng sẽ lệch nhau — cùng một câu trả lời
 * trông khác nhau giữa lúc vừa nhận (client) và sau khi tải lại trang (server).
 * Một bộ luật duy nhất ở đây thì không thể lệch.
 *
 * CHỈ áp dụng cho bong bóng của AI. Tin nhắn người dùng tự gõ được giữ nguyên
 * văn — họ viết "3 * 4 * 5" thì phải thấy đúng như vậy, không phải chữ nghiêng.
 */
function hydrateMarkdownBubbles() {
    const container = document.getElementById('chat-messages');
    if (!container) return;

    container.querySelectorAll('.message-group.assistant .bubble').forEach(bubble => {
        if (bubble.dataset.mdDone === '1') return;
        bubble.dataset.mdDone = '1';

        // Tách riêng những phần KHÔNG phải nội dung (nút copy, khối nguồn) rồi
        // ghép lại sau — nếu quét cả bubble thì nút copy biến mất sau khi render.
        const keep = Array.from(bubble.querySelectorAll(':scope > .copy-btn, :scope > .bubble-sources'));
        const text = Array.from(bubble.childNodes)
            .filter(n => n.nodeType === 3)          // Node.TEXT_NODE
            .map(n => n.textContent)
            .join('')
            .trim();

        if (!text) return;

        // 🆕 (2026-09-02, đợt 4) Danh sách nguồn của chính tin nhắn này, do Razor (hoặc
        // finalizeStreamingBubble) ghi vào data-sources. Thiếu nó thì [1] chỉ là chữ thường —
        // vẫn đọc được, chỉ là không bấm được, nên không cần xử lý lỗi gì thêm.
        const sources = (bubble.dataset.sources || '').split('|').filter(Boolean);

        const body = document.createElement('span');
        body.className = 'md-body';
        body.innerHTML = renderMarkdown(text, sources);

        bubble.innerHTML = '';
        keep.filter(el => el.classList.contains('copy-btn')).forEach(el => bubble.appendChild(el));
        bubble.appendChild(body);
        keep.filter(el => el.classList.contains('bubble-sources')).forEach(el => bubble.appendChild(el));
    });
}

/**
 * 🆕 (2026-11-11, đợt 40) Hiển thị Markdown cho khối NGOÀI khung chat: phần tử mang data-md.
 *
 * Bản tóm tắt tài liệu do AI viết bằng Markdown ("**ASP.NET Core 8.0**, …"), nhưng ba view in thẳng nó ra thẻ chữ nên người dùng
 * thấy nguyên dấu ** (rà giao diện đợt 40: mười cặp ** trong một đoạn tóm tắt). Dùng LẠI renderMarkdown của khung chat — cùng lý
 * do hydrateMarkdownBubbles không render ở máy chủ: một bộ luật duy nhất thì không thể lệch nhau.
 *   data-md        → dựng HTML đầy đủ (đậm, nghiêng, danh sách, đoạn).
 *   data-md="chu"  → chỉ lấy CHỮ đã bỏ dấu Markdown — cho dòng trích ngắn bị cắt hai dòng (danh sách tài liệu), nơi in đậm
 *                    hay xuống dòng chỉ làm vỡ khung cắt.
 * Không có JavaScript thì khối vẫn hiện chữ gốc (kèm dấu **) — vẫn đọc được, chỉ kém đẹp.
 */
function hydrateMarkdownBlocks() {
    document.querySelectorAll('[data-md]').forEach(el => {
        if (el.dataset.mdDone === '1') return;
        el.dataset.mdDone = '1';
        const goc = el.textContent.trim();
        if (!goc) return;
        const html = renderMarkdown(goc, []);
        if (el.dataset.md === 'chu') {
            const tam = document.createElement('div');
            // 🔧 (2026-12-02, đợt 47) Chèn một dấu cách sau mỗi khối trước khi lấy chữ: textContent nối "<p>…dữ liệu.</p><p>Thứ
            // nhất…" thành "dữ liệu.Thứ nhất" — dính chữ ở dòng trích của danh sách Tài liệu (thấy khi chạy thử trên web thật).
            tam.innerHTML = html.replace(/<\/(p|li|h[1-6]|blockquote|div)>|<br\s*\/?>/gi, '$& ');   // renderMarkdown đã thoát ký tự — an toàn
            el.textContent = tam.textContent.replace(/\s+/g, ' ').trim();
        } else {
            el.innerHTML = html;
        }
    });
}

/**
 * 🆕 (2026-11-11, đợt 40) Mở / thu danh sách hội thoại trên màn hẹp (trang Hỏi tài liệu). Trên màn rộng nút này bị ẩn và danh sách luôn
 * hiện — xem .chat-fold-btn trong zenith-ui.css. Gọi qua <button data-act="chatMoDanhSach" data-pass-self="true">.
 */
function chatMoDanhSach(nut) {
    const cot = nut && nut.closest ? nut.closest('.chat-sidebar') : null;
    if (!cot) return;
    const mo = cot.classList.toggle('is-open');
    nut.setAttribute('aria-expanded', mo ? 'true' : 'false');
}

/* ══════════════════════════════════════════════════════════════════════════════
   🆕 (2026-09-02, đợt 4) BA CÂU HỎI GỢI Ý SAU MỖI CÂU TRẢ LỜI
   ──────────────────────────────────────────────────────────────────────────────
   Xem FollowUpSuggestions.cs để biết vì sao tính năng này tồn tại. Tóm tắt: rào
   cản lớn nhất của một trợ lý học tập không phải chất lượng câu trả lời, mà là
   người học KHÔNG BIẾT HỎI GÌ TIẾP — và đó là hệ quả tất yếu của việc đang học
   một chủ đề mình chưa nắm.

   Toàn bộ khối này chạy SAU khi câu trả lời đã hiện xong, và mọi trục trặc đều
   dẫn tới cùng một kết quả: không hiện gì. Một tính năng phụ trợ không bao giờ
   được phép làm người dùng nghĩ rằng câu trả lời chính có vấn đề.
   ══════════════════════════════════════════════════════════════════════════════ */

/** Xoá khối gợi ý cũ — mỗi lượt hỏi chỉ có một khối, luôn nằm dưới câu trả lời mới nhất. */
function clearFollowUps() {
    const old = document.getElementById('follow-ups');
    if (old) old.remove();
}

/**
 * Tải và hiện 3 câu hỏi gợi ý cho phiên hiện tại.
 * Không nhận tham số nội dung: máy chủ tự đọc cặp hỏi–đáp gần nhất từ DB, nên client không
 * phải gửi lại cả câu trả lời vừa nhận (có thể dài vài nghìn ký tự) chỉ để xin gợi ý.
 */
async function loadFollowUps() {
    if (!chatSessionId) return;
    clearFollowUps();

    const container = document.getElementById('chat-messages');
    if (!container) return;

    // Khung chờ hiện ngay: nếu đợi có kết quả mới hiện thì phần gợi ý sẽ "nhảy" vào giữa
    // lúc người học đang đọc câu trả lời và đẩy chữ xuống — rất khó chịu.
    const box = document.createElement('div');
    box.id = 'follow-ups';
    box.className = 'follow-ups is-loading';
    box.innerHTML = '<span class="follow-ups-label">Đang nghĩ câu hỏi tiếp theo…</span>';
    container.appendChild(box);
    scrollChatToBottom();

    try {
        // 🔧 (2026-11-25, đợt 45) POST: mỗi lần gọi tiêu một lượt hạn mức AI — máy chủ chỉ nhận POST kèm token chống
        // CSRF (zenithFetch tự gắn cho mọi động từ khác GET). Mã phiên vẫn đi trên chuỗi truy vấn như cũ.
        const res = await zenithFetch('/chat/suggestions?sessionId=' + encodeURIComponent(chatSessionId), { method: 'POST' });
        if (!res.ok) { clearFollowUps(); return; }

        const data = await res.json();
        const questions = (data && data.questions) || [];
        if (questions.length === 0) { clearFollowUps(); return; }

        box.classList.remove('is-loading');
        box.innerHTML = '<span class="follow-ups-label">Hỏi tiếp:</span>'
            + questions.map(q =>
                `<button type="button" class="follow-up-chip">${escapeHtml(q)}</button>`).join('');
        scrollChatToBottom();
    } catch (err) {
        // Mất mạng giữa chừng — im lặng dọn đi. Người học không mất gì cả.
        clearFollowUps();
    }
}

/**
 * Bấm vào một gợi ý ⇒ gửi luôn câu hỏi đó.
 *
 * Uỷ quyền sự kiện ở cấp container vì các chip được sinh ra liên tục sau mỗi câu trả lời;
 * listener gắn lúc tải trang sẽ không bao giờ thấy chip mới — đúng bài học từ chip nguồn.
 */
function initFollowUps() {
    const container = document.getElementById('chat-messages');
    if (!container || container.dataset.followUpsReady === '1') return;
    container.dataset.followUpsReady = '1';

    container.addEventListener('click', e => {
        const chip = e.target.closest('.follow-up-chip');
        if (!chip) return;

        const input = document.getElementById('chat-input');
        if (!input) return;

        input.value = chip.textContent.trim();
        clearFollowUps();
        sendMessage();
    });
}

/* ══════════════════════════════════════════════════════════════════════════════
   🆕 (2026-09-02, đợt 4) TRÌNH ĐỌC TÀI LIỆU — BÔI ĐEN ĐỂ HÀNH ĐỘNG
   ──────────────────────────────────────────────────────────────────────────────
   Khoảnh khắc người ta thực sự muốn ghi nhớ một điều gì đó là khoảnh khắc vừa đọc
   tới nó và thấy nó quan trọng — không phải lúc ngồi trước một ô chọn tài liệu.
   Hai hành động gắn vào đúng khoảnh khắc đó: hỏi AI về đoạn vừa đọc, hoặc biến nó
   thành thẻ ôn.

   ⚠️ CHI TIẾT KỸ THUẬT QUAN TRỌNG: thanh công cụ được đặt CỐ ĐỊNH ở cuối màn hình,
   KHÔNG bám theo con trỏ. Thanh bám theo con trỏ thì đẹp hơn, nhưng nó phải được
   chèn vào DOM gần vùng chọn — và mọi thao tác chèn/di chuyển phần tử quanh vùng
   chọn đều có nguy cơ làm trình duyệt HUỶ chính vùng chọn đó trên một số nền tảng
   (đặc biệt là Safari trên iOS). Mất vùng chọn nghĩa là bấm nút xong không có gì
   xảy ra — lỗi khó chịu nhất có thể, vì nó chỉ xuất hiện trên máy người khác.
   ══════════════════════════════════════════════════════════════════════════════ */

/** Số ký tự tối thiểu của đoạn bôi đen — phải khớp MinSelectionChars phía máy chủ. */
const READER_MIN_SELECTION = 40;

/** Khoá tạm để chuyển câu hỏi sang trang chat mà không nhét cả đoạn văn vào URL. */
const READER_PENDING_KEY = 'zenith-pending-question';

/** Lấy phần văn bản đang được bôi đen, nếu nó nằm TRONG vùng đọc. */
function readerSelectedText() {
    const selection = window.getSelection ? window.getSelection() : null;
    if (!selection || selection.isCollapsed || selection.rangeCount === 0) return '';

    const body = document.getElementById('reader-body');
    if (!body) return '';

    // Bôi đen ở chỗ khác trên trang (tiêu đề, thanh điều hướng) thì không tính — nếu không,
    // người dùng quét chuột qua tiêu đề cũng làm thanh công cụ nhảy ra.
    const range = selection.getRangeAt(0);
    if (!body.contains(range.commonAncestorContainer)) return '';

    return String(selection).replace(/\s+/g, ' ').trim();
}

/** Ẩn thanh công cụ và bỏ vùng chọn. */
function readerHideToolbar() {
    const bar = document.getElementById('reader-toolbar');
    if (bar) bar.hidden = true;
}

/**
 * Gắn toàn bộ hành vi của trình đọc.
 * @param {string} documentId — tài liệu đang mở, dùng khi chuyển sang trang chat.
 */
function initDocumentReader(documentId) {
    const bar = document.getElementById('reader-toolbar');
    const body = document.getElementById('reader-body');
    if (!bar || !body) return;

    const hiddenText = document.getElementById('reader-selected-text');
    const counter = document.getElementById('reader-selection-count');

    function refresh() {
        const text = readerSelectedText();

        // Chọn quá ngắn thì KHÔNG hiện thanh công cụ. Máy chủ cũng từ chối đoạn dưới ngưỡng
        // này; chặn ngay ở đây để người dùng không bấm rồi mới nhận thông báo lỗi.
        if (text.length < READER_MIN_SELECTION) { readerHideToolbar(); return; }

        if (hiddenText) hiddenText.value = text;
        if (counter) counter.textContent = 'Đã chọn ' + text.length + ' ký tự';
        bar.hidden = false;
    }

    // selectionchange bắt được cả bôi bằng chuột, bằng phím và bằng ngón tay — ba cách mà
    // mouseup/touchend riêng lẻ đều bỏ sót ít nhất một.
    document.addEventListener('selectionchange', refresh);

    document.getElementById('reader-dismiss')?.addEventListener('click', () => {
        const sel = window.getSelection();
        if (sel && sel.removeAllRanges) sel.removeAllRanges();
        readerHideToolbar();
    });

    document.getElementById('reader-ask')?.addEventListener('click', () => {
        const text = hiddenText?.value?.trim();
        if (!text) return;

        // Chuyển qua bộ nhớ phiên chứ KHÔNG nhét vào URL: đoạn văn có thể dài hàng nghìn ký
        // tự, vượt giới hạn độ dài URL của trình duyệt và làm hỏng cả đường dẫn. Đây là dữ
        // liệu tạm sống đúng một lần chuyển trang nên sessionStorage là đúng chỗ.
        luuPhien(READER_PENDING_KEY, 'Giải thích giúp mình đoạn này trong tài liệu:\n\n"' + text + '"');
        window.location.href = '/chat?documentId=' + encodeURIComponent(documentId);
    });

    // Chặn gửi form khi đoạn chọn đã biến mất (người dùng bấm ra ngoài rồi mới bấm nút).
    document.getElementById('reader-card-form')?.addEventListener('submit', e => {
        if (!hiddenText?.value || hiddenText.value.trim().length < READER_MIN_SELECTION) {
            e.preventDefault();
            showToast('Hãy bôi đen một đoạn dài hơn trước đã', 'warning');
        }
    });

    // ── 🆕 (2026-09-03, đợt 5) GHI CHÚ ────────────────────────────────────────────────
    const noteForm  = document.getElementById('reader-note-form');
    const noteChunk = document.getElementById('reader-note-chunk');
    const noteText  = document.getElementById('reader-note-selected');
    const noteQuote = document.getElementById('reader-note-quote');

    /**
     * Tìm SỐ THỨ TỰ ĐOẠN chứa vùng đang bôi đen.
     *
     * Đây là mấu chốt của cả tính năng: ghi chú neo theo (tài liệu, số đoạn) chứ không theo
     * vị trí ký tự — xem chú thích trong DocumentNote để biết vì sao. Nên trước khi lưu,
     * phải xác định được người học đang bôi đen ở đoạn NÀO.
     *
     * Đi ngược lên cây DOM từ nút chứa vùng chọn để tìm .reader-chunk gần nhất. Dùng
     * closest() trên phần tử cha vì commonAncestorContainer thường là một text node, mà
     * text node không có closest().
     */
    function chunkIndexOfSelection() {
        const sel = window.getSelection ? window.getSelection() : null;
        if (!sel || sel.rangeCount === 0) return null;

        let node = sel.getRangeAt(0).commonAncestorContainer;
        if (node.nodeType === Node.TEXT_NODE) node = node.parentElement;
        if (!node || !node.closest) return null;

        const section = node.closest('.reader-chunk');
        if (!section) return null;

        const idx = parseInt(section.getAttribute('data-chunk-index'), 10);
        return Number.isFinite(idx) ? idx : null;
    }

    document.getElementById('reader-note-open')?.addEventListener('click', () => {
        const text = hiddenText?.value?.trim();
        if (!text || text.length < READER_MIN_SELECTION) {
            showToast('Hãy bôi đen một đoạn dài hơn trước đã', 'warning');
            return;
        }

        const idx = chunkIndexOfSelection();
        if (idx === null) {
            // Bôi đen vắt qua ranh giới hai đoạn thì không neo được vào đoạn nào. Nói thẳng
            // thay vì lưu bừa vào đoạn đầu — ghi chú neo sai chỗ còn khó chịu hơn không có.
            showToast('Hãy bôi đen trong phạm vi MỘT đoạn để ghi chú', 'warning');
            return;
        }

        if (noteChunk) noteChunk.value = String(idx);
        if (noteText)  noteText.value  = text;
        if (noteQuote) noteQuote.textContent = text.length > 200 ? text.slice(0, 200) + '…' : text;

        if (noteForm) {
            noteForm.hidden = false;
            noteForm.querySelector('textarea')?.focus();
        }
        readerHideToolbar();
    });

    document.getElementById('reader-note-cancel')?.addEventListener('click', () => {
        if (noteForm) noteForm.hidden = true;
    });
}

/**
 * Nếu người học vừa bấm "Hỏi AI về đoạn này" ở trình đọc, đổ câu hỏi đã dựng sẵn vào ô nhập.
 *
 * CỐ Ý KHÔNG gửi luôn: người học cần thấy được câu hỏi trước khi gửi để sửa lại cho đúng ý
 * mình. Tự gửi sẽ tốn một lượt gọi mô hình cho một câu hỏi họ chưa kịp đọc.
 */
function applyPendingQuestion() {
    const pending = docPhien(READER_PENDING_KEY);
    if (!pending) return;
    xoaPhien(READER_PENDING_KEY);   // dùng một lần rồi bỏ, tránh dính lại ở lần vào chat sau

    const input = document.getElementById('chat-input');
    if (!input) return;

    input.value = pending;
    input.focus();
    input.style.height = 'auto';
    input.style.height = Math.min(input.scrollHeight, 120) + 'px';
}

// ─────────────────────────────────────────────────────────────
// 🆕 (2026-09-20, đợt 17) BỘ ĐỊNH TUYẾN SỰ KIỆN — thay cho thuộc tính onclick nội tuyến
//
// ━━ VÌ SAO PHẢI BỎ onclick ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// Mỗi onclick="..." là một đoạn mã nằm trong thuộc tính HTML, nên trình duyệt chỉ chạy được
// khi chính sách bảo mật nội dung (CSP) cho phép 'unsafe-inline' ở script-src-attr. Mà bật
// 'unsafe-inline' thì CSP MẤT HẲN tác dụng chống XSS: một đoạn chữ độc hại lọt vào trang sẽ
// chạy được y như mã của mình. Đợt 16 vừa vá một lỗi XSS lưu trữ nhắm vào Admin — vá cái lỗ
// rồi vẫn để cửa mở thì công vá đó gần như không còn giá trị.
//
// ━━ VÌ SAO MỘT BỘ ĐỊNH TUYẾN, KHÔNG PHẢI 31 addEventListener ━━━━━━━━━━━━━━━━━━━━━━━━━━━
// Đã loại phương án gắn addEventListener cho từng nút: nhiều nút được dựng động SAU khi trang
// tải (thẻ ghi nhớ, phương án trả lời, danh sách phiên chat), nên chúng sẽ không có người
// nghe nào cả — và hỏng kiểu im lặng, nút bấm không phản ứng chứ không báo lỗi. Bắt sự kiện ở
// cấp document thì nút sinh ra lúc nào cũng chạy được.
//
// ━━ CÁCH DÙNG TRONG VIEW ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
//   <button data-act="toggleTheme">                      → toggleTheme()
//   <button data-act="rateCard" data-arg="3">            → rateCard("3")
//   <button data-act="nav" data-arg="/chat?sessionId=1"> → chuyển trang (xem bên dưới)
//
// Tham số luôn là CHUỖI. Các hàm nhận số như rateCard phải tự ép kiểu — đã kiểm lại từng hàm
// khi chuyển đổi. Ghi rõ ở đây vì đây là bẫy hiển nhiên cho người sửa sau.
// ─────────────────────────────────────────────────────────────

/**
 * Các hành động dựng sẵn, KHÔNG phải hàm toàn cục.
 *
 * "nav" tồn tại để thay cho onclick="window.location='...'". Cố tình bắt buộc đường dẫn phải
 * bắt đầu bằng "/" và không được bắt đầu bằng "//": một đường dẫn kiểu "//ke-xau.example.com"
 * là địa chỉ TUYỆT ĐỐI sang tên miền khác, và trình duyệt hiểu đúng như vậy. Nếu sau này có
 * chỗ nào dựng data-arg từ dữ liệu người dùng nhập, đây là thứ chặn nó lại.
 */
const ZENITH_ACTIONS = {
    nav: function (arg) {
        if (typeof arg === 'string' && arg.startsWith('/') && !arg.startsWith('//')) {
            window.location.assign(arg);
        }
    },
    back: function () { history.back(); },
    /** Bấm hộ vào một ô chọn tệp bị ẩn — thay cho onclick="document.getElementById(...).click()". */
    clickTarget: function (arg) { document.getElementById(arg)?.click(); },
    /**
     * 🆕 (2026-10-21, đợt 26) "In / lưu PDF" — thay cho onclick="window.print()". Bố cục in nằm ở
     * @media print trong zenith-ui.css mục 8 (ẩn thanh điều hướng, nền trắng chữ đen, khổ A4); trong
     * hộp thoại in của trình duyệt chọn "Lưu dưới dạng PDF" là ra tệp PDF.
     */
    print: function () { window.print(); }
};

document.addEventListener('click', function (e) {
    // closest chứ không phải e.target: nút thường bọc một <span> hoặc một biểu tượng, và cú
    // bấm thật rơi vào phần tử con đó chứ không vào nút.
    const el = e.target.closest('[data-act]');
    if (!el) return;

    // 🆕 (2026-11-23, đợt 43) Nút đang KHOÁ (aria-disabled="true") thì không chạy hành động. Lớp pe-none chỉ chặn
    // CHUỘT: người dùng bàn phím vẫn Tab tới được rồi Enter/Space ⇒ trước đây sang câu tiếp / nộp bài khi chưa chọn
    // đáp án. aria-disabled (không dùng thuộc tính disabled) để nút vẫn nhận tiêu điểm và trình đọc màn hình đọc
    // được là "không khả dụng" — người dùng biết nút có đó và vì sao chưa bấm được.
    if (el.getAttribute('aria-disabled') === 'true') { if (el.tagName === 'A') e.preventDefault(); return; }

    const act = el.dataset.act;
    const arg = el.dataset.arg;
    const arg2 = el.dataset.arg2;

    // Gắn data-act lên một thẻ <a> nghĩa là hành động do ta quyết định, không phải cú nhảy mặc
    // định của trình duyệt — nên chặn mặc định ở MỌI thẻ <a> có data-act. Hàm xử lý muốn đi tới
    // href thì tự đọc el.href rồi chuyển (xem saveAnswer trong Quiz/Take).
    //
    // Đã loại phương án chỉ chặn với một danh sách hành động định sẵn: nó đúng cho hôm nay
    // nhưng hành động thêm vào sau sẽ vừa chạy hàm vừa để trình duyệt nhảy trang, và cú nhảy
    // đó CẮT NGANG hàm đang chạy dở — mất dữ liệu đang lưu mà không có dấu hiệu gì.
    if (el.tagName === 'A') e.preventDefault();

    if (ZENITH_ACTIONS[act]) { ZENITH_ACTIONS[act](arg, arg2); return; }

    // Hàm toàn cục do từng trang định nghĩa (openUploadModal, rateCard, flipCard…).
    const fn = window[act];
    if (typeof fn !== 'function') {
        // Báo ra console chứ không im lặng: sai chính tả trong data-act làm nút chết mà không
        // có dấu hiệu gì. Đây đúng là loại lỗi tốn cả buổi để tìm nếu không có dòng này.
        console.warn('[Zenith] data-act="' + act + '" không ứng với hàm nào.');
        return;
    }

    // Truyền chính phần tử vào vị trí "this" quen thuộc: các hàm cũ như
    // togglePasswordVisibility(this) và selectOption(this, ...) trông đợi điều đó.
    if (el.dataset.passSelf === 'true') { fn(el, arg, arg2); return; }
    if (arg === undefined) { fn(); return; }
    fn(arg, arg2);
});

// ─────────────────────────────────────────────────────────────
// 🆕 (2026-09-20, đợt 17) Các sự kiện KHÔNG PHẢI click, cũng bỏ thuộc tính nội tuyến
//
// Bàn giao đợt 16 chỉ đếm 31 thuộc tính onclick, nhưng giao diện còn 16 thuộc tính sự kiện
// khác: onsubmit, onchange, oninput, onmouseover. Chúng cũng bị script-src-attr chi phối,
// nên siết chính sách mà bỏ sót chúng thì hỏng NẶNG và IM LẶNG:
//   • 7 form xác nhận xoá sẽ xoá THẲNG, không hỏi lại — mất dữ liệu thật, không hoàn tác được;
//   • 3 bộ lọc ở trang quản trị ngừng phản hồi khi đổi lựa chọn;
//   • 3 thanh trượt ngừng cập nhật con số bên cạnh, trông như treo;
//   • ô chọn tệp ngừng hiện tên tệp vừa chọn.
// Không cái nào ném lỗi; trình duyệt chỉ ghi một dòng vào console mà không ai mở.
// Đây là lý do tools/kiem-tra/csp_check.py bắt MỌI thuộc tính on*, không riêng onclick.
// ─────────────────────────────────────────────────────────────

/**
 * Hỏi lại trước khi gửi form — thay cho onsubmit="return confirm('…')".
 *
 * Bắt ở giai đoạn BUBBLE như mặc định là đủ: không có người nghe nào khác trên các form này.
 * Câu hỏi nằm trong data-confirm nên Razor tự thoát ký tự cho thuộc tính HTML — hết hẳn
 * chuyện một dấu nháy trong câu hỏi làm vỡ cú pháp, vốn là lỗi đã xảy ra ở Quiz/Take.
 */
document.addEventListener('submit', function (e) {
    const form = e.target.closest('form[data-confirm]');
    if (form && !window.confirm(form.dataset.confirm)) { e.preventDefault(); return; }

    // 🆕 (2026-10-07, đợt 23) Nút "đang làm…" cho form gọi AI: <form data-busy-label="Đang soạn…">.
    //
    // Soạn bản tóm lược hay sinh câu hỏi mất 5–15 giây, và trong lúc đó trang đứng im với một
    // nút vẫn sáng — người dùng bấm lần hai, lần ba, mỗi lần là một lượt gọi mô hình nữa. Đổi
    // nhãn và khoá nút ngay khi form được gửi đi.
    //
    // Nằm trong CÙNG người nghe với bước xác nhận ở trên và đứng SAU nó: người dùng bấm "Huỷ" ở
    // hộp xác nhận thì hàm đã return, nút không bị khoá oan. Khoá nút trong sự kiện submit không
    // chặn lượt gửi đang diễn ra — trình duyệt đã chốt dữ liệu form trước khi phát sự kiện này.
    const formBan = e.target.closest('form[data-busy-label]');
    if (!formBan || e.defaultPrevented) return;
    const nut = formBan.querySelector('button[type="submit"], button:not([type])');
    if (!nut) return;
    nut.textContent = formBan.dataset.busyLabel;
    nut.classList.add('is-busy');
    // Đặt disabled ở nhịp sau: một số trình duyệt bỏ qua lượt gửi nếu nút gửi bị khoá ngay
    // trong lúc sự kiện submit còn đang chạy.
    setTimeout(function () { nut.disabled = true; }, 0);
});

/**
 * 🆕 (2026-10-07, đợt 23) Mở màn "đọc + hỏi" của một tài liệu với câu hỏi điền sẵn.
 * Dùng cho các câu hỏi gợi ý ở trang chi tiết tài liệu: <button data-act="hoiTaiLieu"
 * data-arg="câu hỏi" data-arg2="mã tài liệu">. Câu hỏi đi qua sessionStorage (cùng khoá "câu hỏi
 * chờ" của trình đọc) chứ không lên URL: một câu hỏi dài trên URL vừa xấu vừa nằm lại trong lịch
 * sử duyệt web. Mã tài liệu phải là GUID — không ghép giá trị lạ vào đường dẫn.
 */
function hoiTaiLieu(cauHoi, maTaiLieu) {
    if (!/^[0-9a-fA-F-]{36}$/.test(String(maTaiLieu || ''))) return;
    if (cauHoi) luuPhien(READER_PENDING_KEY, String(cauHoi));
    window.location.assign('/document/study/' + maTaiLieu);
}

document.addEventListener('change', function (e) {
    const el = e.target.closest('[data-act-change]');
    if (!el) return;

    const act = el.dataset.actChange;

    // Gửi form chứa ô này — thay cho onchange="this.form.submit()", dùng ở các bộ lọc quản trị.
    // requestSubmit chứ không submit(): submit() BỎ QUA cả kiểm tra hợp lệ lẫn sự kiện submit,
    // nên nó sẽ đi vòng qua chính bộ xác nhận ngay phía trên.
    if (act === 'submitForm') {
        const form = el.closest('form');
        if (!form) return;
        if (typeof form.requestSubmit === 'function') form.requestSubmit();
        else form.submit();
        return;
    }

    const fn = window[act];
    if (typeof fn !== 'function') { console.warn('[Zenith] data-act-change="' + act + '" không ứng với hàm nào.'); return; }
    fn(el);
});

/**
 * Chép giá trị đang gõ / đang kéo sang một phần tử khác — thay cho các oninput viết tay.
 *
 * Hai kiểu đích, vì hai chỗ dùng khác nhau về bản chất:
 *   data-mirror-text  → đặt textContent (nhãn hiện số bên cạnh thanh trượt)
 *   data-mirror-value → đặt value (ô ẩn mang đáp án đi cùng biểu mẫu)
 *
 * Luôn dùng textContent, KHÔNG BAO GIỜ innerHTML: giá trị này do người dùng gõ, và innerHTML
 * ở đây sẽ là một lỗ XSS mở sẵn — đúng thứ mà cả đợt siết CSP này đang đi bịt.
 */
document.addEventListener('input', function (e) {
    const el = e.target;
    if (!el.dataset) return;

    const dichChu = el.dataset.mirrorText;
    if (dichChu) {
        const t = document.getElementById(dichChu);
        if (t) t.textContent = el.value;
    }

    const dichGiaTri = el.dataset.mirrorValue;
    if (dichGiaTri) {
        const t = document.getElementById(dichGiaTri);
        if (t) t.value = el.value;
    }
});

// ─────────────────────────────────────────────────────────────
// F. 🆕 (2026-12-17, đợt 55) Ô ĐẾM TOKEN TRÊN THANH TRÊN
// ─────────────────────────────────────────────────────────────
/**
 * Số liệu lấy từ /token/status SAU khi trang hiện (khung trang không chờ thêm truy vấn nào). Làm mới khi: mở bảng, vừa có
 * một lời gọi thay đổi dữ liệu (sự kiện zenith:after-post từ zenithFetch), luồng chat vừa xong (zenith:tokens-changed),
 * quay lại tab, và mỗi phút khi tab đang mở. Bị chặn vì hết token ⇒ bảng tự mở với lời giải thích + nút nạp.
 * Ngưỡng màu khớp Razor của trang /token: vàng khi miễn phí còn ≤ 20%, đỏ khi không bắt đầu được lượt AI nào.
 */
(function oDemToken() {
    const pill = document.getElementById('tk-pill');
    const pop = document.getElementById('tk-pop');
    if (!pill || !pop) return;
    const el = id => document.getElementById(id);
    let dangTai = false;
    let henGio = null;

    function datThanh(i, phanTram) {
        if (!i) return;
        const p = Math.min(100, Math.max(0, phanTram || 0));
        i.style.width = p + '%';
        i.parentElement.classList.toggle('is-bad', p >= 100);
        i.parentElement.classList.toggle('is-warn', p >= 80 && p < 100);
    }

    function ve(s) {
        if (!s || s.exempt) { pill.closest('.tk-wrap').hidden = true; return; }
        el('tk-pill-num').textContent = s.availableText;
        // Vạch nhỏ = phần miễn phí còn lại của phiên; tuần đã hết thì phần miễn phí cũng hết dù phiên còn.
        const conMienPhi = s.week.percent >= 100 ? 0 : Math.max(0, 100 - s.window.percent);
        el('tk-pill-bar').style.width = conMienPhi + '%';
        pill.classList.toggle('is-bad', !s.canStart);
        pill.classList.toggle('is-warn', s.canStart && conMienPhi <= 20);
        pill.title = 'Còn ' + s.text.available + ' token dùng được ngay';
        el('tk-pop-hours').textContent = s.window.hours;
        el('tk-pop-window').textContent = s.text.window;
        el('tk-pop-week').textContent = s.text.week;
        el('tk-pop-paid').textContent = s.text.paid;
        datThanh(el('tk-pop-window-bar'), s.window.percent);
        datThanh(el('tk-pop-week-bar'), s.week.percent);
        el('tk-pop-window-reset').textContent = s.window.resets
            ? 'Hồi lúc ' + s.window.resets : '';
        el('tk-pop-week-reset').textContent = 'Hồi lúc ' + s.week.resets;
        const loi = el('tk-pop-msg');
        loi.textContent = s.message || '';
        loi.hidden = !s.message;
    }

    async function tai() {
        if (dangTai) return;
        dangTai = true;
        try {
            const res = await zenithFetch('/token/status');
            if (res.ok) ve(await res.json());
        } catch (e) {
            // Mạng chập: giữ số đang hiện, lần làm mới sau sẽ sửa.
        } finally {
            dangTai = false;
        }
    }

    function henTai(ms) { clearTimeout(henGio); henGio = setTimeout(tai, ms); }

    function mo(coMo) {
        pop.hidden = !coMo;
        pill.setAttribute('aria-expanded', coMo ? 'true' : 'false');
        if (coMo) tai();
    }

    pill.addEventListener('click', e => { e.stopPropagation(); mo(pop.hidden); });
    document.addEventListener('click', e => { if (!pop.hidden && !e.target.closest('.tk-wrap')) mo(false); });
    document.addEventListener('keydown', e => {
        if (e.key === 'Escape' && !pop.hidden) { mo(false); pill.focus(); }
    });
    // Lượt AI không streaming đã trừ token TRƯỚC khi máy chủ trả lời, nhưng việc nền (gợi ý câu hỏi tiếp) có thể chạy
    // ngay sau — chờ một nhịp rồi mới đọc.
    document.addEventListener('zenith:after-post', e => {
        if (e.detail && e.detail.blocked) mo(true); else henTai(1200);
    });
    document.addEventListener('zenith:tokens-changed', () => henTai(400));
    document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') henTai(200); });
    setInterval(() => { if (document.visibilityState === 'visible') tai(); }, 60000);

    tai().then(() => { if (pill.dataset.open === '1') mo(true); });
})();
