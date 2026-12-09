using System.ComponentModel.DataAnnotations;
using System.Reflection;
using EProcurement.Web.Controllers;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Nhận hàng bằng quét mã: nhận dạng mã QR của đơn, mã vạch hàng hóa và các điểm vào của API</summary>
public class ReceivingScanTests
{
    [Fact]
    public void Order_qr_round_trips_and_plain_numbers_are_accepted()
    {
        var qr = ReceivingCodes.ForOrder("PO-2026-0007");
        Assert.Equal((true, "PO-2026-0007"), ReceivingCodes.Parse(qr));
        Assert.Equal((true, "PO-2026-0007"), ReceivingCodes.Parse("  eproc:po:PO-2026-0007 "));
        Assert.Equal((false, "PO-2026-0007"), ReceivingCodes.Parse("PO-2026-0007"));
    }

    [Theory]
    [InlineData("8934563138165")]
    [InlineData("  8934563138165\r\n")]
    public void Item_barcodes_are_trimmed_and_not_taken_for_orders(string raw)
    {
        var (isOrder, value) = ReceivingCodes.Parse(raw);
        Assert.False(isOrder);
        Assert.Equal("8934563138165", value);
    }

    [Fact]
    public void Empty_scan_gives_empty_value()
    {
        Assert.Equal((false, ""), ReceivingCodes.Parse(null));
        Assert.Equal((false, ""), ReceivingCodes.Parse("   "));
        Assert.Equal((true, ""), ReceivingCodes.Parse("EPROC:PO:"));
    }

    [Fact]
    public void Qr_is_a_real_svg_that_differs_per_order()
    {
        var a = ReceivingCodes.QrSvg(ReceivingCodes.ForOrder("PO-1"));
        var b = ReceivingCodes.QrSvg(ReceivingCodes.ForOrder("PO-2"));
        Assert.Contains("<svg", a);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Item_barcode_is_optional_and_short()
    {
        var p = typeof(Item).GetProperty(nameof(Item.Barcode))!;
        Assert.Equal(50, p.GetCustomAttribute<StringLengthAttribute>()!.MaximumLength);
        Assert.Null(p.GetCustomAttribute<RequiredAttribute>());
    }

    [Fact]
    public void Receiving_endpoints_exist_and_need_a_mobile_session()
    {
        var actions = typeof(MobileApiController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().Any()).ToList();
        foreach (var name in new[] { "ReceivingOrders", "ReceivingOrder", "ReceivingLookup", "Receive" })
        {
            var m = actions.Single(a => a.Name == name);
            Assert.Empty(m.GetCustomAttributes<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>());
        }
        // lập phiếu nhận là thao tác ghi: phải là POST
        Assert.Contains(actions.Single(a => a.Name == "Receive").GetCustomAttributes<HttpPostAttribute>(), _ => true);
    }
}
