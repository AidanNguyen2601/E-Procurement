using System.Security.Cryptography.X509Certificates;

namespace EProcurement.Web.Infrastructure;

/// <summary>Tra cứu chứng thư bị thu hồi (CRL / OCSP) khi dựng chuỗi chứng thư; tắt thì không tra (mặc định, vì cần Internet tới CA)</summary>
public static class Revocation
{
    public enum Result { NotChecked, Good, Revoked, Unknown }

    public static void Apply(X509ChainPolicy p, bool check)
    {
        p.RevocationMode = check ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
        p.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        p.UrlRetrievalTimeout = TimeSpan.FromSeconds(10);
        p.DisableCertificateDownloads = !check;
    }

    /// <summary>Đọc kết quả tra cứu từ trạng thái chuỗi</summary>
    public static Result Of(X509Chain chain, bool check)
    {
        if (!check) return Result.NotChecked;
        var flags = chain.ChainElements.Cast<X509ChainElement>().SelectMany(e => e.ChainElementStatus).Concat(chain.ChainStatus).Select(s => s.Status).Aggregate(X509ChainStatusFlags.NoError, (a, b) => a | b);
        if (flags.HasFlag(X509ChainStatusFlags.Revoked)) return Result.Revoked;
        if (flags.HasFlag(X509ChainStatusFlags.RevocationStatusUnknown) || flags.HasFlag(X509ChainStatusFlags.OfflineRevocation)) return Result.Unknown;
        return Result.Good;
    }

    /// <summary>Bỏ các lỗi «không tra được thu hồi» khi xét chuỗi có dẫn tới CA tin cậy (kết quả tra cứu báo riêng)</summary>
    public static bool TrustedIgnoringRevocation(X509Chain chain) =>
        chain.ChainStatus.All(s => s.Status is X509ChainStatusFlags.NoError or X509ChainStatusFlags.RevocationStatusUnknown or X509ChainStatusFlags.OfflineRevocation or X509ChainStatusFlags.Revoked);
}
