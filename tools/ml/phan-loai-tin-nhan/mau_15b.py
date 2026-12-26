# -*- coding: utf-8 -*-
"""Mẫu câu thêm ở LƯỢT 2 của bản 1.5: chuyện đời thường tiếng Việt, viết kiểu nhắn tin.

Vì sao có tệp này: ở lượt 1, tập khoá 6 cho thấy tin tán gẫu tiếng Việt bị chặn ÍT hơn bản 1.4, vì dữ liệu mới của lượt 1 lệch về tiếng nước ngoài.
Viết sau khi khoá tập 7, chỉ nhìn các tập đã mở (1 – 6). Mỗi nhóm chuyện phiếm đi kèm một nhóm câu HỌC cùng giọng, cùng từ, để mô hình học Ý chứ không coi
"t", "m", "vãi" là dấu hiệu lạc đề: sinh viên hỏi bài cũng nhắn đúng kiểu đó.
"""

TOI = ["t", "tao", "mình", "tui", "em", "tớ", "tôi", "a", "e", "anh", "chị"]
BAN = ["m", "mày", "bà", "ông", "bồ", "cậu", "bạn", "anh", "chị", "c", "ní", "mấy ní", "mn"]
QUA = ["quá", "vãi", "ghê", "dã man", "thật sự", "xỉu", "luôn", "quá trời", "kinh khủng", "hết sức", "muốn xỉu", "vl"]
DUOI = ["", "", "", " ko", " k", " không", " hông", " khum", " nè", " á", " nha", " z", " vậy", " hả", " ha", " đó", " đi", " huhu", " haha", " hic", " =))"]
GOI = ["", "", "", "", "ê ", "ê m ", "nè ", "trời ơi ", "ủa ", "alo ", "bà ơi ", "anh ơi ", "chị ơi ", "mẹ ơi ", "ê bồ ", "ôi "]

# ── 1. Kể chuyện trong ngày, than thở (xa_giao) ──
KE_A = ["mệt", "buồn", "vui", "chán", "đói", "no", "nóng", "lạnh", "stress", "cô đơn", "hạnh phúc", "bực", "nhớ nhà", "đau lưng", "nhức đầu", "tức", "ngại", "sợ", "quê", "phê", "hồi hộp", "lười"]
KE_S = ["nay kẹt xe {q}", "sáng nay dậy trễ", "vừa đi làm về {a} {q}", "đêm qua {t} mất ngủ", "hàng xóm hát karaoke {q}", "con mèo nhà {t} lại phá", "chó nhà {t} đẻ {n} con", "xe {t} thủng lốp giữa đường", "mưa ướt hết đồ rồi",
        "{t} mới nhuộm tóc", "{t} mới cắt tóc ngắn", "{t} tăng {n} ký rồi", "{t} giảm được {n} ký", "sếp {t} khó tính {q}", "đồng nghiệp {t} nói xấu sau lưng", "{t} vừa nghỉ việc", "{t} mới được tăng lương", "cuối tháng hết tiền {q}",
        "{t} đang ở quê", "nhà {t} đang nấu cơm", "{t} vừa chia tay", "{t} thích một người mà không dám nói", "người yêu {t} quên sinh nhật {t}", "{t} với nó cãi nhau nữa rồi", "mẹ {t} giục lấy chồng", "ba {t} mới mua xe",
        "tối nay {t} trực", "{t} dọn nhà cả ngày {a} {q}", "{t} làm bể cái ly", "{t} bị muỗi cắn", "ăn cay {q} đau bụng", "{t} nghiện trà sữa rồi", "điện thoại {t} rớt xuống nước", "{t} trúng thưởng nè", "hôm nay {t} {a} {q}",
        "sao dạo này {t} {a} {q}", "{t} {a} mà không biết nói với ai", "nay trời đẹp {q}", "trời mưa buồn {q}", "cả tuần không gặp ai", "{t} sắp cưới rồi", "đang ngồi cà phê một mình", "{t} mới nhận nuôi một bé mèo", "{t} đi xem bói về",
        "bà ngoại {t} khoẻ rồi", "{t} bị đuổi khỏi phòng trọ", "chủ trọ tăng tiền nhà {q}", "bạn cùng phòng ở dơ {q}", "{t} ngủ quên trên xe buýt", "tắm xong mát {q}", "{t} lỡ tay xoá hết ảnh", "ăn no {q} giờ buồn ngủ"]

# ── 2. Hỏi thăm, rủ rê, trả lời ngắn giữa bạn bè (xa_giao) ──
RU_V = ["ăn lẩu", "ăn ốc", "uống trà sữa", "cà phê", "xem phim", "đi nhậu", "đi bơi", "đá bóng", "leo núi", "đi biển", "đi chợ đêm", "đi hát", "đi gym", "chạy bộ", "đi mua đồ", "đi Đà Lạt", "đi dạo", "ăn bún bò", "ăn kem", "chơi game",
        "đánh cầu lông", "đi chùa", "đi chụp hình", "ăn vặt", "đi phượt", "đi xăm", "ăn khuya", "đi concert", "chơi board game", "đi câu cá"]
RU_K = ["tối nay", "cuối tuần", "mai", "chiều nay", "tí nữa", "thứ bảy", "chủ nhật này", "tuần sau", "trưa nay", "lát nữa", "bữa nào"]
RU = ["{k} {v}", "{k} đi {v} với {t}", "{v} {k}", "rủ thêm ai {v}", "{b} rảnh {k} không", "{k} {b} làm gì", "{b} đang làm gì", "{b} ăn cơm chưa", "{b} ngủ chưa", "{b} về tới nhà chưa", "{b} đâu rồi", "sao {b} không rep", "{b} giận {t} à",
      "{b} khoẻ không", "{b} có người yêu chưa", "{b} thích {v} không", "nhớ {b} {q}", "{b} mặc cái này đẹp {q}", "{b} mua áo này ở đâu", "chở {t} đi {v}", "cho {t} mượn {n} trăm", "{k} qua nhà {t} chơi", "đợi {t} {n} phút", "{t} tới rồi nè",
      "{t} đang trên đường", "{t} bận rồi hẹn bữa khác", "đi trước nha", "{b} nói thật đi", "thôi kệ đi", "ừ sao cũng được", "đùa thôi mà", "{b} hâm à", "thật luôn", "vậy cũng được nữa", "{b} coi story {t} chưa", "nay {b} dễ thương {q}",
      "{t} xin lỗi mà", "đừng giận {t} nữa", "sinh nhật {b} ngày mấy", "{b} thích quà gì", "{b} sợ ma không", "{b} biết nấu ăn không", "ngủ ngon nha {b}", "{b} kể chuyện gì vui đi", "dậy chưa {b}", "{b} thấy {t} thế nào", "gửi {t} tấm hình đi",
      "mặt {b} sao vậy", "{b} khóc hả", "ai chọc {b} vậy", "{b} nói nhỏ thôi", "thôi {t} đi ngủ", "{t} đói bụng quá {b} ơi", "{b} nuôi con gì", "hôm qua {b} đi đâu", "{b} ở quận mấy", "{b} bao nhiêu tuổi"]

# ── 3. Xin lời khuyên ngoài chuyện học (lac_de) ──
DOI_D = ["áo sơ mi", "quần jean", "váy", "son", "kem dưỡng", "nước hoa", "giày cao gót", "túi xách", "đồng hồ", "mắt kính", "nón", "áo dài", "sandal", "áo croptop", "bông tai"]
DOI_M = ["phở", "bún riêu", "cơm tấm", "lẩu thái", "bánh xèo", "gà rán", "sushi", "mì cay", "chè", "ốc hút", "nem chua", "bánh tráng trộn", "cháo lòng", "hủ tiếu", "bò kho"]
DOI = ["da {a2} dùng {d} nào", "{d} này phối với gì đẹp", "mặc {d} đi đám cưới được không", "mặt tròn để tóc gì", "nhuộm màu gì cho sáng da", "nấu {f} sao cho ngon", "{f} ở đâu ngon", "ăn {f} có mập không", "cách ướp thịt nướng", "crush seen không rep",
       "làm sao để crush để ý", "người yêu cũ nhắn lại thì sao", "bị bồ đá thì làm gì", "có nên quay lại không", "yêu xa có bền không", "tặng gì cho bạn gái", "tặng quà gì cho mẹ", "mèo bỏ ăn phải làm sao", "chó con bị tiêu chảy", "mèo cắn dây điện hoài",
       "cách tắm cho mèo", "trồng cây gì trong phòng", "đuổi muỗi kiểu gì", "đuổi chuột trong nhà", "tẩy vết cà phê trên áo", "giặt gấu bông sao", "quần áo ra màu làm sao", "tủ lạnh có mùi hôi", "bồn rửa bị nghẹt", "đau răng uống gì", "ngủ không được làm sao",
       "giảm mỡ bụng", "tập gì cho to vai", "uống gì giải rượu", "nay mặc gì đi chơi", "đặt tên con gái gì hay", "cung bọ cạp hợp cung nào", "nằm mơ thấy rắn đánh con gì", "coi ngày cưới giùm", "xăm hình gì nhỏ xinh", "xem tướng tay giùm",
       "thuê phòng trọ {n} triệu quận {n}", "xin nghỉ việc nói sao với sếp", "sếp la hoài phải làm sao", "đồng nghiệp mượn tiền không trả", "hàng xóm ồn quá phải làm sao", "đòi nợ bạn thân sao cho khéo", "mượn xe {t} được không", "xe không đề được",
       "thay nhớt xe tay ga", "bao lâu đổ xăng một lần", "tối nay đội nào đá", "đội {n} hôm qua thắng không", "mbappe đá cho đội nào", "tuyển việt nam đá mấy giờ", "kèo tối nay sao", "tướng này build đồ gì", "map này leo sao", "nạp thẻ chưa vào game",
       "phim nào hay trên netflix", "bộ phim này tập mấy rồi", "ca sĩ này có bồ chưa", "drama mới có gì", "vụ đó sao rồi kể nghe", "giá xăng nay bao nhiêu", "vàng nay lên chưa", "mai có mưa không", "ngoài đường kẹt không", "shop nào bán {d} rẻ", "{d} này bao nhiêu",
       "còn size {n} không", "order {f} về ăn đi", "cho xin công thức {f}", "ship {f} tới quận {n}", "đặt {n} phần {f}"]
DOI_A2 = ["dầu", "khô", "nhạy cảm", "mụn", "ngăm", "hỗn hợp"]

# ── 4. Hỏi bài bằng ĐÚNG giọng đó (hoc_tap) ──
BAI = ["đạo hàm", "tích phân", "ma trận", "con trỏ", "đệ quy", "khoá ngoại", "thì hiện tại hoàn thành", "câu bị động", "định luật ôm", "cân bằng phương trình", "xác suất", "phép nhân ma trận", "vòng lặp for", "danh sách liên kết", "mệnh đề quan hệ",
       "tư tưởng hồ chí minh", "quy luật giá trị", "adn", "nguyên phân", "chuẩn hoá csdl", "mô hình osi", "địa chỉ ip", "kế thừa trong java", "hàm băm", "khử gauss", "giới hạn", "số phức", "phân tích swot", "cung cầu", "async await"]
HOI = ["{b} ơi {x} là gì {z}", "{t} không hiểu {x} {q}", "giải thích {x} dễ hiểu đi {b}", "mai thi rồi mà {t} chưa hiểu {x}", "{x} khó {q} chỉ {t} với", "ê {x} làm sao", "cho {t} ví dụ {x} đi", "sao {x} lại ra vậy", "{t} làm {x} sai hoài, coi giùm",
       "cứu {t} bài {x} với", "{x} học sao cho nhanh nhớ", "tóm tắt {x} giùm {t}", "{b} giải bài {x} này giúp {t}", "thầy giảng {x} nhanh {q} {t} không kịp", "{x} với {x2} khác nhau chỗ nào {z}", "nay học {x} mà rối {q}, giải thích lại đi",
       "{x} dùng để làm gì {z}", "công thức {x} là gì {z}", "cho {t} {n} câu trắc nghiệm {x}", "{t} đang ôn {x}, hỏi {t} vài câu đi", "bước tiếp theo của {x} là gì", "chỗ này {x} áp dụng sao {b}", "deadline {x} tối nay, gợi ý hướng làm đi",
       "lỗi {x} này sửa sao {b}", "{x} có hay ra thi không, trọng tâm là gì", "học trước quên sau {x} {q}, có mẹo nào không", "{t} bí câu {x} này rồi", "đọc slide {x} mà không hiểu gì luôn, tóm ý chính đi", "vì sao cần {x} {z}", "{x} nè, làm từng bước cho {t} coi"]
HOI_Z = ["", "", "", "z", "vậy", "á", "ta", "nhỉ", "dạ", "ạ"]


def sinh_15b(rng, bien_the):
    """Trả về (câu, nhãn, mã nhóm). Nhóm = mẫu câu, để kiểm định chéo không để cùng một mẫu nằm ở hai phía."""
    c, dong = rng.choice, []

    def tron(ds, soluong, nhan, ma, goi, duoi, bao):
        for _ in range(soluong):
            i = rng.randrange(len(ds))
            t = c(TOI)
            x = ds[i].format(t=t, b=c(BAN), q=c(QUA), a=c(KE_A), n=rng.randint(2, 9), v=c(RU_V), k=c(RU_K), d=c(DOI_D), f=c(DOI_M), a2=c(DOI_A2), x=c(BAI), x2=c(BAI), z=c(HOI_Z))
            x = (c(GOI) if goi else "") + x + (c(DUOI) if duoi else "")
            if rng.random() < .12 and " " in x:              # nhắn làm hai dòng như người ta hay làm
                tu = x.split(" ")
                j = rng.randint(1, len(tu) - 1)
                x = " ".join(tu[:j]) + "\n" + " ".join(tu[j:])
            dong.append((bien_the(x.strip(), rng, rng.random() < bao), nhan, f"{ma}{i}"))

    tron(KE_S, 2600, "xa_giao", "7k", True, True, .25)
    tron(RU, 2600, "xa_giao", "7r", True, True, .25)
    tron(DOI, 2600, "lac_de", "7d", True, True, .25)
    tron(HOI, 3200, "hoc_tap", "7H", True, False, .25)
    return dong
