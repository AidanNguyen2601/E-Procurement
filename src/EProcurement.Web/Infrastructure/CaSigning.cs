using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record CaVerifyResult(bool SignatureValid, bool Trusted, string Subject, string? Issuer, string? Serial, string? Thumbprint,
    DateTime NotBefore, DateTime NotAfter, DateTime? ClaimedTime, List<string> Problems);

public enum CaStatus { Valid, ContentChanged, Untrusted, Invalid }

/// <summary>Xác minh chữ ký số CA dạng CMS / PKCS#7 tách rời. Khóa riêng không bao giờ vào hệ thống: người ký dùng USB token / HSM / phần mềm của CA ở ngoài rồi tải tệp chữ ký (.p7s) lên.</summary>
public static class CaRules
{
    public static CaVerifyResult Verify(byte[] content, byte[] cms, IEnumerable<X509Certificate2> trustedCas, DateTime now, bool checkRevocation = false)
    {
        var problems = new List<string>();
        SignedCms doc = new(new ContentInfo(content), detached: true);
        try { doc.Decode(cms); }
        catch (CryptographicException) { return Fail("Tệp không phải chữ ký số CMS / PKCS#7 hợp lệ."); }
        if (doc.SignerInfos.Count != 1) return Fail("Tệp chữ ký phải có đúng một người ký.");
        var signer = doc.SignerInfos[0];
        var cert = signer.Certificate;
        if (cert == null) return Fail("Chữ ký không kèm chứng thư số của người ký.");

        bool sigOk = true;
        try { doc.CheckSignature(verifySignatureOnly: true); }
        catch (CryptographicException) { sigOk = false; problems.Add("Chữ ký không khớp nội dung chứng từ (nội dung đã đổi hoặc ký sai tệp)."); }

        DateTime? claimed = null;
        foreach (var a in signer.SignedAttributes)
            if (a.Oid.Value == "1.2.840.113549.1.9.5") { try { claimed = new Pkcs9SigningTime(a.Values[0].RawData).SigningTime; } catch (CryptographicException) { } }

        bool trusted = false;
        if (sigOk)
        {
            if (now < cert.NotBefore || now > cert.NotAfter) problems.Add("Chứng thư số của người ký ngoài thời hạn hiệu lực.");
            var anchors = trustedCas.ToList();
            if (anchors.Count == 0) problems.Add("Chưa cấu hình CA tin cậy nào.");
            else
            {
                using var chain = new X509Chain();
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                foreach (var c in anchors) chain.ChainPolicy.CustomTrustStore.Add(c);
                foreach (var c in doc.Certificates) chain.ChainPolicy.ExtraStore.Add(c);
                Revocation.Apply(chain.ChainPolicy, checkRevocation);
                chain.ChainPolicy.VerificationTime = now;
                trusted = chain.Build(cert) || Revocation.TrustedIgnoringRevocation(chain);
                switch (Revocation.Of(chain, checkRevocation))
                {
                    case Revocation.Result.Revoked: trusted = false; problems.Add("Chứng thư số của người ký đã bị thu hồi."); break;
                    case Revocation.Result.Unknown: problems.Add("Không tra cứu được tình trạng thu hồi của chứng thư."); trusted = false; break;
                }
                if (!trusted) problems.Add("Chứng thư không dẫn tới CA tin cậy đã cấu hình: " + string.Join("; ", chain.ChainStatus.Select(s => s.StatusInformation.Trim()).Where(s => s.Length > 0).Distinct()));
            }
        }
        trusted = trusted && sigOk && now >= cert.NotBefore && now <= cert.NotAfter;
        return new CaVerifyResult(sigOk, trusted, cert.Subject, cert.Issuer, cert.SerialNumber, cert.Thumbprint, cert.NotBefore, cert.NotAfter, claimed, problems);

        CaVerifyResult Fail(string why) => new(false, false, "", null, null, null, default, default, null, new() { why });
    }

    /// <summary>Tạo chữ ký CMS tách rời – dùng cho kiểm thử và dữ liệu mẫu; môi trường thật ký ở ngoài hệ thống</summary>
    public static byte[] Sign(byte[] content, X509Certificate2 cert, DateTime? signingTime = null)
    {
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, cert) { IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new Pkcs9SigningTime(signingTime ?? DateTime.UtcNow));
        var cms = new SignedCms(new ContentInfo(content), detached: true);
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    public static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    public static CaStatus Status(CaSignature s, string currentHash)
    {
        if (!s.SignatureValid) return CaStatus.Invalid;
        if (!string.Equals(s.ContentHash, currentHash, StringComparison.OrdinalIgnoreCase)) return CaStatus.ContentChanged;
        return s.Trusted ? CaStatus.Valid : CaStatus.Untrusted;
    }

    public static string StatusText(CaStatus s) => s switch
    {
        CaStatus.Valid => "Hợp lệ", CaStatus.ContentChanged => "Nội dung đã thay đổi sau khi ký", CaStatus.Untrusted => "Chữ ký đúng nhưng CA chưa được tin cậy", _ => "Không hợp lệ"
    };

    /// <summary>Tên chung (CN) của chủ thể chứng thư để hiển thị</summary>
    public static string CommonName(string subject)
    {
        foreach (var p in subject.Split(',')) { var t = p.Trim(); if (t.StartsWith("CN=", StringComparison.OrdinalIgnoreCase)) return t[3..]; }
        return subject;
    }

    public static string? ValidateUpload(byte[]? data) => data == null || data.Length == 0 ? "Chọn tệp chữ ký (.p7s)." : data.Length > 1_000_000 ? "Tệp chữ ký quá lớn (tối đa 1 MB)." : null;

    public static X509Certificate2? ParseCertificate(byte[] data)
    {
        try { return X509CertificateLoader.LoadCertificate(data); }   // DER hoặc PEM
        catch (CryptographicException) { return null; }
    }
}

public class CaSignatureService
{
    private readonly EProcDbContext _db;
    private readonly SignatureService _sig;
    private readonly bool _revocation;
    public CaSignatureService(EProcDbContext db, SignatureService sig, Microsoft.Extensions.Options.IOptions<ProcurementSettings>? settings = null)
    { _db = db; _sig = sig; _revocation = settings?.Value.CheckCertificateRevocation == true; }

    public Task<List<X509Certificate2>> TrustedAsync(DateTime now) => TrustedAsync(_db, now);

    /// <summary>Chứng thư CA tin cậy đang hiệu lực (dùng chung cho ký số chứng từ và hóa đơn điện tử XML)</summary>
    public static async Task<List<X509Certificate2>> TrustedAsync(EProcDbContext db, DateTime now)
    {
        var rows = await db.TrustedCas.AsNoTracking().Where(c => c.IsActive && c.NotAfter >= now).ToListAsync();
        var list = new List<X509Certificate2>();
        foreach (var r in rows) { var c = CaRules.ParseCertificate(r.CertificateData); if (c != null) list.Add(c); }
        return list;
    }

    /// <summary>Tải chữ ký lên: chỉ lưu khi chữ ký toán học khớp nội dung hiện tại. Trả về (bản ghi, lỗi).</summary>
    public async Task<(CaSignature? sig, string? error)> UploadAsync(DocType type, int id, byte[] cms, int userId, string? note, DateTime now)
    {
        var content = await _sig.ContentBytesAsync(type, id);
        if (content == null) return (null, "Không tìm thấy chứng từ hoặc loại chứng từ chưa hỗ trợ ký số.");
        var r = CaRules.Verify(content, cms, await TrustedAsync(now), now, _revocation);
        if (!r.SignatureValid) return (null, string.Join(" ", r.Problems));
        var s = new CaSignature
        {
            DocumentType = type, DocumentId = id, ContentHash = CaRules.Hash(content), SignatureData = cms, SignerSubject = Cut(r.Subject, 500) ?? "", Issuer = Cut(r.Issuer, 500), SerialNumber = Cut(r.Serial, 100), Thumbprint = r.Thumbprint,
            NotBefore = r.NotBefore, NotAfter = r.NotAfter, ClaimedSigningTime = r.ClaimedTime, SignatureValid = true, Trusted = r.Trusted, Problems = r.Problems.Count == 0 ? null : Cut(string.Join(" ", r.Problems), 500),
            Note = Cut(note, 300), UploadedById = userId, UploadedAt = now
        };
        _db.CaSignatures.Add(s);
        await _db.SaveChangesAsync();
        return (s, null);
    }

    /// <summary>Kiểm tra lại trạng thái hiện tại: nội dung có đổi không, chuỗi chứng thư còn tin cậy không</summary>
    public async Task<List<(CaSignature Sig, CaStatus Status)>> StatusAsync(DocType type, int id, DateTime now)
    {
        var list = await _db.CaSignatures.AsNoTracking().Include(s => s.UploadedBy).Where(s => s.DocumentType == type && s.DocumentId == id).OrderBy(s => s.UploadedAt).ToListAsync();
        if (list.Count == 0) return new();
        var content = await _sig.ContentBytesAsync(type, id);
        var hash = content == null ? "" : CaRules.Hash(content);
        var anchors = await TrustedAsync(now);
        var res = new List<(CaSignature, CaStatus)>();
        foreach (var s in list)
        {
            if (content != null && s.SignatureValid)
            {
                var re = CaRules.Verify(content, s.SignatureData, anchors, now, _revocation);
                s.Trusted = re.Trusted; // hiển thị theo trạng thái tin cậy hiện tại (CA có thể đã bị gỡ)
            }
            res.Add((s, CaRules.Status(s, hash)));
        }
        return res;
    }

    private static string? Cut(string? s, int n) => s == null ? null : s.Length > n ? s[..n] : s;
}

/// <summary>Gói dữ liệu gói thầu chuẩn hóa (JSON / XML) để đối chiếu, nhập vào Hệ thống mạng đấu thầu quốc gia. Định dạng NỘI BỘ – chưa phải đặc tả chính thức hay đã được chứng nhận kết nối.</summary>
public static class EgpExport
{
    public const string SchemaVersion = "eproc-egp-1.0";

    public record Bidder(string Name, string TaxCode, decimal BidPrice, decimal DiscountPercent, bool Submitted, bool? Valid, bool? Qualified, bool Awarded);
    public record Package(string Number, string Title, string Buyer, string BuyerTaxCode, string Status, decimal Budget, string EnvelopeMethod, string? ContractType, int DurationDays, bool Framework, bool International,
        DateTime? PublishedAt, DateTime ClosingAt, DateTime? OpenedAt, decimal? AwardPrice, string? AwardedVendor, string? AwardedTaxCode, string? ContractNumber, DateTime? ContractSignedDate, decimal? ContractValue, List<Bidder> Bidders);

    public static List<string> Check(Package p)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(p.BuyerTaxCode)) problems.Add("Bên mời thầu chưa có mã số thuế.");
        if (p.Budget <= 0) problems.Add("Giá gói thầu chưa hợp lệ.");
        if (p.Bidders.Any(b => string.IsNullOrWhiteSpace(b.TaxCode))) problems.Add("Có nhà thầu chưa có mã số thuế.");
        if (p.AwardedVendor != null && p.AwardPrice == null) problems.Add("Đã chọn nhà thầu trúng nhưng thiếu giá trúng thầu.");
        if (p.AwardPrice > p.Budget && p.AwardPrice != null) problems.Add("Giá trúng thầu vượt giá gói thầu.");
        return problems;
    }

    public static string ToJson(Package p) => JsonSerializer.Serialize(Model(p), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static object Model(Package p) => new
    {
        schema = SchemaVersion, official = false, exportedAt = DateTime.Now.ToString("s"),
        thongTinGoiThau = new { maGoiThau = p.Number, tenGoiThau = p.Title, benMoiThau = new { ten = p.Buyer, maSoThue = p.BuyerTaxCode }, trangThai = p.Status, giaGoiThau = p.Budget, phuongThuc = p.EnvelopeMethod, loaiHopDong = p.ContractType, thoiGianThucHienNgay = p.DurationDays, hopDongKhung = p.Framework, dauThauQuocTe = p.International, ngayPhatHanh = p.PublishedAt?.ToString("s"), thoiDiemDongThau = p.ClosingAt.ToString("s"), thoiDiemMoThau = p.OpenedAt?.ToString("s") },
        nhaThau = p.Bidders.Select(b => new { ten = b.Name, maSoThue = b.TaxCode, giaDuThau = b.BidPrice, giamGiaPhanTram = b.DiscountPercent, daNop = b.Submitted, hopLe = b.Valid, datNangLuc = b.Qualified, trungThau = b.Awarded }),
        ketQua = p.AwardedVendor == null ? null : new { nhaThauTrungThau = p.AwardedVendor, maSoThue = p.AwardedTaxCode, giaTrungThau = p.AwardPrice },
        hopDong = p.ContractNumber == null ? null : new { so = p.ContractNumber, ngayKy = p.ContractSignedDate?.ToString("yyyy-MM-dd"), giaTri = p.ContractValue }
    };

    public static string ToXml(Package p)
    {
        var x = new XElement("GoiThau", new XAttribute("schema", SchemaVersion), new XAttribute("official", "false"),
            new XElement("MaGoiThau", p.Number), new XElement("TenGoiThau", p.Title),
            new XElement("BenMoiThau", new XElement("Ten", p.Buyer), new XElement("MaSoThue", p.BuyerTaxCode)),
            new XElement("TrangThai", p.Status), new XElement("GiaGoiThau", p.Budget), new XElement("PhuongThuc", p.EnvelopeMethod),
            new XElement("ThoiGianThucHienNgay", p.DurationDays), new XElement("ThoiDiemDongThau", p.ClosingAt.ToString("s")),
            new XElement("DanhSachNhaThau", p.Bidders.Select(b => new XElement("NhaThau", new XElement("Ten", b.Name), new XElement("MaSoThue", b.TaxCode), new XElement("GiaDuThau", b.BidPrice), new XElement("TrungThau", b.Awarded)))));
        if (p.AwardedVendor != null) x.Add(new XElement("KetQua", new XElement("NhaThauTrungThau", p.AwardedVendor), new XElement("MaSoThue", p.AwardedTaxCode), new XElement("GiaTrungThau", p.AwardPrice)));
        if (p.ContractNumber != null) x.Add(new XElement("HopDong", new XElement("So", p.ContractNumber), new XElement("GiaTri", p.ContractValue)));
        return new XDocument(new XDeclaration("1.0", "utf-8", null), x).ToString();
    }
}
