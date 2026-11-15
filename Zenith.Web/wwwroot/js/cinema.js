/* ══════════════════════════════════════════════════════════════════════════════════════════════════════════
   🆕 (2026-10-29, đợt 34) CINEMA — phần JavaScript của lớp giao diện điện ảnh (CSS ở css/cinema.css).

   Chỉ làm đúng việc CSS không tự làm được: mở/đóng trình đơn toàn màn hình (#cz-menu trong _Layout) và tô mục đang
   đứng trong đó. Không gọi mạng, không đụng dữ liệu, không thuộc tính sự kiện nội tuyến (CSP).
   Không có tệp này ⇒ nút MENU không mở được, nhưng trên màn rộng bảy mục chính vẫn nằm trên thanh trên; dưới 1100px
   trang vẫn dùng được nhờ bảng lệnh ⌘K. Nạp SAU zenith.js (data-act trong trình đơn do zenith.js định tuyến).
   ══════════════════════════════════════════════════════════════════════════════════════════════════════════ */
(function () {
    'use strict';
    var goc = document.documentElement;
    var nut = document.getElementById('cz-menu-btn');
    var menu = document.getElementById('cz-menu');
    var nhan = document.getElementById('cz-menu-label');
    if (!nut || !menu) return;

    // Tô mục đang đứng — cùng cách tính với zenith.js (đoạn đầu đường dẫn) để hai nơi không bao giờ lệch nhau.
    var trang = window.location.pathname.split('/')[1] || 'home';
    menu.querySelectorAll('a[data-page]').forEach(function (a) {
        if (a.getAttribute('data-page') === trang) { a.classList.add('active'); a.setAttribute('aria-current', 'page'); }
    });
    // 🆕 (2026-11-11, đợt 40) Trang đang đứng KHÔNG có trên thanh trên (Báo cáo tuần, Lịch học, Xếp hạng, Quản trị…) ⇒ đánh dấu nút MENU
    // (.has-active, gạch chân ở cinema.css). Việc này trước do menu "Thêm" làm — menu đó đã gỡ ở đợt 40. Trang chủ "/" không tính.
    var trenThanh = document.querySelector('.td-nav .nav-item[data-page="' + trang + '"]');
    if (!trenThanh && trang !== 'home' && menu.querySelector('a.active')) nut.classList.add('has-active');

    var truocDo = null;   // phần tử có tiêu điểm trước khi mở — trả tiêu điểm về đó khi đóng (người dùng bàn phím)
    function dat(mo) {
        goc.classList.toggle('cz-menu-open', mo);
        nut.setAttribute('aria-expanded', mo ? 'true' : 'false');
        if (nhan) nhan.textContent = mo ? 'Đóng' : 'Menu';
        if (mo) {
            truocDo = document.activeElement;
            menu.scrollTop = 0;
            // Chờ rèm kéo xuống một nhịp rồi mới đặt tiêu điểm: đặt ngay thì trình duyệt cuộn tới phần tử
            // đang còn bị clip-path che và giật trang.
            setTimeout(function () { var a = menu.querySelector('a'); if (a) a.focus({ preventScroll: true }); }, 320);
        } else if (truocDo && typeof truocDo.focus === 'function') {
            truocDo.focus({ preventScroll: true });
        }
    }
    nut.addEventListener('click', function () { dat(!goc.classList.contains('cz-menu-open')); });

    // Bấm một liên kết hay một nút hành động (tìm kiếm, đổi giao diện) thì đóng trình đơn — trừ nút đổi giao diện:
    // giữ trình đơn mở để người dùng thấy ngay nền đổi màu phía sau và bấm lại được nếu chưa ưng.
    menu.addEventListener('click', function (e) {
        var t = e.target && e.target.closest ? e.target.closest('a, [data-act]') : null;
        if (!t || t.getAttribute('data-act') === 'toggleTheme') return;
        dat(false);
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && goc.classList.contains('cz-menu-open')) { dat(false); nut.focus(); }
    });
    // Đổi sang màn rộng khi đang mở (xoay máy tính bảng) thì vẫn giữ — trình đơn dùng được ở mọi bề ngang.
})();
