@echo off
rem 🆕 (2026-11-15, đợt 40) ĐẨY LÊN GITHUB — bấm đúp để đưa các thay đổi lên GitHub; Render tự deploy khi CI xanh.
rem
rem VÌ SAO có tệp này: Claude không push được từ máy của nó (kho riêng tư, tài khoản GitHub chưa liên kết với Claude),
rem nên bước cuối phải chạy trên máy này, nơi Git đã đăng nhập sẵn. Tệp đi đúng thứ tự an toàn:
rem   1) build + test lại ngay trên máy — ĐỎ thì dừng, không commit gì;
rem   2) git add -A, rồi CHẶN nếu có tệp khoá thật (appsettings*.json) lọt vào — .gitignore đã chặn, đây là chốt thứ hai
rem      vì nếu khoá lên GitHub một lần thì lịch sử commit giữ mãi, phải đổi khoá ở mọi nhà cung cấp;
rem   3) 🆕 (2026-11-30, đợt 47) quét KHOÁ API trong MỌI commit cũ + phần vừa add (tools\kiem-tra\quet-khoa-lich-su.ps1) —
rem      kho sắp chuyển sang CÔNG KHAI để thầy chấm, mà khoá nằm trong một commit cũ cũng lộ y như khoá ở bản mới nhất;
rem   4) commit, push.
rem Không đụng cơ sở dữ liệu. Không tự pull/rebase: nếu GitHub có commit mới hơn, push sẽ báo lỗi và dừng để xử lý tay.
chcp 65001 >nul
cd /d "%~dp0"
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" ( echo Khong tim thay Zenith.sln - hay mo tep nay trong thu muc ZenithFinal. & pause & exit /b 1 )
if not exist ".git" ( echo Thu muc nay khong phai kho git. & pause & exit /b 1 )
echo Thu muc: %CD%
rem 🆕 (2026-12-02, đợt 47) CHẶN CHẠY CHỒNG. Lần chạy 02/12 hỏng vì tệp được bấm đúp hai lần: lần đầu đang chạy test
rem (testhost.exe giữ các DLL trong Zenith.Web.Tests\bin), lần sau build không chép đè được ⇒ MSB3027 "file is locked by
rem testhost" — trông như lỗi code nhưng không phải. Visual Studio đang chạy test cũng gây đúng lỗi này. Kiểm TRƯỚC khi ghi
rem log-push.txt để lần chạy thứ hai không ghi đè log của lần đang chạy.
tasklist /fi "imagename eq testhost.exe" 2>nul | findstr /i "testhost.exe" >nul
if not errorlevel 1 ( echo DANG CO TIEN TRINH TEST KHAC CHAY - testhost.exe. Co the tep nay dang chay o mot cua so khac, hoac Visual Studio dang chay test. Doi no xong, hoac tat testhost.exe trong Task Manager, roi chay lai. & pause & exit /b 1 )
echo bat dau %DATE% %TIME% > log-push.txt

for /f %%b in ('git rev-parse --abbrev-ref HEAD') do set NHANH=%%b
if /i not "%NHANH%"=="main" ( echo Dang o nhanh %NHANH%, khong phai main - dung lai. & pause & exit /b 1 )

echo [1/4] dotnet build ...
dotnet build > log-build.txt 2>&1
if errorlevel 1 ( echo BUILD LOI - khong push. Xem log-build.txt & echo build loi >> log-push.txt & pause & exit /b 1 )

echo [2/4] dotnet test ...
dotnet test --no-build > log-test.txt 2>&1
if errorlevel 1 ( echo TEST DO - khong push. Xem log-test.txt & echo test do >> log-push.txt & pause & exit /b 1 )
findstr /c:"Passed!" log-test.txt
findstr /c:"Passed!" log-test.txt >> log-push.txt

echo [3/4] git add + commit ...
git add -A
rem 🔧 Chốt thứ hai cho khoá thật: so khớp nguyên dòng đường dẫn (appsettings.Example.json không chứa khoá nên được phép).
git diff --cached --name-only > "%TEMP%\zenith-staged.txt"
findstr /i /x /l /c:"Zenith.Web/appsettings.json" /c:"Zenith.Web/appsettings.Development.json" /c:"Zenith.Web/appsettings.Production.json" /c:"Zenith.Web/appsettings.Admin.json" "%TEMP%\zenith-staged.txt" >nul
if not errorlevel 1 ( git reset -q & echo CO TEP KHOA THAT SAP BI DUA LEN - da huy add, khong push. & echo chan khoa that >> log-push.txt & pause & exit /b 1 )
rem 🆕 (2026-11-30, đợt 47) Chốt thứ ba: quét khoá trong toàn bộ lịch sử + phần đã add. Bộ quét chỉ in LOẠI khoá, commit và
rem tên tệp — không in giá trị khoá — nên gửi log-quet-khoa.txt cho Claude là an toàn.
powershell -NoProfile -ExecutionPolicy Bypass -File "tools\kiem-tra\quet-khoa-lich-su.ps1" > log-quet-khoa.txt 2>&1
if errorlevel 1 ( git reset -q & type log-quet-khoa.txt & echo CO CHUOI GIONG KHOA API - da huy add, khong push. Gui log-quet-khoa.txt cho Claude. & echo chan quet khoa >> log-push.txt & pause & exit /b 1 )
type log-quet-khoa.txt
type log-quet-khoa.txt >> log-push.txt
git status --short
git status --short >> log-push.txt
git diff --cached --quiet
if not errorlevel 1 goto khong_co_gi
call :viet_loi_commit
git commit -q -F "%TEMP%\zenith-msg.txt"
if errorlevel 1 ( echo COMMIT LOI. & echo commit loi >> log-push.txt & pause & exit /b 1 )
goto day_len

:khong_co_gi
echo Khong co thay doi moi de commit - van thu push phong khi con commit chua day.

:day_len
echo [4/4] git push ...
git push origin main
set KQ=%ERRORLEVEL%
git log -1 --oneline >> log-push.txt
git status -sb >> log-push.txt
echo     ma thoat push %KQ% >> log-push.txt
if not "%KQ%"=="0" ( echo PUSH LOI - xem thong bao o tren. Neu GitHub co commit moi hon, quay lai Claude va nhan "xong". & pause & exit /b 1 )
echo.
echo DA PUSH. GitHub chay CI khoang 10 phut; xanh thi Render tu deploy.
echo Bo quet khoa bao SACH o tren thi co the chuyen kho sang Public (GitHub - Settings - Danger Zone).
echo Quay lai Claude va nhan "xong".
pause
exit /b 0

rem 🔧 (2026-12-02, đợt 47) Khối commit + push phía trên từng bị MẤT ở bản 30/11: lần thay lời commit tìm chuỗi
rem ":viet_loi_commit" và khớp nhầm vào dòng "call :viet_loi_commit" (chuỗi con), nên cắt bỏ từ đó tới nhãn. Hậu quả:
rem "call" không thấy nhãn, tệp chạy thẳng tới "exit /b 0" và tự đóng — không commit, không push, không báo lỗi.
:viet_loi_commit
> "%TEMP%\zenith-msg.txt" echo Dot 53.2-53.4: bo phan loai tin nhan ban 1.1.0 + cai dat BERT tren Windows
>> "%TEMP%\zenith-msg.txt" echo.
>> "%TEMP%\zenith-msg.txt" echo - Ban 1.1.0: them mau cau nho lam viec kieu menh lenh. Tap kiem tra tin that moi (gan nhan, khoa truoc; tieu chi commit truoc khi do): chan nham cau hoc 25,3%% -^> 5,3%%. Niem phong: F1 0,839 -^> 0,885, chan nham 3,2%% -^> 0%%. Van chay bong.
>> "%TEMP%\zenith-msg.txt" echo - rut_tin_claude.py: rut mau tin that tu ban xuat du lieu Claude (luat co dinh, hat giong co dinh, --loai-tru).
>> "%TEMP%\zenith-msg.txt" echo - requirements*.txt chi con ky tu ASCII: pip tren Windows doc theo cp1258 va vo vi chu thich co dau.
>> "%TEMP%\zenith-msg.txt" echo - requirements-bert.txt khong ghim numpy 2.5 nua (ban nay bo Python 3.11); ban 2 khong huan luyen lai ban 1.
>> "%TEMP%\zenith-msg.txt" echo - huan_luyen_bert.py: bao loi mot cau khi thieu thu vien, ep UTF-8 cho stdout khi chuyen huong ra tep.
>> "%TEMP%\zenith-msg.txt" echo - README: lenh PowerShell goi thang python.exe trong venv (PowerShell chan Activate.ps1).
>> "%TEMP%\zenith-msg.txt" echo - huan_luyen_bert.py: tat hub kernels (USE_HUB_KERNELS=NO) - mang chap mot nhip lam do ca luot huan luyen.
>> "%TEMP%\zenith-msg.txt" echo - export_chat.sql: dem truoc so tin/so nguoi, thay xuong dong trong tin; .gitignore chan moi dang du-lieu/that*.
>> "%TEMP%\zenith-msg.txt" echo Test: 2.106 + 136. Ma C#: mo hinh nhung 1.1.0, nhan dong tin that tren trang Bo loc tin nhan. Khong migration.
>> "%TEMP%\zenith-msg.txt" echo.
>> "%TEMP%\zenith-msg.txt" echo Co-Authored-By: Claude Opus 5.5 ^<noreply@anthropic.com^>
>> "%TEMP%\zenith-msg.txt" echo Claude-Session: https://claude.ai/code/session_01NTxmek5ekXLT2R8ZD2BG4K
exit /b 0
