using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace EProcurement.Web.Infrastructure;

public enum EInvSignStatus
{
    /// <summary>Tệp không có chữ ký của người bán</summary>
    Missing,
    /// <summary>Đúng toán học và chứng thư dẫn tới CA đã cấu hình</summary>
    Trusted,
    /// <summary>Đúng toán học (nội dung chưa bị sửa) nhưng chưa xác nhận được CA hoặc chủ chứng thư</summary>
    Unconfirmed,
    /// <summary>Nội dung đã bị sửa sau khi ký, hoặc chữ ký không phủ phần dữ liệu hóa đơn</summary>
    Invalid,
    /// <summary>Không kiểm được (thuật toán / cấu trúc chưa hỗ trợ)</summary>
    Unsupported
}

public record EInvSignResult(EInvSignStatus Status, string? Signer, string? Issuer, DateTime? SignedAt, List<string> Notes);

/// <summary>
/// Kiểm tra chữ ký số XML (XMLDSig) của người bán trong hóa đơn điện tử. Xác nhận: (1) chữ ký đúng toán học; (2) chữ ký phủ đúng phần DLHDon
/// mà hệ thống đọc số liệu; (3) chứng thư dẫn tới CA tin cậy đã cấu hình, còn hạn lúc ký và có MST người bán.
/// Không tra cứu thu hồi chứng thư (CRL / OCSP) và không thay việc tra cứu hóa đơn trên cổng của cơ quan thuế.
/// </summary>
public static class EInvoiceSignature
{
    // chỉ chấp nhận biến đổi không thể loại bớt nội dung khỏi phần được ký (XPath / XSLT có thể che phần bị sửa)
    private static readonly HashSet<string> SafeTransforms = new()
    {
        SignedXml.XmlDsigEnvelopedSignatureTransformUrl, SignedXml.XmlDsigC14NTransformUrl, SignedXml.XmlDsigC14NWithCommentsTransformUrl,
        SignedXml.XmlDsigExcC14NTransformUrl, SignedXml.XmlDsigExcC14NWithCommentsTransformUrl
    };

    public static EInvSignResult Verify(byte[] xml, string? sellerTax, IEnumerable<X509Certificate2> trustedCas, DateTime now, bool checkRevocation = false)
    {
        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        try
        {
            using var r = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc.Load(r);
        }
        catch (XmlException ex) { return new(EInvSignStatus.Invalid, null, null, null, new() { ex.Message }); }

        var data = doc.SelectNodes("//*[local-name()='DLHDon']")!.Cast<XmlElement>().ToList();
        var all = doc.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl).Cast<XmlElement>().ToList();
        // chữ ký của người bán nằm trong DSCKS/NBan; tệp không theo cấu trúc đó thì xét chữ ký đầu tiên
        var seller = all.FirstOrDefault(s => Inside(s, "NBan") && Inside(s, "DSCKS")) ?? (all.Any(s => Inside(s, "DSCKS")) ? null : all.FirstOrDefault());
        if (seller == null) return new(EInvSignStatus.Missing, null, null, null, new());
        if (data.Count != 1) return Bad(I18n.T("Tệp có nhiều hơn một phần dữ liệu hóa đơn (DLHDon)."));

        var signed = new SignedXml(doc);
        X509Certificate2? cert = null; bool ok;
        try
        {
            signed.LoadXml(seller);
            foreach (Reference re in signed.SignedInfo!.References)
                foreach (Transform t in re.TransformChain)
                    if (!SafeTransforms.Contains(t.Algorithm ?? "")) return new(EInvSignStatus.Unsupported, null, null, null, new() { I18n.T("Chữ ký dùng phép biến đổi chưa hỗ trợ: {0}.", t.Algorithm) });
            var embedded = signed.KeyInfo.OfType<KeyInfoX509Data>().SelectMany(k => k.Certificates?.Cast<X509Certificate2>() ?? Enumerable.Empty<X509Certificate2>()).ToList();
            // tệp có thể kèm cả chứng thư CA: chứng thư người ký là chứng thư có khóa khớp chữ ký
            cert = embedded.FirstOrDefault(c => signed.CheckSignature(c, verifySignatureOnly: true));
            if (embedded.Count == 0) return new(EInvSignStatus.Unsupported, null, null, null, new() { I18n.T("Chữ ký không kèm chứng thư số của người bán.") });
            ok = cert != null;
            cert ??= embedded[0];
        }
        catch (Exception ex) when (ex is CryptographicException or XmlException or FormatException or NotSupportedException or ArgumentException)
        { return new(EInvSignStatus.Unsupported, null, null, null, new() { I18n.T("Không đọc được chữ ký số: {0}", ex.Message) }); }

        var signer = CaRules.CommonName(cert.Subject); var issuer = CaRules.CommonName(cert.Issuer); var at = SigningTime(seller);
        if (!ok) return new(EInvSignStatus.Invalid, signer, issuer, at, new() { I18n.T("Nội dung hóa đơn không khớp chữ ký số – tệp đã bị sửa sau khi ký.") });
        if (!Covers(signed, doc, data[0])) return new(EInvSignStatus.Invalid, signer, issuer, at, new() { I18n.T("Chữ ký số không phủ phần dữ liệu hóa đơn (DLHDon).") });

        // thời điểm ký do người ký tự ghi; chỉ dùng khi không ở tương lai
        var when = at is DateTime d && d <= now.AddDays(1) ? d : now;
        var notes = new List<string>();
        if (when < cert.NotBefore || when > cert.NotAfter) notes.Add(I18n.T("Chứng thư số của người bán ngoài thời hạn hiệu lực lúc ký."));
        if (!HasTax(cert, sellerTax)) notes.Add(I18n.T("Không thấy MST {0} trong chứng thư số của người ký ({1}).", sellerTax, signer));
        var anchors = trustedCas.ToList();
        if (anchors.Count == 0) notes.Add(I18n.T("Chưa cấu hình CA tin cậy nên chưa xác nhận được nơi cấp chứng thư ({0}).", issuer));
        else
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            foreach (var c in anchors) chain.ChainPolicy.CustomTrustStore.Add(c);
            foreach (var c in signed.KeyInfo.OfType<KeyInfoX509Data>().SelectMany(k => k.Certificates?.Cast<X509Certificate2>() ?? Enumerable.Empty<X509Certificate2>())) chain.ChainPolicy.ExtraStore.Add(c);
            Revocation.Apply(chain.ChainPolicy, checkRevocation);
            chain.ChainPolicy.VerificationTime = when;
            var built = chain.Build(cert);
            switch (Revocation.Of(chain, checkRevocation))
            {
                case Revocation.Result.Revoked: return new(EInvSignStatus.Invalid, signer, issuer, at, new() { I18n.T("Chứng thư số của người bán đã bị thu hồi.") });
                case Revocation.Result.Unknown: notes.Add(I18n.T("Không tra cứu được tình trạng thu hồi của chứng thư.")); break;
            }
            if (!built && !Revocation.TrustedIgnoringRevocation(chain)) notes.Add(I18n.T("Chứng thư không dẫn tới CA tin cậy đã cấu hình ({0}).", issuer));
        }
        return new(notes.Count == 0 ? EInvSignStatus.Trusted : EInvSignStatus.Unconfirmed, signer, issuer, at, notes);

        EInvSignResult Bad(string why) => new(EInvSignStatus.Invalid, null, null, null, new() { why });
    }

    private static bool Inside(XmlNode n, string name) { for (var p = n.ParentNode; p != null; p = p.ParentNode) if (p.LocalName == name) return true; return false; }

    /// <summary>Có tham chiếu tới chính DLHDon đang đọc, phần tử chứa nó, hoặc cả tệp; Id phải duy nhất để không bị đánh tráo phần tử</summary>
    private static bool Covers(SignedXml signed, XmlDocument doc, XmlElement data)
    {
        foreach (Reference r in signed.SignedInfo!.References)
        {
            if (r.Uri == "") return true;
            if (r.Uri is not { Length: > 1 } || r.Uri[0] != '#') continue;
            var id = r.Uri[1..];
            var hits = doc.SelectNodes("//*")!.Cast<XmlElement>().Where(e => e.Attributes.Cast<XmlAttribute>().Any(a => a.Name.Equals("id", StringComparison.OrdinalIgnoreCase) && a.Value == id)).ToList();
            if (hits.Count != 1) continue;
            for (XmlNode? p = data; p != null; p = p.ParentNode) if (ReferenceEquals(p, hits[0])) return true;
        }
        return false;
    }

    private static DateTime? SigningTime(XmlElement sig)
    {
        var t = sig.SelectSingleNode(".//*[local-name()='SigningTime']")?.InnerText;
        return DateTime.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>MST người bán có trong chủ thể chứng thư (thường ghi dạng "MST:0101234567"), so đúng cả dãy số</summary>
    private static bool HasTax(X509Certificate2 cert, string? tax)
    {
        var want = TaxCode.Normalize(tax);
        if (want.Length < 10) return false;
        return System.Text.RegularExpressions.Regex.Matches(cert.Subject, @"\d[\d-]*\d").Any(m => { var n = TaxCode.Normalize(m.Value); return n == want || n == want[..10]; });
    }
}
