using System.Globalization;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Infrastructure;

public record InvoiceReadOutcome(EInvoiceData? Data, string? Error);

/// <summary>Đọc hóa đơn PDF / ảnh scan thành số liệu (ký hiệu, số, ngày, dòng hàng, thuế) để điền sẵn cho người dùng duyệt lại</summary>
public interface IInvoiceDocumentReader
{
    bool Enabled { get; }
    Task<InvoiceReadOutcome> ReadAsync(byte[] data, string fileName, CancellationToken ct = default);
}

/// <summary>
/// Đọc bằng Claude (Anthropic API): gửi tệp, nhận JSON theo lược đồ cố định. Tắt mặc định; bật bằng Procurement__InvoiceReaderEnabled=true
/// và khóa API (Procurement__InvoiceReaderApiKey hoặc ANTHROPIC_API_KEY). Tệp hóa đơn được gửi ra dịch vụ bên ngoài.
/// </summary>
public class ClaudeInvoiceReader : IInvoiceDocumentReader
{
    public const int MaxBytes = 20 * 1024 * 1024;
    private readonly ProcurementSettings _s;
    private readonly ILogger<ClaudeInvoiceReader> _log;
    public ClaudeInvoiceReader(IOptions<ProcurementSettings> s, ILogger<ClaudeInvoiceReader> log) { _s = s.Value; _log = log; }

    private string? Key => !string.IsNullOrWhiteSpace(_s.InvoiceReaderApiKey) ? _s.InvoiceReaderApiKey : Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
    public bool Enabled => _s.InvoiceReaderEnabled && !string.IsNullOrWhiteSpace(Key);

    private const string Prompt =
        "Đây là một hóa đơn giá trị gia tăng (hóa đơn điện tử bản thể hiện PDF hoặc ảnh chụp / scan) của Việt Nam. " +
        "Đọc và trả về đúng số liệu in trên hóa đơn theo lược đồ JSON: ký hiệu hóa đơn (series, ví dụ 1C26TAA), số hóa đơn (number), ngày lập (date, dạng yyyy-MM-dd), " +
        "tên và mã số thuế người bán, mã số thuế người mua, đơn vị tiền tệ (currency, mặc định VND), cộng tiền hàng trước thuế (subtotal), tiền thuế GTGT (vat), tổng thanh toán (total) " +
        "và từng dòng hàng hóa / dịch vụ (tên, đơn vị tính, số lượng, đơn giá, thành tiền, thuế suất % nếu có). " +
        "Số tiền là số thuần (không dấu chấm phân cách nghìn). Không đoán: chỗ nào không đọc được thì để null. Bỏ qua dòng chiết khấu và dòng ghi chú. " +
        "Nếu tệp không phải hóa đơn thì đặt is_invoice = false.";

    private static Dictionary<string, JsonElement> Schema()
    {
        static object Str() => new { type = new[] { "string", "null" } };
        static object Num() => new { type = new[] { "number", "null" } };
        var line = new
        {
            type = "object", additionalProperties = false,
            properties = new { name = Str(), unit = Str(), quantity = Num(), unit_price = Num(), amount = Num(), vat_rate = Num() },
            required = new[] { "name", "unit", "quantity", "unit_price", "amount", "vat_rate" }
        };
        return new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            ["properties"] = JsonSerializer.SerializeToElement(new
            {
                is_invoice = new { type = "boolean" }, series = Str(), number = Str(), date = Str(), seller_name = Str(), seller_tax = Str(), buyer_tax = Str(), currency = Str(),
                subtotal = Num(), vat = Num(), total = Num(), lines = new { type = "array", items = line }
            }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "is_invoice", "series", "number", "date", "seller_name", "seller_tax", "buyer_tax", "currency", "subtotal", "vat", "total", "lines" }),
        };
    }

    public async Task<InvoiceReadOutcome> ReadAsync(byte[] data, string fileName, CancellationToken ct = default)
    {
        if (!Enabled) return new(null, I18n.T("Chưa bật đọc hóa đơn tự động."));
        if (data.Length == 0 || data.Length > MaxBytes) return new(null, I18n.T("Tệp rỗng hoặc lớn hơn 20 MB."));
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var b64 = Convert.ToBase64String(data);
        BetaContentBlockParam file = ext switch
        {
            ".pdf" => new BetaRequestDocumentBlock { Source = new BetaBase64PdfSource { Data = b64 } },
            ".png" => new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = b64, MediaType = MediaType.ImagePng } },
            ".jpg" or ".jpeg" => new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = b64, MediaType = MediaType.ImageJpeg } },
            _ => throw new ArgumentException("ext")
        };
        try
        {
            var client = new AnthropicClient { ApiKey = Key };
            var resp = await client.Beta.Messages.Create(new MessageCreateParams
            {
                Model = string.IsNullOrWhiteSpace(_s.InvoiceReaderModel) ? "claude-opus-5-5" : _s.InvoiceReaderModel,
                MaxTokens = 16000,
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new Default(),
                OutputConfig = new BetaOutputConfig { Effort = Effort.Medium, Format = new BetaJsonOutputFormat { Schema = Schema() } },
                Messages = [new BetaUserMessageParam { Content = new List<BetaContentBlockParam> { file, new BetaTextBlockParam { Text = Prompt } } }],
            }, ct);
            if (resp.StopReason == "refusal") return new(null, I18n.T("Dịch vụ AI từ chối đọc tệp này."));
            if (resp.StopReason == "max_tokens") return new(null, I18n.T("Hóa đơn quá dài để đọc tự động – nhập tay."));
            var json = string.Concat(resp.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
            return InvoiceReadParser.Parse(json);
        }
        catch (AnthropicRateLimitException ex) { _log.LogWarning(ex, "Invoice reader rate limited"); return new(null, I18n.T("Dịch vụ AI đang quá tải – thử lại sau ít phút.")); }
        catch (AnthropicUnauthorizedException ex) { _log.LogError(ex, "Invoice reader key rejected"); return new(null, I18n.T("Khóa API của dịch vụ AI không hợp lệ – báo quản trị hệ thống.")); }
        catch (AnthropicApiException ex) { _log.LogError(ex, "Invoice reader API error"); return new(null, I18n.T("Dịch vụ AI báo lỗi – nhập hóa đơn bằng tay.")); }
        catch (HttpRequestException ex) { _log.LogError(ex, "Invoice reader connection error"); return new(null, I18n.T("Không kết nối được dịch vụ AI – nhập hóa đơn bằng tay.")); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new(null, I18n.T("Dịch vụ AI không trả lời kịp – nhập hóa đơn bằng tay.")); }
    }
}

/// <summary>JSON trả về từ dịch vụ đọc → dữ liệu hóa đơn (cùng dạng với đọc XML để dùng chung bước ghép dòng)</summary>
public static class InvoiceReadParser
{
    public static InvoiceReadOutcome Parse(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return new(null, I18n.T("Không đọc được kết quả của dịch vụ AI.")); }
        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return new(null, I18n.T("Không đọc được kết quả của dịch vụ AI."));
            if (r.TryGetProperty("is_invoice", out var isInv) && isInv.ValueKind == JsonValueKind.False) return new(null, I18n.T("Tệp không phải hóa đơn."));
            string? S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()!.Trim() : null;
            decimal? D(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;
            var d = new EInvoiceData
            {
                Series = S(r, "series")?.ToUpperInvariant(), No = S(r, "number") ?? "", Currency = S(r, "currency"), SellerName = S(r, "seller_name"),
                SellerTax = S(r, "seller_tax"), BuyerTax = S(r, "buyer_tax"), SubTotal = D(r, "subtotal") ?? 0, Vat = D(r, "vat") ?? 0, Total = D(r, "total") ?? 0
            };
            if (DateTime.TryParseExact(S(r, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) d.Date = dt;
            if (r.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Array)
                foreach (var l in lines.EnumerateArray())
                {
                    var name = S(l, "name"); var qty = D(l, "quantity"); var price = D(l, "unit_price"); var amount = D(l, "amount");
                    if (name == null || (qty ?? 0) <= 0) continue;
                    price ??= amount is decimal a && qty > 0 ? Math.Round(a / qty!.Value, 0) : 0;
                    d.Lines.Add(new EInvLine(name, S(l, "unit"), qty!.Value, price.Value, amount ?? Math.Round(qty.Value * price.Value, 0), D(l, "vat_rate")));
                }
            if (d.SubTotal == 0) d.SubTotal = d.Lines.Sum(l => l.Amount);
            if (d.Total == 0) d.Total = d.SubTotal + d.Vat;
            if (string.IsNullOrEmpty(d.No) && d.Lines.Count == 0) return new(null, I18n.T("Không đọc được số liệu nào trên tệp – nhập tay."));
            return new(d, null);
        }
    }
}

/// <summary>Điền sẵn form hóa đơn từ số liệu đọc tự động (thuần để kiểm thử)</summary>
public static class InvoiceDocs
{
    public static bool Readable(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() is ".pdf" or ".jpg" or ".jpeg" or ".png";

    public static string ContentType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".xml" => "application/xml", _ => "application/octet-stream"
    };

    /// <summary>Mọi dòng PO đều có mặt (dòng không có trên hóa đơn để số lượng 0); dòng hóa đơn ghép theo tên hàng</summary>
    public static (Controllers.InvoiceForm Form, List<string> Notes) Prefill(EInvoiceData d, Models.Entities.PurchaseOrder po)
    {
        var notes = new List<string>();
        var poLines = po.Lines.OrderBy(l => l.SortOrder).ToList();
        var map = EInvoiceMatcher.Match(d.Lines, poLines);
        var f = new Controllers.InvoiceForm
        {
            PurchaseOrderId = po.Id, InvoiceNo = d.No, Series = d.Series, InvoiceDate = d.Date ?? DateTime.Today, VatAmount = d.Vat > 0 ? d.Vat : null,
            Lines = poLines.Select(l => new Controllers.InvoiceLineInput { PurchaseOrderLineId = l.Id, Quantity = 0, UnitPrice = l.UnitPrice }).ToList()
        };
        for (var i = 0; i < d.Lines.Count; i++)
        {
            var target = f.Lines.FirstOrDefault(x => x.PurchaseOrderLineId == map[i]);
            if (target == null) { notes.Add(I18n.T("Dòng \"{0}\" trên hóa đơn chưa ghép được với dòng đơn hàng – nhập tay.", d.Lines[i].Name)); continue; }
            target.Quantity += d.Lines[i].Quantity; target.UnitPrice = d.Lines[i].UnitPrice;
        }
        if (string.IsNullOrEmpty(d.No)) notes.Add(I18n.T("Không đọc được số hóa đơn."));
        if (d.Date == null) notes.Add(I18n.T("Không đọc được ngày hóa đơn – đang để ngày hôm nay."));
        if (!string.IsNullOrEmpty(d.SellerTax) && !TaxCode.Same(d.SellerTax, po.Vendor?.TaxCode))
            notes.Add(I18n.T("MST người bán đọc được ({0}) khác MST của nhà cung cấp ({1}) – kiểm tra đúng hóa đơn của NCC này.", d.SellerTax, po.Vendor?.TaxCode));
        if (!string.IsNullOrEmpty(d.Currency) && !d.Currency.Equals("VND", StringComparison.OrdinalIgnoreCase)) notes.Add(I18n.T("Hóa đơn bằng {0} – chỉ nhận hóa đơn VND.", d.Currency));
        var sum = f.Lines.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 0));
        if (d.SubTotal > 0 && Math.Abs(sum - d.SubTotal) > Math.Max(2, d.Lines.Count)) notes.Add(I18n.T("Tổng các dòng ({0}) khác cộng tiền hàng đọc được ({1}).", sum.ToMoney(), d.SubTotal.ToMoney()));
        return (f, notes);
    }
}
