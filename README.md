
# CEMIS – BACKEND API HỆ THỐNG QUẢN LÝ VÀ BÁO CÁO DẤU CHÂN CARBON CHO DOANH NGHIỆP

**ĐỒ ÁN TỐT NGHIỆP – NGÀNH HỆ THỐNG THÔNG TIN**

**Sinh viên thực hiện:** Nguyễn Quang Tiến  
**Mã số sinh viên:** 1150070044  
**Giảng viên hướng dẫn:** TS. Báo Văn Tuy  
**Trường:** Đại học Tài nguyên và Môi trường Thành phố Hồ Chí Minh

---

## 1. GIỚI THIỆU ĐỀ TÀI

CEMIS là hệ thống quản lý và báo cáo dấu chân carbon cho doanh nghiệp, được xây dựng trong khuôn khổ đồ án tốt nghiệp ngành Hệ thống thông tin.

Hệ thống hỗ trợ quản lý dữ liệu hoạt động, tính toán lượng phát thải khí nhà kính, kiểm soát quy trình thẩm định và tổng hợp các báo cáo phục vụ quản lý.

Repository `cemis-api` chứa mã nguồn Backend, được xây dựng bằng ASP.NET Core 8 Web API, chịu trách nhiệm xử lý nghiệp vụ, xác thực người dùng, quản lý dữ liệu và kết nối cơ sở dữ liệu PostgreSQL.

### Liên kết hệ thống

- **Website demo:** https://cemis-web.vercel.app/
- **Backend API:** https://cemis-api.onrender.com/
- **Kiểm tra hoạt động API:** https://cemis-api.onrender.com/health
- **GitHub Frontend:** https://github.com/1150070044-cyber/cemis-web
- **GitHub Backend:** https://github.com/1150070044-cyber/cemis-api

---

## 2. MỤC TIÊU XÂY DỰNG BACKEND

Backend được phát triển nhằm đáp ứng các mục tiêu:

- Xây dựng hệ thống API phục vụ giao diện Web.
- Quản lý dữ liệu hoạt động phát thải của doanh nghiệp.
- Lưu trữ dữ liệu theo từng cơ sở và kỳ báo cáo.
- Thực hiện tính toán lượng phát thải CO2 tương đương.
- Quản lý nguồn và hệ số phát thải.
- Kiểm soát quy trình thẩm định, phê duyệt.
- Xác thực và phân quyền truy cập.
- Tổng hợp dữ liệu phục vụ xuất báo cáo.
- Hỗ trợ truy vết dữ liệu và lịch sử phê duyệt.

---

## 3. CÔNG NGHỆ SỬ DỤNG

| Thành phần | Công nghệ |
|---|---|
| Ngôn ngữ | C# |
| Backend Framework | ASP.NET Core 8 Web API |
| Truy cập dữ liệu | Entity Framework Core 8 |
| Cơ sở dữ liệu | PostgreSQL |
| PostgreSQL Provider | Npgsql |
| Xác thực | JWT |
| Mã hóa mật khẩu | BCrypt |
| Phân quyền | Role-Based Access Control (RBAC) |
| Xuất báo cáo Excel | ClosedXML |
| Xuất báo cáo PDF | QuestPDF |
| Đóng gói ứng dụng | Docker |
| Triển khai Backend | Render |
| Cơ sở dữ liệu trực tuyến | Neon PostgreSQL |
| Quản lý mã nguồn | Git, GitHub |

---

## 4. KIẾN TRÚC BACKEND

Hệ thống sử dụng kiến trúc phân lớp nhằm tách biệt các thành phần xử lý.

### 4.1. Controller Layer

Tiếp nhận yêu cầu HTTP từ Frontend, gọi các dịch vụ nghiệp vụ và trả kết quả về cho người dùng.

### 4.2. Service Layer

Xử lý các nghiệp vụ chính:

- Kiểm tra dữ liệu đầu vào.
- Xác thực và phân quyền.
- Quản lý kê khai dữ liệu hoạt động.
- Thẩm định và phê duyệt.
- Lựa chọn hệ số phát thải.
- Tính toán CO2 tương đương.
- Tổng hợp và xuất báo cáo.

### 4.3. Data Access Layer

Sử dụng Entity Framework Core và Npgsql để giao tiếp với PostgreSQL.

Các bảng dữ liệu được liên kết bằng khóa chính và khóa ngoại nhằm bảo đảm tính nhất quán và hỗ trợ truy vết.

---

## 5. CÁC CHỨC NĂNG CHÍNH

### 5.1. Xác thực và phân quyền

- Đăng nhập bằng tên tài khoản và mật khẩu.
- Xác thực người dùng bằng JWT.
- Kiểm tra vai trò và quyền truy cập.
- Giới hạn truy cập dữ liệu theo cơ sở phụ trách.

### 5.2. Quản lý dữ liệu hoạt động

- Tiếp nhận dữ liệu kê khai từ Frontend.
- Kiểm tra số lượng tiêu thụ, đơn vị và kỳ báo cáo.
- Lưu thông tin nguồn phát thải, hóa đơn và chứng từ.
- Quản lý trạng thái xử lý của từng phiếu.

### 5.3. Thẩm định và phê duyệt

- Kiểm tra dữ liệu kê khai.
- Phê duyệt hoặc từ chối phiếu theo thẩm quyền.
- Lưu lý do từ chối và lịch sử xử lý.
- Kiểm soát thao tác trên dữ liệu đã được phê duyệt.

### 5.4. Tính toán phát thải khí nhà kính

Backend thực hiện lựa chọn hệ số phát thải phù hợp với nguồn hoạt động và năm áp dụng.

Công thức cơ bản khi hệ số có đơn vị kgCO2e trên một đơn vị hoạt động:

**Phát thải (tCO2e) = Dữ liệu hoạt động × Hệ số phát thải / 1000**

Ví dụ:

- Điện năng tiêu thụ: 1.000 kWh.
- Hệ số phát thải demo: 0,7221 kgCO2e/kWh.
- Kết quả: 0,7221 tCO2e.

Đối với các trường hợp khác, hệ thống cần xét đơn vị của hệ số và phiên bản GWP tương ứng.

Các hệ số trong dữ liệu demo phục vụ kiểm thử chức năng, không mặc nhiên là hệ số chính thức để công bố phát thải.

### 5.5. Quản lý hệ số phát thải

- Quản lý danh mục nguồn phát thải.
- Lưu trữ giá trị hệ số.
- Phân loại theo Scope.
- Kiểm tra đơn vị và năm áp dụng.
- Quản lý hệ số GWP phục vụ quy đổi khí nhà kính.

### 5.6. Tổng hợp và xuất báo cáo

- Báo cáo kiểm kê khí nhà kính.
- Báo cáo năng lượng GRI 302.
- Báo cáo phát thải GRI 305.
- Xuất báo cáo Excel.
- Xuất báo cáo PDF theo điều kiện nghiệp vụ.
- Tổng hợp bảng truy vết Audit Trail.

### 5.7. Quản lý người dùng và tổ chức

- Quản lý thông tin tài khoản.
- Phân quyền theo vai trò.
- Quản lý doanh nghiệp và cơ sở.
- Kiểm soát dữ liệu theo phạm vi được cấp quyền.

---

## 6. THIẾT KẾ CƠ SỞ DỮ LIỆU

Hệ thống sử dụng PostgreSQL để lưu trữ dữ liệu nghiệp vụ.

Bộ cơ sở dữ liệu demo được triển khai trên Neon PostgreSQL.

### Cấu trúc dữ liệu

| Thành phần | Số lượng |
|---|---:|
| Bảng dữ liệu | 15 |
| Khóa chính | 15 |
| Khóa ngoại | 27 |
| Sequence | 15 |

### Các bảng dữ liệu chính

- `nguoi_dung`: Quản lý người dùng.
- `vai_tro`: Quản lý vai trò.
- `to_chuc`: Quản lý doanh nghiệp và cơ sở.
- `ky_bao_cao`: Quản lý kỳ báo cáo.
- `danh_muc_nguon_phat_thai`: Danh mục nguồn phát thải.
- `he_so_phat_thai`: Hệ số phát thải.
- `he_so_gwp`: Hệ số tiềm năng nóng lên toàn cầu.
- `du_lieu_hoat_dong`: Dữ liệu hoạt động.
- `ket_qua_tinh_toan`: Kết quả tính phát thải.
- `lich_su_phe_duyet`: Lịch sử phê duyệt.
- `file_minh_chung`: Thông tin minh chứng.
- `bao_cao_xuat`: Quản lý báo cáo xuất.

Các bảng còn lại phục vụ quản lý dữ liệu sản xuất kinh doanh, định mức và cảnh báo.

---

## 7. CẤU TRÚC THƯ MỤC DỰ ÁN

```text
cemis-api/
├── CEMIS/
│   ├── Common/
│   ├── Controllers/
│   ├── DTOs/
│   ├── Models/
│   ├── Services/
│   │   ├── Interfaces/
│   │   └── Implementations/
│   ├── Migrations/
│   ├── Properties/
│   ├── uploads/
│   ├── Program.cs
│   ├── CEMIS.csproj
│   └── appsettings.json
├── Dockerfile
├── .dockerignore
├── .env.example
├── .gitignore
├── render.yaml
└── CEMIS.slnx
```

**Giải thích:**

- `Controllers/`: Tiếp nhận và xử lý yêu cầu API.
- `DTOs/`: Định nghĩa cấu trúc dữ liệu trao đổi.
- `Models/`: Các thực thể và DbContext.
- `Services/`: Xử lý nghiệp vụ hệ thống.
- `Common/`: Các tiện ích và xử lý dùng chung.
- `Migrations/`: Tài liệu thay đổi cấu trúc dữ liệu.
- `Program.cs`: Cấu hình khởi động ứng dụng.
- `Dockerfile`: Cấu hình đóng gói Docker.
- `render.yaml`: Cấu hình hỗ trợ triển khai Render.

---

## 8. HƯỚNG DẪN CÀI ĐẶT BACKEND

### 8.1. Yêu cầu môi trường

- .NET SDK 8.
- PostgreSQL.
- Visual Studio hoặc Visual Studio Code.
- Git.

### 8.2. Tải mã nguồn

```bash
git clone https://github.com/1150070044-cyber/cemis-api.git
cd cemis-api
```

Repository hiện được quản lý ở chế độ Private, vì vậy người tải mã nguồn cần có quyền truy cập phù hợp.

### 8.3. Khôi phục thư viện

```bash
dotnet restore CEMIS/CEMIS.csproj
```

### 8.4. Cấu hình môi trường

Ứng dụng cần được cấu hình chuỗi kết nối cơ sở dữ liệu và khóa JWT thông qua biến môi trường hoặc cơ chế lưu bí mật phù hợp.

Các biến cấu hình quan trọng:

| Biến môi trường | Chức năng |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | Môi trường chạy ứng dụng |
| `ConnectionStrings__DefaultConnection` | Chuỗi kết nối PostgreSQL |
| `Jwt__Key` | Khóa ký JWT |
| `Jwt__Issuer` | Đơn vị phát hành JWT |
| `Jwt__Audience` | Đối tượng sử dụng JWT |
| `Cors__AllowedOriginsCsv` | Danh sách nguồn truy cập được phép |
| `Auth__AllowLegacyDemoPassword` | Kiểm soát cơ chế mật khẩu cũ |
| `Database__RunStartupSeeder` | Kiểm soát nạp dữ liệu khởi tạo |
| `Storage__UploadsRoot` | Đường dẫn lưu tệp tải lên |

Khóa JWT phải được tạo riêng, có độ dài phù hợp với yêu cầu bảo mật của ứng dụng.

Không đưa thông tin đăng nhập hoặc chuỗi kết nối thật vào repository.

### 8.5. Chạy ứng dụng

Sau khi đã cấu hình đầy đủ:

```bash
dotnet run --project CEMIS/CEMIS.csproj
```

Địa chỉ và cổng của ứng dụng được hiển thị trong Terminal khi khởi động thành công.

---

## 9. TRIỂN KHAI BACKEND

Backend được đóng gói bằng Docker và triển khai trên Render.

### Cấu hình triển khai

- Runtime: Docker.
- Branch: `main`.
- Dockerfile: `./Dockerfile`.
- Health Check Path: `/health`.
- Database: Neon PostgreSQL.

### Kiểm tra trạng thái

Truy cập:

https://cemis-api.onrender.com/health

Khi hoạt động bình thường, API trả về thông tin trạng thái tương tự:

```json
{
  "status": "ok",
  "service": "CEMIS API",
  "environment": "Production"
}
```

Dịch vụ sử dụng môi trường triển khai trực tuyến phục vụ trình diễn đồ án.

---

## 10. QUY TRÌNH XỬ LÝ NGHIỆP VỤ

Quy trình nghiệp vụ chính:

1. Người dùng đăng nhập vào hệ thống.
2. Backend xác thực tài khoản và kiểm tra quyền truy cập.
3. Nhân viên nhập dữ liệu hoạt động phát thải.
4. Backend kiểm tra dữ liệu và kỳ báo cáo.
5. Dữ liệu được gửi vào quy trình thẩm định.
6. Người có thẩm quyền kiểm tra và phê duyệt.
7. Backend lựa chọn hệ số phát thải phù hợp.
8. Hệ thống tính kết quả CO2e và lưu dữ liệu.
9. Kết quả được tổng hợp trên Dashboard.
10. Người dùng khai thác và xuất báo cáo theo quyền.

---

## 11. KIỂM THỬ VÀ ĐÁNH GIÁ

Các nhóm chức năng đã được kiểm tra trong phạm vi đồ án:

- Đăng nhập và xác thực JWT.
- Kiểm tra phân quyền người dùng.
- Nhập và kiểm tra dữ liệu kê khai.
- Thẩm định và phê duyệt.
- Xử lý trường hợp thiếu hệ số phát thải.
- Kiểm soát kỳ báo cáo đã khóa.
- Tính toán CO2e.
- Đối chiếu dữ liệu giữa báo cáo và cơ sở dữ liệu.
- Xuất báo cáo Excel/PDF.
- Truy vết kết quả và thông tin phê duyệt.

Việc kiểm thử tập trung vào các chức năng và quy tắc nghiệp vụ của nguyên mẫu, chưa thay thế kiểm thử bảo mật hoặc thẩm định phát thải độc lập trong môi trường thực tế.

---

## 12. HẠN CHẾ VÀ HƯỚNG PHÁT TRIỂN

### Hạn chế

- Một số dữ liệu và hệ số phát thải phục vụ mục đích minh họa.
- Phạm vi kiểm kê chưa bao phủ toàn bộ hoạt động của doanh nghiệp.
- Hệ thống chưa thay thế quy trình thẩm tra phát thải độc lập.
- Môi trường triển khai miễn phí có giới hạn tài nguyên và lưu trữ tệp.

### Hướng phát triển

- Mở rộng nguồn phát thải và phương pháp tính toán.
- Hoàn thiện hệ thống quản lý chứng từ.
- Tăng cường bảo mật và kiểm soát truy cập.
- Bổ sung kiểm thử tự động và giám sát hệ thống.
- Hoàn thiện báo cáo phục vụ triển khai thực tế.
- Nâng cao khả năng quản lý nhiều doanh nghiệp và cơ sở.

---

## 13. THÔNG TIN ĐỒ ÁN

**Tên đề tài:** Hệ thống quản lý và báo cáo dấu chân carbon cho doanh nghiệp.

**Sinh viên:** Nguyễn Quang Tiến  
**MSSV:** 1150070044  
**Ngành:** Hệ thống thông tin  
**Giảng viên hướng dẫn:** TS. Báo Văn Tuy  
**Trường:** Đại học Tài nguyên và Môi trường Thành phố Hồ Chí Minh

---

*Tài liệu được xây dựng phục vụ mục đích học tập, nghiên cứu và bảo vệ đồ án tốt nghiệp.*
