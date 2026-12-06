using CEMIS.Common;
using CEMIS.Models;
using CEMIS.Services.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CEMIS.Services.Implementations;

public class PdfReportService : IPdfReportService
{
    // Hiển thị đến 12 chữ số thập phân để giữ được các kỳ phát thải rất nhỏ.
    private static string FormatTon(decimal value) => value.ToString("#,##0.############");

    private readonly CemisDbContext _context;
    private readonly IWebHostEnvironment _environment;

    public PdfReportService(CemisDbContext context, IWebHostEnvironment environment)
    {
        _context = context;
        _environment = environment;
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public async Task<(byte[] FileBytes, string FileName, string ContentType)> GenerateConfirmedKiemKePdfAsync(
        long toChucId, 
        long kyBaoCaoId, 
        long nguoiXacNhanId, 
        string? ghiChuXacNhan = null)
    {
        var toChuc = await _context.ToChucs.FindAsync(toChucId);
        var kyBaoCao = await _context.KyBaoCaos.FindAsync(kyBaoCaoId);
        var nguoiXacNhan = await _context.NguoiDungs
            .Include(u => u.IdVaiTroNavigation)
            .FirstOrDefaultAsync(u => u.Id == nguoiXacNhanId);

        if (toChuc == null)
            throw new KeyNotFoundException($"Không tìm thấy thông tin cơ sở với ID: {toChucId}.");
        if (kyBaoCao == null)
            throw new KeyNotFoundException($"Không tìm thấy thông tin kỳ báo cáo với ID: {kyBaoCaoId}.");
        if (kyBaoCao.IdToChuc != toChucId)
            throw new InvalidOperationException("Kỳ báo cáo không thuộc cơ sở được chọn.");
        if (kyBaoCao.TrangThaiKhoaSo != "da_khoa_so")
            throw new InvalidOperationException("Cần khóa sổ kỳ báo cáo trước khi xuất PDF có xác nhận.");
        if (nguoiXacNhan == null)
            throw new KeyNotFoundException($"Không tìm thấy thông tin người dùng với ID: {nguoiXacNhanId}.");

        if (nguoiXacNhan.TrangThai == "khoa")
            throw new UnauthorizedAccessException("Tài khoản của bạn đã bị khóa.");

        // Kiểm tra phân quyền: Quản trị hệ thống hoặc Quản lý cơ sở của chính cơ sở đó
        var roleCode = nguoiXacNhan.IdVaiTroNavigation?.MaVaiTro ?? string.Empty;
        if (roleCode != "super_admin" && roleCode != "quan_ly_co_so")
        {
            throw new UnauthorizedAccessException("Chỉ Quản lý cơ sở hoặc Quản trị hệ thống mới có quyền xác nhận báo cáo kiểm kê KNK.");
        }

        if (roleCode == "quan_ly_co_so" && nguoiXacNhan.IdToChuc.HasValue && nguoiXacNhan.IdToChuc.Value != toChucId)
        {
            throw new UnauthorizedAccessException("Bạn không có quyền xác nhận báo cáo cho cơ sở này.");
        }

        // Kiểm tra cấu hình ảnh chữ ký tay
        if (string.IsNullOrWhiteSpace(nguoiXacNhan.DuongDanChuKyAnh))
        {
            throw new InvalidOperationException("Tài khoản của bạn chưa được cài đặt ảnh chữ ký tay. Vui lòng liên hệ quản trị viên hoặc cập nhật ảnh chữ ký trong hồ sơ để xuất báo cáo có xác nhận.");
        }

        // Tải và xác thực an toàn ảnh chữ ký tay (chống SSRF, file magic bytes)
        byte[] signatureImageBytes;
        try
        {
            signatureImageBytes = await SignatureImageLoader.LoadAndValidateSignatureImageAsync(
                nguoiXacNhan.DuongDanChuKyAnh,
                _environment.ContentRootPath);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Không thể tải hoặc xử lý ảnh chữ ký tay: {ex.Message}");
        }

        var calculations = await _context.KetQuaTinhToans
            .Include(k => k.IdDuLieuHoatDongNavigation)
                .ThenInclude(d => d.IdNguonPhatThaiNavigation)
            .Include(k => k.IdDuLieuHoatDongNavigation)
                .ThenInclude(d => d.FileMinhChungs)
            .Include(k => k.IdHeSoPhatThaiNavigation)
            .Where(k => k.IdToChuc == toChucId && k.IdKyBaoCao == kyBaoCaoId)
            .ToListAsync();

        decimal totalScope1 = calculations.Where(c => c.PhamVi == "scope_1").Sum(c => c.TongPhatThaiTanCo2e);
        decimal totalScope2 = calculations.Where(c => c.PhamVi == "scope_2").Sum(c => c.TongPhatThaiTanCo2e);
        decimal totalScope3 = calculations.Where(c => c.PhamVi == "scope_3").Sum(c => c.TongPhatThaiTanCo2e);
        decimal grandTotal = totalScope1 + totalScope2 + totalScope3;

        // Các nhận định chất lượng dữ liệu chỉ được lập từ thông tin có thực
        // trong kỳ, không được khẳng định 100% chứng từ hoặc sai số <5%.
        var activities = calculations
            .Where(c => c.IdDuLieuHoatDongNavigation != null)
            .Select(c => c.IdDuLieuHoatDongNavigation!)
            .DistinctBy(d => d.Id)
            .ToList();
        int approvedActivities = activities.Count(d => d.TrangThaiDuyet == "da_duyet");
        int activitiesWithAttachments = activities.Count(d => d.FileMinhChungs.Count > 0);
        bool isDemo = (toChuc.MaToChuc?.Contains("TEST", StringComparison.OrdinalIgnoreCase) ?? false)
            || (toChuc.TenToChuc?.Contains("TEST", StringComparison.OrdinalIgnoreCase) ?? false)
            || activities.Any(d => d.SoHoaDon?.StartsWith("TEST", StringComparison.OrdinalIgnoreCase) == true);

        string DescribeSources(string scope)
        {
            var names = calculations
                .Where(c => c.PhamVi == scope)
                .Select(c => c.IdDuLieuHoatDongNavigation?.IdNguonPhatThaiNavigation?.TenNguon)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct()
                .ToArray();
            return names.Length == 0 ? "Chưa ghi nhận nguồn trong kỳ." : string.Join("; ", names) + ".";
        }

        var signTime = DateTime.UtcNow.AddHours(7); // Giờ Việt Nam GMT+7
        var roleName = nguoiXacNhan.IdVaiTroNavigation?.TenVaiTro ?? "Người đại diện phê duyệt";

        // Tạo tài liệu PDF trắng đen đơn sắc (monochrome / black text only)
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(25);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Arial").FontColor(Colors.Black));

                // Header Quốc hiệu & Tiêu ngữ theo Mẫu số 06 (Nghị định 06/2022/NĐ-CP)
                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(5).Column(c =>
                        {
                            c.Item().Text((toChuc.TenToChuc ?? string.Empty).ToUpper()).Bold().FontSize(8.5f).FontColor(Colors.Black);
                            c.Item().Text($"Mã cơ sở: {toChuc.MaToChuc}").FontSize(7.5f).FontColor(Colors.Black);
                        });

                        row.RelativeItem(6).Column(c =>
                        {
                            c.Item().AlignCenter().Text("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM").Bold().FontSize(8.5f).FontColor(Colors.Black);
                            c.Item().AlignCenter().Text("Độc lập - Tự do - Hạnh phúc").Underline().FontSize(8f).FontColor(Colors.Black);
                        });
                    });

                    col.Item().PaddingTop(3).LineHorizontal(0.5f).LineColor(Colors.Black);
                });

                // Body Nội dung báo cáo theo đúng 3 phần của Mẫu số 06
                page.Content().PaddingTop(5).Column(col =>
                {
                    // Tiêu đề báo cáo
                    var displayPeriod = DisplayTextHelper.FormatPeriodName(kyBaoCao.TenKy);
                    col.Item().AlignCenter().Text("BÁO CÁO").Bold().FontSize(12).FontColor(Colors.Black);
                    col.Item().AlignCenter().Text($"KẾT QUẢ KIỂM KÊ KHÍ NHÀ KÍNH KỲ {displayPeriod.ToUpper()}").Bold().FontSize(11).FontColor(Colors.Black);
                    col.Item().AlignCenter().Text("Báo cáo quản trị nội bộ tham chiếu Nghị định 06/2022/NĐ-CP; không thay thế hồ sơ kiểm kê theo mẫu pháp định.").Italic().FontSize(8f).FontColor(Colors.Black);
                    if (isDemo)
                        col.Item().AlignCenter().Text("DỮ LIỆU THỬ NGHIỆM – KHÔNG SỬ DỤNG LÀM BÁO CÁO KIỂM KÊ CHÍNH THỨC.").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingTop(4).LineHorizontal(0.5f).LineColor(Colors.Black);

                    // I. THÔNG TIN CỦA CƠ SỞ PHẢI THỰC HIỆN KIỂM KÊ KHÍ NHÀ KÍNH
                    col.Item().PaddingTop(6).Text("I. THÔNG TIN CỦA CƠ SỞ PHẢI THỰC HIỆN KIỂM KÊ KHÍ NHÀ KÍNH").Bold().FontSize(9f).FontColor(Colors.Black);
                    
                    col.Item().PaddingTop(2).Text("1. Tên cơ sở, địa chỉ, thông tin đăng ký hoạt động:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"• Tên cơ sở: {toChuc.TenToChuc}").FontColor(Colors.Black);
                            c.Item().Text($"• Địa chỉ cơ sở: {toChuc.DiaChi ?? "Chưa cập nhật"}").FontColor(Colors.Black);
                        });
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"• Diện tích sàn hoạt động: {(toChuc.DienTichSanM2.HasValue ? $"{toChuc.DienTichSanM2.Value:N0} m²" : "Chưa cập nhật")}").FontColor(Colors.Black);
                            c.Item().Text($"• Quy mô nhân sự: {(toChuc.SoNhanVien.HasValue ? $"{toChuc.SoNhanVien.Value} người" : "Chưa cập nhật")}").FontColor(Colors.Black);
                        });
                    });

                    col.Item().PaddingTop(3).Text("2. Thông tin người xác nhận báo cáo trên hệ thống:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Row(r =>
                    {
                        r.RelativeItem().Text($"• Họ và tên người xác nhận: {nguoiXacNhan.HoTen}").FontColor(Colors.Black);
                        r.RelativeItem().Text($"• Chức vụ / Vai trò: {roleName}").FontColor(Colors.Black);
                    });

                    var linhVuc = toChuc.LoaiToChuc switch
                    {
                        "nha_may" => "Sản xuất công nghiệp & Chế biến chế tạo",
                        "tap_doan" => "Trụ sở điều hành & Văn phòng quản trị tập đoàn",
                        _ => toChuc.LoaiToChuc ?? "Sản xuất / Dịch vụ công nghiệp"
                    };

                    col.Item().PaddingTop(3).Text("3. Thông tin về lĩnh vực hoạt động sản xuất kinh doanh:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Text($"• Lĩnh vực: {linhVuc}").FontColor(Colors.Black);

                    // II. THÔNG TIN VỀ HOẠT ĐỘNG SẢN XUẤT KINH DOANH VÀ SỐ LIỆU HOẠT ĐỘNG CỦA CƠ SỞ
                    col.Item().PaddingTop(6).Text("II. THÔNG TIN VỀ HOẠT ĐỘNG SẢN XUẤT KINH DOANH VÀ SỐ LIỆU HOẠT ĐỘNG").Bold().FontSize(9f).FontColor(Colors.Black);

                    col.Item().PaddingTop(2).Text("1. Ranh giới và phạm vi hoạt động của cơ sở:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Text("• Ranh giới kiểm kê: Kiểm soát vận hành toàn bộ khuôn viên, dây chuyền sản xuất và phương tiện trực thuộc cơ sở. Phạm vi kiểm kê gồm: Phát thải trực tiếp (Scope 1), Phát thải gián tiếp từ điện (Scope 2) và Phát thải gián tiếp khác (Scope 3).").FontColor(Colors.Black);

                    col.Item().PaddingTop(3).Text("2. Cơ sở hạ tầng, công nghệ và hoạt động:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Text($"• Thông tin hạ tầng cơ sở được ghi nhận theo dữ liệu tổ chức; diện tích: {(toChuc.DienTichSanM2.HasValue ? $"{toChuc.DienTichSanM2.Value:N0} m²" : "chưa cập nhật")}.").FontColor(Colors.Black);

                    col.Item().PaddingTop(3).Text("3. Các nguồn phát thải và bể hấp thụ khí nhà kính trong phạm vi cơ sở:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Column(c =>
                    {
                        c.Item().Text($"• Nguồn Scope 1 (Trực tiếp): {DescribeSources("scope_1")}").FontColor(Colors.Black);
                        c.Item().Text($"• Nguồn Scope 2 (Điện mua ngoài): {DescribeSources("scope_2")}").FontColor(Colors.Black);
                        c.Item().Text($"• Nguồn Scope 3 (Gián tiếp khác): {DescribeSources("scope_3")}").FontColor(Colors.Black);
                        c.Item().Text("• Bể hấp thụ: Chưa có số liệu bể hấp thụ trong bảng kết quả tính của kỳ này; cần đối chiếu riêng nếu cơ sở có hoạt động hấp thụ.").FontColor(Colors.Black);
                    });

                    col.Item().PaddingTop(3).Text("4. Hệ thống thông tin, dữ liệu về phát thải khí nhà kính của cơ sở:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Text("• Số liệu hoạt động và kết quả tính được quản lý trên CEMIS. Chứng từ, hóa đơn và phiếu đo (nếu có) cần được đối chiếu với từng hồ sơ nguồn phát thải.").FontColor(Colors.Black);

                    // III. KẾT QUẢ THỰC HIỆN KIỂM KÊ PHÁT THẢI KHÍ NHÀ KÍNH
                    col.Item().PaddingTop(6).Text("III. KẾT QUẢ THỰC HIỆN KIỂM KÊ PHÁT THẢI KHÍ NHÀ KÍNH").Bold().FontSize(9f).FontColor(Colors.Black);

                    col.Item().PaddingTop(2).Text("1. Mô tả phương pháp kiểm kê phát thải khí nhà kính:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Text("• Phương pháp tham chiếu TCVN ISO 14064-1:2018, IPCC 2006 và GWP AR5. Khi EF tính bằng kgCO₂e/đơn vị: Phát thải (tCO₂e) = Số liệu hoạt động (AD) × EF / 1.000.").FontColor(Colors.Black);

                    col.Item().PaddingTop(3).Text("2. Số liệu hoạt động và kết quả tính toán chi tiết:").Bold().FontSize(8f).FontColor(Colors.Black);

                    // Bảng chi tiết kết quả kiểm kê (Trắng đen, viền mảnh)
                    col.Item().PaddingTop(2).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(24);  // STT
                            columns.RelativeColumn(3);  // Nguồn
                            columns.ConstantColumn(52);  // Scope
                            columns.ConstantColumn(62);  // Tiêu thụ
                            columns.ConstantColumn(36);  // ĐVT
                            columns.ConstantColumn(62);  // EF
                            columns.ConstantColumn(66);  // tCO2e
                        });

                        table.Header(header =>
                        {
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).Text("STT").Bold().FontColor(Colors.Black).FontSize(7.5f);
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).Text("Nguồn phát thải").Bold().FontColor(Colors.Black).FontSize(7.5f);
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).Text("Phạm vi").Bold().FontColor(Colors.Black).FontSize(7.5f);
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).AlignRight().Text("Tiêu thụ").Bold().FontColor(Colors.Black).FontSize(7.5f);
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).Text("ĐVT").Bold().FontColor(Colors.Black).FontSize(7.5f);
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).AlignRight().Text("Hệ số EF").Bold().FontColor(Colors.Black).FontSize(7.5f);
                            header.Cell().BorderTop(1).BorderBottom(1).BorderColor(Colors.Black).Padding(3).AlignRight().Text("tCO₂e").Bold().FontColor(Colors.Black).FontSize(7.5f);
                        });

                        int index = 1;
                        foreach (var r in calculations)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).Text(index.ToString()).FontColor(Colors.Black).FontSize(7.5f);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).Text(r.IdDuLieuHoatDongNavigation?.IdNguonPhatThaiNavigation?.TenNguon ?? "").FontColor(Colors.Black).FontSize(7.5f);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).Text(r.PhamVi.ToUpper().Replace("_", " ")).FontColor(Colors.Black).FontSize(7.5f).Bold();
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).AlignRight().Text(r.SoLuongHoatDong.ToString("N0")).FontColor(Colors.Black).FontSize(7.5f);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).Text(r.DonViTinh).FontColor(Colors.Black).FontSize(7.5f);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).AlignRight().Text((r.SoLuongHoatDong > 0 ? r.TongPhatThaiKgCo2e / r.SoLuongHoatDong : 0).ToString("N4")).FontColor(Colors.Black).FontSize(7.5f);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Black).Padding(3).AlignRight().Text(FormatTon(r.TongPhatThaiTanCo2e)).Bold().FontSize(7.5f).FontColor(Colors.Black);
                            index++;
                        }
                    });

                    // 3. Tổng hợp kết quả kiểm kê
                    col.Item().PaddingTop(4).Text("3. Tổng hợp kết quả kiểm kê khí nhà kính của cơ sở:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingTop(2).Row(row =>
                    {
                        row.RelativeItem().Border(0.5f).BorderColor(Colors.Black).Background(Colors.White).Padding(4).Column(c =>
                        {
                            c.Item().Text("Scope 1 (Trực tiếp)").Bold().FontSize(7.5f).FontColor(Colors.Black);
                            c.Item().Text($"{FormatTon(totalScope1)} tCO₂e").Bold().FontSize(10).FontColor(Colors.Black);
                            c.Item().Text($"Tỷ trọng: {(grandTotal > 0 ? (totalScope1 / grandTotal * 100).ToString("N1") : "0")}%").FontSize(7).FontColor(Colors.Black);
                        });

                        row.ConstantItem(5);

                        row.RelativeItem().Border(0.5f).BorderColor(Colors.Black).Background(Colors.White).Padding(4).Column(c =>
                        {
                            c.Item().Text("Scope 2 (Điện lưới)").Bold().FontSize(7.5f).FontColor(Colors.Black);
                            c.Item().Text($"{FormatTon(totalScope2)} tCO₂e").Bold().FontSize(10).FontColor(Colors.Black);
                            c.Item().Text($"Tỷ trọng: {(grandTotal > 0 ? (totalScope2 / grandTotal * 100).ToString("N1") : "0")}%").FontSize(7).FontColor(Colors.Black);
                        });

                        row.ConstantItem(5);

                        row.RelativeItem().Border(0.5f).BorderColor(Colors.Black).Background(Colors.White).Padding(4).Column(c =>
                        {
                            c.Item().Text("Scope 3 (Gián tiếp)").Bold().FontSize(7.5f).FontColor(Colors.Black);
                            c.Item().Text($"{FormatTon(totalScope3)} tCO₂e").Bold().FontSize(10).FontColor(Colors.Black);
                            c.Item().Text($"Tỷ trọng: {(grandTotal > 0 ? (totalScope3 / grandTotal * 100).ToString("N1") : "0")}%").FontSize(7).FontColor(Colors.Black);
                        });
                    });

                    // Tổng phát thải toàn cơ sở (Trắng đen, viền mảnh)
                    col.Item().PaddingTop(3).Border(0.5f).BorderColor(Colors.Black).Background(Colors.White).Padding(4).Row(r =>
                    {
                        r.RelativeItem().Text("TỔNG PHÁT THẢI TOÀN CƠ SỞ:").Bold().FontSize(9f).FontColor(Colors.Black);
                        r.RelativeItem().AlignRight().Text($"{FormatTon(grandTotal)} tCO₂e").Bold().FontSize(10.5f).FontColor(Colors.Black);
                    });

                    // 4. Đánh giá độ tin cậy, tính đầy đủ và độ không chắc chắn
                    col.Item().PaddingTop(4).Text("4. Đánh giá độ tin cậy, tính đầy đủ và độ không chắc chắn:").Bold().FontSize(8f).FontColor(Colors.Black);
                    col.Item().PaddingLeft(10).Column(c =>
                    {
                        c.Item().Text($"• Tính đầy đủ: Có {calculations.Count} dòng kết quả tính trong kỳ; chưa đánh giá độc lập mức bao phủ toàn bộ nguồn phát thải thực tế.").FontColor(Colors.Black);
                        c.Item().Text($"• Đối chiếu hồ sơ: {approvedActivities}/{activities.Count} dữ liệu hoạt động ở trạng thái đã duyệt; {activitiesWithAttachments}/{activities.Count} có tệp minh chứng trong CEMIS. Chưa xác minh tính hợp lệ của chứng từ.").FontColor(Colors.Black);
                        c.Item().Text("• Độ không chắc chắn: Chưa có kết quả lượng hóa độ không chắc chắn được ghi nhận trong báo cáo này; không đưa ra tỷ lệ sai số khi thiếu căn cứ.").FontColor(Colors.Black);
                    });

                    // KHỐI CHỮ KÝ XÁC NHẬN BÁO CÁO (Trắng đen, chữ đen, gom nguyên khối chống vỡ trang)
                    col.Item().ShowEntire().PaddingTop(10).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text("ĐẠI DIỆN ĐƠN VỊ LẬP BÁO CÁO").Bold().FontSize(8f).FontColor(Colors.Black);
                            c.Item().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(7.5f).FontColor(Colors.Black);
                            c.Item().PaddingTop(45).Text("Bộ phận Quản lý KNK & ESG").Bold().FontSize(8f).FontColor(Colors.Black);
                            c.Item().Text(toChuc.TenToChuc).FontSize(7.5f).FontColor(Colors.Black);
                        });

                        // Khung xác nhận chữ ký tay đại diện cơ sở (Viền đen mảnh, nền trắng, chữ đen)
                        r.RelativeItem().Border(0.5f).BorderColor(Colors.Black).Background(Colors.White).Padding(6).Column(box =>
                        {
                            box.Item().Row(hr =>
                            {
                                hr.RelativeItem().Text("ĐẠI DIỆN CƠ SỞ").Bold().FontSize(8f).FontColor(Colors.Black);
                                hr.AutoItem().Text("ĐÃ XÁC NHẬN").FontSize(7f).Bold().FontColor(Colors.Black);
                            });
                            box.Item().Text("(Ảnh chữ ký tay xác nhận nội bộ; không phải chữ ký số)").Italic().FontSize(7f).FontColor(Colors.Black);

                            // Nhúng ảnh chữ ký tay PNG trong suốt
                            box.Item().PaddingVertical(3).Height(45).AlignCenter().Image(signatureImageBytes).FitArea();

                            box.Item().AlignCenter().Text(nguoiXacNhan.HoTen).Bold().FontSize(8f).FontColor(Colors.Black);
                            box.Item().AlignCenter().Text(roleName).FontSize(7f).FontColor(Colors.Black);
                            box.Item().AlignCenter().Text($"Đơn vị: {toChuc.TenToChuc}").FontSize(7f).FontColor(Colors.Black);
                            box.Item().AlignCenter().Text($"Thời gian xác nhận: {signTime:dd/MM/yyyy HH:mm:ss} (GMT+7)").FontSize(6.5f).FontColor(Colors.Black);
                        });
                    });
                });

                // Footer (Chữ đen)
                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("CEMIS - Báo cáo nội bộ xác nhận bằng ảnh chữ ký tay").FontSize(7).FontColor(Colors.Black);
                    r.RelativeItem().AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontColor(Colors.Black);
                        x.CurrentPageNumber();
                        x.Span(" / ").FontColor(Colors.Black);
                        x.TotalPages();
                    });
                });
            });
        });

        var pdfBytes = doc.GeneratePdf();
        var fileName = $"BaoCao_KNK_XacNhan_{toChuc.MaToChuc}_{kyBaoCao.Nam}_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf";

        // Lưu vết lịch sử xuất báo cáo đã xác nhận bằng chữ ký tay
        var history = new BaoCaoXuat
        {
            IdToChuc = toChucId,
            IdKyBaoCao = kyBaoCaoId,
            IdNguoiXuat = nguoiXacNhanId,
            TenBaoCao = fileName,
            LoaiBaoCao = "kiem_ke_knk_vn_confirmed",
            DinhDang = "pdf",
            DuongDanFile = $"/reports/{fileName}",
            NgayXuat = DateTime.UtcNow,
            GhiChu = $"Xác nhận báo cáo bằng ảnh chữ ký bởi: {nguoiXacNhan.HoTen} ({roleName}) lúc {signTime:dd/MM/yyyy HH:mm:ss}"
        };
        _context.BaoCaoXuats.Add(history);

        // Khóa sổ kỳ báo cáo sau khi lãnh đạo xác nhận
        kyBaoCao.TrangThaiKhoaSo = "da_khoa_so";

        await _context.SaveChangesAsync();

        return (pdfBytes, fileName, "application/pdf");
    }

    public async Task<(byte[] FileBytes, string FileName, string ContentType, string HashSha256)> GenerateAndSignKiemKePdfAsync(
        long toChucId, 
        long kyBaoCaoId, 
        long nguoiKyId, 
        string? lyDoKy = null, 
        string? pinCode = null)
    {
        var res = await GenerateConfirmedKiemKePdfAsync(toChucId, kyBaoCaoId, nguoiKyId, lyDoKy);
        return (res.FileBytes, res.FileName, res.ContentType, string.Empty);
    }
}
