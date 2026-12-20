@echo off
rem 🆕 (2026-10-25, đợt 29) SINH MIGRATION BẰNG CHÍNH dotnet ef (không viết tay) rồi kiểm lại tất cả.
rem
rem VÌ SAO: lần kiểm thật đầu tiên cho thấy snapshot viết tay lệch mô hình (thừa chỉ mục
rem IX_UserActivityLogs_UserId từ đợt 7). Để EF tự sinh migration thì cả .Designer.cs lẫn snapshot đều
rem do EF viết — đúng từng dòng với mô hình, và hết luôn rủi ro "snapshot viết tay" cho các lần sau.
rem
rem 🔧 (25/10, lần 2) DỪNG NGAY KHI BUILD ĐỎ. Lần chạy trước build lỗi nhưng tệp vẫn chạy tiếp, và
rem "migrations add --no-build" dùng bản dựng CŨ (chưa có cột mới) ⇒ sinh ra một migration RỖNG. Nay:
rem   • build đỏ ⇒ dừng, không sinh gì;
rem   • nếu đã có migration cùng tên mà CHƯA áp vào cơ sở dữ liệu (bản rỗng lần trước) ⇒ gỡ nó trước rồi sinh lại.
rem Không đụng tới appsettings*.json.
chcp 65001 >nul
cd /d "%~dp0"
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" (
  echo Khong tim thay Zenith.sln - hay mo tep nay trong thu muc ZenithFinal.
  pause
  exit /b 1
)
echo Thu muc: %CD%
rem TÊN MIGRATION — Claude sửa dòng này mỗi lần cần migration mới (lần trước: WeaknessRemediation).
rem 🔧 (2026-11-25, đợt 45) Quiz.RetryOfAttemptId + chỉ mục duy nhất lọc (UserId, RetryOfAttemptId); QuizStart.AdaptiveAnswersJson
rem + QuizStart.ServedQuestionId (concurrency token) — xem CreateRetryQuizCommand và AdaptiveProgress.
rem 🆕 (2026-12-17, đợt 55) Ví token: ba bảng TokenWallets (Id = mã người dùng, Version là token đồng thời),
rem TokenUsageLogs, TokenTopUpOrders (TxnRef duy nhất, Status là token đồng thời) — xem TokenConfigurations.cs.
set TEN=Dot55ViToken
rem Migration đứng NGAY TRƯỚC %TEN% — dùng để lùi cơ sở dữ liệu nếu bản %TEN% cũ (rỗng) đã lỡ được áp.
set TRUOC=Dot46BangChungHoc
set EF=--project Zenith.Infrastructure --startup-project Zenith.Web --no-build
rem 🔧 (26/10, lần 3) CHỐNG CHẠY HAI CỬA SỔ CÙNG LÚC. Lần chạy 26/10 có hai bản chạy song song: hai lệnh build
rem tranh nhau tệp .dll, "migrations add" đọc phải bản dựng CŨ và sinh migration RỖNG. Nay có tệp khoá; mọi đường
rem thoát đều đi qua :ket để xoá khoá. Kẹt khoá vì đóng cửa sổ giữa chừng thì tự xoá tệp .dang-chay.lock rồi chạy lại.
if exist ".dang-chay.lock" (
  echo DANG CO MOT CUA SO KHAC CHAY TEP NAY - doi no xong.
  echo Neu chac chan khong co cua so nao, xoa tep .dang-chay.lock roi chay lai.
  pause
  exit /b 1
)
echo khoa > .dang-chay.lock
del /q log-build2.txt log-ef-add.txt log-ef-remove.txt log-ef.txt log-ef-model.txt log-test.txt 2>nul

echo [1/6] dotnet build ...
dotnet build > log-build.txt 2>&1
if errorlevel 1 ( echo     ma thoat 1 >> log-build.txt & echo BUILD LOI - dung lai. Nhan "xong" cho Claude doc log. & goto :loi )
echo     ma thoat 0 >> log-build.txt

echo [2/6] go migration %TEN% cu neu co ...
if not exist "Zenith.Infrastructure\Migrations\*_%TEN%.cs" goto :them
rem Lùi CSDL về %TRUOC% nếu bản cũ lỡ được áp, rồi gỡ bằng EF để snapshot cũng được trả lại.
dotnet ef database update %TRUOC% %EF% > log-ef-remove.txt 2>&1
dotnet ef migrations remove %EF% >> log-ef-remove.txt 2>&1
if not errorlevel 1 goto :dabuild
rem EF không gỡ được. Chỉ được tự xoá tệp khi bản cũ RỖNG (không có lệnh migrationBuilder nào) - khi đó snapshot
rem chưa hề bị đổi nên xoá hai tệp là đủ. Bản cũ có nội dung thì dừng, không đoán.
findstr /m /c:"migrationBuilder." "Zenith.Infrastructure\Migrations\*_%TEN%.cs" >nul
if not errorlevel 1 ( echo KHONG GO DUOC migration %TEN% co noi dung - xem log-ef-remove.txt & goto :loi )
del /q "Zenith.Infrastructure\Migrations\*_%TEN%.cs" "Zenith.Infrastructure\Migrations\*_%TEN%.Designer.cs"
echo     da xoa tay migration rong %TEN% >> log-ef-remove.txt
:dabuild
dotnet build > log-build.txt 2>&1
if errorlevel 1 ( echo BUILD LOI sau khi go - dung lai. & goto :loi )

:them
echo [3/6] dotnet ef migrations add %TEN% ...
dotnet ef migrations add %TEN% %EF% > log-ef-add.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-ef-add.txt
rem Chặn migration RỖNG ngay tại đây: có thay đổi mô hình mà bản sinh ra không có lệnh nào nghĩa là EF đọc bản dựng cũ.
findstr /m /c:"migrationBuilder." "Zenith.Infrastructure\Migrations\*_%TEN%.cs" >nul
if errorlevel 1 ( echo MIGRATION SINH RA BI RONG - dung lai, khong ap vao CSDL. >> log-ef-add.txt & echo MIGRATION RONG - dung lai. Nhan "xong" cho Claude. & goto :loi )

echo [4/6] build lai (co migration moi) ...
dotnet build > log-build2.txt 2>&1
if errorlevel 1 ( echo     ma thoat 1 >> log-build2.txt & echo BUILD LOI - dung lai. & goto :loi )
echo     ma thoat 0 >> log-build2.txt

echo [5/6] database update + kiem mo hinh ...
dotnet ef database update %EF% > log-ef.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-ef.txt
dotnet ef migrations has-pending-model-changes %EF% > log-ef-model.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-ef-model.txt

echo [6/6] dotnet test ...
dotnet test --no-build > log-test.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-test.txt

echo.
echo Xong. Quay lai Claude va nhan "xong".
del /q .dang-chay.lock 2>nul
pause
exit /b 0

:loi
del /q .dang-chay.lock 2>nul
pause
exit /b 1
