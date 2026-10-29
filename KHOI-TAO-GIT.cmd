@echo off
rem 🆕 (2026-10-25, đợt 29) KHỞI TẠO GIT CHO DỰ ÁN — chạy MỘT lần.
rem
rem VÌ SAO: dự án có .gitignore nhưng chưa có kho Git, nên không có lịch sử: một lần giải nén đè nhầm hay
rem một đợt sửa hỏng là không quay lại được. Tệp này tạo kho, KIỂM rằng không tệp appsettings thật nào bị
rem đưa vào (thấy là dừng, không commit), rồi tạo mốc đầu tiên. Chưa đẩy lên đâu cả — đẩy lên GitHub là
rem việc August tự quyết sau.
chcp 65001 >nul
cd /d "%~dp0"
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" ( echo Khong tim thay Zenith.sln & pause & exit /b 1 )
echo Thu muc: %CD%

where git >nul 2>&1
if errorlevel 1 (
  echo CHUA CAI GIT. Tai o https://git-scm.com/download/win , cai xong chay lai tep nay. > log-git.txt
  type log-git.txt
  pause & exit /b 1
)

if exist ".git" (
  echo Da co kho Git roi - khong khoi tao lai. > log-git.txt
  git status --short >> log-git.txt 2>&1
  type log-git.txt
  pause & exit /b 0
)

git init -b main > log-git.txt 2>&1
rem Chưa đặt tên/email cho Git thì dùng tên GitHub của August (email noreply của GitHub, không lộ email thật).
git config user.name >nul 2>&1 || git config user.name "August308"
git config user.email >nul 2>&1 || git config user.email "August308@users.noreply.github.com"
git add -A >> log-git.txt 2>&1

rem KIỂM: không tệp appsettings thật nào được đưa vào kho (chỉ appsettings.Example.json được phép).
git diff --cached --name-only | findstr /i "appsettings" | findstr /v /i "appsettings.Example.json" > log-git-lo.txt
for %%A in (log-git-lo.txt) do if %%~zA GTR 0 (
  echo DUNG LAI: cac tep sau chua khoa that ma sap vao kho: >> log-git.txt
  type log-git-lo.txt >> log-git.txt
  rmdir /s /q .git
  type log-git.txt
  pause & exit /b 1
)
del log-git-lo.txt

git commit -q -m "Mốc đầu tiên: Zenith sau đợt 29 (build 0 lỗi, 1.764 test đạt)" >> log-git.txt 2>&1
echo. >> log-git.txt
git log --oneline -1 >> log-git.txt 2>&1
for /f %%n in ('git ls-files ^| find /c /v ""') do echo So tep trong kho: %%n >> log-git.txt
echo ma thoat %ERRORLEVEL% >> log-git.txt
type log-git.txt
echo.
echo Xong. Quay lai Claude va nhan "xong".
pause
