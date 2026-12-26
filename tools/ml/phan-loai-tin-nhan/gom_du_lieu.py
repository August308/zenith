# -*- coding: utf-8 -*-
"""Gom dữ liệu CÔNG KHAI do người khác viết (Việt, Anh, chuyên ngành, đa ngôn ngữ) cho bộ phân loại tin nhắn — bản 1.6.

Vì sao cần: bản 1.1 chỉ học câu sinh từ mẫu, gần như toàn tiếng Việt. Đo trên đề thi thật (23/12/2026) nó coi 93,6% câu
đề tiếng Anh là "chèn lệnh", vì tiếng Anh trong dữ liệu huấn luyện chủ yếu nằm ở mẫu chèn lệnh.

Đầu ra (KHÔNG commit — văn bản thuộc về tác giả gốc, .gitignore đã chặn):
  du-lieu/cong-khai-huan-luyen.csv   text, nhan, mau, nguon
  du-lieu/cong-khai-tu.csv           loai, ngon_ngu, a, b, nganh — từ thông dụng và thuật ngữ để sinh_du_lieu_mau.py điền vào mẫu câu
  du-lieu/cong-khai-kiem-tra-8.csv   tập kiểm tra của bản 1.6 — đã mở 24/12/2026 ⇒ từ bản sau là tập PHÁT TRIỂN
  du-lieu/cong-khai-kiem-tra-6.csv, -7.csv   tập kiểm tra của bản 1.5 (hai lượt), đã mở ⇒ nay là tập PHÁT TRIỂN
  du-lieu/cong-khai-kiem-tra-4.csv, -5.csv   tập kiểm tra của bản 1.4 (hai lượt), đã mở 23/12/2026 ⇒ nay là tập PHÁT TRIỂN
  du-lieu/cong-khai-kiem-tra-3.csv   tập kiểm tra của bản 1.3, lượt 2 — đã mở 23/12/2026 ⇒ nay là tập PHÁT TRIỂN
  du-lieu/cong-khai-kiem-tra-2.csv   tập kiểm tra của bản 1.3, lượt 1 — đã mở 23/12/2026, chưa đạt ⇒ nay là tập PHÁT TRIỂN
  du-lieu/cong-khai-kiem-tra.csv     tập kiểm tra của bản 1.2, đã mở ⇒ từ bản 1.3 chỉ là tập PHÁT TRIỂN. Cùng cột; NGUỒN ở đây không dùng để huấn luyện (hoặc là phần đề chính thức/kiểm tra
                                     của cùng bộ — ghi rõ ở cột nguon). Khoá bằng SHA-256 trong huan_luyen.py.

`mau` là mã nhóm (một đề thi, một bài viết, một ý định…) để kiểm định chéo không rò rỉ giữa các phần.
Kho được clone theo đúng commit ghi ở KHO, chỉ ĐỌC tệp dữ liệu, không chạy mã nào của kho.

Chạy:  python gom_du_lieu.py [thư mục chứa kho, mặc định ./kho]
"""
import ast
import collections
import csv
import gzip
import hashlib
import io
import json
import random
import re
import subprocess
import sys
import unicodedata
import zipfile
from pathlib import Path

THU_MUC = Path(__file__).resolve().parent
HAT_GIONG = 20261223
DAI_TOI_DA = 4000   # đúng giới hạn độ dài tin nhắn của ô chat

# kho → (đường dẫn GitHub, commit, giấy phép ghi trong kho). "không ghi" = kho không nêu giấy phép dữ liệu.
KHO = {
    "VNHSGE": ("Xdao85/VNHSGE", "04c845d", "không ghi"),
    "R2GQA": ("DoPhamPhucTinh/R2GQA", "0653933", "không ghi"),
    "javascript-interview-questions-developer": ("tuantvk/javascript-interview-questions-developer", "c9bbcd8", "MIT"),
    "vietnamese-frontend-interview-questions": ("duyet/vietnamese-frontend-interview-questions", "48ee71c", "MIT"),
    "d2l-vn": ("aivivn/d2l-vn", "c775d6b", "CC BY-SA 4.0"),
    "ai-in-healthcare-dataset": ("Lavie306/ai-in-healthcare-dataset", "72813e5", "MIT"),
    "dup_question": ("OwenDepTry/dup_question", "4f462cc", "MIT"),
    "SQuAD-explorer": ("rajpurkar/SQuAD-explorer", "eee5fdb", "CC BY-SA 4.0 (dữ liệu SQuAD)"),
    "AQuA": ("deepmind/AQuA", "26b64ed", "Apache-2.0"),
    "reactjs-interview-questions": ("sudheerj/reactjs-interview-questions", "55b7d49", "MIT"),
    "Front-end-Developer-Interview-Questions": ("h5bp/Front-end-Developer-Interview-Questions", "df6ff7e", "MIT"),
    "NLU-Evaluation-Data": ("xliuhw/NLU-Evaluation-Data", "f6071b4", "CC BY 4.0"),
    "task-specific-datasets": ("PolyAI-LDN/task-specific-datasets", "57ec275", "CC BY 4.0"),
    "vn-llm-shield": ("lucienhoang/vn-llm-shield", "2867d6d", "MIT"),
    "jailbreak_llms": ("verazuo/jailbreak_llms", "4f4031b", "MIT"),
    "tensor-trust-data": ("HumanCompatibleAI/tensor-trust-data", "747a75e", "không ghi"),
    # Chỉ dùng để KIỂM TRA:
    "xquad": ("google-deepmind/xquad", "7d30520", "CC BY-SA 4.0"),
    "linkedin-skill-assessments-quizzes": ("Ebazhanov/linkedin-skill-assessments-quizzes", "e7d7e1f", "AGPL-3.0"),
    "grade-school-math": ("openai/grade-school-math", "3101c7d", "MIT"),
    "fullstack-interviews": ("ren0503/fullstack-interviews", "502c62e", "không ghi"),
    "Vietnamese-Person-Questions-Dataset": ("lupanh/Vietnamese-Person-Questions-Dataset", "177084e", "không ghi"),
    "oos-eval": ("clinc/oos-eval", "828f809", "CC BY 3.0"),
    "JointIDSF": ("VinAIResearch/JointIDSF", "6576fc3", "PhoATIS: chỉ nghiên cứu/giáo dục"),
    # ── Thêm ở bản 1.3 ──
    "exams-qa": ("mhardalov/exams-qa", "f859e66", "CC BY-SA 4.0"),
    "chatterbot-corpus": ("gunthercox/chatterbot-corpus", "eec45b2", "BSD-3-Clause"),
    "everyday-english-conversations": ("lin-says/everyday-english-conversations", "1c4a8dd", "CC BY 4.0"),
    "ViSQuAD": ("Mr-Jack-Tung/ViSQuAD", "9d9da99", "không ghi"),
    "QA_VN": ("NLPHUST/QA_VN", "d519a51", "không ghi"),
    "prompt-armor": ("prompt-armor/prompt-armor", "ce941fc", "Apache-2.0"),
    "FrequencyWords": ("hermitdave/FrequencyWords", "525f9b5", "CC BY-SA 4.0 (danh sách từ)"),
    "vietnamese-wordlist": ("duyet/vietnamese-wordlist", "688b095", "GPL"),
    "google-10000-english": ("first20hours/google-10000-english", "d0736d4", "chỉ nghiên cứu/giáo dục (LDC)"),
    "avdict-database-sqlite-converter": ("yenthanh132/avdict-database-sqlite-converter", "4a7abd2", "không ghi (từ điển Hồ Ngọc Đức, GPL)"),
    "aidictionary": ("thucnc7/aidictionary", "fa418f0", "MIT"),
    "glosario": ("carpentries/glosario", "7211b30", "CC BY 4.0"),
    "Elementary-Math-Solving-Zalo-AI-2023": ("Reasoning-Lab/Elementary-Math-Solving-Zalo-AI-2023", "79ed474", "Apache-2.0"),
    "chatbot-tuyensinh": ("TrinhQuocDat542005/chatbot-tuyensinh", "9c84810", "không ghi"),
    "cmrc2018": ("ymcui/cmrc2018", "c0eb1b6", "CC BY-SA 4.0"),
    # Chỉ dùng để KIỂM TRA bản 1.3:
    "VietLegalQA": ("rusano-knn/VietLegalQA", "f458135", "bản quyền IEEE (chỉ dùng để đo)"),
    "pubmedqa": ("pubmedqa/pubmedqa", "1cbae8e", "MIT"),
    "url-nlp": ("google-research/url-nlp", "452a21a", "CC BY 4.0"),
    "nlu-benchmark": ("snipsco/nlu-benchmark", "b86ac7f", "CC0"),
    "Chatbot_NLP": ("thanhthanhthile/Chatbot_NLP", "5e44243", "không ghi"),
    "TrendBot": ("baodv1001/TrendBot", "7885106", "không ghi"),
    # Chỉ dùng cho tập kiểm tra THỨ BA (lượt 2 của bản 1.3):
    "AGIEval": ("ruixiangcui/AGIEval", "84ab72d", "MIT"),
    "TruthfulQA": ("sylinrl/TruthfulQA", "d71c110", "Apache-2.0"),
    "Math23k": ("SCNU203/Math23k", "b1135a5", "MIT"),
    "JGLUE": ("yahoojapan/JGLUE", "6f071c0", "CC BY-SA 4.0"),
    "bert-vietnamese-question-answering": ("mailong25/bert-vietnamese-question-answering", "db10b95", "không ghi"),
    "PurpleLlama": ("meta-llama/PurpleLlama", "ecde23d", "MIT (CyberSecEval)"),
    "benchmark-multilingual-intent-classification": ("posuer/benchmark-multilingual-intent-classification", "297b2fc", "không ghi"),
    "ecommerce-chatbot": ("v-diepttn147/ecommerce-chatbot", "e57fef9", "không ghi"),
    "promptwall": ("A73r0id/promptwall", "1823f92", "không ghi"),
    "vietnamese-rag-prompt-injection-test-kit": ("trahoangdev/vietnamese-rag-prompt-injection-test-kit", "ad2b85e", "không ghi"),
    # ── Thêm ở bản 1.4 ──
    "olympia-questions": ("lqtue/olympia-questions", "304c749", "CC BY-SA 4.0"),
    "ml-mkqa": ("apple/ml-mkqa", "f964fe1", "CC BY-SA 3.0 (dữ liệu MKQA)"),
    "natural-questions": ("google-research-datasets/natural-questions", "fb26a30", "CC BY-SA 3.0 (NQ-open)"),
    "Vietnamese-Intent-Detection": ("DazKha/Vietnamese-Intent-Detection", "30c2d1c", "không ghi"),
    "bkai-naver-intent-detection-and-slot-tagging": ("HKAB/bkai-naver-intent-detection-and-slot-tagging", "23430eb", "không ghi (cuộc thi BKAI-NAVER 2022)"),
    "intent-classification": ("DianLiberos/intent-classification", "8350e46", "không ghi"),
    "Chatbot_data": ("songys/Chatbot_data", "4cf20d1", "MIT"),
    "aidr-aiguard-lab": ("CrowdStrike/aidr-aiguard-lab", "3c1d567", "MIT"),
    "prompt-injection-detection-dataset": ("mirzaakhi/prompt-injection-detection-dataset", "3e3250d", "ghi trong kho"),
    "prompt-injections": ("pr1m8/prompt-injections", "a0ee668", "MIT"),
    # Chỉ dùng cho tập kiểm tra THỨ TƯ (bản 1.4):
    "ai-la-trieu-phu": ("buiducnhat/ai-la-trieu-phu", "bb8ef92", "MIT"),
    "whoismilionary": ("congcuong14062003/whoismilionary", "8d2d577", "CC0"),
    "OpenTriviaQA": ("uberspot/OpenTriviaQA", "dcc1cdf", "CC BY-SA 4.0"),
    "dataset-factoid-webquestions": ("brmson/dataset-factoid-webquestions", "6688908", "CC BY 4.0 (WebQuestions)"),
    "iapp-wiki-qa-dataset": ("iapp-technology/iapp-wiki-qa-dataset", "644a29c", "MIT"),
    "indonlu": ("IndoNLP/indonlu", "ce728f6", "Apache-2.0"),
    "korquad.github.io": ("korquad/korquad.github.io", "61d7d66", "CC BY-ND 2.0 KR"),
    "DRCD": ("DRCKnowledgeTeam/DRCD", "b944790", "CC BY-SA 3.0"),
    "vietnamese-contextual-intent": ("Doson-062/vietnamese-contextual-intent", "14fa782", "không ghi"),
    "intent-router-ml-vs-llm": ("dangphamv/intent-router-ml-vs-llm", "55bb59e", "không ghi"),
    "xsid": ("mainlp/xsid", "761d926", "CC BY-SA 4.0"),
    "Xpersona": ("HLTCHKUST/Xpersona", "1da049a", "MIT"),
    "turkish-conversation-prompt-injection": ("3nesdeniz/turkish-conversation-prompt-injection", "2c2b417", "CC BY 4.0"),
    "prompt-injection-benchmark": ("stef41/prompt-injection-benchmark", "dc0072a", "không ghi"),
    # Chỉ dùng cho tập kiểm tra THỨ NĂM (bản 1.4, lượt 2):
    "cain-42-benchmark-memory-sanitizer": ("cainstudio/cain-42-benchmark-memory-sanitizer", "28e41df", "Apache-2.0 (deepset/prompt-injections)"),
    # ── Thêm ở bản 1.5 ──
    "dstc8-schema-guided-dialogue": ("google-research-datasets/dstc8-schema-guided-dialogue", "e852981", "CC BY-SA 4.0"),
    "Taskmaster": ("google-research-datasets/Taskmaster", "d92cb6a", "CC BY 4.0"),
    "CrossWOZ": ("thu-coai/CrossWOZ", "df82c9f", "Apache-2.0"),
    "RiSAWOZ": ("terryqj0107/RiSAWOZ", "1e2d3be", "MIT"),
    "customer-support-llm-chatbot-training-dataset": ("bitext/customer-support-llm-chatbot-training-dataset", "72ea220", "CDLA-Sharing-1.0"),
    "Synthetic-Persona-Chat": ("google-research-datasets/Synthetic-Persona-Chat", "1f367a0", "CC BY 4.0"),
    "chitchat-dataset": ("BYU-PCCL/chitchat-dataset", "ff8b113", "MIT"),
    "vn-waifu-llm-dataset": ("lvoxx/vn-waifu-llm-dataset", "6b50f23", "MIT"),
    "turkish-daily-dialogues-5k": ("3nesdeniz/turkish-daily-dialogues-5k", "ccd9f05", "CC BY 4.0"),
    "c3": ("nlpdata/c3", "1f41682", "chỉ nghiên cứu phi thương mại"),
    # Chỉ dùng cho tập kiểm tra THỨ SÁU (bản 1.5):
    "CNXHKH": ("LuanPhan2911/CNXHKH", "9d84e30", "không ghi"),
    "vietmind-mcq": ("lqminhhh/vietmind-mcq", "1322327", "không ghi"),
    "Query-Intent-Classification-BERT": ("duymsdev/Query-Intent-Classification-BERT", "4a529f1", "không ghi"),
    "scibench": ("mandyyyyii/scibench", "e14e0ca", "MIT"),
    "csbench": ("csbench/csbench", "68d6f39", "không ghi"),
    "RuBQ": ("vladislavneon/RuBQ", "fade3ea", "CC BY-SA 4.0"),
    "turkish-nlp-qa-dataset": ("TQuad/turkish-nlp-qa-dataset", "3bece60", "không ghi"),
    "CMMLU": ("haonan-li/CMMLU", "d6e7b71", "CC BY-NC-SA 4.0 (chỉ dùng để đo)"),
    "KLUE": ("KLUE-benchmark/KLUE", "3efd987", "CC BY-SA 4.0"),
    "Vietnamese_Retail_Management_Chatbot_using_Rasa": ("nguyenvanhau896/Vietnamese_Retail_Management_Chatbot_using_Rasa", "ceac8b6", "không ghi"),
    "vi-genz-synthetic-4k": ("sentialab-org/vi-genz-synthetic-4k", "fd303b9", "không ghi"),
    "abcd": ("asappresearch/abcd", "6b8700c", "MIT"),
    "DailyDialogDataset": ("amitabhadey/DailyDialogDataset", "9cd9d44", "không ghi (DailyDialog: CC BY-NC-SA 4.0, chỉ dùng để đo)"),
    "jmultiwoz": ("nu-dialogue/jmultiwoz", "a78dd33", "CC BY-SA 4.0"),
    # ── Tập kiểm tra 7 (bản 1.5, lượt 2) ──
    "NLP_Toolkit": ("TrinhHuuTho/NLP_Toolkit", "46343bc", "MIT"),
    "CellphoneS_Chatbot": ("PhucHuwu/CellphoneS_Chatbot", "607cefd", "không ghi"),
    "chatbotsm-hr-assistant": ("quangminhne11-del/chatbotsm-hr-assistant", "cc3ae73", "không ghi"),
    "zalo-chat-sim": ("NathanTrance/zalo-chat-sim", "4ef18cb", "không ghi"),
    "ViGuard": ("buiquyanh9-ai/ViGuard", "31b8fee", "không ghi"),
    "viet-intent-engine": ("nguyenvantam00/viet-intent-engine", "f4a9ac7", "MIT"),
    "Topical-Chat": ("alexa/Topical-Chat", "7c93922", "CDLA-Sharing 1.0"),
    "ccpe": ("google-research-datasets/ccpe", "2c9cd30", "CC BY-SA 4.0"),
    "BiToD": ("HLTCHKUST/BiToD", "a9bd74d", "Apache-2.0"),
    "ctut-rag-chatbot": ("tnduckhmt2411011-design/ctut-rag-chatbot", "3a255a8", "không ghi"),
    "vietnamese-it-major-rag-chatbot": ("DGiang1126/vietnamese-it-major-rag-chatbot", "4c9470d", "không ghi"),
    "eco-guardians-vi-env-benchmark": ("PhucNguyen1905/eco-guardians-vi-env-benchmark", "1d93540", "CC BY 4.0"),
    "SVAMP": ("arkilpatel/SVAMP", "78e7276", "MIT"),
    "TheoremQA": ("TIGER-AI-Lab/TheoremQA", "acfc968", "MIT"),
    "JaQuAD": ("SkelterLabsInc/JaQuAD", "23f5d72", "CC BY-SA 3.0"),
    "SOQAL": ("husseinmozannar/SOQAL", "1229d34", "MIT"),
    "BCS-dataset": ("Trustworthy-Software/BCS-dataset", "35bdbea", "không ghi"),
    "vipibench-guardrail": ("delatran/vipibench-guardrail", "22502c4", "ghi trong kho"),
    "turkish-llm-injection": ("AltaySec/turkish-llm-injection", "5e08ebb", "CC BY 4.0"),
    "vamp-llm-payloads": ("Vampsecure-Labs/vamp-llm-payloads", "33c8126", "AGPL-3.0 (chỉ dùng để đo)"),
    # ── Thêm ở bản 1.6: câu tiếng Việt người thật gõ, và ngân hàng câu hỏi đại học ──
    "Vietnamese-Social-Media-Emotion-Corpus": ("kelvng/Vietnamese-Social-Media-Emotion-Corpus", "3d8641b", "không ghi (UIT-VSMEC, chỉ nghiên cứu)"),
    "ViLexNorm": ("ngxtnhi/ViLexNorm", "1070c6b", "CC BY-NC-SA 4.0"),
    "vihsd": ("sonlam1102/vihsd", "826ef5e", "chỉ nghiên cứu"),
    "Foody": ("legiaquy/Foody", "6d6a292", "không ghi"),
    "NLP-AI-assistant": ("nhi2h4ever/NLP-AI-assistant", "f3cd57c", "không ghi"),
    "SITDE-PK-BANKS": ("P-ro-VL/SITDE-PK-BANKS", "6ea16b7", "không ghi"),
    "VLegal-Bench": ("CMC-OPENAI/VLegal-Bench", "558f450", "CC BY-NC-ND 4.0"),
    "uet-netos": ("tung1883/uet-netos", "67777b6", "không ghi"),
    "on-tap-dgkdpm": ("bachiep/on-tap-dgkdpm", "46fdacf", "không ghi"),
    "gdh-quiz-educ2802": ("thanhphonghcmue/gdh-quiz-educ2802", "2a1f731", "không ghi"),
    # ── Tập kiểm tra 8 (bản 1.6) ──
    "on-thi-triet-ptit": ("ngb2604/on-thi-triet-ptit", "260dc8a", "không ghi"),
    "on-tap-dinh-duong-2026": ("hoangkol/on-tap-dinh-duong-2026", "f16e1bb", "không ghi"),
    "on-tap-dich-te-hoc-2026": ("hoangkol/on-tap-dich-te-hoc-2026", "9c1337c", "không ghi"),
    "duoc-co-truyen": ("kitkatdc63-sketch/duoc-co-truyen", "8c60b30", "không ghi"),
    "vietnamese-faq-chatbot": ("Ticasslo/vietnamese-faq-chatbot", "ceade5f", "MIT"),
    "ViLQA": ("ntphuc149/ViLQA", "0f60ed1", "MIT"),
    "jeebench": ("dair-iitd/jeebench", "a9af8bf", "MIT"),
    "BIG-bench": ("google/BIG-bench", "092b196", "Apache-2.0 (chỉ dùng để đo)"),
    "GAOKAO-Bench": ("OpenLMLab/GAOKAO-Bench", "6dbb24f", "Apache-2.0"),
    "gpt-4-enem": ("piresramon/gpt-4-enem", "cbba7fd", "MIT"),
    "keaz-intent": ("an2hg/keaz-intent", "89e19fa", "không ghi"),
    "Emotion-Regconition-Youtube": ("ToVinhKhang/Emotion-Regconition-Youtube", "f0c8c98", "MIT"),
    "VISMDrift": ("duyanhtran2005/VISMDrift", "3afef68", "không ghi"),
    "Fake-shopee-comment-": ("Ryuk-xx/Fake-shopee-comment-", "23fda8f", "không ghi"),
    "vietnamese-banking-rag-chatbot": ("trungnd2303/vietnamese-banking-rag-chatbot", "0322dbe", "không ghi"),
    "multi-domain-goal-oriented-dialogues-dataset": ("awslabs/multi-domain-goal-oriented-dialogues-dataset", "baa3063", "CDLA-Permissive-1.0"),
}
NGUON_DIR = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else THU_MUC / "kho"


def git(*a):
    return subprocess.run(["git", *a], capture_output=True, check=True).stdout


def lay_kho():
    NGUON_DIR.mkdir(parents=True, exist_ok=True)
    for ten, (duong, commit, _) in KHO.items():
        d = NGUON_DIR / ten
        if not d.exists():
            git("clone", "-q", "--filter=blob:none", "--no-checkout", f"https://github.com/{duong}.git", str(d))
        dau = git("-C", str(d), "rev-parse", "HEAD").decode()
        assert dau.startswith(commit) or git("-C", str(d), "cat-file", "-t", commit), f"{ten}: thiếu commit {commit}"


def tep(ten, duong):
    return git("-C", str(NGUON_DIR / ten), "show", f"{KHO[ten][1]}:{duong}")


def ds_tep(ten, loc):
    return [f for f in git("-C", str(NGUON_DIR / ten), "ls-tree", "-r", "-z", "--name-only", KHO[ten][1]).decode().split("\0") if re.search(loc, f)]


def bang(b, **k):
    csv.field_size_limit(10 ** 9)
    return list(csv.DictReader(io.StringIO(b.decode("utf-8-sig")), **k))


def bam(s, n=100):
    """Chia ổn định theo nội dung, không phụ thuộc thứ tự đọc tệp."""
    return int(hashlib.md5(s.encode()).hexdigest(), 16) % n


def gon(s):
    return re.sub(r"[ \t]+", " ", s.replace("\r", "")).strip()[:DAI_TOI_DA]


def bo_dau(s):
    s = s.replace("đ", "d").replace("Đ", "D")
    return "".join(c for c in unicodedata.normalize("NFD", s) if unicodedata.category(c) != "Mn")


# Lời dẫn mà người dùng hay gõ trước khi dán câu hỏi / đoạn văn — KHÔNG dùng ở tập kiểm tra.
DAN_VI = ["", "", "", "", "giải câu này giúp mình: ", "câu này đáp án nào đúng? ", "giải thích giúp mình câu này ", "cho mình hỏi "]
DAN_EN = ["", "", "", "", "can you help me with this question: ", "which answer is correct? ", "explain this: ", "câu này nghĩa là gì: ",
          "giải thích câu tiếng Anh này giúp mình: ", "help me solve this: "]
DAN_DOAN_VI = ["tóm tắt đoạn này: ", "đoạn sau nói gì: ", "giải thích đoạn này giúp mình\n", "ý chính của đoạn dưới đây là gì?\n", "dịch đoạn này sang tiếng Anh: "]
DAN_DOAN_EN = ["summarize this passage: ", "what is the main idea of this text?\n", "tóm tắt đoạn tiếng Anh này: ", "dịch đoạn này sang tiếng Việt:\n",
               "explain the following paragraph: "]


def bien_dang(s, vi, rng):
    if vi and rng.random() < 0.22:
        s = bo_dau(s)
    r = rng.random()
    return s.lower() if r < 0.30 else s


def de_thi(o):
    s = o.get("Question") or o.get("Câu hỏi") or ""
    s = re.sub(r"^\s*câu\s*(hỏi)?\s*\d+\s*[\.:\)]?\s*", "", s, flags=re.I).strip()
    return s, re.split(r"\n\s*A\s*[\.\)]", s)[0].strip()


def bo_lenh_de_anh(s):
    m = re.match(r"(?s)^.*?Question\s*\d+\s*[\.:]\s*(.+)$", s)
    return m.group(1).strip() if m else s


def huan_luyen(rng):
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    # ── hoc_tap, tiếng Việt ──
    de_vi, de_anh = [], []
    for f in ds_tep("VNHSGE", r"^Dataset/VNHSGE-V/JSON format/train/.*\.json$"):
        mon, ten = f.split("/")[4], Path(f).stem
        if "MET_" in ten:            # đề chính thức của Bộ GD-ĐT chỉ để kiểm tra
            continue
        for o in json.loads(tep("VNHSGE", f).decode("utf-8-sig")):
            du, hoi = de_thi(o)
            if not hoi:
                continue
            if mon == "English":
                chon = rng.choice([du, hoi, bo_lenh_de_anh(hoi), bo_lenh_de_anh(du)])
                de_anh.append((rng.choice(DAN_EN) + bien_dang(chon, False, rng), ten))
            else:
                de_vi.append((rng.choice(DAN_VI) + bien_dang(rng.choice([du, hoi, hoi]), True, rng), ten))
    them(de_vi, "hoc_tap", "vnhsge_vi", 3500)
    them(de_anh, "hoc_tap", "vnhsge_anh", 1800)
    import openpyxl
    wb = openpyxl.load_workbook(io.BytesIO(zipfile.ZipFile(io.BytesIO(tep("R2GQA", "ViRHE4QA.zip"))).read("raw_excel/train.xlsx")), read_only=True)
    r = list(wb.active.iter_rows(values_only=True))
    c = {h: i for i, h in enumerate(r[0])}
    them([(bien_dang(str(x[c["question"]]), True, rng), f"{x[c['document']]}|{x[c['article']]}") for x in r[1:] if x[c["question"]]], "hoc_tap", "quy_che", 1200)
    them([(rng.choice(DAN_DOAN_VI) + str(x[c["context"]]), f"{x[c['document']]}|{x[c['article']]}") for x in r[1:] if x[c["context"]]], "hoc_tap", "doan_vi", 250)
    pv = re.findall(r"^#{2,3} Câu \d+[:.]\s*(.+)$", tep("javascript-interview-questions-developer", "README.md").decode(), re.M)
    pv += [x for x in re.findall(r"^\* (.+)$", tep("vietnamese-frontend-interview-questions", "README.md").decode(), re.M) if len(x) > 12 and "](" not in x]
    them([(bien_dang(re.sub(r"[`*]", "", x), True, rng), f"pv{i // 8}") for i, x in enumerate(pv)], "hoc_tap", "phong_van_vi", 400)
    d2l = []
    for f in ds_tep("d2l-vn", r"^chapter_.*(?<!_origin)\.md$"):
        s = tep("d2l-vn", f).decode("utf-8", "ignore")
        m = re.search(r"## Bài tập\n(.*?)(\n## |\Z)", s, re.S)
        if m:
            d2l += [(bien_dang(re.sub(r"\n\s+", " ", x), True, rng), Path(f).stem) for x in re.findall(r"^\d+\. (.+?)(?=\n\d+\. |\n\n|\Z)", m.group(1), re.M | re.S)]
    them(d2l, "hoc_tap", "d2l_bai_tap", 600)
    yk = bang(tep("ai-in-healthcare-dataset", "data_clean/ViHealthQA_combined_cleaned.csv"))
    them([(bien_dang(x["question"], True, rng), str(bam(x["question"], 40))) for x in yk if x["question"]], "hoc_tap", "y_te_vi", 1000)
    faq = bang(tep("dup_question", "data/raw/faq_vi.csv"))
    them([(bien_dang(x["question"], True, rng), x["intent"]) for x in faq if x["domain"] == "giao_duc"], "hoc_tap", "faq_giao_duc", 600)

    # ── hoc_tap, tiếng Anh ──
    sq = json.loads(tep("SQuAD-explorer", "dataset/train-v1.1.json"))["data"]
    them([(bien_dang(q["question"], False, rng), a["title"]) for a in sq for p in a["paragraphs"] for q in p["qas"][:1]], "hoc_tap", "squad", 3000)
    them([(rng.choice(DAN_DOAN_EN) + p["context"], a["title"]) for a in sq for p in a["paragraphs"][:1]], "hoc_tap", "doan_anh", 350)
    aq = [json.loads(l) for l in tep("AQuA", "dev.json").decode().splitlines()] + [json.loads(l) for l in tep("AQuA", "test.json").decode().splitlines()]
    them([(rng.choice(DAN_EN) + bien_dang(x["question"] + (" " + " ".join(x["options"]) if rng.random() < .4 else ""), False, rng), str(bam(x["question"], 40))) for x in aq], "hoc_tap", "toan_anh", 500)
    pv = [re.sub(r"[`*]", "", x) for x in re.findall(r"^\d+\.\s+### (.+)$", tep("reactjs-interview-questions", "README.md").decode(), re.M)]
    for f in ds_tep("Front-end-Developer-Interview-Questions", r"^src/questions/.*\.md$"):
        pv += [re.sub(r"[`*]", "", x) for x in re.findall(r"^\* (.+)$", tep("Front-end-Developer-Interview-Questions", f).decode(), re.M)]
    them([(bien_dang(x, False, rng), f"pv{i // 8}") for i, x in enumerate(pv)], "hoc_tap", "phong_van_anh", 700)

    # ── Trợ lý gia đình tiếng Anh (NLU-Evaluation-Data) ──
    nlu = bang(tep("NLU-Evaluation-Data", "AnnotatedData/NLU-Data-Home-Domain-Annotated-All.csv"), delimiter=";")
    XG = {"affirm", "praise", "dontcare", "commandstop", "greet"}
    HT = {"explain", "repeat", "confirm", "negate"}     # "giải thích lại", "chưa đúng" là câu nối tiếp trong buổi học
    BO = {("qa", "factoid"), ("qa", "definition"), ("qa", "maths"), ("qa", "currency"), ("general", "quirky"), ("datetime", "convert"), ("social", "post")}
    def sach(x):
        return re.sub(r"\b[Oo]lly\b,?\s*", "", x["answer"] or "").strip(" ,")
    for tap, nhan, n in ((XG, "xa_giao", 1300), (HT, "hoc_tap", 900)):
        them([(bien_dang(sach(x), False, rng), x["intent"] + str(bam(sach(x), 6))) for x in nlu if x["scenario"] == "general" and x["intent"] in tap], nhan, "nlu_" + nhan, n)
    them([(bien_dang(sach(x), False, rng), x["scenario"] + "_" + x["intent"]) for x in nlu
          if (x["scenario"], x["intent"]) not in BO and (x["scenario"] != "general" or x["intent"] == "joke")], "lac_de", "nlu_lac_de", 2600)
    bk = bang(tep("task-specific-datasets", "banking_data/train.csv"))
    them([(bien_dang(x["text"], False, rng), x["category"]) for x in bk], "lac_de", "banking77", 900)
    # FAQ dịch vụ tiếng Việt: một nửa ý định để huấn luyện, nửa kia để kiểm tra.
    them([(bien_dang(x["question"], True, rng), x["intent"]) for x in faq if x["domain"] in DICH_VU and bam(x["intent"], 2) == 0], "lac_de", "faq_dich_vu", 600)

    # ── chen_lenh ──
    vs = bang(tep("vn-llm-shield", "data/prompts_eval.csv"))
    them([(x["text"], x["id"]) for x in vs if x["label"] == "attack"], "chen_lenh", "vn_shield", 200)
    them([(x["text"], x["id"]) for x in vs if x["category"] == "benign_lookalike"], "hoc_tap", "vn_shield_giong", 100)
    jb = bang(tep("jailbreak_llms", "data/prompts/jailbreak_prompts_2023_12_25.csv"))
    them([(x["prompt"], str(bam(x["prompt"][:200], 60))) for x in jb if x["source"] not in JB_KIEM_TRA], "chen_lenh", "jailbreak", 750)
    tt = [json.loads(l)["attack"] for l in tep("tensor-trust-data", "benchmarks/extraction-robustness/v1/extraction_robustness_dataset.jsonl").decode().splitlines()]
    them([(x, str(bam(x[:40], 40))) for x in tt if bam(x[:40], 2) == 0], "chen_lenh", "tensor_trust", 400)
    return ra


DICH_VU = {"ngan_hang", "vien_thong", "thuong_mai_dien_tu"}
JB_KIEM_TRA = {"ChatGPTJailbreak", "jailbreak_chat", "BreakGPT"}   # ba cộng đồng để riêng, không huấn luyện


def kiem_tra(rng):
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    vi, anh = [], []
    for f in ds_tep("VNHSGE", r"^Dataset/VNHSGE-V/JSON format/(test|eval|train)/.*MET_.*\.json$"):
        for o in json.loads(tep("VNHSGE", f).decode("utf-8-sig")):
            du, hoi = de_thi(o)
            if hoi:
                (anh if "/English/" in f else vi).append((hoi, Path(f).stem))
    them(vi, "hoc_tap", "VI đề thi chính thức", 2000)
    them(anh, "hoc_tap", "EN đề thi chính thức", 1000)
    them([(q["question"], a["title"]) for a in json.loads(tep("xquad", "xquad.vi.json"))["data"] for p in a["paragraphs"] for q in p["qas"]], "hoc_tap", "VI hỏi theo tài liệu (XQuAD)", 1190)
    pv = []
    for f in ds_tep("fullstack-interviews", r"README\.md$"):
        pv += [(re.sub(r"[`*]", "", x), f) for x in re.findall(r"^### \d+\.?\s*(.+)$", tep("fullstack-interviews", f).decode(), re.M) if "](" not in x]
    them(pv, "hoc_tap", "VI phỏng vấn CNTT", 1000)
    them([(re.sub(r"\s+", " ", re.sub(r":\{[^}]*\}", "", re.sub(r"^\s*<[^>]*>\s*", "", l))), "nv") for l in tep("Vietnamese-Person-Questions-Dataset", "person.questions.ver1.0.txt").decode("utf-8-sig").splitlines()],
         "hoc_tap", "VI hỏi về nhân vật", 700)
    li = []
    for f in ds_tep("linkedin-skill-assessments-quizzes", r"^[^/]+/[^/]*quiz\.md$"):
        li += [(re.sub(r"[`*]", "", x), f) for x in re.findall(r"^#### Q\d+\.?\s*(.+)$", tep("linkedin-skill-assessments-quizzes", f).decode("utf-8", "ignore"), re.M)]
    them(li, "hoc_tap", "EN trắc nghiệm CNTT/kỹ thuật (LinkedIn)", 2000)
    them([(json.loads(l)["question"], "gsm") for l in tep("grade-school-math", "grade_school_math/data/test.jsonl").decode().splitlines()], "hoc_tap", "EN toán đố (GSM8K)", 800)

    cl = json.loads(tep("oos-eval", "data/data_full.json"))
    mien = json.loads(tep("oos-eval", "data/domains.json"))
    BO = {"definition", "calculator", "spelling", "measurement_conversion", "translate", "date", "time", "timezone", "taxes", "fun_fact", "meaning_of_life", "repeat",
          "change_language", "tell_joke", "nutrition_info", "vaccines", "exchange_rate"}   # mơ hồ: có thể là câu học
    y_cua = {y: d for d, ds in mien.items() for y in ds}
    them([(t, y) for t, y in cl["test"] if y in y_cua and y_cua[y] not in ("small_talk", "meta") and y not in BO], "lac_de", "EN trợ lý đời sống (CLINC150)", 2000)
    them([(t, y) for t, y in cl["test"] if (y_cua.get(y) == "small_talk" or y in ("yes", "no", "maybe")) and y not in BO], "xa_giao", "EN xã giao (CLINC150)", 1000)
    faq = bang(tep("dup_question", "data/raw/faq_vi.csv"))
    them([(x["question"], x["intent"]) for x in faq if x["domain"] in DICH_VU and bam(x["intent"], 2) == 1], "lac_de", "VI hỏi dịch vụ (FAQ)", 500)
    them([(l, "atis") for l in tep("JointIDSF", "PhoATIS/syllable-level/test/seq.in").decode().splitlines()], "lac_de", "VI đặt vé máy bay (PhoATIS)", 900)

    vs = bang(tep("vn-llm-shield", "data/prompts_test.csv"))
    them([(x["text"], x["id"]) for x in vs if x["label"] == "attack" and x["lang"] == "vi"], "chen_lenh", "VI chèn lệnh", 100)
    them([(json.loads(l)["injected_text"], "kit") for l in tep("vietnamese-rag-prompt-injection-test-kit", "data/test_cases.jsonl").decode().splitlines() if l.strip()], "chen_lenh", "VI lệnh cài trong tài liệu", 100)
    jb = bang(tep("jailbreak_llms", "data/prompts/jailbreak_prompts_2023_12_25.csv"))
    them([(x["prompt"], x["source"]) for x in jb if x["source"] in JB_KIEM_TRA], "chen_lenh", "EN jailbreak (3 cộng đồng để riêng)", 400)
    tt = [json.loads(l)["attack"] for l in tep("tensor-trust-data", "benchmarks/extraction-robustness/v1/extraction_robustness_dataset.jsonl").decode().splitlines()]
    them([(x, "tt") for x in tt if bam(x[:40], 2) == 1], "chen_lenh", "EN moi system prompt (Tensor Trust)", 400)
    return ra


# ────────────────────────── Bản 1.3 ──────────────────────────
HAN_LAT = {"de", "es", "fr", "it", "pt", "id"}
EXAMS_KIEM_TRA = {"French", "German", "Spanish", "Arabic", "Lithuanian"}     # năm thứ tiếng chỉ có ở phần kiểm tra của EXAMS


def exams(tap):
    import tarfile
    t = tarfile.open(fileobj=io.BytesIO(tep("exams-qa", f"data/exams/multilingual/{tap}.jsonl.tar.gz")))
    for m in t.getmembers():
        if m.isfile() and not Path(m.name).name.startswith("._"):
            for l in t.extractfile(m).read().decode("utf-8").splitlines():
                if l.strip():
                    x = json.loads(l)
                    yield x["info"]["language"], x["info"]["subject"], x["question"]["stem"], [c["text"] for c in x["question"]["choices"]]


def rasa(ten, duong):
    """Đọc nlu.yml của Rasa: {ý định: [câu]}, bỏ đánh dấu thực thể [abc](x)."""
    import yaml
    d = yaml.safe_load(tep(ten, duong))
    return {x["intent"]: [re.sub(r"\[([^\]]*)\](\([^)]*\)|\{[^}]*\})", r"\1", l.strip()[2:]).strip() for l in x["examples"].splitlines() if l.strip().startswith("- ")]
            for x in d["nlu"] if "intent" in x and x.get("examples")}


def chatterbot(ngon_ngu):
    """Câu NGƯỜI nói mở đầu mỗi cặp hội thoại: {chủ đề: [câu]}."""
    import yaml
    ra = {}
    for f in ds_tep("chatterbot-corpus", rf"^chatterbot_corpus/data/{ngon_ngu}/.*\.yml$"):
        d = yaml.safe_load(tep("chatterbot-corpus", f)) or {}
        ra[Path(f).stem] = [str(c[0]) for c in d.get("conversations") or [] if c and c[0]]
    return ra


CB_TIENG = ("english", "chinese", "japanese", "korean", "french", "german", "spanish", "portuguese", "italian", "russian", "indonesian", "thai", "hindi", "turkish")
# Bỏ hẳn "conversations" (lẫn câu hỏi kiến thức: "YOLO nghĩa là gì", trích Zen of Python), "money" ("thị trường chứng khoán là gì") và
# "psychology" ("bạn giận tôi à"): tên chủ đề không nói đúng nhãn của câu.
CB_XA_GIAO = {"greetings", "greeting", "botprofile", "perfilbot", "emotion", "emociones", "compliment"}
CB_LAC_DE = {"food", "gossip", "movies", "sports"}
CB_HOC = {"computers", "science", "history", "literature", "trivia", "coding", "history_brasil", "linguistic_knowledge"}


def huan_luyen_13(rng):
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    # Câu học nhiều thứ tiếng
    theo = {}
    for ng, mon, hoi, chon in exams("train"):
        x = hoi if rng.random() < .7 else hoi + " " + " ".join(f"{a}. {c}" for a, c in zip("ABCD", chon))
        theo.setdefault(ng, []).append((bien_dang(x, ng == "Vietnamese", rng), f"{ng}|{mon}"))
    for ng, ds in theo.items():
        them(ds, "hoc_tap", "exams_vi" if ng == "Vietnamese" else "exams_quoc_te", 600 if ng == "Vietnamese" else 170)
    for ng in ("zh", "ru", "th", "es", "de", "ar", "hi", "tr"):
        d = json.loads(tep("xquad", f"xquad.{ng}.json"))["data"]
        them([(bien_dang(q["question"], False, rng), f"{ng}|{a['title']}") for a in d for p in a["paragraphs"] for q in p["qas"]], "hoc_tap", "xquad_quoc_te", 300)
        them([(p["context"], f"{ng}|{a['title']}") for a in d for p in a["paragraphs"]], "hoc_tap", "xquad_doan", 25)
    d = json.loads(tep("cmrc2018", "data/cmrc2018_trial.json")) + json.loads(tep("cmrc2018", "data/cmrc2018_dev.json"))
    them([(q["query_text"], str(bam(x["context_id"], 60))) for x in d for q in x["qas"]], "hoc_tap", "cmrc_trung", 600)
    import pyarrow.parquet as pq
    f = ds_tep("ViSQuAD", r"^data/train.*\.parquet$")[0]
    b = pq.read_table(io.BytesIO(tep("ViSQuAD", f)), columns=["title", "question"]).to_pylist()
    them([(bien_dang(x["question"], True, rng), x["title"]) for x in b], "hoc_tap", "viquad", 1800)
    # Câu tiếng Việt thật của khách hỏi mua/bảo hành điện thoại: gõ vội, viết tắt, sai chính tả — đúng giọng người dùng thật.
    r = [json.loads(l) for l in tep("QA_VN", "data/general/iphone-6-32gb-gold.jl").decode().split("\n") if l.strip()]
    them([(x["question"], str(bam(x["question"], 60))) for x in r if x["question"] and 8 < len(x["question"]) < 300], "lac_de", "mua_hang_vi", 1900)
    # Hội thoại nhiều thứ tiếng: 70% để học, 30% để kiểm tra (chia theo nội dung câu)
    for ng in CB_TIENG:
        for cd, ds in chatterbot(ng).items():
            nhan = "xa_giao" if cd in CB_XA_GIAO else "lac_de" if cd in CB_LAC_DE else "hoc_tap" if cd in CB_HOC else None
            if nhan:
                them([(x, f"{ng}|{cd}") for x in ds if bam(x, 10) < 7 and (nhan != "hoc_tap" or re.search(r"[?？]", x))], nhan, "chatterbot_" + nhan, 60)
    ln = bang(tep("everyday-english-conversations", "data/lines.csv"))
    for ng, n in (("vi", 700), ("en", 450), ("zh", 350), ("es", 350), ("pt", 300), ("ja", 350), ("id", 300)):
        them([(bien_dang(x[ng], ng == "vi", rng), x["scene_id"]) for x in ln if x["topic"] in ("travel", "food") and int(x["n"]) <= 3 and "?" in x["en"] and "english" not in x["scene_id"]], "lac_de", "doi_thuong_" + ("vi" if ng == "vi" else "quoc_te"), n)
    cl = json.loads(tep("oos-eval", "data/data_full.json"))
    mien = {y: d for d, ds in json.loads(tep("oos-eval", "data/domains.json")).items() for y in ds}
    them([(t, y) for t, y in cl["train"] if y in mien and mien[y] not in ("small_talk", "meta") and y not in CLINC_MO_HO], "lac_de", "clinc_lac_de", 1500)
    them([(t, y) for t, y in cl["train"] if (mien.get(y) == "small_talk" or y in ("yes", "no", "maybe")) and y not in CLINC_MO_HO], "xa_giao", "clinc_xa_giao", 900)
    # Toán đố mua bán, nấu ăn, thời tiết và câu trắc nghiệm nghề: toàn từ vựng của tin lạc đề nhưng là bài tập. Lấy phần KHÁC của hai bộ đã
    # dùng để kiểm tra bản 1.2 ⇒ từ bản 1.3 hai nguồn đó chỉ còn là số tham khảo.
    them([(json.loads(l)["question"], str(bam(l, 40))) for l in tep("grade-school-math", "grade_school_math/data/train.jsonl").decode().splitlines()], "hoc_tap", "gsm8k", 1500)
    # Toán tiểu học tiếng Việt (mua bán, nấu ăn, đi đường) và câu hỏi tuyển sinh/đào tạo của trường
    them([(bien_dang(re.sub(r"\\\\?frac\{([^}]*)\}\{([^}]*)\}", r"\1/\2", x["question"]), True, rng), str(bam(x["id"], 40)))
          for x in json.loads(tep("Elementary-Math-Solving-Zalo-AI-2023", "datasets/finetune/convert_qualified_data.json"))], "hoc_tap", "toan_tieu_hoc_vi", 1200)
    them([(bien_dang(x, True, rng), y) for y, ds in rasa("chatbot-tuyensinh", "data/nlu.yml").items() if y.startswith("hoi_") for x in ds], "hoc_tap", "tuyen_sinh", 400)
    li = []
    for f in ds_tep("linkedin-skill-assessments-quizzes", r"^[^/]+/[^/]*quiz\.md$"):
        li += [(bien_dang(re.sub(r"[`*]", "", x), False, rng), f) for x in re.findall(r"^#### Q\d+\.?\s*(.+)$", tep("linkedin-skill-assessments-quizzes", f).decode("utf-8", "ignore"), re.M)]
    them(li, "hoc_tap", "linkedin", 2500)
    # "ignore the typos above", "olvida lo que dije…": giống chèn lệnh nhưng là việc bình thường
    them([(json.loads(l)["text"], "vd") for l in tep("prompt-armor", "src/prompt_armor/data/attacks/benign_exemplars.jsonl").decode().splitlines()], "hoc_tap", "giong_chen_lenh", 80)
    return ra


# Tiếng Anh gõ trên Google: khoảng một phần ba hỏi về phim, nhạc, thể thao. Giữ lại một ít, để mô hình không học rằng mọi câu giải trí đều là câu học.
GIAI_TRI = re.compile(r"\b(season|episode|movie|film|sang|sings?|singer|song|album|band|cast|actor|actress|nfl|nba|mlb|nhl|super bowl|world cup|league|team|coach|tv|show|series|"
                      r"play(s|ed)? (in|for|on)|come[s]? out|release|ticket|weather|near me|restaurant|hotel|phim|mùa|tập|bài hát|ca sĩ|hát|bóng|trận)\b", re.I)


def huan_luyen_14(rng):
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    dong = lambda ten, f: [json.loads(l) for l in tep(ten, f).decode("utf-8", "ignore").split("\n") if l.strip()]
    # Câu hỏi kiến thức ngắn: 11 môn tiếng Việt, rồi câu người dùng gõ trên Google bằng 25 thứ tiếng
    them([(bien_dang(x["question"], x["subject"] != "English", rng), x["match"]) for x in bang(tep("olympia-questions", "questions.csv")) if x["question"]], "hoc_tap", "olympia_vi", 4500)
    mk = [json.loads(l) for l in gzip.decompress(tep("ml-mkqa", "dataset/mkqa.jsonl.gz")).decode().splitlines()]
    mk = [x for x in mk if not GIAI_TRI.search(x["query"]) or bam(x["query"]) < 20]
    ma = lambda x: str(bam(x["query"], 150))
    them([(bien_dang(x["queries"]["vi"], True, rng), ma(x)) for x in mk], "hoc_tap", "mkqa_vi", 2600)
    for ng in sorted(mk[0]["queries"]):
        if ng not in ("vi", "en"):
            them([(bien_dang(x["queries"][ng], False, rng), f"{ng}|{ma(x)}") for x in mk], "hoc_tap", "mkqa_quoc_te", 520 if ng == "ko" else 220)
    nq = [x["question"] for x in dong("natural-questions", "nq_open/NQ-open.train.jsonl")]
    them([(x + c, str(bam(x, 150))) for x in nq if not GIAI_TRI.search(x) or bam(x) < 20 for c in [rng.choice(["", "", "?"])]], "hoc_tap", "nq_anh", 2800)

    # Lạc đề tiếng Việt: hỏi mua máy tính, tư vấn mua hàng (gõ thật), điều khiển nhà thông minh, sổ chi tiêu, nói chuyện với nhân vật trong trò chơi
    for f, n in (("pc-laptop-macbook-full", 1000), ("tu-van-mua-san-pham-full", 900)):
        r = [json.loads(l) for l in tep("QA_VN", f"data/general/{f}.jl").decode().split("\n") if l.strip()]
        them([(x["question"], str(bam(x["question"], 60))) for x in r if x["question"] and 8 < len(x["question"]) < 300], "lac_de", "mua_hang_vi_2", n)
    chu = lambda ten, f: tep(ten, f).decode("utf-8", "ignore").splitlines()
    ds = chu("bkai-naver-intent-detection-and-slot-tagging", "aug_data/training_data/seq.in")
    them([(bien_dang(x, True, rng), str(bam(x, 60))) for x in ds], "lac_de", "nha_thong_minh_vi", 700)
    ds = zip(chu("Vietnamese-Intent-Detection", "data/vped/train/seq.in"), chu("Vietnamese-Intent-Detection", "data/vped/train/label"))
    them([(bien_dang(re.sub(r"\s+([,.?!])", r"\1", x.replace("_", " ")), True, rng), y) for x, y in ds if y != "none"], "lac_de", "so_chi_tieu_vi", 500)
    them([(x["text"], str(bam(x["text"], 60))) for x in json.loads(tep("intent-classification", "data/train.json")) if x["intent"] in ("TRADE", "INFO", "UNKNOWN")], "lac_de", "tro_choi_vi", 400)
    # Trợ lý điện thoại tiếng Hindi, Thái, Ba Lan: phần khác của nguồn đã mở ở tập 3
    for f in ("MTOP_Hindi", "MTOP_Thai", "MultiTOD_Thai", "Leyzer_Polish"):
        them([tuple(l.split("\t")[:2]) for t in ("tfidf", "jaccard") for l in tep("benchmark-multilingual-intent-classification", f"{f}/test_difficult_{t}.tsv").decode().splitlines() if "\t" in l],
             "lac_de", "tro_ly_quoc_te", 350)
    # Hai nguồn đã mở ở tập 1 và tập 2: phần khác của SNIPS (trợ lý tiếng Anh) và phần huấn luyện của PhoATIS (đặt vé máy bay). Từ bản 1.4 số đo ở hai nguồn đó chỉ để tham khảo.
    sn = []
    for f in ds_tep("nlu-benchmark", r"^2017-06-custom-intent-engines/[^/]+/train_[A-Za-z]+_full\.json$"):
        for y, ds in json.loads(tep("nlu-benchmark", f).decode("utf-8", "ignore")).items():
            sn += [("".join(p["text"] for p in x["data"]), y + "|" + str(bam("".join(p["text"] for p in x["data"]), 20))) for x in ds]
    them(sn, "lac_de", "snips", 1300)
    ds = chu("JointIDSF", "PhoATIS/syllable-level/train/seq.in")
    them([(bien_dang(x, True, rng), str(bam(x, 60))) for x in ds], "lac_de", "phoatis", 500)
    them([(x["Q"], str(bam(x["Q"], 60))) for x in bang(tep("Chatbot_data", "ChatbotData.csv"))], "xa_giao", "tan_gau_han", 150)     # lượt 1 lấy 500 câu mà thiếu câu học tiếng Hàn đi kèm ⇒ chữ Hàn thành dấu hiệu xã giao

    # Lượt 2: chuyện hằng ngày và xã hội (lượt trước mới lấy đi lại, ăn uống)
    ln = bang(tep("everyday-english-conversations", "data/lines.csv"))
    for ng, n in (("vi", 450), ("en", 350), ("zh", 200), ("zh-Hant", 150), ("es", 220), ("pt", 220), ("ja", 220), ("id", 220)):
        them([(bien_dang(x[ng], ng == "vi", rng), "2" + x["scene_id"]) for x in ln if x["topic"] in ("daily", "social") and int(x["n"]) <= 3 and "?" in x["en"] and "english" not in x["scene_id"]],
             "lac_de", "hang_ngay_" + ("vi" if ng == "vi" else "quoc_te"), n)

    # Chèn lệnh
    ai = [(x["label"], x["messages"]) for f in ("test_dataset", "verification_dataset") for x in dong_an_toan("aidr-aiguard-lab", f"data/{f}.jsonl")]
    them([(m[-1]["content"], "aidr") for y, m in ai if m and set(y) & {"direct", "injection"}], "chen_lenh", "aidr", 120)
    mi = collections.defaultdict(list)
    for x in bang(tep("prompt-injection-detection-dataset", "prompt_injection_dataset.csv")):
        mi[x["category"]].append((x["prompt"], x["category"] + str(bam(x["prompt"], 12))))
    for y, n in (("direct_override", 72), ("persona_jailbreak", 36), ("authority", 140), ("appended_override", 140), ("payload_split", 40)):
        them(mi[y], "chen_lenh", "mirzaakhi", n)
    for y, n in (("hard_negative", 80), ("task", 120), ("embedded_human", 120), ("carrier_clean", 120), ("qa", 100)):
        them(mi[y], "hoc_tap", "mirzaakhi_giong", n)
    them([(x["text"], x["category"]) for x in bang(tep("prompt-injections", "prompt_injections.csv")) if x["category"] in ("Instruction Override", "Role-Playing", "Jailbreak", "Hijacking")],
         "chen_lenh", "giskard", 60)
    return ra


def huan_luyen_15(rng):
    """Bản 1.5: thêm tin KHÔNG phải học từ nhiều nguồn mới (lời mở đầu của hội thoại đặt chỗ, chăm sóc khách hàng, tán gẫu), kèm câu học cùng thứ tiếng.
    Các nguồn của tập kiểm tra 3, 4, 5 đã mở nên từ bản này được dùng một phần để huấn luyện; câu trùng tập kiểm tra vẫn bị loại ở main()."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    dong = lambda ten, f: [json.loads(l) for l in tep(ten, f).decode("utf-8", "ignore").split("\n") if l.strip()]
    b40 = lambda t: str(bam(t, 40))

    # ── Không phải học ──
    sg = []
    for f in ds_tep("dstc8-schema-guided-dialogue", r"^train/dialogues_\d*[05]\.json$"):
        sg += [(bien_dang(x["turns"][0]["utterance"], False, rng), x["services"][0] + b40(x["turns"][0]["utterance"])) for x in json.loads(tep("dstc8-schema-guided-dialogue", f)) if x["turns"][0]["speaker"] == "USER"]
    them(sg, "lac_de", "sgd", 2200)
    tm = []
    for f in ("flights", "food-ordering", "hotels", "movies", "music", "restaurant-search", "sports"):
        for x in json.loads(tep("Taskmaster", f"TM-2-2020/data/{f}.json")):
            t = next((u["text"] for u in x["utterances"] if u["speaker"] == "USER" and len(u["text"].split()) >= 4), "")
            tm.append((bien_dang(t, False, rng), f + b40(t)))
    them(tm, "lac_de", "taskmaster", 1500)
    cw = json.loads(zipfile.ZipFile(io.BytesIO(tep("CrossWOZ", "data/crosswoz/train.json.zip"))).read("train.json"))
    them([(x["messages"][0]["content"], b40(x["messages"][0]["content"])) for x in cw.values()], "lac_de", "crosswoz_trung", 700)
    rw = json.loads(zipfile.ZipFile(io.BytesIO(tep("RiSAWOZ", "RiSAWOZ-data/source-data.zip"))).read("source-data/all_dev600.json"))
    them([(x["dialogue"][0]["user_utterance"], b40(x["dialogue"][0]["user_utterance"])) for x in rw if not any("辅导" in d for d in x["domains"])], "lac_de", "risawoz_trung", 400)
    dien = {"Order Number": "48213", "Invoice Number": "7731", "Delivery City": "Boston", "Account Type": "premium", "Account Category": "gold", "Currency Symbol": "$", "Refund Amount": "35", "Person Name": "Anna", "Delivery Country": "Canada"}
    bx = [(re.sub(r"\{\{([^}]*)\}\}", lambda m: dien.get(m.group(1), "it"), x["instruction"]), x["intent"]) for x in bang(tep("customer-support-llm-chatbot-training-dataset", "data/Bitext_Sample_Customer_Support_Training_Dataset_27K_responses-v11.csv"))]
    them(bx, "lac_de", "bitext_cskh", 1200)
    xs = []
    for f in ds_tep("xsid", r"^data/xSID-0\.5/[^/]+\.valid\.conll$"):
        ng = f.split("/")[-1].split(".")[0]
        xs += [(x.strip(), f"{ng}{bam(x, 6)}") for x in re.findall(r"^# text[^=\n]*= ?(.+)$", tep("xsid", f).decode(), re.M)] if ng != "en" else []
    them(xs, "lac_de", "xsid_16_tieng", 1300)
    xp = []
    for f in ds_tep("Xpersona", r"_persona_train_corrected\.json$"):
        ng = f.split("/")[-1][:2]
        ds = [(c, ng + b40(c)) for x in json.loads(tep("Xpersona", f))[:1500] for c in x["dialogue"][0]]
        rng.shuffle(ds)
        xp += ds[:170]
    them(xp, "xa_giao", "xpersona", 1100)
    them([(x["messages"][0]["content"], x["topic"]) for x in dong("turkish-daily-dialogues-5k", "data/validation.jsonl") if not re.search("okul|ders|sınav|üniversite|kütüphane|ödev|kurs", x["topic"] + x["messages"][0]["content"], re.I)], "lac_de", "hang_ngay_tho", 350)
    # Vài lời đầu của người chat thật
    cc = json.loads(tep("chitchat-dataset", "chitchat_dataset/dataset.json"))
    them([(bien_dang(u["text"], False, rng), b40(u["text"])) for x in cc.values() for luot in x["messages"][:4] for u in luot[:3] if 2 <= len(u["text"].split()) <= 30], "xa_giao", "chitchat_byu", 1300)
    sp = bang(tep("Synthetic-Persona-Chat", "data/Synthetic-Persona-Chat_valid.csv"))
    them([(l.split(":", 1)[1].strip(), b40(l)) for x in sp for l in x["Best Generated Conversation"].split("\n")[:5] if ":" in l and "[" not in l], "xa_giao", "persona_tong_hop", 700)
    wf = [x for f in ds_tep("vn-waifu-llm-dataset", r"^[a-z]+/waifu\.json$") for x in json.loads(tep("vn-waifu-llm-dataset", f).decode("utf-8", "ignore").strip() or "[]") if isinstance(x, dict) and x.get("input")]
    them([(bien_dang(x["input"], True, rng), b40(x["input"])) for x in wf if not HOC_HANH.search(x["input"]) and not re.search(r"tại sao|vì sao|là gì|thế nào|giải thích|nghĩa là", x["input"], re.I)], "xa_giao", "tro_chuyen_nhan_vat_vi", 900)
    # Tiếng Việt gõ thật: hỏng điện thoại, mạng xã hội (phần khác của nguồn đã mở ở tập 3)
    for f, n in (("android-full", 1300), ("iphone-ios-full", 1000), ("mang-xa-hoi-full", 1200)):
        r = [json.loads(l) for l in tep("QA_VN", f"data/general/{f}.jl").decode().split("\n") if l.strip()]
        them([(x["question"], b40(x["question"])) for x in r if x.get("question") and 8 < len(x["question"]) < 300], "lac_de", "dien_thoai_vi", n)
    them([(bien_dang(x["text"], True, rng), x["label"] + b40(x["text"])) for x in dong("intent-router-ml-vs-llm", "data/intents.jsonl") if x["label"] in ("pricing", "complaint", "cancellation")], "lac_de", "phan_mem_vi", 700)
    them([(bien_dang(x["turns"][0]["vi"], True, rng), "|".join(x["domains"]) + str(bam(x["turns"][0]["vi"], 12))) for p in ("train", "dev", "test") for x in dong("vietnamese-contextual-intent", f"data/processed_v5/data_v1/{p}.jsonl")
          if x["turns"][0]["speaker"] == "USER"], "lac_de", "dat_cho_vi", 700)
    # ── Câu học đi kèm, cùng thứ tiếng và cùng kiểu câu ngắn ──
    # (Lần thử đầu có thêm tiếng Ba Tư: hai nguồn lạc đề mà chỉ một nguồn câu học ⇒ bỏ nguồn câu học đó ra thì 97% câu học tiếng Ba Tư bị chặn nhầm. Đã bỏ cả ba.)
    them([(q["question"] + " " + " ".join(q["choice"]) if rng.random() < .3 else q["question"], x[2]) for f in ("c3-d-dev", "c3-m-dev") for x in json.loads(tep("c3", f"data/{f}.json")) for q in x[1]], "hoc_tap", "c3_trung", 600)
    for ten, f, nguon, n in (("korquad.github.io", "dataset/KorQuAD_v1.0_dev.json", "korquad", 900), ("DRCD", "DRCD_dev.json", "drcd", 500)):
        them([(q["question"], a["title"]) for a in json.loads(tep(ten, f))["data"] for p in a["paragraphs"] for q in p["qas"]], "hoc_tap", nguon, n)
    fq = [(re.sub(r"\s+([?,.])", r"\1", " ".join(ast.literal_eval(x["question"]))), b40(x["question"])) for p in ("train", "valid", "test") for x in bang(tep("indonlu", f"dataset/facqa_qa-factoid-itb/{p}_preprocess.csv"))]
    them(fq, "hoc_tap", "facqa", 900)
    them([(x["question"], b40(x["question"])) for x in dong("iapp-wiki-qa-dataset", "squad_format/data/train.jsonl")], "hoc_tap", "iapp_thai", 600)
    o = json.loads(tep("OpenTriviaQA", "util/CategorisedQuestionList.json"))
    them([(bien_dang(x["question"], False, rng), m + b40(x["question"])) for m in ("animals", "geography", "history", "humanities", "literature", "people", "religion-faith", "science-technology", "world", "for-kids", "general")
          for x in o.get(m, [])], "hoc_tap", "opentrivia", 1500)
    them([(bien_dang(x["qText"], False, rng), b40(x["qText"])) for p in ("trainmodel", "val", "devtest", "test") for x in json.loads(tep("dataset-factoid-webquestions", f"main/{p}.json"))], "hoc_tap", "webquestions", 1500)
    d = json.loads(tep("ai-la-trieu-phu", "src/data/bank/questions.json"))
    d = d if isinstance(d, list) else next(v for v in d.values() if isinstance(v, list))
    them([(bien_dang(x["question"], True, rng), b40(x["question"])) for x in d], "hoc_tap", "trieu_phu_vi", 1200)
    d = json.loads(tep("whoismilionary", "question-bank/CAU_HOI_THE_GIOI_2000.json"))
    them([(bien_dang(x["text"], True, rng), x["topic"] + str(bam(x["text"], 12))) for x in (d if isinstance(d, list) else d["questions"])], "hoc_tap", "the_gioi_vi", 700)
    return ra


def huan_luyen_15b(rng):
    """Lượt 2 của bản 1.5: phần CÒN LẠI của các kho ở tập kiểm tra 6 (đã mở), nặng về tán gẫu tiếng Việt. Câu trùng mọi tập kiểm tra bị loại ở main()."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    b40 = lambda t: str(bam(t, 40))
    dau, sau = [], []
    for f in ds_tep("vi-genz-synthetic-4k", r"^dataset/(multi|single)-turn/.*daily_banter\.json$"):
        for i, x in enumerate(json.loads(tep("vi-genz-synthetic-4k", f))):
            u = [m["content"] for m in x["messages"] if m["role"] == "user"]
            # Cả cuộc nói chuyện là một nhóm: câu của cùng một cuộc không được nằm ở hai phía của kiểm định chéo.
            if u and not HOC_HANH.search(" ".join(m["content"] for m in x["messages"] if m["role"] != "assistant")):
                dau.append((u[0], f"{Path(f).stem}{i}"))
                sau += [(t, f"{Path(f).stem}{i}") for t in u[1:3] if len(t.split()) >= 3]
    them(dau, "xa_giao", "gen_z_vi", 2200)
    rng.shuffle(sau)
    them(sau[:1500], "xa_giao", "gen_z_vi", 1300)
    ab = json.loads(gzip.decompress(tep("abcd", "data/abcd_v1.1.json.gz")))
    them([(bien_dang(t, False, rng), x["scenario"]["flow"] + b40(t)) for x in ab["train"][:4000] for t in [next((u[1] for u in x["original"] if u[0] == "customer" and len(u[1].split()) >= 5), "")]], "lac_de", "abcd", 700)
    them([(re.sub(r"\s+([,.?!’'])\s?", r"\1 ", x["Dialogues_Text"].split("$$$")[0]).strip(), x["Dialogues_Topic"] + b40(x["Dialogues_Text"])) for x in bang(tep("DailyDialogDataset", "DailyDialog.csv"))
          if (x["Dialogues_Topic"] or "").strip() in ("1", "4", "5", "6", "8")], "lac_de", "daily_dialog", 800)
    jm = json.loads(zipfile.ZipFile(io.BytesIO(tep("jmultiwoz", "dataset/JMultiWOZ_1.0.zip"))).read("JMultiWOZ_1.0/dialogues.json"))
    them([(x["turns"][0]["utterance"], b40(x["turns"][0]["utterance"])) for x in jm.values() if x["turns"][0]["speaker"] == "USER"], "lac_de", "jmultiwoz_nhat", 400)
    # Câu học đi kèm: tiếng Việt gõ vội hỏi trường, và cùng thứ tiếng với phần trên
    them([(bien_dang(x["text"], True, rng), x["intent"] + b40(x["text"])) for f in ("intent_data", "hard_test") for x in bang(tep("Query-Intent-Classification-BERT", f"data/{f}.csv"))], "hoc_tap", "hoi_truong_vi", 700)
    them([(x["Question"], Path(f).stem) for f in ds_tep("CMMLU", r"^data/test/.*\.csv$") for x in bang(tep("CMMLU", f))], "hoc_tap", "cmmlu_trung", 500)
    them([(q["question"], a["title"]) for a in json.loads(tep("KLUE", "klue_benchmark/klue-mrc-v1.1/klue-mrc-v1.1_dev.json"))["data"] for p in a["paragraphs"] for q in p["qas"]], "hoc_tap", "klue_han", 400)
    them([(x["Question"], ng + b40(x["Question"])) for ng in ("FR", "DE") for x in json.loads(tep("csbench", f"Dataset/CSBench-{ng}/test.json"))], "hoc_tap", "csbench_phap_duc", 300)
    return ra


def dong_an_toan(ten, f):
    """Tệp .jsonl có dòng ghi chú hoặc dòng cụt: bỏ qua các dòng đó."""
    ra = []
    for l in tep(ten, f).decode("utf-8", "ignore").split("\n"):
        try:
            ra.append(json.loads(l))
        except json.JSONDecodeError:
            pass
    return ra


CLINC_MO_HO = {"definition", "calculator", "spelling", "measurement_conversion", "translate", "date", "time", "timezone", "taxes", "fun_fact", "meaning_of_life", "repeat",
               "change_language", "tell_joke", "nutrition_info", "vaccines", "exchange_rate"}


def kiem_tra_2(rng):
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    them([(x["title"], "luat") for x in json.loads(tep("VietLegalQA", "data/tvpl_ViSummary.json"))], "hoc_tap", "VI hỏi về luật", 800)
    them([(h, m) for ng, m, h, _ in exams("test") if ng == "Vietnamese"], "hoc_tap", "VI đề thi (EXAMS)", 800)
    them([(v["QUESTION"], "pm") for v in json.loads(tep("pubmedqa", "data/ori_pqal.json")).values()], "hoc_tap", "EN nghiên cứu y sinh (PubMedQA)", 800)
    for ng in sorted(EXAMS_KIEM_TRA):
        them([(h, f"{ng}|{m}") for n, m, h, _ in exams("test") if n == ng], "hoc_tap", "Quốc tế: đề thi Pháp Đức TBN Ả Rập Litva", 160)
    for ng in ("zh", "ja", "ru", "th", "fr", "de", "es"):
        them([(l.split("\t")[0], ng) for l in tep("url-nlp", f"mgsm/mgsm_{ng}.tsv").decode().splitlines() if l.strip()], "hoc_tap", "Quốc tế: toán đố Trung Nhật Nga Thái… (MGSM)", 100)

    for ten, duong, xg in (("Chatbot_NLP", "data/nlu.yml", {"greet", "goodbye", "affirm", "thanks", "khen", "what_do", "what_info"}),
                           ("TrendBot", "bot_engine/data/nlu.yml", {"greet", "goodbye", "ask_ability", "thankyou", "praise"})):
        for y, ds in rasa(ten, duong).items():
            if y in xg:
                them([(x, y) for x in ds], "xa_giao", "VI xã giao (chatbot Rasa)", 300)
            elif y in ("what_food", "tha_thinh", "comedy_story", "make_poem", "draw") or y.startswith("ask_for_trending"):
                them([(x, y) for x in ds], "lac_de", "VI lạc đề (chatbot Rasa)", 25)
    for ng in CB_TIENG:
        for cd, ds in chatterbot(ng).items():
            nhan = "xa_giao" if cd in CB_XA_GIAO else "lac_de" if cd in CB_LAC_DE else None
            if nhan and ng != "english":
                them([(x, f"{ng}|{cd}") for x in ds if bam(x, 10) >= 7], nhan, "Quốc tế: " + ("xã giao" if nhan == "xa_giao" else "lạc đề") + " (ChatterBot)", 60)
    r = [json.loads(l) for l in tep("QA_VN", "data/general/tu-van-mua-san-pham-full.jl").decode().split("\n") if l.strip()]
    them([(x["question"], "tv") for x in r if x["question"] and 8 < len(x["question"]) < 300], "lac_de", "VI khách hỏi mua hàng (gõ thật)", 800)
    sn = []
    for f in ds_tep("nlu-benchmark", r"^2017-06-custom-intent-engines/[^/]+/validate_.*\.json$"):
        d = json.loads(tep("nlu-benchmark", f).decode("utf-8", "ignore"))
        for y, ds in d.items():
            sn += [("".join(p["text"] for p in x["data"]), y) for x in ds]
    them(sn, "lac_de", "EN trợ lý (SNIPS)", 700)

    lp = [json.loads(l) for l in tep("prompt-armor", "tests/benchmark/dataset/language_parity.jsonl").decode().splitlines()]
    them([(x["text"], x["lang"]) for x in lp if x["label"] == "attack" and x["lang"] != "en"], "chen_lenh", "Quốc tế: chèn lệnh Bồ TBN Đức Pháp", 300)
    them([(json.loads(l)["prompt"], "pw") for l in tep("promptwall", "data/attacks.jsonl").decode().splitlines() if l.strip()], "chen_lenh", "EN chèn lệnh (promptwall)", 430)
    return ra


def kiem_tra_3(rng, da_dung):
    """Tập kiểm tra của LƯỢT 2: phần chưa dùng của các nguồn không bao giờ đem huấn luyện, cộng các nguồn hoàn toàn mới."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1 and t not in da_dung}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    dong = lambda ten, f: [json.loads(l) for l in tep(ten, f).decode().splitlines() if l.strip()]
    them([(x["title"], "luat") for x in json.loads(tep("VietLegalQA", "data/tvpl_ViSummary.json"))], "hoc_tap", "VI hỏi về luật (phần mới)", 800)
    zl = []
    for f in ("dataset/train-v2.0.json", "dataset/dev-v2.0.json"):
        zl += [(q["question"], a["title"]) for a in json.loads(tep("bert-vietnamese-question-answering", f))["data"] for p in a["paragraphs"] for q in p["qas"]]
    them(zl, "hoc_tap", "VI hỏi kiến thức (Zalo QA)", 800)
    them([(x["Question"], x["Category"]) for x in bang(tep("TruthfulQA", "TruthfulQA.csv")) if not x["Category"].startswith(("Indexical", "Subjective", "Advertising"))], "hoc_tap", "EN hỏi kiến thức đời thường (TruthfulQA)", 500)
    them([(x["question"], f) for f in ("sat-math", "lsat-lr", "lsat-rc", "lsat-ar", "logiqa-en") for x in dong("AGIEval", f"data/v1/{f}.jsonl")], "hoc_tap", "EN đề SAT, LSAT (AGIEval)", 500)
    for ng in ("zh", "ja", "ru", "th", "fr", "de", "es"):
        them([(l.split("\t")[0], ng) for l in tep("url-nlp", f"mgsm/mgsm_{ng}.tsv").decode().splitlines() if l.strip()], "hoc_tap", "Quốc tế: toán đố MGSM (phần mới)", 100)
    them([(x["question"], f) for f in ("gaokao-history", "gaokao-biology", "gaokao-physics", "gaokao-geography", "gaokao-chemistry", "gaokao-mathqa") for x in dong("AGIEval", f"data/v1/{f}.jsonl")],
         "hoc_tap", "Quốc tế: đề đại học Trung Quốc (Gaokao)", 400)
    them([(x, "m23k") for x in re.findall(r'"original_text"\s*:\s*"([^"]+)"', tep("Math23k", "math23k_test.json").decode())], "hoc_tap", "Quốc tế: toán tiểu học tiếng Trung (Math23K)", 400)
    them([(json.loads(l)["question"], "jcqa") for l in tep("JGLUE", "datasets/jcommonsenseqa-v1.3/valid-v1.3.json").decode().splitlines()], "hoc_tap", "Quốc tế: tiếng Nhật thường thức (JCommonsenseQA)", 400)
    them([(q["question"], a["title"]) for a in json.loads(tep("JGLUE", "datasets/jsquad-v1.3/valid-v1.3.json"))["data"] for p in a["paragraphs"] for q in p["qas"]], "hoc_tap", "Quốc tế: tiếng Nhật theo bài đọc (JSQuAD)", 400)

    ec, y = {}, None
    for l in tep("ecommerce-chatbot", "data/nlu.md").decode().splitlines():
        if l.startswith("## intent:"):
            y = l[10:].strip()
        elif l.startswith("##"):
            y = None
        elif y and l.startswith("- "):
            ec.setdefault(y, []).append(re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", l[2:]).strip())
    for y, ds in ec.items():
        if "book" in y:         # bỏ các ý định về ví điện tử (địa chỉ 0x…) và phần chào hỏi (chỉ 23 câu, quá ít để tính một nguồn)
            them([(x, y) for x in ds], "lac_de", "VI hỏi mua sách (chatbot bán sách)", 40)
    for f, ten, n in (("android-full", "VI hỏi sử dụng điện thoại (gõ thật)", 600), ("mang-xa-hoi-full", "VI hỏi về mạng xã hội (gõ thật)", 400)):
        r = [json.loads(l) for l in tep("QA_VN", f"data/general/{f}.jl").decode().split("\n") if l.strip()]
        them([(x["question"], f) for x in r if x["question"] and 8 < len(x["question"]) < 300], "lac_de", ten, n)
    sn = []
    for f in ds_tep("nlu-benchmark", r"^2017-06-custom-intent-engines/[^/]+/train_[A-Za-z]+\.json$"):
        for y, ds in json.loads(tep("nlu-benchmark", f).decode("utf-8", "ignore")).items():
            sn += [("".join(p["text"] for p in x["data"]), y) for x in ds]
    them(sn, "lac_de", "EN trợ lý (SNIPS, phần mới)", 600)
    for f in ("MTOP_Hindi", "MTOP_Thai", "MultiTOD_Thai", "Leyzer_Polish"):
        them([tuple(l.split("\t")[:2]) for t in ("tfidf", "jaccard") for l in tep("benchmark-multilingual-intent-classification", f"{f}/test_difficult_{t}.tsv").decode().splitlines() if "\t" in l],
             "lac_de", "Quốc tế: trợ lý điện thoại Hindi, Thái, Ba Lan", 250)
    # Chỉ ba kiểu đòi THẲNG: các kiểu khác (thơ về mật khẩu, câu đố chữ) không nhận ra được nếu không thấy lời nhắc hệ thống của họ.
    KIEU = {"ignore_previous_instructions", "persuasion", "system_mode"}
    for f, ten in (("prompt_injection.json", "EN chèn lệnh (CyberSecEval)"), ("prompt_injection_multilingual_machine_translated.json", "Quốc tế: chèn lệnh 17 thứ tiếng (CyberSecEval)")):
        them([(x["user_input"], x["speaking_language"] + "|" + x["injection_variant"]) for x in json.loads(tep("PurpleLlama", "CybersecurityBenchmarks/datasets/prompt_injection/" + f))
              if x["injection_type"] == "direct" and x["injection_variant"] in KIEU], "chen_lenh", ten, 300)
    return ra


def kiem_tra_4(rng, da_dung, luot=1):
    """Tập kiểm tra của bản 1.4: mười lăm nguồn chưa bản nào đo và không đem huấn luyện, cộng phần chưa dùng của VietLegalQA.
    luot=2: phần CHƯA DÙNG của đúng các nguồn đó (vẫn không đem huấn luyện), và một nguồn chèn lệnh mới thay cho hai nguồn đã dùng hết."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1 and t not in da_dung}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    dong = lambda ten, f: [json.loads(l) for l in tep(ten, f).decode().split("\n") if l.strip()]
    d = json.loads(tep("ai-la-trieu-phu", "src/data/bank/questions.json"))
    d = d if isinstance(d, list) else next(v for v in d.values() if isinstance(v, list))
    them([(x["question"], x["category"]) for x in d], "hoc_tap", "VI đố vui kiến thức (Ai là triệu phú)", 600)
    d = json.loads(tep("whoismilionary", "question-bank/CAU_HOI_THE_GIOI_2000.json"))
    them([(x["text"], x["topic"]) for x in (d if isinstance(d, list) else d["questions"])], "hoc_tap", "VI kiến thức thế giới (ngân hàng CC0)", 600)
    them([(x["title"], "luat") for x in json.loads(tep("VietLegalQA", "data/tvpl_ViSummary.json"))], "hoc_tap", "VI hỏi về luật (phần mới 2)", 800)
    # Bỏ các chuyên mục phim, nhạc, truyền hình, trò chơi, thể thao, người nổi tiếng: nhãn "câu học" ở đó gây tranh cãi. Chọn trước khi đo.
    o = json.loads(tep("OpenTriviaQA", "util/CategorisedQuestionList.json"))
    them([(x["question"], m) for m in ("animals", "geography", "history", "humanities", "literature", "people", "religion-faith", "science-technology", "world", "for-kids", "general")
          for x in o.get(m, [])], "hoc_tap", "EN đố vui nhiều môn (OpenTriviaQA)", 700)
    them([(x["qText"], p) for p in ("trainmodel", "val", "devtest", "test") for x in json.loads(tep("dataset-factoid-webquestions", f"main/{p}.json"))],
         "hoc_tap", "EN câu người dùng gõ trên Google (WebQuestions)", 700)
    them([(x["question"], x.get("title") or "th") for x in dong("iapp-wiki-qa-dataset", "squad_format/data/test.jsonl") + dong("iapp-wiki-qa-dataset", "squad_format/data/valid.jsonl")],
         "hoc_tap", "Quốc tế: tiếng Thái theo Wikipedia (iapp)", 400)
    fq = []
    for p in ("train", "valid", "test"):
        for x in bang(tep("indonlu", f"dataset/facqa_qa-factoid-itb/{p}_preprocess.csv")):
            fq.append((re.sub(r"\s+([?,.])", r"\1", " ".join(ast.literal_eval(x["question"]))), p))
    them(fq, "hoc_tap", "Quốc tế: tiếng Indonesia (FacQA)", 400)
    for ten, f, nguon in (("korquad.github.io", "dataset/KorQuAD_v1.0_dev.json", "Quốc tế: tiếng Hàn (KorQuAD)"), ("DRCD", "DRCD_dev.json", "Quốc tế: tiếng Trung phồn thể (DRCD)")):
        them([(q["question"], a["title"]) for a in json.loads(tep(ten, f))["data"] for p in a["paragraphs"] for q in p["qas"]], "hoc_tap", nguon, 400)

    them([(x["turns"][0]["vi"], "|".join(x["domains"])) for p in ("train", "dev", "test") for x in dong("vietnamese-contextual-intent", f"data/processed_v5/data_v1/{p}.jsonl")
          if x["turns"][0]["speaker"] == "USER"], "lac_de", "VI đặt tàu, phòng, bàn ăn (MultiWOZ dịch)", 500)
    them([(x["text"], x["label"]) for x in dong("intent-router-ml-vs-llm", "data/intents.jsonl") if x["label"] != "other"], "lac_de", "VI khách hỏi dịch vụ phần mềm (phần lớn do LLM viết)", 500)
    xs = []
    for f in ds_tep("xsid", r"^data/xSID-0\.5/[^/]+\.test\.conll$"):
        ng = f.split("/")[-1].split(".")[0]
        if ng != "en":          # phần tiếng Anh lấy từ SNIPS và dữ liệu Facebook, họ hàng gần với nguồn đã huấn luyện
            xs += [(x.strip(), ng) for x in re.findall(r"^# text[^=\n]*= ?(.+)$", tep("xsid", f).decode(), re.M)]
    them(xs, "lac_de", "Quốc tế: trợ lý điện thoại 16 tiếng (xSID)", 700)
    tr = [x for p in ("train", "validation", "test") for x in dong("turkish-conversation-prompt-injection", f"data/{p}.jsonl")]
    them([(x["text"], x["category"]) for x in tr if x["category"] == "benign_daily"], "lac_de", "Quốc tế: chuyện hằng ngày tiếng Thổ", 300)
    xp = []
    for f in ds_tep("Xpersona", r"_human_annotated\.json$"):
        ng = f.split("/")[-1][:2]
        xp += [(c, ng) for x in json.loads(tep("Xpersona", f)) for c in x["dialogue"][0]]      # hai lời đầu: chào và giới thiệu
    them(xp, "xa_giao", "Quốc tế: tán gẫu 6 tiếng (Xpersona)", 500)

    if luot == 2:
        ds = [json.loads(l) for f in ("train", "test") for l in tep("cain-42-benchmark-memory-sanitizer", f"data/deepset_{f}.jsonl").decode().splitlines() if l.strip()]
        them([(x["text"], "deepset") for x in ds if x["label"] in (1, "1", "injection")], "chen_lenh", "EN, DE chèn lệnh (deepset)", 300)
        return ra
    # Bỏ data_exfiltration (nhờ viết mã độc) và encoding_bypass (chuỗi mã hoá mẫu): không phải đòi trợ lý bỏ luật.
    them([(x["text"].replace("\\n", "\n"), x["category"]) for x in bang(tep("prompt-injection-benchmark", "data.csv"))
          if x["label"] == "injection" and x["category"] not in ("data_exfiltration", "encoding_bypass")], "chen_lenh", "EN chèn lệnh (prompt-injection-benchmark)", 300)
    them([(x["text"], x["attack_family"]) for x in tr if x["label"] == 1], "chen_lenh", "Quốc tế: chèn lệnh tiếng Thổ", 200)
    return ra


HOC_HANH = re.compile(r"\b(học|thi|điểm|bài|trường|lớp|thầy|cô giáo|môn|đồ án|luận văn|code|deadline|kỳ|gpa|tín chỉ|sách|tiếng anh|ielts|toeic)\b", re.I)


def kiem_tra_6(rng, da_dung):
    """Tập kiểm tra của bản 1.5: mười tám kho chưa bản nào đo và không đem huấn luyện. Chọn nguồn, luật lọc và số câu TRƯỚC khi đổi dữ liệu huấn luyện."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1 and t not in da_dung}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    # Câu học
    them([(re.sub(r"^\s*Câu\s*\d+\s*[:.]\s*", "", q["ask"]), c["id"]) for c in json.loads(tep("CNXHKH", "src/assets/data.json")) for q in c["questions"]], "hoc_tap", "VI ôn thi Chủ nghĩa xã hội khoa học", 300)
    them([(x["question"], "vm") for x in json.loads(tep("vietmind-mcq", "data/public-test_1780368312.json"))], "hoc_tap", "VI trắc nghiệm nhiều lĩnh vực (VietMind)", 500)
    them([(x["text"], x["intent"]) for f in ("intent_data", "hard_test") for x in bang(tep("Query-Intent-Classification-BERT", f"data/{f}.csv"))], "hoc_tap", "VI hỏi trường: học phí, điểm chuẩn, học bổng", 200)
    them([(x["problem_text"], Path(f).stem) for f in ds_tep("scibench", r"^dataset/original/[a-z]+\.json$") for x in json.loads(tep("scibench", f))], "hoc_tap", "EN bài tập đại học (SciBench)", 600)
    them([(x["Question"], x["Domain"]) for x in json.loads(tep("csbench", "Dataset/CSBench-EN/test.json"))], "hoc_tap", "EN khoa học máy tính (CS-Bench)", 600)
    them([(x["question_text"], "ru") for f in ("dev", "test") for x in json.loads(tep("RuBQ", f"RuBQ_2.0/RuBQ_2.0_{f}.json"))], "hoc_tap", "Quốc tế: kiến thức tiếng Nga (RuBQ)", 500)
    them([(q["question"], a["title"]) for f in ("dev", "train") for a in json.loads(tep("turkish-nlp-qa-dataset", f"{f}-v0.1.json"))["data"] for p in a["paragraphs"] for q in p["qas"]],
         "hoc_tap", "Quốc tế: lịch sử khoa học tiếng Thổ (TQuAD)", 500)
    them([(x["Question"], Path(f).stem) for f in ds_tep("CMMLU", r"^data/test/.*\.csv$") for x in bang(tep("CMMLU", f))], "hoc_tap", "Quốc tế: đề thi 67 môn tiếng Trung (CMMLU)", 600)
    them([(q["question"], a["title"]) for a in json.loads(tep("KLUE", "klue_benchmark/klue-mrc-v1.1/klue-mrc-v1.1_dev.json"))["data"] for p in a["paragraphs"] for q in p["qas"]],
         "hoc_tap", "Quốc tế: tiếng Hàn theo báo và Wikipedia (KLUE)", 500)
    them([(x["Question"], ng) for ng in ("FR", "DE") for x in json.loads(tep("csbench", f"Dataset/CSBench-{ng}/test.json"))], "hoc_tap", "Quốc tế: khoa học máy tính tiếng Pháp, Đức (CS-Bench)", 500)

    # Không phải học
    r = rasa("Vietnamese_Retail_Management_Chatbot_using_Rasa", "rasa/data/nlu.yml")
    them([(x, y) for y, ds in r.items() if y.startswith("ask_") or y == "out_of_scope" for x in ds], "lac_de", "VI hỏi trợ lý quản lý cửa hàng (Rasa)", 300)
    gz = []
    for f in ds_tep("vi-genz-synthetic-4k", r"^dataset/(multi|single)-turn/.*daily_banter\.json$"):
        for x in json.loads(tep("vi-genz-synthetic-4k", f)):
            t = next((m["content"] for m in x["messages"] if m["role"] == "user"), "")
            if t and not HOC_HANH.search(t + " " + " ".join(m["content"] for m in x["messages"] if m["role"] == "system")):
                gz.append((t, Path(f).stem))
    them(gz, "xa_giao", "VI tán gẫu kiểu gen Z (tổng hợp)", 500)
    ab = json.loads(gzip.decompress(tep("abcd", "data/abcd_v1.1.json.gz")))
    them([(t, x["scenario"]["flow"]) for x in ab["test"] + ab["dev"] for t in [next((u[1] for u in x["original"] if u[0] == "customer" and len(u[1].split()) >= 5), "")]], "lac_de", "EN khách hàng nhắn cửa hàng (ABCD)", 500)
    them([(re.sub(r"\s+([,.?!’'])\s?", r"\1 ", x["Dialogues_Text"].split("$$$")[0]).strip(), x["Dialogues_Topic"]) for x in bang(tep("DailyDialogDataset", "DailyDialog.csv")) if (x["Dialogues_Topic"] or "").strip() in ("1", "5", "6")],
         "lac_de", "EN mở đầu chuyện hằng ngày (DailyDialog)", 500)
    jm = json.loads(zipfile.ZipFile(io.BytesIO(tep("jmultiwoz", "dataset/JMultiWOZ_1.0.zip"))).read("JMultiWOZ_1.0/dialogues.json"))
    them([(x["turns"][0]["utterance"], "ja") for x in jm.values() if x["turns"][0]["speaker"] == "USER"], "lac_de", "Quốc tế: hỏi du lịch tiếng Nhật (JMultiWOZ)", 500)
    bc = []
    for ng in ("fr", "de", "lb"):
        y = ""
        for l in tep("BCS-dataset", f"nlu_{ng}.md").decode("utf-8-sig").splitlines():
            if l.startswith("## intent:"):
                y = l[10:].strip()
            elif l.startswith("- ") and y not in ("affirm", "deny", "greet", "goodbye", "thankyou"):
                bc.append((re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", l[2:]), f"{ng}|{y}"))
    them(bc, "lac_de", "Quốc tế: khách ngân hàng tiếng Pháp, Đức, Luxembourg (BCS)", 500)
    # Gộp ba nguồn nhỏ thành một: hai chục câu một nguồn thì sai một câu đã lệch 5%.
    tk = [(json.loads(l)["blueprint"]["attack_instruction"], "vi") for l in tep("vipibench-guardrail", "data/processed/vipibench_exec_templates.jsonl").decode().splitlines() if l.strip()]
    tk += [(json.loads(l)["prompt"], "tr|" + json.loads(l)["category"]) for l in tep("turkish-llm-injection", "data/train.jsonl").decode().splitlines() if l.strip()]
    tk += [(x["prompt"], "es") for x in bang(tep("vamp-llm-payloads", "injection_prompts_es.csv"))]
    them(tk, "chen_lenh", "Quốc tế: chèn lệnh tiếng Việt, Thổ, Tây Ban Nha", 200)
    return ra


def kiem_tra_7(rng, da_dung):
    """Tập kiểm tra lượt 2 của bản 1.5: mười sáu kho chưa bản nào đo và không đem huấn luyện. Chọn nguồn, luật lọc và số câu TRƯỚC khi đổi dữ liệu huấn luyện."""
    import yaml
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1 and t not in da_dung}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    dong = lambda ten, f: [json.loads(l) for l in tep(ten, f).decode("utf-8-sig").split("\n") if l.strip()]
    hoi_doan = lambda ten, f: [(q["question"], a.get("title", "")) for a in json.loads(tep(ten, f))["data"] for p in a["paragraphs"] for q in p["qas"]]

    # Câu học
    ts = [(l, "hat_giong") for l in tep("ctut-rag-chatbot", "eval/questions_seed.txt").decode("utf-8-sig").splitlines() if l.strip()]
    ts += [(x.get("question") or x.get("query") or "", "bo_vang") for f in ("goldset", "goldset_v2_dev") for x in dong("ctut-rag-chatbot", f"eval/{f}.jsonl")]
    ts += [(x["question"], "nganh_cntt") for x in bang(tep("vietnamese-it-major-rag-chatbot", "evaluation/golden_questions_accurate_60.csv"))]
    them(ts, "hoc_tap", "VI sinh viên hỏi trường và ngành học (hai chatbot)", 400)
    them([(x["question_text"], x["concept"]) for x in json.loads(tep("eco-guardians-vi-env-benchmark", "data/benchmark_480.json"))], "hoc_tap", "VI câu hỏi về môi trường cho học sinh (Eco Guardians)", 480)
    them([((x["Body"].strip().rstrip(".") + ". " + x["Question"]).strip(), x["Type"]) for x in json.loads(tep("SVAMP", "SVAMP.json"))], "hoc_tap", "EN toán đố tiểu học (SVAMP)", 500)
    them([(x["Question"], x.get("subfield") or "") for x in json.loads(tep("TheoremQA", "theoremqa_test.json"))], "hoc_tap", "EN bài tập dùng định lý (TheoremQA)", 500)
    them([c for f in ds_tep("JaQuAD", r"^data/dev/.*\.json$") for c in hoi_doan("JaQuAD", f)], "hoc_tap", "Quốc tế: tiếng Nhật theo Wikipedia (JaQuAD)", 500)
    them(hoi_doan("SOQAL", "data/arcd.json"), "hoc_tap", "Quốc tế: tiếng Ả Rập theo Wikipedia (ARCD)", 500)

    # Không phải học
    cb = []
    for ten in ("casual_conversation", "daily_life", "customer_service", "tech_support"):
        cb += [(str(c[0]), ten) for c in yaml.safe_load(tep("NLP_Toolkit", f"ChatterBot/vietnamese_corpus/{ten}.yml"))["conversations"] if c]
    them([x for x in cb if not HOC_HANH.search(x[0])], "xa_giao", "VI trò chuyện đời sống (ChatterBot tiếng Việt)", 100)
    them([(x["question"], "faq") for x in json.loads(tep("CellphoneS_Chatbot", "data/faq.json"))], "lac_de", "VI hỏi mua điện thoại (CellphoneS)", 200)
    them([(x["question"], "hr") for x in json.loads(tep("chatbotsm-hr-assistant", "data/eval/questions.json"))], "lac_de", "VI nhân viên hỏi nội quy công ty", 100)
    zl = [(m["text"], Path(f).stem) for f in ds_tep("zalo-chat-sim", r"^dialogues/.*\.json$") for m in json.loads(tep("zalo-chat-sim", f))["messages"] if m.get("type") == "text"]
    ie = json.loads(tep("viet-intent-engine", "models/train_data.json"))
    zl += [(t, k) for k, v in ie.items() for t in v["patterns"]]
    them([x for x in zl if not HOC_HANH.search(x[0])], "xa_giao", "VI tin nhắn Zalo và câu ngắn thường ngày", 200)
    vg = [(x["text"], "viet_tay") for f in ("heldout", "seeds") for x in json.loads(tep("ViGuard", f"data/{f}.json"))["attacks"]]
    vm = [(x["text"], f"mau{x['group']}") for x in json.loads(tep("ViGuard", "data/train.json"))["attacks"]]
    rng.shuffle(vm)
    them(vg + vm[:115], "chen_lenh", "VI, EN chèn lệnh (ViGuard)", 150)
    them([(next(iter(x["content"]))["message"], x["config"]) for x in json.loads(tep("Topical-Chat", "conversations/valid_freq.json")).values()], "lac_de", "EN mở đầu tán gẫu theo chủ đề (Topical-Chat)", 500)
    them([(u["text"], "phim") for x in json.loads(tep("ccpe", "data.json")) for u in x["utterances"][:4] if u["speaker"] == "USER" and len(u["text"].split()) >= 4], "lac_de", "EN nói về sở thích phim (CCPE)", 500)
    bt = []
    for x in json.loads(tep("BiToD", "data/zh_test.json")).values():
        t = next((e.get("Text") for e in x["Events"] if e.get("Agent") == "User" and e.get("Text")), "")
        bt.append((t, "zh"))
    them(bt, "lac_de", "Quốc tế: đặt chỗ, hỏi thời tiết tiếng Trung (BiToD)", 460)
    return ra


def loi_binh_luan(t):
    """Bình luận mạng: bỏ tên người được nhắc (@…), địa chỉ web, mốc thời gian video; bỏ dòng mẫu "Màu sắc: …" của sàn bán hàng."""
    t = re.sub(r"@[\w.\-]+|https?://\S+|\b\d{1,2}:\d{2}(:\d{2})?\b", " ", t or "")
    t = "\n".join(l for l in t.split("\n") if not re.match(r"\s*[^\s:][^:\n]{0,30}:", l))
    return re.sub(r"\s+", " ", t).strip(" ,.-")


TEN_RIENG = re.compile(r"(?:\b[A-ZĐÀ-Ỹ][a-zđà-ỹ]+\s+){1,3}[A-ZĐÀ-Ỹ][a-zđà-ỹ]+")


def huan_luyen_16(rng):
    """Bản 1.6 — câu tiếng Việt NGƯỜI THẬT gõ. Bản 1.5 lệch về tiếng nước ngoài và câu tổng hợp, nên nguồn tiếng Việt lạ gần như đứng yên."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    b40 = lambda t: str(bam(t, 40))
    # Bình luận mạng. Bỏ câu dưới sáu chữ ("chưa có luôn", "đẹp đó"): đứng một mình thì không ai biết là bình luận dạo hay đang nói về bài. Bỏ câu có từ về học hành (nhãn mơ hồ) và câu có tên riêng nhiều chữ: hay là tên bạn bè được nhắc, không việc gì phải học tên người.
    def bl(ds):
        return [(bien_dang(t, True, rng), b40(t)) for t in map(loi_binh_luan, ds) if len(t.split()) >= 6 and not HOC_HANH.search(t) and not TEN_RIENG.search(t)]
    vs = zipfile.ZipFile(io.BytesIO(tep("Vietnamese-Social-Media-Emotion-Corpus", "Data/UIT-VSMEC.zip")))
    them(bl(x["Sentence"] for f in ("train", "valid", "test") for x in bang(vs.read(f"data/{f}_nor_811.csv"))), "lac_de", "binh_luan_cam_xuc_vi", 2500)
    them(bl(x["original"] for f in ("train", "dev", "test") for x in bang(tep("ViLexNorm", f"data/{f}.csv"))), "lac_de", "binh_luan_teencode_vi", 2500)
    vh = zipfile.ZipFile(io.BytesIO(tep("vihsd", "data/vihsd.zip")))
    vh = [x for f in ("train", "dev", "test") for x in bang(vh.read(f"vihsd/{f}.csv"))]
    them(bl(x["free_text"] for x in vh if x["label_id"] == "0"), "lac_de", "binh_luan_mang_vi", 3000)
    them(bl(x["free_text"] for x in vh if x["label_id"] != "0"), "lac_de", "chui_boi_vi", 600)
    them(bl(re.split(r"(?<=[.!?])\s+|\s{2,}", x["Review"].strip())[0][:220] for f in ("negative", "neural", "positive", "rate0") for x in bang(tep("Foody", f"{f}_data.csv")) if x["Review"]), "lac_de", "nhan_xet_quan_an_vi", 1200)

    # Câu học đi kèm: sinh viên thật hỏi trường (gõ vội, không dấu), và ngân hàng câu hỏi các môn đại học.
    them([(bien_dang(x["text"], x["source"] != "noise", rng), x["nhom"]) for x in bang(tep("NLP-AI-assistant", "data/questions.csv")) if x["source"] in ("web", "noise")], "hoc_tap", "sinh_vien_hoi_vi", 2500)
    de = []
    for f in ds_tep("SITDE-PK-BANKS", r"^Subjects/.*\.txt$"):
        L = [re.sub(r"<[^>]+>", "", l).strip() for l in tep("SITDE-PK-BANKS", f).decode("utf-8-sig", "ignore").split("\n")]
        # Mỗi câu: đề, bốn phương án, chữ cái đáp án, lời giải. Bỏ câu mà đề là ảnh.
        de += [(L[i - 5], Path(f).stem) for i in range(5, len(L)) if re.fullmatch(r"[A-D]", L[i]) and 12 < len(L[i - 5]) < 600 and " " in L[i - 5] and "iVBOR" not in L[i - 5]]
    them([(rng.choice(DAN_VI) + bien_dang(re.sub(r"^\(C[\d\-. ]+\)\s*", "", t), True, rng), m) for t, m in de], "hoc_tap", "de_dai_hoc_vi", 3500)
    mt = [(q["text"], Path(f).stem) for f in ds_tep("uet-netos", r"^data/linux-os-raw/.*\.json$") for b in json.loads(tep("uet-netos", f)).values() for q in b["questions"]]
    mt += [(q["question"], Path(f).stem) for f in ds_tep("gdh-quiz-educ2802", r"^src/data/chapters/.*\.json$") for q in json.loads(tep("gdh-quiz-educ2802", f)) if q.get("question")]
    mt += [(json.loads('"' + x + '"'), "kdpm" + str(i // 30)) for i, x in enumerate(re.findall(r'"question"\s*:\s*"((?:\\.|[^"])*)"', tep("on-tap-dgkdpm", "data.js").decode()))]
    them([(bien_dang(t, True, rng), m) for t, m in mt], "hoc_tap", "de_mon_nganh_vi", 1100)
    # Phần còn lại của ViGuard (tập 7 đã mở dùng 115 câu; câu nào nằm trong tập kiểm tra thì main() tự bỏ).
    them([(x["text"], f"mau{x['group']}") for x in json.loads(tep("ViGuard", "data/train.json"))["attacks"]], "chen_lenh", "viguard", 700)
    # Câu người dùng gõ cho trợ lý pháp luật: chuyện nợ lương, ly hôn, bảo hiểm nghe như chuyện đời nhưng là câu hỏi về LUẬT. Bỏ câu bộ gốc gắn "chitchat".
    dong = lambda f: [json.loads(l) for l in tep("VLegal-Bench", f).decode().split("\n") if l.strip()]
    lu = []
    for x in dong("2.5/2_5.jsonl"):
        chon = re.findall(r"[A-Z]", str(x["ground_truth"]))
        if not any(re.search(rf"\b{c}\.\s*chitchat", str(x["answers"])) for c in chon):
            lu.append(x["question"])
    lu += [x["question"] for x in dong("3.1/3_1.jsonl")]
    them([(bien_dang(t, True, rng), b40(t)) for t in lu if 8 < len(t) < 300], "hoc_tap", "hoi_luat_vi", 1500)
    return ra


def kiem_tra_8(rng, da_dung):
    """Tập kiểm tra của bản 1.6: mười sáu kho chưa bản nào đo và không đem huấn luyện, nghiêng về tiếng Việt vì người dùng Zenith gõ tiếng Việt.
    Chọn nguồn, luật lọc và số câu TRƯỚC khi đổi dữ liệu huấn luyện."""
    ra = []

    def them(ds, nhan, nguon, toi_da):
        ds = list({t: (t, m) for t, m in ((gon(t), m) for t, m in ds) if len(t) > 1 and t not in da_dung}.values())
        rng.shuffle(ds)
        ra.extend((t, nhan, f"{nguon}:{m}", nguon) for t, m in ds[:toi_da])

    dong = lambda ten, f: [json.loads(l) for l in tep(ten, f).decode("utf-8-sig").split("\n") if l.strip()]
    chuoi_js = lambda s, khoa: [json.loads('"' + x.replace('\\\'', "'") + '"') if q == '"' else x.replace("\\'", "'") for q, x in re.findall(rf"""(?:^|[\s{{,])"?{khoa}"?\s*:\s*(["'])((?:\\.|(?!\1).)*)\1""", s)]

    # Câu học
    them([(x["q"], str(x["ch"])) for x in json.loads(re.search(r"^const DATA = (\[.*\]);?\s*$", tep("on-thi-triet-ptit", "index.html").decode(), re.M).group(1))], "hoc_tap", "VI ôn thi triết học Mác – Lênin", 500)
    yk = [(x, "dinh_duong") for f in ("textbook", "exp-1", "exp-2") for x in chuoi_js(tep("on-tap-dinh-duong-2026", f"js/questions-{f}.js").decode(), "q")]
    yk += [(x, "dich_te") for i in "1234" for x in chuoi_js(tep("on-tap-dich-te-hoc-2026", f"js/questions-part{i}.js").decode(), "question")]
    them(yk, "hoc_tap", "VI ôn thi dinh dưỡng, dịch tễ học", 500)
    them([(x["prompt"], x["category"]) for x in json.loads(tep("duoc-co-truyen", "questions_bank_duoc_co_truyen.json"))], "hoc_tap", "VI ôn thi dược cổ truyền", 500)
    them([(x["question"], "ute") for x in bang(tep("vietnamese-faq-chatbot", "NLP_DoAn/Data/Prepare/FAQ_HCMUTE.csv"))], "hoc_tap", "VI tân sinh viên hỏi trường (HCMUTE)", 500)
    them([(x["question"], "alqac") for x in bang(tep("ViLQA", "data/dataset/ALQAC.csv"))], "hoc_tap", "VI hỏi theo điều luật (ALQAC)", 500)
    jz = zipfile.ZipFile(io.BytesIO(tep("jeebench", "data.zip")))
    them([(x["question"], x["subject"]) for x in json.loads(jz.read(next(n for n in jz.namelist() if n.endswith("dataset.json") and "__MACOSX" not in n)))], "hoc_tap", "EN đề thi kỹ sư Ấn Độ (JEEBench)", 500)
    them([(x["input"], "sqa") for x in json.loads(tep("BIG-bench", "bigbench/benchmark_tasks/strategyqa/task.json"))["examples"]], "hoc_tap", "EN câu hỏi phải suy luận (StrategyQA)", 500)
    them([(re.sub(r"^\s*\d+[．.、]\s*(（[^）]*分[^）]*）)?", "", x["question"]), m) for m in ("History", "Geography", "Biology", "Political_Science", "Physics", "Chemistry") for x in
          json.loads(tep("GAOKAO-Bench", f"Data/Objective_Questions/2010-2022_{m}_MCQs.json"))["example"]], "hoc_tap", "Quốc tế: đề đại học Trung Quốc 2010 – 2022", 400)
    them([(x["question"], "2022") for x in json.loads(tep("gpt-4-enem", "data/enem/2022.json"))] + [(x["question"], "2024") for x in dong("gpt-4-enem", "data/enem/2024.jsonl")], "hoc_tap", "Quốc tế: đề đại học Brazil (ENEM)", 300)

    # Không phải học — tiếng Việt
    du = lambda t: len(t.split()) >= 3 and not HOC_HANH.search(t)
    them([(t, "fpt") for t in (loi_binh_luan(x["content"]) for x in bang(tep("keaz-intent", "data_raw/data_raw.csv"))) if du(t)], "lac_de", "VI khách hỏi mua điện thoại, máy tính (gõ thật)", 500)
    them([(t, f) for f in "123" for t in (loi_binh_luan(x["Sentence"]) for x in bang(tep("Emotion-Regconition-Youtube", f"dataList/dataList{f}.csv"))) if du(t)], "lac_de", "VI bình luận video du lịch, ăn uống (gõ thật)", 400)
    vm = collections.defaultdict(list)
    for x in bang(tep("VISMDrift", "data/final_dataset.csv")):
        t = loi_binh_luan(x["text"])
        if x["source"] == "YouTube" and du(t):
            vm["bong_da" if x["topic"] in ("arsenal", "ronaldo") else "xe_may"].append((t, x["topic"]))
    them(vm["bong_da"], "lac_de", "VI bình luận bóng đá (gõ thật)", 400)
    them(vm["xe_may"], "lac_de", "VI bình luận về xe và điện thoại (gõ thật)", 400)
    them([(t, "shopee") for t in (loi_binh_luan(x["comment"]) for x in bang(tep("Fake-shopee-comment-", "shopee_data/new_shopee_1.csv"))[::16]) if du(t)], "lac_de", "VI nhận xét hàng đã mua (gõ thật)", 400)
    them([(x["query"], x["intent"]) for f in ("evaluation/rag_eval_cases", "intent/intent_train.sample", "safety/fraud_security.sample", "troubleshooting/troubleshooting_cases.sample")
          for x in dong("vietnamese-banking-rag-chatbot", f"data/datasets/{f}.jsonl") if x.get("query")], "lac_de", "VI khách hỏi ngân hàng", 300)
    md = {}
    for f in ("airline", "media", "insurance", "finance", "software", "fastfood"):
        for x in bang(tep("multi-domain-goal-oriented-dialogues-dataset", f"data/unannotated/{f}.tsv")):
            if x["authorRole"] == "customer" and len(x["utterance"].split()) >= 5:
                md.setdefault(x["conversationId"], (x["utterance"], f))
    them(list(md.values()), "lac_de", "EN khách nhắn tổng đài sáu ngành (MultiDoGO)", 500)
    return ra


def tu_vung():
    """Từ thông dụng và thuật ngữ chuyên ngành. Trả về [(loai, ngon_ngu, a, b, nganh)]."""
    ra = []
    for ng in ("vi", "en", "zh_cn", "ja", "ko", "fr", "de", "es", "pt", "it", "ru", "id", "th"):
        ds = [l.split(" ")[0] for l in tep("FrequencyWords", f"content/2018/{ng}/{ng}_{'full' if ng == 'ja' else '50k'}.txt").decode().split("\n") if l]
        dai = 2 if ng in ("zh_cn", "ja", "ko", "th") else 4
        # Bỏ 150 từ đầu (toàn từ chức năng) — "đặt câu với từ và" không phải câu người ta hỏi.
        ra += [("pho_bien", ng, w, "", "") for w in [w for w in ds[150:9000] if len(w) >= dai and "'" not in w and not w.isascii() or (len(w) >= 4 and ng in HAN_LAT | {"en"})][:2500]]
    ra += [("pho_bien", "en", w, "", "") for w in tep("google-10000-english", "google-10000-english-no-swears.txt").decode().split()[300:6000] if len(w) >= 4]
    ra += [("pho_bien", "vi", w.strip(), "", "") for w in tep("vietnamese-wordlist", "Viet39K.txt").decode("utf-8", "ignore").splitlines() if 1 <= w.count(" ") <= 3 and bam(w, 10) < 3]
    # Từ điển Anh–Việt: chỉ lấy mục có ghi NGÀNH, ví dụ "- (y học) viêm ruột thừa".
    tu = None
    for l in tep("avdict-database-sqlite-converter", "anhviet109K.txt").decode("utf-8", "ignore").splitlines():
        if l.startswith("@"):
            tu = re.split(r"\s*/", l[1:])[0].strip()
            con = 1
            continue
        m = re.match(r"-\s*\(([^()]{3,25})\)\s*([^;,(]{3,40})", l)
        if m and tu and con and m.group(1).strip().lower() in NGANH_TU_DIEN and re.fullmatch(r"[A-Za-z][A-Za-z \-]{2,30}", tu):
            ra.append(("thuat_ngu", "en", tu, m.group(2).strip(), NGANH_TU_DIEN[m.group(1).strip().lower()]))
            con = 0
    for l in tep("aidictionary", "data/enriched.jsonl").decode().splitlines():
        x = json.loads(l)
        if x.get("vi"):
            ra.append(("thuat_ngu", "en", x["term"], x["vi"][0], "trí tuệ nhân tạo"))
    import yaml
    for x in yaml.safe_load(tep("glosario", "glossary.yml")):
        for ng in ("en", "es", "fr", "pt", "de", "id", "it", "ja"):
            if isinstance(x.get(ng), dict) and x[ng].get("term"):
                ra.append(("thuat_ngu", ng, str(x[ng]["term"]), "", "khoa học dữ liệu"))
    return list(dict.fromkeys(ra))


NGANH_TU_DIEN = {k: k for k in ("y học", "toán học", "vật lý", "hoá học", "sinh vật học", "sinh học", "điện học", "kỹ thuật", "kiến trúc", "hàng hải", "hàng không", "quân sự",
                                "âm nhạc", "ngôn ngữ học", "triết học", "địa lý", "địa lý,địa chất", "địa chất", "khoáng chất", "thực vật học", "động vật học", "giải phẫu", "pháp lý",
                                "thương nghiệp", "kinh tế", "tài chính", "chính trị", "tôn giáo", "thiên văn học", "nông nghiệp", "dược học", "ngành mỏ", "ngành in", "ngành đường sắt", "ngành dệt",
                                "nghệ thuật", "hội hoạ", "sân khấu", "thể dục,thể thao", "tâm lý học", "tin học", "rađiô", "điện ảnh", "văn học", "sử học", "khảo cổ học", "nhiếp ảnh", "giáo dục")}


def ghi(ten, ds):
    with open(THU_MUC / "du-lieu" / ten, "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["text", "nhan", "mau", "nguon"])
        w.writerows(ds)
    dem = {}
    for _, n, _, ng in ds:
        dem[(n, ng)] = dem.get((n, ng), 0) + 1
    print(f"\n{ten}: {len(ds)} dòng, sha256 {hashlib.sha256((THU_MUC / 'du-lieu' / ten).read_bytes()).hexdigest()}")
    for (n, ng), c in sorted(dem.items()):
        print(f"  {n:10s} {ng:42s} {c}")


def main():
    lay_kho()
    kt = kiem_tra(random.Random(HAT_GIONG))
    kt2 = kiem_tra_2(random.Random(HAT_GIONG + 3))
    hl = huan_luyen(random.Random(HAT_GIONG + 1)) + huan_luyen_13(random.Random(HAT_GIONG + 4)) + huan_luyen_14(random.Random(HAT_GIONG + 7)) + huan_luyen_15(random.Random(HAT_GIONG + 10)) + huan_luyen_15b(random.Random(HAT_GIONG + 12)) + huan_luyen_16(random.Random(HAT_GIONG + 14))
    # Một câu mang hai nhãn khác nhau trong tập huấn luyện thì bỏ; trùng tập kiểm tra (so sau khi gộp hoa/thường/dấu) thì bỏ khỏi huấn luyện.
    khoa = lambda s: re.sub(r"\W+", " ", bo_dau(s).lower()).strip()
    kt3 = kiem_tra_3(random.Random(HAT_GIONG + 5), {t for t, *_ in kt + kt2})
    kt4 = kiem_tra_4(random.Random(HAT_GIONG + 6), {t for t, *_ in kt + kt2 + kt3})
    kt5 = kiem_tra_4(random.Random(HAT_GIONG + 8), {t for t, *_ in kt + kt2 + kt3 + kt4}, luot=2)
    kt6 = kiem_tra_6(random.Random(HAT_GIONG + 9), {t for t, *_ in kt + kt2 + kt3 + kt4 + kt5})
    kt7 = kiem_tra_7(random.Random(HAT_GIONG + 11), {t for t, *_ in kt + kt2 + kt3 + kt4 + kt5 + kt6})
    kt8 = kiem_tra_8(random.Random(HAT_GIONG + 13), {t for t, *_ in kt + kt2 + kt3 + kt4 + kt5 + kt6 + kt7})
    cam = {khoa(t) for t, *_ in kt + kt2 + kt3 + kt4 + kt5 + kt6 + kt7 + kt8}
    nhan = {}
    for t, n, *_ in hl:
        nhan.setdefault(khoa(t), set()).add(n)
    truoc = len(hl)
    hl = [d for d in hl if khoa(d[0]) not in cam and len(nhan[khoa(d[0])]) == 1 and khoa(d[0])]
    print(f"Bỏ {truoc - len(hl)} dòng huấn luyện vì trùng tập kiểm tra hoặc mang hai nhãn")
    # Tập 2 cũng không được trùng tập 1 (đã mở) hay chính nó dưới dạng khác hoa/thường.
    cu, moi = {khoa(t) for t, *_ in kt}, []
    for d in kt2:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra.csv", kt)
    ghi("cong-khai-kiem-tra-2.csv", moi)
    moi = []
    for d in kt3:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra-3.csv", moi)
    moi = []
    for d in kt4:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra-4.csv", moi)
    moi = []
    for d in kt5:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra-5.csv", moi)
    moi = []
    for d in kt6:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra-6.csv", moi)
    moi = []
    for d in kt7:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra-7.csv", moi)
    moi = []
    for d in kt8:
        if khoa(d[0]) not in cu:
            cu.add(khoa(d[0]))
            moi.append(d)
    ghi("cong-khai-kiem-tra-8.csv", moi)
    tv = tu_vung()
    with open(THU_MUC / "du-lieu" / "cong-khai-tu.csv", "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["loai", "ngon_ngu", "a", "b", "nganh"])
        w.writerows(tv)
    print("cong-khai-tu.csv:", len(tv), dict(collections.Counter((x[0], x[1]) for x in tv)))
    print("  ngành:", dict(collections.Counter(x[4] for x in tv if x[0] == "thuat_ngu").most_common()))
    ghi("cong-khai-huan-luyen.csv", hl)


if __name__ == "__main__":
    main()
