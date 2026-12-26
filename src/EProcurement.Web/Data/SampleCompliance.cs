using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>Dữ liệu mẫu tuân thủ dữ liệu cá nhân (NĐ 13) và chữ ký số CA. Mọi bản ghi mang dấu "[Mẫu]".</summary>
public static class SampleCompliance
{
    public const string Marker = "[Mẫu]";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.DataSubjectRequests.AnyAsync(r => r.Description != null && r.Description.StartsWith(Marker))) return done;
        using var _noAudit = AuditScope.Suppress();
        var admin = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Admin && u.IsActive);
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer");
        if (admin == null || buyer == null) return done;
        var vu = await db.VendorUsers.OrderBy(x => x.Id).FirstOrDefaultAsync();
        var now = DateTime.Now;

        if (!await db.DataProcessingActivities.AnyAsync())
        {
            foreach (var a in PrivacyRules.DefaultActivities()) { a.Owner = a.Owner + " " + Marker; db.DataProcessingActivities.Add(a); }
            await db.SaveChangesAsync();
        }
        if (vu != null)
        {
            db.ConsentRecords.Add(new ConsentRecord { SubjectType = PrivacySubject.VendorUser, SubjectId = vu.Id, Purpose = "Sử dụng cổng nhà cung cấp", Granted = true, Source = Marker + " Điều khoản khi đăng ký", RecordedById = admin.Id, RecordedAt = now.AddDays(-20) });
            db.ConsentRecords.Add(new ConsentRecord { SubjectType = PrivacySubject.VendorUser, SubjectId = vu.Id, Purpose = "Nhận thư khảo sát nhà cung cấp", Granted = true, Source = Marker + " Biểu mẫu", RecordedById = admin.Id, RecordedAt = now.AddDays(-20) });
            db.ConsentRecords.Add(new ConsentRecord { SubjectType = PrivacySubject.VendorUser, SubjectId = vu.Id, Purpose = "Nhận thư khảo sát nhà cung cấp", Granted = false, Source = Marker + " Email yêu cầu", RecordedById = admin.Id, RecordedAt = now.AddDays(-3) });
            var rcv = now.AddHours(-30);
            db.DataSubjectRequests.Add(new DataSubjectRequest { Number = await DocNumbers.NextAsync(db.DataSubjectRequests.Select(x => x.Number), "DSR"), SubjectType = PrivacySubject.VendorUser, SubjectId = vu.Id, SubjectName = vu.FullName, Kind = DsrKind.Access, Description = Marker + " Đề nghị cung cấp bản sao dữ liệu cá nhân", ReceivedAt = rcv, DueAt = PrivacyRules.RequestDue(rcv), CreatedById = admin.Id });
            await db.SaveChangesAsync();
        }
        var done0 = now.AddDays(-6);
        db.DataSubjectRequests.Add(new DataSubjectRequest { Number = await DocNumbers.NextAsync(db.DataSubjectRequests.Select(x => x.Number), "DSR"), SubjectType = PrivacySubject.User, SubjectId = buyer.Id, SubjectName = buyer.FullName, Kind = DsrKind.Correct, Description = Marker + " Sửa phòng ban hiển thị", ReceivedAt = done0, DueAt = PrivacyRules.RequestDue(done0), Status = DsrStatus.Completed, CreatedById = admin.Id, HandledById = admin.Id, CompletedAt = done0.AddHours(20), ResultNote = "Đã cập nhật phòng ban theo đề nghị." });
        var det = now.AddHours(-20);
        db.DataBreaches.Add(new DataBreach { Number = await DocNumbers.NextAsync(db.DataBreaches.Select(x => x.Number), "SC-DLCN"), DetectedAt = det, DueAt = PrivacyRules.BreachDue(det), Description = Marker + " Gửi nhầm bảng giá kèm thông tin liên hệ cho nhà cung cấp khác", DataAffected = "Họ tên, số điện thoại đầu mối", AffectedCount = 3, Measures = "Đã yêu cầu bên nhận xóa tệp và xác nhận bằng văn bản", CreatedById = admin.Id });
        await db.SaveChangesAsync();
        done.Add("Sổ xử lý dữ liệu cá nhân, 3 bản ghi đồng ý, 2 yêu cầu của chủ thể (1 đang chờ, 1 đã xong), 1 sự cố chờ thông báo");

        // chữ ký số CA: CA thử nghiệm + người ký, ký lên một hợp đồng mẫu (khóa riêng chỉ dùng tạm trong bộ nhớ rồi bỏ)
        var contract = await db.Contracts.Where(c => c.Number.StartsWith(SampleDataSeeder.Prefix) && c.Status == ContractStatus.Active && !c.IsFramework).OrderBy(c => c.Id).FirstOrDefaultAsync();
        if (contract != null && !await db.TrustedCas.AnyAsync(c => c.Note != null && c.Note.StartsWith(Marker)))
        {
            using var caKey = RSA.Create(2048);
            var caReq = new CertificateRequest("CN=CA Thử nghiệm Mẫu, O=E-Procurement Demo", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            caReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            caReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            using var ca = caReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-60), DateTimeOffset.UtcNow.AddYears(3));
            using var leafKey = RSA.Create(2048);
            var leafReq = new CertificateRequest("CN=Giám đốc Mẫu, O=E-Procurement Demo", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            leafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
            leafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
            using var leafPub = leafReq.Create(ca, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddYears(1), Guid.NewGuid().ToByteArray());
            using var leaf = leafPub.CopyWithPrivateKey(leafKey);
            var caPublic = X509CertificateLoader.LoadCertificate(ca.Export(X509ContentType.Cert));
            db.TrustedCas.Add(new TrustedCa { Subject = caPublic.Subject, Thumbprint = caPublic.Thumbprint, CertificateData = caPublic.RawData, NotAfter = caPublic.NotAfter, Note = Marker + " CA thử nghiệm – không dùng cho môi trường thật", AddedById = admin.Id });
            await db.SaveChangesAsync();
            var content = await new SignatureService(db, new EphemeralDataProtectionProvider()).ContentBytesAsync(DocType.Contract, contract.Id);
            if (content != null)
            {
                var ca1 = new CaSignatureService(db, new SignatureService(db, new EphemeralDataProtectionProvider()));
                var (s, err) = await ca1.UploadAsync(DocType.Contract, contract.Id, CaRules.Sign(content, leaf), admin.Id, Marker + " Chữ ký mẫu của Giám đốc", DateTime.Now);
                if (s != null) done.Add("1 CA tin cậy thử nghiệm và 1 chữ ký số CA hợp lệ trên hợp đồng " + contract.Number);
            }
        }
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        await db.CaSignatures.Where(s => s.Note != null && s.Note.StartsWith(Marker)).ExecuteDeleteAsync();
        await db.TrustedCas.Where(c => c.Note != null && c.Note.StartsWith(Marker)).ExecuteDeleteAsync();
        await db.DataBreaches.Where(b => b.Description.StartsWith(Marker)).ExecuteDeleteAsync();
        await db.DataSubjectRequests.Where(r => r.Description != null && r.Description.StartsWith(Marker)).ExecuteDeleteAsync();
        await db.ConsentRecords.Where(c => c.Source != null && c.Source.StartsWith(Marker)).ExecuteDeleteAsync();
        await db.DataProcessingActivities.Where(a => a.Owner != null && a.Owner.EndsWith(Marker)).ExecuteDeleteAsync();
    }
}
