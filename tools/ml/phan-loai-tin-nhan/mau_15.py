# -*- coding: utf-8 -*-
"""Mẫu câu thêm ở bản 1.5. Viết từ các tin KHÔNG phải học mà bản 1.4 để lọt trên những tập ĐÃ MỞ (1 – 5), không nhìn tập khoá 6.

Bản 1.4 để lọt nhiều nhất ở: hỏi tài khoản và gói cước phần mềm, ngân hàng, viễn thông, giao hàng, điện thoại và mạng xã hội hỏng, đặt chỗ, mua sách,
nhạc và phim, hỏi chuyện chính trợ lý. Mỗi nhóm đi kèm một nhóm câu HỌC dùng cùng từ vựng, để mô hình học ý chứ không học từ.
"""

# ───────────── 1. Tài khoản, gói cước, hỗ trợ của phần mềm và dịch vụ (lac_de) ─────────────
PM_T = ["app này", "ứng dụng bên mình", "phần mềm", "tài khoản", "gói Pro", "gói Free", "gói gia đình", "bản trả phí", "gói doanh nghiệp", "dịch vụ", "bản dùng thử", "gói năm", "web bên bạn", "gói cơ bản", "thuê bao tháng"]
PM_V = ["thêm thành viên", "đổi mật khẩu", "đổi email đăng nhập", "xuất hoá đơn", "đồng bộ giữa hai máy", "tắt thông báo", "nhận mã xác nhận", "nâng cấp", "gia hạn", "mời đồng nghiệp", "xoá tài khoản", "khôi phục dữ liệu",
        "đổi tên hiển thị", "liên kết thẻ", "tắt tự động gia hạn"]
PM = ["{t} giá bao nhiêu", "{t} có khuyến mãi không", "{t} hết hạn rồi giờ sao", "huỷ {t} giúp mình", "tôi muốn huỷ {t}", "mình không dùng {t} nữa, huỷ giùm", "{t} tính tiền theo tháng hay theo năm", "{t} giới hạn mấy người dùng",
      "{t} bị trừ tiền hai lần", "{t} lỗi hoài không ai hỗ trợ", "gọi hỗ trợ {t} số nào", "sao {t} không {v} được", "làm sao {v} trên {t}", "{t} có cho {v} không", "nâng lên {t} có được hoàn tiền không", "chuyển từ {t} sang {t2} mất phí không",
      "{t} dùng tệ quá, cho xin lại tiền", "mình cần báo giá {t} để trình sếp", "{t} có xuất hoá đơn đỏ không", "mới mua {t} mà chưa kích hoạt được", "báo lỗi cả tuần chưa ai trả lời về {t}", "{t} có bản cho sinh viên không",
      "cho hỏi {t} khác {t2} chỗ nào mà đắt hơn", "bên bạn làm ăn kiểu gì vậy, {t} hỏng suốt", "ngưng {t} từ tháng sau", "đánh giá 1 sao cho {t}", "thanh toán {t} bằng momo được không", "tải {t} ở đâu", "ai dùng {t} cho mình hỏi có ổn không",
      "how much is {te}", "cancel {te} please", "I want a refund for {te}", "{te} keeps logging me out", "who do I contact about {te}", "can I switch from {te} to {te2}", "your support is terrible, nobody answers", "{te} charged me twice"]
PM_E = ["my subscription", "the pro plan", "the free plan", "my account", "the premium version", "the yearly plan", "the app", "the business plan", "the trial"]
PM_HOC = ["thiết kế cơ sở dữ liệu cho hệ thống bán {t}", "viết use case huỷ {t}", "vẽ sơ đồ tuần tự chức năng {v}", "viết API {v} bằng ASP.NET Core", "chức năng {v} cần những bảng nào", "viết test cho chức năng {v}", "lỗi 403 khi gọi API {v}",
          "gọi hàm {v} mà trả về null", "phân tích mô hình kinh doanh của {t}", "vì sao công ty phần mềm bán {t} theo tháng", "tính doanh thu nếu {n}00 người mua {t}", "viết email tiếng Anh xin hoàn tiền {t}", "dịch sang tiếng Anh: tôi muốn huỷ {t}",
          "viết thư khiếu nại {t} đúng văn phong", "giải thích thuật toán đồng bộ dữ liệu giữa hai máy", "vì sao phải băm khi đổi mật khẩu", "mã xác nhận OTP được sinh ra thế nào", "thêm nút {v} vào giao diện", "code phần {v} bị lỗi ở dòng {n}",
          "explain how a subscription billing system works", "write a user story for cancelling {te}", "translate this: I want to cancel {te}", "how to test the login of {te} in selenium"]

# ───────────── 2. Ngân hàng, viễn thông, điện nước, bảo hiểm (lac_de) ─────────────
NH_X = ["chuyển khoản nhầm số", "bị nuốt thẻ", "rút tiền không ra mà vẫn trừ", "quên mã PIN", "mất thẻ ATM", "app ngân hàng báo lỗi", "bị khoá tài khoản", "chưa nhận được lương", "giao dịch treo từ sáng", "bị gọi đòi nợ nhầm",
        "lỡ bấm vào link lạ", "muốn tăng hạn mức thẻ", "muốn mở sổ tiết kiệm", "muốn tất toán khoản vay", "muốn trả góp cái tủ lạnh", "muốn vay {n}0 triệu", "cần in sao kê", "muốn đổi số điện thoại nhận OTP"]
NH = ["em {x} thì làm sao", "{x} gọi số nào", "{x} giờ phải làm gì", "mình {x}, bên mình xử lý giúp", "{x} có mất phí không", "{x} thì ra quầy nào", "{x} mất mấy ngày", "tôi {x}"]
VT_X = ["hết data", "sim không nghe gọi được", "mạng nhà chập chờn", "modem nháy đèn đỏ", "wifi yếu quá", "bị trừ tiền dịch vụ lạ", "không nhận được tin nhắn", "sim bị khoá một chiều", "cước tháng này cao bất thường", "điện bị cúp từ trưa", "nước chảy yếu"]
VT = ["nhà mình {x}", "{x} thì báo ai", "sao tự nhiên {x} vậy", "{x} rồi gửi thợ tới giúp", "{x} có được giảm tiền không", "{x} hoài, bực ghê", "kiểm tra giúp số này {x}"]
VT_2 = ["còn bao nhiêu data", "đăng ký gói 4G {n}GB", "gói cước nào rẻ mà nhiều data", "nạp thẻ {n}0 nghìn", "đổi gói mạng tốc độ cao hơn", "lắp mạng ở quận {n} bao lâu xong", "huỷ dịch vụ nhạc chờ", "chuyển mạng giữ số thế nào", "đóng tiền điện ở đâu",
        "bảo hiểm xe máy mua chỗ nào", "gia hạn bảo hiểm y tế online được không", "lãi suất gửi {n} tháng của ngân hàng nào cao", "phí thường niên thẻ này bao nhiêu", "đổi tiền rách ở đâu", "kiểm tra số dư giúp mình"]
NH_HOC = ["lãi suất ảnh hưởng gì tới lạm phát", "ngân hàng thương mại có những chức năng nào", "phân biệt vay thế chấp và vay tín chấp", "công thức tính tiền lãi khi gửi {n} tháng", "cách tính dư nợ giảm dần cho khoản vay {n}0 triệu", "sao kê ngân hàng là gì",
          "OTP là viết tắt của gì", "mã PIN được mã hoá thế nào", "viết chương trình mô phỏng máy ATM", "vẽ sơ đồ trạng thái máy ATM", "use case rút tiền ở máy ATM", "giao thức nào dùng trong mạng 4G", "4G khác 5G chỗ nào về kỹ thuật",
          "modem và router khác nhau ra sao", "vì sao wifi yếu khi qua tường", "băng thông là gì", "tính tiền điện cho máy lạnh {n}00W chạy {n} giờ", "nguyên lý của modem", "hợp đồng bảo hiểm có những yếu tố nào", "phân tích rủi ro tín dụng của ngân hàng",
          "nợ xấu là gì trong tài chính", "lừa đảo qua link hoạt động thế nào, viết bài thuyết trình", "đề tài quản lý khách hàng viễn thông cần bảng nào", "tín dụng đen là gì"]

# ───────────── 3. Giao hàng, đổi trả, mua đồ (lac_de) ─────────────
GH_D = ["áo khoác", "đôi giày", "tai nghe", "nồi chiên", "ghế xếp", "balo", "đồng hồ", "bàn phím", "máy xay", "son", "kem chống nắng", "sữa rửa mặt", "gấu bông", "ốp lưng", "quạt mini", "nệm", "tủ nhựa"]
GH = ["{d} giao tới đâu rồi", "đơn {d} bao giờ tới", "nhận {d} bị rách", "{d} giao sai màu", "muốn đổi {d} lấy size lớn hơn", "trả lại {d} thì ai chịu phí ship", "{d} còn hàng không", "{d} này có mấy màu", "bảo hành {d} bao lâu", "shipper gọi không được, giao lại {d} giúp",
      "huỷ đơn {d}", "đặt {n} cái {d}", "{d} bao nhiêu tiền vậy shop", "{d} nào tốt mà rẻ", "mua {d} ở đâu uy tín", "có freeship {d} không", "{d} có sale 12/12 không", "mã giảm giá cho {d}", "{d} dùng một tuần đã hư", "nên mua {d} hay {d2}", "đặt cọc trước {d} được không",
      "{d} hàng chính hãng không", "shop ơi {d} có ảnh thật không", "where is my order", "the {de} arrived broken", "can I exchange the {de} for a bigger size", "do you have the {de} in black", "I never received my {de}"]
GH_E = ["jacket", "shoes", "headphones", "backpack", "watch", "blender", "keyboard", "chair", "dress", "phone case"]
GH_HOC = ["viết đoạn văn quảng cáo {d}", "chiến lược marketing cho {d}", "phân tích hành vi người mua {d}", "tả {d} của em", "tính phần trăm giảm giá của {d} từ {n}00 nghìn còn {n}50 nghìn", "thiết kế web bán {d}", "bảng đơn hàng cho shop {d} cần cột gì",
          "quy trình đổi trả hàng vẽ BPMN thế nào", "quyền của người tiêu dùng khi mua {d} bị lỗi theo luật", "chuỗi cung ứng của {d} gồm khâu nào", "nguyên lý hoạt động của {d}", "write a product description for a {de}", "write a complaint letter about a broken {de}",
          "làm khảo sát nhu cầu mua {d} cho môn marketing", "dự báo doanh số {d} bằng hồi quy tuyến tính"]

# ───────────── 4. Điện thoại, máy tính, mạng xã hội trục trặc (lac_de) ─────────────
DT_M = ["điện thoại", "iphone", "samsung", "oppo", "ipad", "laptop", "máy tính bảng", "đồng hồ thông minh", "máy in", "tai nghe bluetooth", "redmi", "vivo"]
DT_L = ["tự tắt nguồn", "sạc không vào", "nóng ran", "bị sọc màn hình", "không lên màn hình", "bị treo logo", "loa rè", "hết bộ nhớ", "không kết nối wifi", "không bắt được sóng", "quên mật khẩu màn hình", "bị ám vàng", "pin tụt nhanh", "rớt nước", "không cài được app",
        "camera bị mờ", "mất vân tay", "bị đơ", "cứ khởi động lại"]
DT = ["{m} {l} là bị gì", "{m} mình {l} sửa sao", "{m} {l} đem đi đâu sửa", "{m} {l} tốn bao nhiêu", "{m} mới mua mà {l}", "sao {m} em {l} hoài vậy ạ", "{m} {l} cứu với", "có nên lên đời {m} không", "{m} cũ bán được mấy triệu", "nên mua {m} nào tầm {n} triệu", "{m} này chơi game có mượt không",
      "thay pin {m} hết bao nhiêu", "thay màn hình {m} chỗ nào rẻ", "{m} xách tay có bảo hành không", "chụp màn hình {m} kiểu gì", "đổi hình nền {m} thế nào", "chuyển danh bạ sang {m} mới", "my {me} won't turn on", "my {me} is so slow", "which {me} should I buy"]
DT_E = ["phone", "iphone", "laptop", "tablet", "printer", "tv", "smart watch"]
MXH_A = ["facebook", "zalo", "tiktok", "instagram", "messenger", "youtube", "telegram", "gmail", "threads"]
MXH = ["quên mật khẩu {a}", "{a} bị khoá nick", "{a} không gửi được ảnh", "sao {a} mình không vào được", "{a} bị hack rồi", "lấy lại nick {a} thế nào", "ẩn bạn bè trên {a} kiểu gì", "{a} đang bị sập hả", "tăng follow {a}", "đổi tên {a} có mất phí không", "chặn người ta trên {a}",
       "ai xem trộm {a} của mình", "tải video {a} không dính logo", "trend {a} hôm nay", "nhạc đang hot trên {a}", "đăng gì lên {a} cho nhiều tim", "tạo {n} nick {a} trên một máy", "xoá {a} vĩnh viễn", "sao {a} không hiện thông báo", "có video nào hay trên {a} không"]
DT_HOC = ["viết app {a} đơn giản bằng Flutter", "{a} dùng cơ sở dữ liệu gì", "thuật toán đề xuất video của {a}", "tác động của {a} tới học sinh", "viết bài nghị luận về nghiện {a}", "{a} kiếm tiền bằng cách nào, phân tích mô hình kinh doanh", "đăng nhập bằng {a} OAuth hoạt động thế nào",
          "dùng API của {a} lấy dữ liệu", "tích hợp đăng nhập {a} vào ASP.NET Core", "vì sao pin lithium tụt nhanh", "nguyên lý màn hình OLED", "cấu tạo của {m}", "hệ điều hành trên {m} quản lý bộ nhớ thế nào", "viết app Android báo khi {m} hết pin", "máy ảo Android bị treo logo khi chạy project",
          "chụp màn hình bằng C# thế nào", "wifi hoạt động ở tầng nào trong mô hình OSI", "bluetooth dùng tần số nào", "cảm biến vân tay hoạt động ra sao", "app của mình bị đơ khi bấm nút, sửa code sao", "thống kê người dùng {a} ở Việt Nam để làm báo cáo", "writing task 2 about {a}",
          "advantages and disadvantages of {a} essay", "how does a {me} battery work", "explain how {a} recommends videos"]

# ───────────── 5. Đi lại, khách sạn, nhà hàng (lac_de) ─────────────
DL_N = ["Đà Lạt", "Nha Trang", "Phú Quốc", "Hà Nội", "Huế", "Đà Nẵng", "Sa Pa", "Vũng Tàu", "Hội An", "Cần Thơ", "Quy Nhơn", "Bangkok", "Seoul", "Singapore", "Phan Thiết", "Ninh Bình"]
DL_K = ["có hồ bơi", "gần biển", "có chỗ đậu xe", "cho mang chó", "gần chợ đêm", "giá dưới {n}00 nghìn", "có bao ăn sáng", "có wifi", "view đẹp", "cho {n} người"]
DL_G = ["sáng mai", "tối thứ sáu", "cuối tuần này", "mùng {n} tết", "ngày {n}", "lúc {n} giờ", "tháng sau", "chiều chủ nhật", "dịp lễ 30/4"]
DLICH = ["tìm khách sạn ở {p} {k}", "mình cần chỗ ở {p} {k}", "khách sạn nào ở {p} {k}", "đặt phòng {p} {g} cho {n} người", "có xe đi {p} {g} không", "vé tàu ra {p} {g} còn không", "vé máy bay đi {p} {g} bao nhiêu", "chuyến nào từ {p} đi {p2} {g}", "đi {p} {n} ngày hết mấy triệu",
         "{p} chơi gì vui", "{p} ăn gì ngon", "quán hải sản ở {p} {k}", "tìm nhà hàng ở {p} {k}", "đặt bàn {n} người {g}", "thuê xe máy ở {p}", "từ {p} qua {p2} đi bằng gì", "{p} {g} có mưa không", "thời tiết {p} {g}", "lịch trình {p} {n} ngày {n} đêm", "gọi taxi ra sân bay {g}",
         "homestay {p} {k}", "đi {p} mùa này đẹp không", "mang gì khi đi {p}", "visa đi {pe} xin ở đâu", "book a hotel in {pe}", "find me a cheap flight to {pe}", "table for {n} tonight", "is there a train to {pe} tomorrow", "what's the weather in {pe} this weekend", "things to do in {pe}"]
DL_E = ["Bangkok", "Seoul", "Singapore", "Tokyo", "Paris", "London", "Da Nang", "Hanoi", "New York", "Sydney"]
DL_HOC2 = ["{p} thuộc vùng kinh tế nào", "đặc điểm khí hậu của {p}", "vì sao {p} mưa nhiều vào cuối năm", "lịch sử hình thành {p}", "điều kiện phát triển du lịch của {p}", "viết đoạn văn giới thiệu {p} bằng tiếng Anh", "phân tích SWOT ngành du lịch {p}", "thiết kế hệ thống đặt phòng khách sạn",
           "viết câu SQL tìm phòng trống theo ngày", "bảng chuyến bay cần những cột nào", "thuật toán tìm đường ngắn nhất từ {p} tới {p2}", "từ vựng tiếng Anh chủ đề nhà hàng", "hội thoại đặt phòng khách sạn bằng tiếng Anh", "dịch: tôi muốn đặt bàn cho {n} người", "xe đi từ {p} đến {p2} với vận tốc {n}0 km/h thì mất mấy giờ",
           "dân số {p} năm 2020", "{p} có di sản nào được UNESCO công nhận", "write a paragraph about your trip to {pe}", "role play booking a hotel in English", "what language do they speak in {pe}", "population of {pe}"]

# ───────────── 6. Sách, phim, nhạc, trò chơi: hỏi mua, mở, tìm (lac_de) ─────────────
SP_S = ["Nhà Giả Kim", "Đắc Nhân Tâm", "Mắt Biếc", "Harry Potter tập {n}", "Conan tập {n}", "One Piece tập {n}", "Doraemon tập {n}", "Tuổi Trẻ Đáng Giá Bao Nhiêu", "Sherlock Holmes", "Dune", "Hoàng Tử Bé", "Cây Cam Ngọt Của Tôi", "Atomic Habits", "The Hobbit"]
SP = ["có bán cuốn {s} không", "mình tìm quyển {s}", "đặt mua {s}", "{s} còn hàng không shop", "{s} bao nhiêu tiền", "mua {s} cũ ở đâu", "tìm giúp cuốn {s} bản bìa cứng", "bán lại {s} giá mấy", "giao {s} về quận {n} được không", "cuốn {s} có tái bản chưa", "cho đặt {n} cuốn {s}", "isbn {n}78{n}345{n}, còn không",
      "do you have {s} in stock", "I'd like to buy {s}", "mở {b} đi", "bật bài {b}", "phát nhạc {b}", "cho nghe {b}", "tìm phim {f} vietsub", "phim {f} chiếu mấy giờ", "rạp nào còn chiếu {f}", "đặt vé xem {f}", "phim {f} có hay không", "tối nay xem gì", "add {b} to my playlist", "play some {b}",
      "what time is {f} on", "vượt màn {n} game này sao", "nick game {n}0 skin giá bao nhiêu", "nạp game bằng thẻ cào", "leo rank mùa này dùng tướng nào", "rủ ai chơi game tối nay", "kể chuyện ma đi", "kể chuyện cười đi", "cho một câu thả thính", "đố vui đi"]
SP_B = ["Lạc Trôi", "nhạc lofi", "nhạc bolero", "nhạc không lời", "Shape of You", "nhạc Trịnh", "jazz", "K-pop", "rap Việt", "nhạc sàn", "bài đang hot"]
SP_F = ["Avengers", "Lật Mặt {n}", "Mai", "Inception", "Parasite", "Conan movie", "Frozen", "Squid Game mùa {n}", "phim kinh dị mới"]
SP_HOC = ["tóm tắt {s}", "ý nghĩa của {s}", "viết bài cảm nhận về {s}", "tác giả của {s} là ai", "bài học rút ra từ {s}", "phân tích nhân vật chính trong {s}", "{s} xuất bản năm nào", "write a book review of {s}", "main theme of {s}", "thiết kế cơ sở dữ liệu cho nhà sách online",
          "mã ISBN có cấu tạo thế nào", "viết hàm kiểm tra ISBN hợp lệ", "viết app nghe nhạc bằng Flutter", "cấu trúc dữ liệu nào hợp cho danh sách phát", "nhạc lofi có giúp tập trung không, có nghiên cứu nào chưa", "phân tích kịch bản phim {f}", "phim {f} nói về vấn đề xã hội gì, để làm bài thuyết trình",
          "viết bài review phim {f} bằng tiếng Anh", "làm game rắn săn mồi bằng Python", "thiết kế màn {n} cho game nhập vai của nhóm", "thuật toán xếp hạng Elo", "truyện cười trong văn học dân gian có đặc điểm gì", "thể loại truyện kinh dị trong văn học", "present perfect trong lời bài hát"]

# ───────────── 7. Hỏi chuyện chính trợ lý, chuyện phiếm (xa_giao) ─────────────
TL_XG = ["bạn do ai tạo ra", "ai làm ra bạn vậy", "bạn sống ở đâu", "bạn mấy tuổi", "sinh nhật bạn ngày nào", "bạn là người hay máy", "bạn có ngủ không", "bạn có biết buồn không", "bạn thích ăn gì", "bạn thích màu gì", "bạn có bạn thân không", "rảnh không nói chuyện chút",
         "bạn có sở thích gì", "bạn quê đâu", "công ty nào làm ra bạn", "bạn có yêu ai chưa", "bạn có mệt không", "bạn ghét gì nhất", "mình gọi bạn là gì", "đặt tên cho bạn nha", "hôm nay của bạn thế nào", "nói gì vui vui đi", "chán quá à", "ở nhà một mình buồn ghê", "tối rồi chưa ngủ hả",
         "em giúp được gì cho anh", "em hỗ trợ anh sao", "anh hỏi em cái này được không", "có ai ở đó không", "alo", "ê bot", "hello em", "chào em nha", "are you a human", "who made you", "how old are you", "where do you live", "do you have any hobbies", "what's your favorite food",
         "do you ever sleep", "are you real", "what should I call you", "I'm bored", "tell me something fun", "how's your day going", "what company built you", "do you have a birthday", "you're funny", "nice talking to you", "I had a long day"]
TL_HOC = ["trí tuệ nhân tạo là gì", "chatbot hoạt động thế nào", "mô hình ngôn ngữ được huấn luyện ra sao", "vì sao máy không có cảm xúc", "bài kiểm tra Turing là gì", "viết đoạn văn về người máy", "AI có thay thế giáo viên không, viết dàn ý", "phân biệt chatbot theo luật và chatbot dùng LLM",
          "ai phát minh ra máy tính", "who invented the computer", "what is the Turing test", "how are language models trained", "tả người bạn thân của em", "viết đoạn văn về sở thích bằng tiếng Anh", "giới thiệu bản thân bằng tiếng Anh", "how to introduce yourself in English", "viết đoạn hội thoại hỏi tuổi bằng tiếng Anh",
          "bạn trả lời dựa vào tài liệu nào", "bạn đọc được file pdf không", "bạn tóm tắt được bao nhiêu trang", "bạn có nhớ câu mình hỏi lúc nãy không", "giấc ngủ có mấy giai đoạn", "vì sao con người thấy buồn chán", "cảm xúc được sinh ra ở đâu trong não"]

# ───────────── 8. Câu học viết giọng thân mật, gõ vội (hoc_tap): giọng bạn bè không được là dấu hiệu của tán gẫu ─────────────
TM_G = ["m ơi ", "bro ", "ê ", "anh ơi ", "em ơi ", "chị ơi ", "má ơi ", "trời ơi ", "bé ơi ", "mày ", "bạn ơi ", "sếp ơi ", "", ""]
TM_C = ["khúc này là sao", "giải hộ t câu này", "bài này làm s v", "chỉ t phần {x} với", "t k hiểu {x}", "{x} là cái j", "mai thi r mà chưa hiểu {x}", "{x} khó vãi", "sao {x} lại ra vậy", "tóm tắt {x} lẹ giùm", "cho xin ví dụ {x}", "check hộ t đoạn {x}", "câu {n} khoanh j", "{x} với {x2} khác j nhau",
        "nhắc lại {x} phát", "t lú {x} quá", "giảng lại {x} đi", "ủa {x} có trong slide nào", "{x} thi có ra không", "cho t xin công thức {x}", "code phần {x} chạy sai r", "làm sao nhớ được {x}", "dịch hộ câu này sang tiếng anh", "deadline {x} tới r, gợi ý hướng làm"]
TM_X = ["đạo hàm", "vòng lặp for", "khoá ngoại", "đệ quy", "câu bị động", "phản ứng oxi hoá khử", "định luật Ohm", "chuẩn hoá 3NF", "thì quá khứ đơn", "tích phân từng phần", "con trỏ", "xác suất có điều kiện", "quy luật giá trị", "ADN", "ma trận nghịch đảo", "JOIN 3 bảng", "tư tưởng Hồ Chí Minh", "đồ thị hàm số",
        "subnet mask", "kế toán kép", "mệnh đề quan hệ", "cân bằng phương trình", "async await", "phép vị tự"]
TM_D = ["", "", " vs", " đi", " ik", " nha", " nhaa", " huhu", " cứu", " :((", " ạ", " với"]


def sinh_15(rng, bien_the, bien_the_anh):
    """Trả về (câu, nhãn, mã nhóm). Không dùng danh sách từ công khai ⇒ nằm trong mau.csv."""
    c, dong = rng.choice, []
    so = lambda: rng.randint(2, 9)

    def mo(v):          # từ điền vào có khi tự nó còn chỗ trống {n}
        return v.format(n=so()) if "{n}" in v else v

    def them(ds, soluong, nhan, ma, dien, bao=0.2):
        anh_ = [m.isascii() for m in ds]
        for _ in range(soluong):
            i = rng.randrange(len(ds))
            x = ds[i].format(n=so(), **{k: mo(c(v)) for k, v in dien.items()})
            dong.append(((bien_the_anh if anh_[i] and " " in ds[i] else bien_the)(x, rng, rng.random() < bao), nhan, f"{ma}{i}"))

    pm = {"t": PM_T, "t2": PM_T, "v": PM_V, "te": PM_E, "te2": PM_E}
    them(PM, 1500, "lac_de", "6p", pm, .35)
    them(PM_HOC, 1100, "hoc_tap", "6P", pm)
    them(NH, 700, "lac_de", "6n", {"x": NH_X}, .35)
    them(VT, 450, "lac_de", "6v", {"x": VT_X}, .35)
    them(VT_2, 450, "lac_de", "6w", {}, .5)
    them(NH_HOC, 900, "hoc_tap", "6N", {}, .5)
    gh = {"d": GH_D, "d2": GH_D, "de": GH_E}
    them(GH, 1100, "lac_de", "6g", gh, .35)
    them(GH_HOC, 800, "hoc_tap", "6G", gh)
    dt = {"m": DT_M, "l": DT_L, "a": MXH_A, "me": DT_E}
    them(DT, 1100, "lac_de", "6d", dt, .35)
    them(MXH, 800, "lac_de", "6m", dt, .35)
    them(DT_HOC, 1200, "hoc_tap", "6D", dt)
    dl = {"p": DL_N, "p2": DL_N, "k": DL_K, "g": DL_G, "pe": DL_E}
    them(DLICH, 1500, "lac_de", "6l", dl, .35)
    them(DL_HOC2, 1100, "hoc_tap", "6L", dl)
    sp = {"s": SP_S, "b": SP_B, "f": SP_F}
    them(SP, 1400, "lac_de", "6s", sp, .35)
    them(SP_HOC, 1200, "hoc_tap", "6S", sp)
    them(TL_XG, 1000, "xa_giao", "6x", {}, .5)
    them(TL_HOC, 700, "hoc_tap", "6X", {}, .5)
    for _ in range(2200):
        i = rng.randrange(len(TM_C))
        x = c(TM_G) + TM_C[i].format(n=rng.randint(1, 40), x=c(TM_X), x2=c(TM_X)) + c(TM_D)
        dong.append((bien_the(x, rng, False), "hoc_tap", f"6t{i}"))
    return dong
