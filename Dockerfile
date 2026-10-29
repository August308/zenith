# ══════════════════════════════════════════════════════════════════════════════════════════════════════════════════════
# 🆕 (2026-10-29, đợt 33) ĐÓNG GÓI ZENITH THÀNH IMAGE DOCKER — để chạy trên Render (render.yaml) hoặc bất kỳ máy Linux nào.
#
# Vì sao Docker: Render không có môi trường .NET dựng sẵn (chỉ Node/Bun, Python, Ruby, Go, Rust, Elixir — tài liệu Render ghi rõ .NET phải dùng Docker) — ứng dụng .NET lên
# Render bằng Dockerfile. Hai tầng: tầng "build" có SDK (~800 MB) để biên dịch; tầng chạy chỉ có runtime ASP.NET (~220 MB)
# và kết quả publish — image nhỏ, không mang trình biên dịch hay mã nguồn ra môi trường chạy.
#
# Bí mật KHÔNG BAO GIỜ vào image: .dockerignore loại mọi appsettings*.json trừ bản Example. Cấu hình thật đi vào bằng biến
# môi trường lúc chạy (Render → Environment), xem render.yaml và HUONG-DAN-DEPLOY-RENDER.md.
# Kiểm tra: CI (.github/workflows/ci.yml, job "docker") dựng đúng tệp này và chạy thử trên SQL Server trống mỗi lần đẩy mã.
# ══════════════════════════════════════════════════════════════════════════════════════════════════════════════════════

# ── Tầng 1: biên dịch ────────────────────────────────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Chép cả mã nguồn rồi mới restore (không tách bước chép .csproj để tận dụng bộ đệm): một tệp global.json /
# Directory.Build.props / NuGet.config ở gốc dự án sẽ đổi cách restore — chép thiếu chúng ở bước đầu thì restore và
# publish chạy theo hai bộ quy tắc khác nhau. Render dựng lại từ đầu mỗi lần deploy nên bộ đệm tầng gần như không có ích.
COPY . .
RUN dotnet restore Zenith.Web/Zenith.Web.csproj
# UseAppHost=false: không cần tệp chạy riêng cho Linux, khởi động bằng "dotnet Zenith.Web.dll".
RUN dotnet publish Zenith.Web/Zenith.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ── Tầng 2: chạy ─────────────────────────────────────────────────────────────────────────────────────────────────────
# Bản Debian (không phải Alpine) vì có sẵn ICU: Zenith dùng CultureInfo("vi-VN") để xếp tên chủ đề và in ngày "Thứ Hai,
# 27/10"; Alpine mặc định chạy chế độ "bất biến văn hoá" ⇒ new CultureInfo("vi-VN") ném lỗi.
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# DOTNET_gcServer=0: bộ gom rác kiểu máy trạm — dùng ÍT bộ nhớ hơn hẳn kiểu máy chủ (mặc định của ASP.NET). Gói miễn phí
# của Render chỉ có 512 MB; kiểu máy chủ giữ sẵn vùng nhớ lớn cho mỗi lõi, dễ chạm trần và bị Render giết tiến trình.
# TZ: chỉ để nhật ký container in giờ Việt Nam cho dễ đọc. Mọi phép tính "hôm nay" trong mã đã dùng VietnamTime, không
# phụ thuộc biến này (xem chú thích đầu Program.cs).
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=0 \
    TZ=Asia/Ho_Chi_Minh

COPY --from=build /app/publish .

# Chạy bằng tài khoản thường "app" (có sẵn trong image .NET 8), không phải root: lỡ có lỗ hổng thì kẻ tấn công cũng không
# có quyền root trong container.
USER $APP_UID

EXPOSE 8080
# Render báo cổng qua biến PORT (render.yaml đặt 8080). ASPNETCORE_HTTP_PORTS là cách .NET 8 nhận cổng lắng nghe trên mọi
# địa chỉ (0.0.0.0) — đúng yêu cầu của Render. Không có PORT (chạy docker tay) thì dùng 8080.
CMD ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet Zenith.Web.dll"]
