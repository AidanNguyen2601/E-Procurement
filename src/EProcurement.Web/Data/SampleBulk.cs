using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Dữ liệu mẫu khối lượng lớn để thử tải, báo cáo, phân tích chi tiêu và dự báo: thêm nhà cung cấp (mã NCC-B…), hàng hóa (mã MB-…) và
/// 18 tháng chu trình đề nghị → đơn hàng → nhận hàng → hóa đơn → thanh toán → đánh giá. Chứng từ đánh số MAU-…-B… nên được gỡ cùng dữ liệu mẫu.
/// </summary>
public static class SampleBulk
{
    private const string P = SampleDataSeeder.Prefix;
    public const string VendorPrefix = "NCC-B", ItemPrefix = "MB-", Tag = "[Mẫu]";
    private static readonly byte[] Pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 mau");

    public static Task<bool> ExistsAsync(EProcDbContext db) => db.Vendors.AnyAsync(v => v.Code.StartsWith(VendorPrefix));

    // ---------------------------------------------------------------- danh mục mẫu
    private record Tpl(string Cat, string Unit, decimal Price, params string[] Names);
    private static readonly Tpl[] Templates =
    {
        new("IT", "Cái", 18_000_000, "Laptop doanh nghiệp 15 inch", "Laptop đồ họa 16 inch", "Máy tính để bàn All-in-One", "Máy tính trạm (workstation)", "Máy tính bảng 11 inch", "Điện thoại di động doanh nghiệp"),
        new("IT", "Cái", 4_200_000, "Màn hình 27 inch 2K", "Màn hình 32 inch 4K", "Bàn phím cơ không dây", "Chuột không dây công thái học", "Webcam họp trực tuyến Full HD", "Tai nghe hội nghị USB"),
        new("IT", "Cái", 9_500_000, "Switch 48 port PoE", "Router doanh nghiệp VPN", "Tường lửa thế hệ mới (UTM)", "Bộ phát WiFi 6E ngoài trời", "Máy chiếu 4000 lumens", "Màn hình tương tác 65 inch"),
        new("SW", "License", 2_800_000, "Bản quyền Adobe Acrobat Pro (1 năm)", "Bản quyền diệt virus endpoint (1 năm)", "Bản quyền phần mềm CAD (1 năm)", "Bản quyền hội nghị trực tuyến (1 năm)", "Bản quyền quản lý dự án (1 năm)"),
        new("VPP", "Ram", 76_000, "Giấy A4 Paper One 70gsm", "Giấy A3 80gsm", "Giấy in màu A4 100gsm", "Giấy decal A4", "Giấy photo A4 Idea 70gsm"),
        new("VPP", "Hộp", 58_000, "Bút bi Thiên Long TL-027 (hộp 20)", "Bút gel Pentel (hộp 12)", "Bút lông bảng Thiên Long (hộp 10)", "Bút dạ quang (hộp 10)", "Kẹp giấy các cỡ (hộp)", "Ghim bấm số 3 (hộp)", "Mực dấu các màu (hộp)"),
        new("VPP", "Cái", 38_000, "Bìa lá nhựa A4", "Bìa hộp 10cm", "Kẹp tài liệu 32mm", "Bấm kim số 10", "Cắt giấy A4", "Băng keo trong lớn", "Hồ dán khô"),
        new("NT", "Cái", 2_300_000, "Ghế xoay giám đốc da", "Ghế họp bọc nỉ", "Ghế sofa tiếp khách đơn", "Tủ locker 12 ngăn", "Kệ trưng bày 5 tầng", "Bảng trắng treo tường 1,2×2,4m"),
        new("NT", "Bộ", 11_500_000, "Bàn làm việc chữ L", "Bàn họp 10 chỗ", "Quầy lễ tân", "Bộ bàn ghế phòng chờ", "Vách ngăn module văn phòng"),
        new("BHLD", "Cái", 135_000, "Mũ bảo hộ có kính", "Áo phản quang", "Khẩu trang chống bụi N95 (hộp)", "Kính bảo hộ chống hóa chất", "Nút chống ồn", "Dây đai an toàn toàn thân"),
        new("BHLD", "Đôi", 420_000, "Giày bảo hộ chống đinh", "Ủng cao su chống hóa chất", "Găng tay cách điện", "Găng tay hàn da"),
        new("VT", "Cái", 185_000, "Bóng đèn LED panel 600×600", "Ổ cắm điện đa năng", "Aptomat 3 pha 63A", "Cáp mạng Cat6 (cuộn 305m)", "Quạt thông gió âm trần", "Vòi rửa tay cảm ứng", "Van khóa nước DN25"),
        new("VT", "Bộ", 3_600_000, "Bộ đèn chiếu sáng khẩn cấp", "Bộ lưu điện mini 1kVA", "Bộ camera giám sát 4 mắt", "Bộ chuông cửa có hình"),
        new("AT", "Cái", 640_000, "Bình chữa cháy bột ABC 4kg", "Bình chữa cháy CO2 5kg", "Đèn exit chỉ dẫn thoát hiểm", "Chuông báo cháy địa chỉ", "Tủ thuốc y tế sơ cứu", "Biển báo an toàn PCCC"),
        new("DV", "Tháng", 9_000_000, "Dịch vụ giặt thảm định kỳ (tháng)", "Dịch vụ diệt côn trùng (tháng)", "Dịch vụ chăm sóc cây xanh (tháng)", "Dịch vụ vận chuyển nội bộ (tháng)", "Dịch vụ lễ tân (tháng)", "Dịch vụ bảo trì thang máy (tháng)", "Dịch vụ in ấn thuê ngoài (tháng)")
    };

    private static readonly string[] VendorKind = { "Thiết bị Tin học", "Công nghệ", "Văn phòng phẩm", "Nội thất", "Bảo hộ lao động", "Điện – Điện tử", "An toàn PCCC", "Thương mại Tổng hợp", "Dịch vụ", "Phần mềm", "Viễn thông", "Vật tư Công nghiệp" };
    private static readonly string[] VendorName = { "An Khang", "Bình Minh", "Cát Tường", "Đại Phát", "Gia Hưng", "Hải Đăng", "Kim Long", "Lạc Việt", "Minh Phương", "Nam Việt", "Phú Thịnh", "Quang Huy", "Sao Việt", "Tân Phát", "Thành Đạt", "Thiên Ân", "Trường An", "Vạn Xuân", "Việt Tín", "Xuân Mai", "Á Châu", "Bảo Long", "Đông Dương", "Hòa Bình", "Hoàng Gia", "Hưng Thịnh", "Khánh An", "Long Thành", "Mai Linh", "Ngọc Hà", "Phúc Lộc", "Sơn Hà", "Tây Nam", "Thái Dương", "Thiên Phú", "Toàn Cầu", "Trí Việt", "Vĩnh Phát", "Yên Bái", "Ánh Dương" };
    private static readonly string[] Legal = { "Công ty TNHH", "Công ty CP", "Công ty TNHH MTV", "Doanh nghiệp TN" };
    private static readonly string[] Cities = { "TP. Hồ Chí Minh", "Hà Nội", "Đà Nẵng", "Bình Dương", "Hải Phòng", "Cần Thơ", "Đồng Nai" };
    private static readonly string[] Banks = { "Vietcombank", "VietinBank", "BIDV", "Techcombank", "ACB", "MB Bank", "VPBank" };

    /// <summary>Mã số thuế 10 số hợp lệ theo chữ số kiểm tra (để không bị cảnh báo MST khi nhập hóa đơn XML)</summary>
    private static string Mst(int n)
    {
        int[] w = { 31, 29, 23, 19, 17, 13, 7, 5, 3 };
        for (var k = 0; ; k++)
        {
            var d = (310_000_000L + n * 137L + k).ToString("000000000");
            var sum = 0; for (var i = 0; i < 9; i++) sum += (d[i] - '0') * w[i];
            var c = 10 - sum % 11;
            if (c is >= 0 and <= 9) return d + c;          // c = 10 không hợp lệ → thử số kế tiếp
        }
    }

    public static async Task<List<string>> LoadAsync(EProcDbContext db, Microsoft.AspNetCore.Identity.IPasswordHasher<AppUser> hasher)
    {
        var done = new List<string>();
        if (await ExistsAsync(db)) return done;
        var rnd = new Random(77); var today = DateTime.Today;
        var users = await db.Users.Where(u => u.IsActive).ToListAsync();
        var buyer = users.FirstOrDefault(u => u.Username == "buyer") ?? users.First(u => u.Role == AppRoles.Admin);
        var director = users.FirstOrDefault(u => u.Role == AppRoles.Director) ?? buyer;
        var accountant = users.FirstOrDefault(u => u.Username == "ketoan.tt") ?? users.FirstOrDefault(u => u.Role == AppRoles.Accountant) ?? buyer;
        var requesters = users.Where(u => u.Role == AppRoles.Requester).GroupBy(u => u.Department).ToDictionary(g => g.Key, g => g.First());
        var approvers = users.Where(u => u.Role == AppRoles.Approver).GroupBy(u => u.Department).ToDictionary(g => g.Key, g => g.First());
        var depts = requesters.Keys.Where(k => approvers.ContainsKey(k)).OrderBy(k => k).ToList();
        if (depts.Count == 0) throw new InvalidOperationException("Cần nạp dữ liệu mẫu chính trước (chưa có người đề nghị / trưởng bộ phận).");

        // ---- Nhóm hàng bổ sung
        Category Cat(string code, string name) { var c = db.Categories.Local.FirstOrDefault(x => x.Code == code) ?? db.Categories.FirstOrDefault(x => x.Code == code); if (c == null) { c = new Category { Code = code, Name = name, IsActive = true }; db.Categories.Add(c); } return c; }
        var cats = new Dictionary<string, Category>
        {
            ["IT"] = Cat("IT", "Thiết bị CNTT"), ["SW"] = Cat("SW", "Phần mềm & bản quyền"), ["VPP"] = Cat("VPP", "Văn phòng phẩm"), ["NT"] = Cat("NT", "Nội thất văn phòng"),
            ["BHLD"] = Cat("BHLD", "Bảo hộ lao động"), ["DV"] = Cat("DV", "Dịch vụ"), ["VT"] = Cat("VT", "Vật tư điện – nước"), ["AT"] = Cat("AT", "An toàn – PCCC")
        };
        await db.SaveChangesAsync();

        // ---- Hàng hóa
        var items = new List<(Item It, string Cat)>(); var itemNo = 0;
        foreach (var t in Templates)
            foreach (var name in t.Names)
            {
                itemNo++; var price = Math.Round(t.Price * (decimal)(0.55 + rnd.NextDouble() * 1.6) / 1000m) * 1000m;
                var it = new Item { Code = $"{ItemPrefix}{t.Cat}-{itemNo:000}", Name = name, CategoryId = cats[t.Cat].Id, Unit = t.Unit, ReferencePrice = Math.Max(1000, price) };
                items.Add((it, t.Cat)); db.Items.Add(it);
            }
        await db.SaveChangesAsync();

        // ---- Nhà cung cấp
        var catIds = new Dictionary<string, int> { ["IT"] = cats["IT"].Id, ["SW"] = cats["SW"].Id, ["VPP"] = cats["VPP"].Id, ["NT"] = cats["NT"].Id, ["BHLD"] = cats["BHLD"].Id, ["DV"] = cats["DV"].Id, ["VT"] = cats["VT"].Id, ["AT"] = cats["AT"].Id };
        var codes = catIds.Keys.ToArray(); var vendors = new List<(Vendor V, string[] Cats)>();
        for (var i = 0; i < VendorName.Length; i++)
        {
            var primary = codes[i % codes.Length]; var extra = codes[(i * 3 + 1) % codes.Length];
            var vc = primary == extra ? new[] { primary } : new[] { primary, extra };
            var status = i % 20 == 7 ? VendorStatus.Pending : i % 20 == 13 ? VendorStatus.Suspended : VendorStatus.Approved;
            var tax = Mst(i + 1);
            var v = new Vendor
            {
                Code = $"{VendorPrefix}{i + 1:000}", Name = $"{Legal[i % Legal.Length]} {VendorKind[i % VendorKind.Length]} {VendorName[i]}", TaxCode = tax, Status = status,
                Rating = status == VendorStatus.Approved ? Math.Round(3m + (decimal)rnd.NextDouble() * 2m, 2) : 0, Address = $"{rnd.Next(10, 400)} Đường số {rnd.Next(1, 30)}, {Cities[i % Cities.Length]}",
                ContactPerson = $"Nguyễn {VendorName[(i + 5) % VendorName.Length].Split(' ')[^1]}", ContactPhone = "09" + tax[^8..], Phone = "028 3" + tax[^7..], Email = $"kinhdoanh@ncc-b{i + 1:000}.vn",
                PaymentTerms = i % 3 == 0 ? "Thanh toán 15 ngày sau khi nhận hàng và hóa đơn" : i % 3 == 1 ? "Thanh toán 30 ngày sau khi nhận hàng và hóa đơn" : "Thanh toán 45 ngày sau khi nhận hàng và hóa đơn",
                BankName = Banks[i % Banks.Length], BankAccount = "00" + tax[^8..] + (i % 7), BusinessSector = "Thương mại", CreatedAt = today.AddMonths(-20)
            };
            foreach (var c in vc) v.Categories.Add(new VendorCategory { CategoryId = catIds[c] });
            // Hồ sơ pháp lý: giấy đăng ký đã xác minh; một số NCC có chứng chỉ sắp / đã hết hạn để minh họa rủi ro
            if (status != VendorStatus.Pending)
                db.VendorDocuments.Add(new VendorDocument { Vendor = v, Type = VendorDocumentType.BusinessLicense, Number = tax, IssueDate = today.AddYears(-6), FileName = $"GPKD-{v.Code}.pdf", ContentType = "application/pdf", Size = Pdf.Length, Data = Pdf, Status = VendorDocumentStatus.Verified, Note = $"{Tag} Giấy chứng nhận đăng ký doanh nghiệp", VerifiedById = buyer.Id, VerifiedAt = today.AddMonths(-10) });
            if (i % 4 == 0)
                db.VendorDocuments.Add(new VendorDocument { Vendor = v, Type = VendorDocumentType.Quality, Number = $"ISO-9001-{i:000}", IssueDate = today.AddYears(-2), ExpiryDate = today.AddDays(i % 8 == 0 ? -20 : i % 12 == 0 ? 15 : 300 + i * 7), FileName = $"ISO9001-{v.Code}.pdf", ContentType = "application/pdf", Size = Pdf.Length, Data = Pdf, Status = VendorDocumentStatus.Verified, Note = $"{Tag} Chứng chỉ ISO 9001", VerifiedById = buyer.Id, VerifiedAt = today.AddMonths(-8) });
            vendors.Add((v, vc)); db.Vendors.Add(v);
        }
        await db.SaveChangesAsync();
        var vendorsByCat = codes.ToDictionary(c => c, c => vendors.Where(x => x.V.Status == VendorStatus.Approved && x.Cats.Contains(c)).Select(x => x.V).ToList());
        var itemsByCat = codes.ToDictionary(c => c, c => items.Where(x => x.Cat == c).Select(x => x.It).ToList());
        done.Add($"{vendors.Count} nhà cung cấp, {items.Count} hàng hóa");

        // ---- Chu trình mua hàng 18 tháng
        var seq = new Dictionary<string, int>();
        string No(string p, DateTime d) { var k = p + d.Year; seq[k] = seq.GetValueOrDefault(k) + 1; return $"{P}{p}-B{d:yyyy}-{seq[k]:000}"; }
        var logs = new List<(DocType T, Func<int> Id, int User, string Action, DateTime At, string? Comment)>();
        void Log(DocType t, Func<int> id, AppUser u, string a, DateTime at, string? c = null) => logs.Add((t, id, u.Id, a, at, c));
        var pos = new List<PurchaseOrder>(); var lastReceipt = new Dictionary<PurchaseOrder, DateTime>();
        var weights = new[] { 22, 6, 18, 14, 8, 7, 12, 13 };   // theo thứ tự codes: IT, SW, VPP, NT, BHLD, DV, VT, AT (ước lượng tỷ trọng chi tiêu)
        string PickCat() { var r = rnd.Next(weights.Sum()); for (var i = 0; i < codes.Length; i++) { r -= weights[i]; if (r < 0) return codes[i]; } return codes[0]; }

        for (var mAgo = 17; mAgo >= 0; mAgo--)
        {
            var count = 18 + rnd.Next(0, 16) + (mAgo is 1 or 4 or 7 or 10 ? 8 : 0);   // quý cuối kỳ nhiều đơn hơn
            for (var k = 0; k < count; k++)
            {
                var cat = PickCat(); if (itemsByCat[cat].Count == 0 || vendorsByCat[cat].Count == 0) continue;
                var date = new DateTime(today.Year, today.Month, 1).AddMonths(-mAgo).AddDays(rnd.Next(0, 27)); if (date >= today.AddDays(-1)) date = today.AddDays(-rnd.Next(1, 6));
                var dept = depts[rnd.Next(depts.Count)]; var req = requesters[dept]; var appr = approvers[dept];
                var chosen = itemsByCat[cat].OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 4)).ToList();
                var vendor = vendorsByCat[cat][rnd.Next(vendorsByCat[cat].Count)];
                var lines = chosen.Select(it => (It: it, Qty: cat == "DV" ? rnd.Next(1, 7) : Math.Max(1, (decimal)Math.Round(rnd.Next(1, 40) * (it.ReferencePrice > 5_000_000 ? 0.3 : it.ReferencePrice > 500_000 ? 1.0 : 6.0))))).ToList();
                var est = lines.Sum(l => l.Qty * l.It.ReferencePrice);

                var pr = new PurchaseRequest { Number = No("PR", date), Title = $"{chosen[0].Name}{(chosen.Count > 1 ? $" và {chosen.Count - 1} mặt hàng khác" : "")} – {dept}", RequesterId = req.Id, Department = dept, RequestDate = date, NeededDate = date.AddDays(21), Priority = PrPriority.Normal, Purpose = "Phục vụ hoạt động thường xuyên của phòng ban.", CreatedAt = date.AddHours(8.5), SubmittedAt = date.AddHours(9), Status = PrStatus.Processing };
                var s = 1; foreach (var l in lines) pr.Lines.Add(new PurchaseRequestLine { ItemId = l.It.Id, Description = l.It.Name, Unit = l.It.Unit, Quantity = l.Qty, EstimatedPrice = l.It.ReferencePrice, SortOrder = s++ });
                pr.Recalculate(); db.PurchaseRequests.Add(pr);
                var t = date.AddHours(9);
                Log(DocType.PR, () => pr.Id, req, "Gửi duyệt", t); t = t.AddHours(rnd.Next(2, 30)); Log(DocType.PR, () => pr.Id, appr, "Trưởng bộ phận duyệt", t);
                if (pr.EstimatedTotal > 50_000_000) { t = t.AddHours(rnd.Next(3, 40)); Log(DocType.PR, () => pr.Id, director, "Giám đốc duyệt", t); }

                var method = est < 50_000_000 ? ProcurementMethod.DirectPurchase : est < 600_000_000 ? ProcurementMethod.CompetitiveQuotation : ProcurementMethod.DirectAward;
                pr.Method = method; Log(DocType.PR, () => pr.Id, buyer, $"Chọn hình thức: {method.GetDisplayName()}", t.AddHours(2));
                var lead = rnd.Next(5, 26); var poDate = date.AddDays(rnd.Next(1, 6)); if (poDate > today) poDate = today.AddDays(-1);
                var po = new PurchaseOrder { Number = No("PO", poDate), VendorId = vendor.Id, Vendor = vendor, PurchaseRequest = pr, BuyerId = buyer.Id, Method = method, OrderDate = poDate, DeliveryDate = poDate.AddDays(lead), DeliveryAddress = "Kho công ty – Tầng 1, tòa nhà văn phòng", PaymentTerms = vendor.PaymentTerms, Status = PoStatus.Issued, CreatedAt = poDate.AddHours(10) };
                s = 1; foreach (var l in lines) po.Lines.Add(new PurchaseOrderLine { ItemId = l.It.Id, Description = l.It.Name, Unit = l.It.Unit, Quantity = l.Qty, UnitPrice = Math.Round(l.It.ReferencePrice * (decimal)(0.88 + rnd.NextDouble() * 0.2) / 1000m) * 1000m, SortOrder = s++ });
                po.Recalculate(); po.IssuedAt = poDate.AddHours(12); db.PurchaseOrders.Add(po); pos.Add(po);
                Log(DocType.PO, () => po.Id, buyer, "Lập đơn mua hàng", poDate.AddHours(10)); Log(DocType.PR, () => pr.Id, buyer, $"Mua hàng lập {po.Number}", poDate.AddHours(10));
                if (po.Total > 100_000_000) { Log(DocType.PO, () => po.Id, buyer, "Trình Giám đốc duyệt", poDate.AddHours(11)); Log(DocType.PO, () => po.Id, director, "Giám đốc duyệt", poDate.AddHours(15)); }
                else Log(DocType.PO, () => po.Id, buyer, "Duyệt (dưới ngưỡng phân cấp)", poDate.AddHours(11));
                Log(DocType.PO, () => po.Id, buyer, "Gửi NCC", po.IssuedAt.Value);

                if (rnd.NextDouble() < 0.035) { po.Status = PoStatus.Cancelled; Log(DocType.PO, () => po.Id, buyer, "Hủy đơn mua hàng", poDate.AddDays(2).AddHours(15), "NCC không đáp ứng được tiến độ"); pr.Status = PrStatus.Approved; continue; }
                int[] delays = { -1, 0, 0, 0, 0, 1, 2, 4, 7 }; var recvDate = po.DeliveryDate.AddDays(delays[rnd.Next(delays.Length)]);
                if (recvDate >= today) continue;                       // chưa đến hạn giao → còn "Đã gửi NCC"
                var partial = rnd.NextDouble() < 0.07 && recvDate > today.AddDays(-12);
                var g = new GoodsReceipt { Number = No("GRN", recvDate), PurchaseOrder = po, ReceiptDate = recvDate, ReceivedById = buyer.Id, DeliveryNoteNo = "PGH-" + rnd.Next(10000, 99999), CreatedAt = recvDate.AddHours(14) };
                foreach (var l in po.Lines)
                {
                    var a = partial ? Math.Max(1, Math.Floor(l.Quantity * 0.5m)) : l.Quantity; var rej = !partial && l.Quantity >= 5 && rnd.NextDouble() < 0.05 ? Math.Max(1, Math.Floor(l.Quantity * 0.08m)) : 0;
                    g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLine = l, QuantityAccepted = a, QuantityRejected = rej, Note = rej > 0 ? "Hàng lỗi / sai quy cách – NCC đổi bù" : null }); l.ReceivedQuantity += a;
                }
                po.Status = po.Lines.All(l => l.ReceivedQuantity >= l.Quantity) ? PoStatus.Received : PoStatus.PartiallyReceived; db.GoodsReceipts.Add(g); lastReceipt[po] = recvDate;
                Log(DocType.PO, () => po.Id, buyer, $"Nhận hàng {g.Number}" + (po.Status == PoStatus.Received ? " – đã nhận đủ" : " – nhận một phần"), recvDate.AddHours(14));
                if (po.Status == PoStatus.Received) { pr.Status = PrStatus.Completed; Log(DocType.PR, () => pr.Id, buyer, "Hoàn tất – đã nhận đủ hàng", recvDate.AddHours(15)); }

                // Giá lịch sử (nguồn: giá hợp đồng / đơn hàng) cho ngân hàng giá
                if (rnd.NextDouble() < 0.5)
                    foreach (var l in po.Lines.Take(1)) db.PriceRecords.Add(new PriceRecord { ItemId = l.ItemId!.Value, VendorId = vendor.Id, CreatedById = buyer.Id, Source = PriceSource.Contract, SourceNote = $"{Tag} Giá đơn hàng {po.Number}", UnitPrice = l.UnitPrice, PriceDate = poDate, Unit = l.Unit, Currency = "VND" });
            }
        }
        await db.SaveChangesAsync();

        // ---- Hóa đơn, thanh toán, đánh giá
        var inv = 0; var pay = 0; var eva = 0;
        foreach (var po in pos.Where(p => p.Status is PoStatus.Received or PoStatus.PartiallyReceived && lastReceipt.ContainsKey(p) && (today - lastReceipt[p]).Days >= 4 || p.Status == PoStatus.Received))
        {
            if (!lastReceipt.TryGetValue(po, out var recv)) continue;
            var invDate = recv.AddDays(rnd.Next(1, 4)); if (invDate > today) continue;
            var invoice = new Invoice
            {
                Number = No("HDV", invDate), VendorId = po.VendorId!.Value, PurchaseOrder = po, InvoiceNo = rnd.Next(1000, 99999).ToString("0000000"), Series = "1C" + invDate.ToString("yy") + "T" + (char)('A' + rnd.Next(0, 6)) + "A",
                InvoiceDate = invDate.Date, DueDate = FinanceService.DueDate(invDate, po.PaymentTerms), FromPortal = rnd.NextDouble() < 0.3, CreatedById = accountant.Id, CreatedAt = invDate.AddHours(11)
            };
            var bad = rnd.NextDouble() < 0.025 && (today - recv).Days < 60;       // một số hóa đơn lệch giá, chờ xử lý
            foreach (var l in po.Lines.Where(l => l.ReceivedQuantity > 0)) { var price = bad ? Math.Round(l.UnitPrice * 1.06m / 1000m) * 1000m : l.UnitPrice; invoice.Lines.Add(new InvoiceLine { PurchaseOrderLine = l, Quantity = l.ReceivedQuantity, UnitPrice = price, Amount = Math.Round(l.ReceivedQuantity * price) }); }
            invoice.SubTotal = invoice.Lines.Sum(l => l.Amount); invoice.VatAmount = Math.Round(invoice.SubTotal * po.VatPercent / 100m); invoice.Total = invoice.SubTotal + invoice.VatAmount;
            Log(DocType.Invoice, () => invoice.Id, accountant, $"Nhận hóa đơn {invoice.Series} {invoice.InvoiceNo} – {invoice.Total.ToMoney()} đ", invDate.AddHours(11)); inv++;
            if (bad) { invoice.Status = InvoiceStatus.Exception; invoice.MatchNote = "Đơn giá hóa đơn cao hơn giá PO 6%"; Log(DocType.Invoice, () => invoice.Id, accountant, "Đối chiếu 3 bên: lệch", invDate.AddHours(11), invoice.MatchNote); db.Invoices.Add(invoice); continue; }
            invoice.Status = InvoiceStatus.Matched; invoice.MatchNote = "Khớp 3 bên: số lượng ≤ đã nhận, đơn giá ≤ PO, thuế GTGT đúng."; Log(DocType.Invoice, () => invoice.Id, accountant, "Đối chiếu 3 bên: khớp", invDate.AddHours(11)); db.Invoices.Add(invoice);
            var age = (today - invDate).Days; if (age < 6 || po.Status == PoStatus.PartiallyReceived) continue;
            var st = age > 35 ? PaymentStatus.Paid : age > 16 ? PaymentStatus.Approved : PaymentStatus.Requested; var at = invDate.AddDays(rnd.Next(2, 5));
            var p = new Payment { Number = No("TT", at), Type = PaymentType.Invoice, VendorId = po.VendorId!.Value, Invoice = invoice, Amount = invoice.Total, NetAmount = invoice.Total, Note = $"Thanh toán hóa đơn {invoice.Series} {invoice.InvoiceNo} – {po.Number}", Status = st, RequestedById = accountant.Id, RequestedAt = at.AddHours(10) };
            Log(DocType.Payment, () => p.Id, accountant, $"Đề nghị thanh toán {p.NetAmount.ToMoney()} đ", p.RequestedAt, p.Note);
            if (st != PaymentStatus.Requested) { p.ApprovedById = director.Id; p.ApprovedAt = at.AddDays(1).AddHours(9); Log(DocType.Payment, () => p.Id, director, "Giám đốc duyệt thanh toán", p.ApprovedAt.Value); }
            if (st == PaymentStatus.Paid) { p.PaidById = accountant.Id; p.PaidAt = at.AddDays(rnd.Next(2, 5)).Date; p.PaymentRef = "UNC" + rnd.Next(10000, 99999); Log(DocType.Payment, () => p.Id, accountant, $"Đã chi {p.NetAmount.ToMoney()} đ", p.PaidAt.Value.AddHours(15), $"UNC {p.PaymentRef}"); }
            invoice.Status = st == PaymentStatus.Paid ? InvoiceStatus.Paid : InvoiceStatus.PaymentRequested; db.Payments.Add(p); pay++;
            Log(DocType.Invoice, () => invoice.Id, accountant, $"Lập đề nghị thanh toán {p.Number}", p.RequestedAt);
        }
        foreach (var po in pos.Where(p => p.Status == PoStatus.Received && rnd.NextDouble() < 0.4 && lastReceipt.ContainsKey(p)))
        {
            var v = po.Vendor!; var late = lastReceipt[po] > po.DeliveryDate; eva++;
            int S(decimal bias = 0) => Math.Clamp((int)Math.Round((v.Rating == 0 ? 4 : v.Rating) + bias + (decimal)(rnd.NextDouble() - 0.5) * 1.6m), 1, 5);
            db.VendorEvaluations.Add(new VendorEvaluation { VendorId = v.Id, PurchaseOrder = po, EvaluatorId = buyer.Id, Quality = S(), Delivery = S(late ? -1.2m : 0.2m), Price = S(), Service = S(), Comment = late ? "Giao hàng trễ so với cam kết." : "Giao đủ, đúng hẹn.", CreatedAt = lastReceipt[po].AddDays(1).AddHours(10) });
        }
        await db.SaveChangesAsync();
        foreach (var l in logs) db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = l.T, DocumentId = l.Id(), UserId = l.User, Action = l.Action.Length > 100 ? l.Action[..99] + "…" : l.Action, Comment = l.Comment, CreatedAt = l.At });
        await db.SaveChangesAsync();
        done.Add($"{pos.Count} đơn hàng trong 18 tháng ({pos.Count(p => p.Status == PoStatus.Received)} đã nhận đủ), {inv} hóa đơn, {pay} đề nghị thanh toán, {eva} đánh giá NCC");

        // ---- Tồn kho & xuất kho cho 18 mặt hàng mua nhiều (để có dữ liệu dự báo)
        var stockItems = items.Where(x => x.Cat is "VPP" or "VT" or "BHLD" or "AT").Select(x => x.It).Take(18).ToList();
        foreach (var it in stockItems)
        {
            var monthly = Math.Max(4m, (decimal)Math.Round(rnd.Next(10, 60) * (it.ReferencePrice > 500_000 ? 0.3 : 1.0)));
            db.ItemStockPolicies.Add(new ItemStockPolicy { ItemId = it.Id, TrackFrom = new DateTime(today.Year, today.Month, 1).AddMonths(-12), Opening = monthly * 14, SafetyStock = Math.Round(monthly * 0.5m), ReorderPoint = Math.Round(monthly * 1.3m), ReorderQty = Math.Round(monthly * 2), LeadTimeDays = 14, Note = SampleInventoryData.Note });
            for (var m = 11; m >= 1; m--)
                db.StockMovements.Add(new StockMovement { ItemId = it.Id, Type = StockMovementType.Issue, Quantity = Math.Max(1, Math.Round(monthly * (0.7m + (decimal)rnd.NextDouble() * 0.6m) * (1 + (11 - m) * 0.015m))), Date = new DateTime(today.Year, today.Month, 1).AddMonths(-m).AddDays(rnd.Next(2, 24)), Department = depts[rnd.Next(depts.Count)], Note = SampleInventoryData.Note, UserId = buyer.Id });
        }
        await db.SaveChangesAsync(); done.Add($"tồn kho {stockItems.Count} mặt hàng với 11 tháng xuất kho");
        return done;
    }

    /// <summary>Gỡ danh mục NCC / hàng hóa nạp khối lượng lớn (gọi sau khi chứng từ mẫu đã gỡ)</summary>
    public static async Task RemoveAsync(EProcDbContext db)
    {
        var vIds = await db.Vendors.Where(v => v.Code.StartsWith(VendorPrefix)).Select(v => v.Id).ToListAsync();
        var iIds = await db.Items.Where(i => i.Code.StartsWith(ItemPrefix)).Select(i => i.Id).ToListAsync();
        if (vIds.Count + iIds.Count == 0) return;
        db.StockMovements.RemoveRange(await db.StockMovements.Where(m => iIds.Contains(m.ItemId)).ToListAsync());
        db.ItemStockPolicies.RemoveRange(await db.ItemStockPolicies.Where(p => iIds.Contains(p.ItemId)).ToListAsync());
        db.PriceRecords.RemoveRange(await db.PriceRecords.Where(r => iIds.Contains(r.ItemId) || (r.VendorId != null && vIds.Contains(r.VendorId.Value))).ToListAsync());
        db.VendorEvaluations.RemoveRange(await db.VendorEvaluations.Where(e => vIds.Contains(e.VendorId)).ToListAsync());
        db.VendorDocuments.RemoveRange(await db.VendorDocuments.Where(d => vIds.Contains(d.VendorId)).ToListAsync());
        db.VendorFinancials.RemoveRange(await db.VendorFinancials.Where(f => vIds.Contains(f.VendorId)).ToListAsync());
        db.VendorRiskSnapshots.RemoveRange(await db.VendorRiskSnapshots.Where(s => vIds.Contains(s.VendorId)).ToListAsync());
        db.VendorCategories.RemoveRange(await db.VendorCategories.Where(c => vIds.Contains(c.VendorId)).ToListAsync());
        await db.SaveChangesAsync();
        db.Items.RemoveRange(await db.Items.Where(i => iIds.Contains(i.Id)).ToListAsync());
        db.Vendors.RemoveRange(await db.Vendors.Where(v => vIds.Contains(v.Id)).ToListAsync());
        await db.SaveChangesAsync();
    }
}
