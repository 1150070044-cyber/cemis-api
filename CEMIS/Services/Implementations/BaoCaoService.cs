using ClosedXML.Excel;
using CEMIS.Common;
using CEMIS.DTOs;
using CEMIS.Models;
using CEMIS.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CEMIS.Services.Implementations;

public class BaoCaoService : IBaoCaoService
{
    private readonly CemisDbContext _context;

    public BaoCaoService(CemisDbContext context)
    {
        _context = context;
    }

    public async Task<(byte[] FileBytes, string FileName, string ContentType)> ExportReportAsync(ExportReportRequestDto request, long nguoiXuatId)
    {
        var toChuc = await _context.ToChucs.FindAsync(request.IdToChuc);
        var kyBaoCao = await _context.KyBaoCaos.FindAsync(request.IdKyBaoCao);

        if (toChuc == null || kyBaoCao == null)
            throw new KeyNotFoundException("Không tìm thấy thông tin Cơ sở hoặc Kỳ báo cáo.");

        if (kyBaoCao.IdToChuc != request.IdToChuc)
            throw new InvalidOperationException("Kỳ báo cáo không thuộc cơ sở được chọn.");

        var calculations = await _context.KetQuaTinhToans
            .Include(k => k.IdDuLieuHoatDongNavigation)
                .ThenInclude(d => d.IdNguonPhatThaiNavigation)
            .Include(k => k.IdDuLieuHoatDongNavigation)
                .ThenInclude(d => d.IdNguoiNhapNavigation)
            .Include(k => k.IdDuLieuHoatDongNavigation)
                .ThenInclude(d => d.FileMinhChungs)
            .Include(k => k.IdDuLieuHoatDongNavigation)
                .ThenInclude(d => d.LichSuPheDuyets)
                    .ThenInclude(l => l.IdNguoiThucHienNavigation)
            .Include(k => k.IdHeSoPhatThaiNavigation)
                .ThenInclude(h => h.IdGwpNavigation)
            .Where(k => k.IdToChuc == request.IdToChuc && k.IdKyBaoCao == request.IdKyBaoCao)
            .ToListAsync();

        using var workbook = new XLWorkbook();
        string reportType = request.LoaiBaoCao?.ToLower().Trim() ?? "kiem_ke_knk_vn";
        string fileName;

        switch (reportType)
        {
            case "gri_302_nang_luong":
                await GenerateGri302Sheet(workbook, toChuc, kyBaoCao, calculations);
                fileName = $"BaoCao_GRI302_NangLuong_{toChuc.MaToChuc}_{kyBaoCao.Nam}_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
                break;

            case "gri_305_phat_thai":
                await GenerateGri305Sheet(workbook, toChuc, kyBaoCao, calculations);
                fileName = $"BaoCao_GRI305_PhatThai_{toChuc.MaToChuc}_{kyBaoCao.Nam}_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
                break;

            case "audit_trail":
                GenerateAuditTrailSheet(workbook, toChuc, kyBaoCao, calculations);
                fileName = $"Bang_DoiChieu_KiemToan_{toChuc.MaToChuc}_{kyBaoCao.Nam}_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
                break;

            default:
                GenerateKiemKeKnkSheet(workbook, toChuc, kyBaoCao, calculations);
                fileName = $"BaoCao_KNK_{toChuc.MaToChuc}_{kyBaoCao.Nam}_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
                break;
        }

        // Tách tình trạng thử nghiệm khỏi việc có file đính kèm: file tồn tại
        // không có nghĩa hóa đơn/phiếu đo đã được xác minh hợp lệ.
        var notes = workbook.Worksheets.Add("Luu_y_kiem_chung");
        notes.Cell(1, 1).Value = "LƯU Ý VỀ PHẠM VI SỬ DỤNG DỮ LIỆU";
        notes.Cell(1, 1).Style.Font.Bold = true;
        notes.Cell(2, 1).Value = "Bản xuất từ CEMIS phục vụ đối chiếu nội bộ; không tự động thay thế báo cáo kiểm kê chính thức.";
        notes.Cell(3, 1).Value = "Cần xác minh hóa đơn, chứng từ, hệ số áp dụng, phạm vi kiểm kê và quy trình thẩm định trước khi công bố.";
        notes.Cell(4, 1).Value = "Các dữ liệu thử nghiệm hoặc mang mã TEST/DEMO không được sử dụng làm chứng từ kiểm kê thực tế.";
        notes.Cell(5, 1).Value = $"Đơn vị: {toChuc.TenToChuc}; kỳ: {DisplayTextHelper.FormatPeriodName(kyBaoCao.TenKy)}.";
        notes.Column(1).Width = 115;

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var bytes = ms.ToArray();

        // Ghi lịch sử xuất báo cáo
        var history = new BaoCaoXuat
        {
            IdToChuc = request.IdToChuc,
            IdKyBaoCao = request.IdKyBaoCao,
            IdNguoiXuat = nguoiXuatId,
            TenBaoCao = fileName,
            LoaiBaoCao = request.LoaiBaoCao ?? "kiem_ke_knk_vn",
            DinhDang = "excel",
            DuongDanFile = $"/reports/{fileName}",
            NgayXuat = DateTime.UtcNow
        };
        _context.BaoCaoXuats.Add(history);
        await _context.SaveChangesAsync();

        return (bytes, fileName, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    private void GenerateKiemKeKnkSheet(XLWorkbook workbook, ToChuc toChuc, KyBaoCao kyBaoCao, List<KetQuaTinhToan> calculations)
    {
        var ws = workbook.Worksheets.Add("BaoCao_KiemKe_KNK");
        ws.Cell(1, 1).Value = "HỆ THỐNG QUẢN LÝ VÀ KIỂM KÊ PHÁT THẢI KHÍ NHÀ KÍNH (CEMIS)";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Range(1, 1, 1, 10).Merge();

        ws.Cell(2, 1).Value = $"Đơn vị báo cáo: {toChuc.TenToChuc} (Mã cơ sở: {toChuc.MaToChuc})";
        ws.Cell(3, 1).Value = $"Kỳ kiểm kê: {DisplayTextHelper.FormatPeriodName(kyBaoCao.TenKy)} - Tham chiếu ISO 14064-1 & GHG Protocol";
        ws.Cell(4, 1).Value = $"Thời gian xuất: {DateTime.UtcNow.AddHours(7):dd/MM/yyyy HH:mm:ss} (GMT+7)";
        ws.Cell(5, 1).Value = "Cột H: kết quả tính đã lưu trong CEMIS (đối chiếu với PDF). Cột J: phép tính Excel để kiểm tra, có thể sai khác do làm tròn.";
        ws.Range(5, 1, 5, 10).Merge();
        ws.Cell(5, 1).Style.Font.Italic = true;

        int row = 6;
        ws.Cell(row, 1).Value = "STT";
        ws.Cell(row, 2).Value = "Phạm vi (Scope)";
        ws.Cell(row, 3).Value = "Nguồn phát thải";
        ws.Cell(row, 4).Value = "Số lượng tiêu thụ";
        ws.Cell(row, 5).Value = "Đơn vị";
        ws.Cell(row, 6).Value = "Hệ số phát thải (EF)";
        ws.Cell(row, 7).Value = "Đơn vị EF";
        ws.Cell(row, 8).Value = "Tổng phát thải (tCO2e)";
        ws.Cell(row, 9).Value = "Phép tính đối chiếu";
        ws.Cell(row, 10).Value = "Đối chiếu Excel (tCO2e)";

        var headerRange = ws.Range(row, 1, row, 10);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontColor = XLColor.Black;
        headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        int stt = 1;
        decimal totalScope1 = 0, totalScope2 = 0, totalScope3 = 0;

        foreach (var c in calculations.OrderBy(c => c.PhamVi))
        {
            row++;
            ws.Cell(row, 1).Value = stt++;
            ws.Cell(row, 2).Value = c.PhamVi.ToUpper().Replace("_", " ");
            ws.Cell(row, 3).Value = c.IdDuLieuHoatDongNavigation?.IdNguonPhatThaiNavigation?.TenNguon ?? "";
            ws.Cell(row, 4).Value = c.SoLuongHoatDong;
            ws.Cell(row, 5).Value = c.DonViTinh;
            ws.Cell(row, 6).Value = c.SoLuongHoatDong > 0
                ? c.TongPhatThaiKgCo2e / c.SoLuongHoatDong : 0;
            ws.Cell(row, 7).Value = c.IdHeSoPhatThaiNavigation?.DonViHeSo ?? "";
            // Cột H là kết quả đã được hệ thống tính và lưu; giữ nguyên để
            // báo cáo Excel khớp với kết quả trên giao diện và tài liệu PDF.
            ws.Cell(row, 8).Value = c.TongPhatThaiTanCo2e;
            // Không lấy CongThucApDung lưu trước đây: chuỗi đó có thể mang
            // hệ số cũ, không trùng với EF thực tế hiển thị tại cột F.
            ws.Cell(row, 9).Value = $"H{row} ≈ D{row} × F{row} / 1000";
            // Đây là công thức Excel thực, có thể kiểm tra khi mở bằng Excel.
            // Đối chiếu đến 6 số thập phân, hạn chế sai khác do làm tròn.
            ws.Cell(row, 10).FormulaA1 = $"ROUND(D{row}*F{row}/1000,6)";

            if (c.PhamVi == "scope_1") totalScope1 += c.TongPhatThaiTanCo2e;
            else if (c.PhamVi == "scope_2") totalScope2 += c.TongPhatThaiTanCo2e;
            else if (c.PhamVi == "scope_3") totalScope3 += c.TongPhatThaiTanCo2e;
        }

        int lastDataRow = row;

        row++;
        ws.Cell(row, 2).Value = "TỔNG SCOPE 1 (Trực tiếp):";
        ws.Cell(row, 8).Value = totalScope1;
        if (lastDataRow >= 7)
            ws.Cell(row, 10).FormulaA1 = $"SUMIF(B7:B{lastDataRow},\"SCOPE 1\",J7:J{lastDataRow})";
        else
            ws.Cell(row, 10).Value = 0;
        ws.Range(row, 2, row, 7).Merge().Style.Font.Bold = true;

        row++;
        ws.Cell(row, 2).Value = "TỔNG SCOPE 2 (Điện lưới mua ngoài):";
        ws.Cell(row, 8).Value = totalScope2;
        if (lastDataRow >= 7)
            ws.Cell(row, 10).FormulaA1 = $"SUMIF(B7:B{lastDataRow},\"SCOPE 2\",J7:J{lastDataRow})";
        else
            ws.Cell(row, 10).Value = 0;
        ws.Range(row, 2, row, 7).Merge().Style.Font.Bold = true;

        row++;
        ws.Cell(row, 2).Value = "TỔNG SCOPE 3 (Gián tiếp khác):";
        ws.Cell(row, 8).Value = totalScope3;
        if (lastDataRow >= 7)
            ws.Cell(row, 10).FormulaA1 = $"SUMIF(B7:B{lastDataRow},\"SCOPE 3\",J7:J{lastDataRow})";
        else
            ws.Cell(row, 10).Value = 0;
        ws.Range(row, 2, row, 7).Merge().Style.Font.Bold = true;

        row++;
        ws.Cell(row, 2).Value = "TỔNG PHÁT THẢI CƠ SỞ ĐƯỢC CHỌN (tCO2e):";
        ws.Cell(row, 8).Value = totalScope1 + totalScope2 + totalScope3;
        ws.Cell(row, 10).FormulaA1 = $"SUM(J{row - 3}:J{row - 1})";
        ws.Range(row, 2, row, 7).Merge().Style.Font.Bold = true;

        var dataTableRange = ws.Range(6, 1, row, 10);
        dataTableRange.Style.Font.FontColor = XLColor.Black;
        dataTableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dataTableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        ws.Column(4).Style.NumberFormat.Format = "#,##0.00";
        ws.Column(6).Style.NumberFormat.Format = "0.########";
        ws.Column(8).Style.NumberFormat.Format = "#,##0.000000";
        ws.Column(10).Style.NumberFormat.Format = "#,##0.000000";
        ws.Columns().AdjustToContents();
        ws.Column(9).Width = 32;
        ws.Column(10).Width = 25;
        ws.SheetView.FreezeRows(6);
    }

    private async Task GenerateGri302Sheet(XLWorkbook workbook, ToChuc toChuc, KyBaoCao kyBaoCao, List<KetQuaTinhToan> calculations)
    {
        var ws = workbook.Worksheets.Add("GRI_302_Nang_Luong");
        ws.Cell(1, 1).Value = "BÁO CÁO PHÂN TÍCH TIÊU THỤ NĂNG LƯỢNG - TIÊU CHUẨN GRI 302: ENERGY";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Range(1, 1, 1, 8).Merge();

        ws.Cell(2, 1).Value = $"Doanh nghiệp: {toChuc.TenToChuc} | Kỳ kiểm kê: {DisplayTextHelper.FormatPeriodName(kyBaoCao.TenKy)} ({kyBaoCao.Nam})";
        ws.Cell(3, 1).Value = "Chỉ tiêu tham chiếu: GRI 302-1 (tiêu thụ năng lượng), GRI 302-3 (cường độ năng lượng)";

        int row = 5;
        ws.Cell(row, 1).Value = "Mã Chỉ Số GRI";
        ws.Cell(row, 2).Value = "Phân Loại Năng Lượng";
        ws.Cell(row, 3).Value = "Nguồn Tiêu Thụ";
        ws.Cell(row, 4).Value = "Lượng Tiêu Thụ Gốc";
        ws.Cell(row, 5).Value = "Đơn Vị Gốc";
        ws.Cell(row, 6).Value = "Quy Đổi Năng Lượng (GJ)";
        ws.Cell(row, 7).Value = "Tỷ Trọng Năng Lượng (%)";
        ws.Cell(row, 8).Value = "Ghi Chú Kỹ Thuật";

        var headerRange = ws.Range(row, 1, row, 8);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontColor = XLColor.Black;
        headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        decimal totalGJ = 0;
        var energyRows = new List<(string GriCode, string Category, string Source, decimal Qty, string Unit, decimal GjValue, string Note)>();

        foreach (var c in calculations)
        {
            var maNguon = c.IdDuLieuHoatDongNavigation?.IdNguonPhatThaiNavigation?.MaNguon ?? "";
            var tenNguon = c.IdDuLieuHoatDongNavigation?.IdNguonPhatThaiNavigation?.TenNguon ?? "";
            decimal qty = c.SoLuongHoatDong;
            decimal gj = 0;
            string category = "Nhiên liệu không tái tạo";
            string griCode = "GRI 302-1";
            string note = "";

            if (maNguon == "DIEN_LUOI")
            {
                category = "Điện năng mua ngoài (Electricity purchased)";
                gj = qty * 0.0036m; // 1 kWh = 0.0036 GJ
                note = "Hệ số chuẩn: 1 kWh = 3.6 MJ = 0.0036 GJ";
            }
            else if (maNguon == "DAU_DO")
            {
                category = "Nhiên liệu tĩnh (Dầu Diesel DO)";
                gj = qty * 0.0386m; // 1 lít DO ~ 38.6 MJ = 0.0386 GJ
                note = "Nhiệt trị ròng NCV (IPCC 2006): ~38.6 MJ/lít";
            }
            else if (maNguon == "XANG_RON95")
            {
                category = "Nhiên liệu di động (Xăng RON 95)";
                gj = qty * 0.0342m; // 1 lít xăng ~ 34.2 MJ = 0.0342 GJ
                note = "Nhiệt trị ròng NCV: ~34.2 MJ/lít";
            }
            else if (maNguon == "GAS_LPG")
            {
                category = "Khí hóa lỏng (LPG)";
                gj = qty * 0.0461m; // 1 kg LPG ~ 46.1 MJ = 0.0461 GJ
                note = "Nhiệt trị ròng: ~46.1 MJ/kg";
            }
            else
            {
                continue; // Không phải dạng năng lượng (vd: nước sạch)
            }

            totalGJ += gj;
            energyRows.Add((griCode, category, tenNguon, qty, c.DonViTinh, gj, note));
        }

        foreach (var e in energyRows)
        {
            row++;
            decimal percentage = totalGJ > 0 ? Math.Round((e.GjValue / totalGJ) * 100, 2) : 0;
            ws.Cell(row, 1).Value = e.GriCode;
            ws.Cell(row, 2).Value = e.Category;
            ws.Cell(row, 3).Value = e.Source;
            ws.Cell(row, 4).Value = e.Qty;
            ws.Cell(row, 5).Value = e.Unit;
            ws.Cell(row, 6).Value = e.GjValue;
            ws.Cell(row, 7).Value = $"{percentage}%";
            ws.Cell(row, 8).Value = e.Note;
        }

        row++;
        ws.Cell(row, 2).Value = "TỔNG NĂNG LƯỢNG TIÊU THỤ NỘI BỘ (GJ):";
        ws.Cell(row, 6).Value = totalGJ;
        ws.Cell(row, 7).Value = "100%";
        ws.Range(row, 2, row, 5).Merge().Style.Font.Bold = true;

        // GRI 302-3: mẫu số phải được cung cấp thực tế; không coi dữ liệu thiếu là 0.
        var bizData = await _context.DuLieuSanXuatKinhDoanhs
            .FirstOrDefaultAsync(b => b.IdToChuc == toChuc.Id && b.IdKyBaoCao == kyBaoCao.Id);
        decimal area = toChuc.DienTichSanM2 ?? 0;
        decimal output = bizData?.SanLuongSanPham ?? 0;
        decimal revenueMillion = bizData?.DoanhThuTrieuDong ?? 0;

        row += 2;
        ws.Cell(row, 1).Value = "GRI 302-3: CƯỜNG ĐỘ NĂNG LƯỢNG (ENERGY INTENSITY)";
        ws.Range(row, 1, row, 8).Merge().Style.Font.Bold = true;

        void AddIntensity(string denominatorLabel, decimal denominator, string unit)
        {
            row++;
            ws.Cell(row, 1).Value = "GRI 302-3";
            ws.Cell(row, 2).Value = denominatorLabel;
            ws.Cell(row, 5).Value = unit;
            if (denominator > 0)
            {
                ws.Cell(row, 4).Value = denominator;
                ws.Cell(row, 6).Value = totalGJ / denominator;
                ws.Cell(row, 6).Style.NumberFormat.Format = "0.############";
            }
            else
            {
                ws.Cell(row, 4).Value = "Chưa cập nhật";
                ws.Cell(row, 6).Value = "Chưa có dữ liệu mẫu số";
            }
            ws.Cell(row, 8).Value = "Cường độ = Tổng năng lượng (GJ) / mẫu số";
        }

        AddIntensity("Theo diện tích sàn", area, "m²");
        AddIntensity("Theo sản lượng", output, "sản phẩm");
        AddIntensity("Theo doanh thu", revenueMillion > 0 ? revenueMillion / 1000m : 0, "tỷ đồng");

        var dataTableRange = ws.Range(5, 1, row, 8);
        dataTableRange.Style.Font.FontColor = XLColor.Black;
        dataTableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dataTableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        ws.Column(6).Style.NumberFormat.Format = "0.############";
        ws.Columns().AdjustToContents();
    }

    private async Task GenerateGri305Sheet(XLWorkbook workbook, ToChuc toChuc, KyBaoCao kyBaoCao, List<KetQuaTinhToan> calculations)
    {
        var ws = workbook.Worksheets.Add("GRI_305_Phat_Thai");
        ws.Cell(1, 1).Value = "BÁO CÁO PHÁT THẢI KHÍ NHÀ KÍNH - TIÊU CHUẨN BỀN VỮNG GRI 305: EMISSIONS";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Range(1, 1, 1, 9).Merge();

        ws.Cell(2, 1).Value = $"Đơn vị báo cáo: {toChuc.TenToChuc} | Kỳ kiểm kê: {DisplayTextHelper.FormatPeriodName(kyBaoCao.TenKy)} ({kyBaoCao.Nam})";
        ws.Cell(3, 1).Value = "Phân loại theo tiêu chuẩn: GRI 305-1 (Scope 1), GRI 305-2 (Scope 2), GRI 305-3 (Scope 3), GRI 305-4 (Intensity)";

        int row = 5;
        ws.Cell(row, 1).Value = "Mã Chỉ Số GRI";
        ws.Cell(row, 2).Value = "Phạm Vi Phát Thải";
        ws.Cell(row, 3).Value = "Nguồn Phát Thải";
        ws.Cell(row, 4).Value = "Khí CO₂ (kg)";
        ws.Cell(row, 5).Value = "Khí CH₄ (kg)";
        ws.Cell(row, 6).Value = "Khí N₂O (kg)";
        ws.Cell(row, 7).Value = "Tổng Tương Đương (tCO₂e)";
        ws.Cell(row, 8).Value = "Tỷ Trọng (%)";
        ws.Cell(row, 9).Value = "Phương Pháp & Chuẩn GWP";

        var headerRange = ws.Range(row, 1, row, 9);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontColor = XLColor.Black;
        headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        decimal totalScope1 = calculations.Where(c => c.PhamVi == "scope_1").Sum(c => c.TongPhatThaiTanCo2e);
        decimal totalScope2 = calculations.Where(c => c.PhamVi == "scope_2").Sum(c => c.TongPhatThaiTanCo2e);
        decimal totalScope3 = calculations.Where(c => c.PhamVi == "scope_3").Sum(c => c.TongPhatThaiTanCo2e);
        decimal grandTotal = totalScope1 + totalScope2 + totalScope3;

        foreach (var c in calculations.OrderBy(c => c.PhamVi))
        {
            row++;
            string griCode = c.PhamVi == "scope_1" ? "GRI 305-1" : c.PhamVi == "scope_2" ? "GRI 305-2" : "GRI 305-3";
            decimal pct = grandTotal > 0 ? Math.Round((c.TongPhatThaiTanCo2e / grandTotal) * 100, 2) : 0;

            ws.Cell(row, 1).Value = griCode;
            ws.Cell(row, 2).Value = c.PhamVi.ToUpper().Replace("_", " ");
            ws.Cell(row, 3).Value = c.IdDuLieuHoatDongNavigation?.IdNguonPhatThaiNavigation?.TenNguon ?? "";
            ws.Cell(row, 4).Value = c.PhatThaiCo2Kg ?? 0;
            ws.Cell(row, 5).Value = c.PhatThaiCh4Kg ?? 0;
            ws.Cell(row, 6).Value = c.PhatThaiN2oKg ?? 0;
            ws.Cell(row, 7).Value = c.TongPhatThaiTanCo2e;
            ws.Cell(row, 8).Value = $"{pct}%";
            ws.Cell(row, 9).Value = $"IPCC {c.IdHeSoPhatThaiNavigation?.IdGwpNavigation?.PhienBanIpcc ?? "AR5"} ({c.IdHeSoPhatThaiNavigation?.NguonGoc ?? "IPCC"})";
        }

        var dataTableRange = ws.Range(5, 1, row, 9);
        dataTableRange.Style.Font.FontColor = XLColor.Black;
        dataTableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dataTableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        row += 2;
        ws.Cell(row, 1).Value = "GRI 305-4: CƯỜNG ĐỘ PHÁT THẢI (GHG EMISSIONS INTENSITY)";
        ws.Range(row, 1, row, 9).Merge().Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontColor = XLColor.Black;

        var bizData = await _context.DuLieuSanXuatKinhDoanhs
            .FirstOrDefaultAsync(b => b.IdToChuc == toChuc.Id && b.IdKyBaoCao == kyBaoCao.Id);

        decimal sanLuong = bizData?.SanLuongSanPham ?? 0;
        decimal doanhThu = bizData?.DoanhThuTrieuDong ?? 0;
        decimal dienTich = toChuc.DienTichSanM2 ?? 0;

        int intensityStartRow = row;
        row++;
        ws.Cell(row, 2).Value = "Cường độ theo diện tích sàn:";
        if (dienTich > 0)
        {
            ws.Cell(row, 7).Value = grandTotal / dienTich;
            ws.Cell(row, 7).Style.NumberFormat.Format = "0.############";
            ws.Cell(row, 9).Value = "tCO₂e/m²";
        }
        else ws.Cell(row, 7).Value = "Chưa có dữ liệu";
        ws.Range(row, 2, row, 6).Merge();

        row++;
        ws.Cell(row, 2).Value = "Cường độ theo sản lượng sản phẩm:";
        if (sanLuong > 0)
        {
            ws.Cell(row, 7).Value = grandTotal / sanLuong;
            ws.Cell(row, 7).Style.NumberFormat.Format = "0.############";
            ws.Cell(row, 9).Value = "tCO₂e/sản phẩm";
        }
        else ws.Cell(row, 7).Value = "Chưa có dữ liệu";
        ws.Range(row, 2, row, 6).Merge();

        row++;
        ws.Cell(row, 2).Value = "Cường độ theo doanh thu:";
        if (doanhThu > 0)
        {
            ws.Cell(row, 7).Value = grandTotal / (doanhThu / 1000m);
            ws.Cell(row, 7).Style.NumberFormat.Format = "0.############";
            ws.Cell(row, 9).Value = "tCO₂e/tỷ đồng";
        }
        else ws.Cell(row, 7).Value = "Chưa có dữ liệu";
        ws.Range(row, 2, row, 6).Merge();

        var intensityRange = ws.Range(intensityStartRow, 1, row, 9);
        intensityRange.Style.Font.FontColor = XLColor.Black;
        intensityRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        intensityRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        ws.Columns().AdjustToContents();
    }

    private void GenerateAuditTrailSheet(XLWorkbook workbook, ToChuc toChuc, KyBaoCao kyBaoCao, List<KetQuaTinhToan> calculations)
    {
        var ws = workbook.Worksheets.Add("Doi_Chieu_Kiem_Toan");
        ws.Cell(1, 1).Value = "BẢNG ĐỐI CHIẾU KIỂM TOÁN VÀ TRUY VẾT DỮ LIỆU PHÁT THẢI (AUDIT TRAIL LOG)";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Range(1, 1, 1, 13).Merge();

        ws.Cell(2, 1).Value = $"Cơ sở kiểm tra: {toChuc.TenToChuc} | Kỳ: {DisplayTextHelper.FormatPeriodName(kyBaoCao.TenKy)} - Tham chiếu ISO 14064-3";

        int row = 5;
        ws.Cell(row, 1).Value = "Mã Dữ Liệu";
        ws.Cell(row, 2).Value = "Nguồn Phát Thải";
        ws.Cell(row, 3).Value = "Lượng Nhập Gốc";
        ws.Cell(row, 4).Value = "Hệ Số Quy Đổi";
        ws.Cell(row, 5).Value = "Lượng Chuẩn Hóa";
        ws.Cell(row, 6).Value = "Hệ Số EF Áp Dụng";
        ws.Cell(row, 7).Value = "Nguồn Gốc EF";
        ws.Cell(row, 8).Value = "Tổng tCO₂e";
        ws.Cell(row, 9).Value = "Số Hóa Đơn VAT";
        ws.Cell(row, 10).Value = "File Minh Chứng";
        ws.Cell(row, 11).Value = "Người Phê Duyệt";
        ws.Cell(row, 12).Value = "Thời Gian Duyệt";
        ws.Cell(row, 13).Value = "Phép Tính Đối Chiếu (EF Hiệu Dụng)";

        var headerRange = ws.Range(row, 1, row, 13);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontColor = XLColor.Black;
        headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        foreach (var c in calculations)
        {
            row++;
            var d = c.IdDuLieuHoatDongNavigation;
            var heSo = c.IdHeSoPhatThaiNavigation;
            var approval = d?.LichSuPheDuyets?.OrderByDescending(l => l.NgayThucHien).FirstOrDefault(l => l.HanhDong == "da_duyet");
            var proof = d?.FileMinhChungs?.FirstOrDefault();

            ws.Cell(row, 1).Value = $"ACT-{c.IdDuLieuHoatDong}";
            ws.Cell(row, 2).Value = d?.IdNguonPhatThaiNavigation?.TenNguon ?? "";
            ws.Cell(row, 3).Value = $"{d?.SoLuongNhap} {d?.DonViNhap}";
            ws.Cell(row, 4).Value = d?.HeSoQuyDoi ?? 1.0m;
            ws.Cell(row, 5).Value = $"{d?.SoLuongQuyChuan} {c.DonViTinh}";
            var actualFactor = c.SoLuongHoatDong > 0
                ? c.TongPhatThaiKgCo2e / c.SoLuongHoatDong : 0;
            ws.Cell(row, 6).Value = $"{actualFactor:0.######} {heSo?.DonViHeSo}";
            ws.Cell(row, 7).Value = heSo?.NguonGoc ?? "";
            ws.Cell(row, 8).Value = c.TongPhatThaiTanCo2e;
            ws.Cell(row, 9).Value = d?.SoHoaDon ?? "Không có";
            ws.Cell(row, 10).Value = proof != null ? proof.TenFile : "Chưa đính kèm";
            ws.Cell(row, 11).Value = approval?.IdNguoiThucHienNavigation?.HoTen ?? "Hệ thống duyệt";
            ws.Cell(row, 12).Value = approval != null ? approval.NgayThucHien.AddHours(7).ToString("dd/MM/yyyy HH:mm") : "—";
            ws.Cell(row, 13).Value = c.SoLuongHoatDong > 0
                ? $"{c.SoLuongHoatDong:0.######} {c.DonViTinh} × {actualFactor:0.########} kgCO₂e/{c.DonViTinh} / 1000 ≈ {c.TongPhatThaiTanCo2e:0.####} tCO₂e"
                : "Chưa đủ số liệu hoạt động để đối chiếu";
        }

        var dataTableRange = ws.Range(5, 1, row, 13);
        dataTableRange.Style.Font.FontColor = XLColor.Black;
        dataTableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dataTableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        ws.Columns().AdjustToContents();
        ws.Column(13).Width = 56;
    }

    public async Task<List<BaoCaoLichSuDto>> GetReportHistoryAsync(long? toChucId = null)
    {
        var query = _context.BaoCaoXuats
            .Include(b => b.IdToChucNavigation)
            .Include(b => b.IdKyBaoCaoNavigation)
            .Include(b => b.IdNguoiXuatNavigation)
            .AsQueryable();

        if (toChucId.HasValue)
            query = query.Where(b => b.IdToChuc == toChucId.Value);

        var list = await query.OrderByDescending(b => b.NgayXuat).ToListAsync();

        return list.Select(b => new BaoCaoLichSuDto
        {
            Id = b.Id,
            TenToChuc = b.IdToChucNavigation?.TenToChuc ?? "",
            TenKyBaoCao = DisplayTextHelper.FormatPeriodName(b.IdKyBaoCaoNavigation?.TenKy),
            TenNguoiXuat = b.IdNguoiXuatNavigation?.HoTen ?? "Quản trị viên",
            TenBaoCao = b.TenBaoCao,
            LoaiBaoCao = b.LoaiBaoCao,
            DinhDang = b.DinhDang,
            DuongDanFile = b.DuongDanFile,
            NgayXuat = b.NgayXuat
        }).ToList();
    }
}
