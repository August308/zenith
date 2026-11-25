@echo off
rem 🆕 (2026-11-15, đợt 40) ĐẨY LÊN GITHUB — bấm đúp để đưa các thay đổi lên GitHub; Render tự deploy khi CI xanh.
rem
rem VÌ SAO có tệp này: Claude không push được từ máy của nó (kho riêng tư, tài khoản GitHub chưa liên kết với Claude),
rem nên bước cuối phải chạy trên máy này, nơi Git đã đăng nhập sẵn. Tệp đi đúng thứ tự an toàn:
rem   1) build + test lại ngay trên máy — ĐỎ thì dừng, không commit gì;
rem   2) git add -A, rồi CHẶN nếu có tệp khoá thật (appsettings*.json) lọt vào — .gitignore đã chặn, đây là chốt thứ hai
rem      vì nếu khoá lên GitHub một lần thì lịch sử commit giữ mãi, phải đổi khoá ở mọi nhà cung cấp;
rem   3) commit, push.
rem Không đụng cơ sở dữ liệu. Không tự pull/rebase: nếu GitHub có commit mới hơn, push sẽ báo lỗi và dừng để xử lý tay.
chcp 65001 >nul
cd /d "%~dp0"
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" ( echo Khong tim thay Zenith.sln - hay mo tep nay trong thu muc ZenithFinal. & pause & exit /b 1 )
if not exist ".git" ( echo Thu muc nay khong phai kho git. & pause & exit /b 1 )
echo Thu muc: %CD%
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
echo Quay lai Claude va nhan "xong".
pause
exit /b 0

:viet_loi_commit
> "%TEMP%\zenith-msg.txt" echo Dot 43 + 44: sua toan bo phat hien review (Backend 7 -^> 10, UI 7 -^> 10) va soat lai logic
>> "%TEMP%\zenith-msg.txt" echo.
>> "%TEMP%\zenith-msg.txt" echo Gia su nop trong het 500; chat kiem quyen documentId; /quiz het N+1; chat toi da 4000 ky tu;
>> "%TEMP%\zenith-msg.txt" echo chan nop quiz hai lan; loi AI bang tieng Viet; Admin Nguoi dung phan trang. Logic 4 controller
>> "%TEMP%\zenith-msg.txt" echo (Chat, AdminExam, Quiz, Document) doi sang Application; 22 view het nhan entity domain.
>> "%TEMP%\zenith-msg.txt" echo Them Zenith.Web.Tests (23 test: phan quyen, CSRF moi POST, IDOR moi action, moi trang, kien truc, hoi quy).
>> "%TEMP%\zenith-msg.txt" echo Giao dien: CLS duoi 0.01 (phong du phong chinh so do), tuong phan dat ca che do sang, 2 ho phong, 6 bac co chu,
>> "%TEMP%\zenith-msg.txt" echo co cham 44px tren dien thoai, du vong tieu diem, nut khoa khong bam duoc bang phim; axe 0 vi pham.
>> "%TEMP%\zenith-msg.txt" echo Dot 44: chan nop trang o Gia su xet gia tri (o dien khuyet rong van lot); nop quiz trung tra du nhan xet,
>> "%TEMP%\zenith-msg.txt" echo kiem trung ca khi nop song song; /admin/users?page khong lo khong tran so; Back sau khi nop khong ket nut.
>> "%TEMP%\zenith-msg.txt" echo sw.js v37. 1896 + 23 test dat, check_all sach, khong migration.
>> "%TEMP%\zenith-msg.txt" echo.
>> "%TEMP%\zenith-msg.txt" echo Co-Authored-By: Claude Opus 5.5 ^<noreply@anthropic.com^>
>> "%TEMP%\zenith-msg.txt" echo Claude-Session: https://claude.ai/code/session_01NTxmejXr4w5W3F4cXBkG7u
exit /b 0
