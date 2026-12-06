# syntax=docker/dockerfile:1

# ==============================================================================
# Stage 1: Build & Publish ASP.NET Core 8 (Release)
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Sao chép file csproj trước để tối ưu cache khi restore NuGet
COPY ["CEMIS/CEMIS.csproj", "CEMIS/"]
RUN dotnet restore "CEMIS/CEMIS.csproj"

# Sao chép toàn bộ mã nguồn dự án và publish bản Release
COPY ["CEMIS/", "CEMIS/"]
WORKDIR "/src/CEMIS"
RUN dotnet publish "CEMIS.csproj" -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ==============================================================================
# Stage 2: Runtime image (Debian Bookworm + QuestPDF Linux native libs & fonts)
# ==============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Cài thư viện hệ thống & font Unicode tiếng Việt cho QuestPDF (Liberation Sans ánh xạ chuẩn Arial)
RUN apt-get update && apt-get install -y --no-install-recommends \
        fontconfig \
        libfontconfig1 \
        libfreetype6 \
        fonts-liberation \
        fonts-dejavu-core \
    && fc-cache -f \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

# Chuẩn bị thư mục lưu tệp minh chứng và phân quyền cho non-root user (app)
RUN mkdir -p /app/uploads/proofs && chown -R app:app /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    PORT=10000

EXPOSE 10000

USER app

ENTRYPOINT ["dotnet", "CEMIS.dll"]
