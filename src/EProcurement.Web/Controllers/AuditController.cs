using System.Text;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Nhật ký thay đổi dữ liệu (ai đổi trường nào, từ giá trị nào sang giá trị nào) – Quản trị và Giám đốc</summary>
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
public class AuditController : Controller
{
    private readonly EProcDbContext _db;
    public AuditController(EProcDbContext db) => _db = db;

    public const int MaxRows = 2000;

    private IQueryable<AuditLog> Filter(string? entityType, int? entityId, string? user, DateTime? from, DateTime? to, string? q)
    {
        var x = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(entityType)) x = x.Where(a => a.EntityType == entityType);
        if (entityId.HasValue) x = x.Where(a => a.EntityId == entityId);
        if (!string.IsNullOrWhiteSpace(user)) x = x.Where(a => a.UserName.Contains(user));
        if (from.HasValue) x = x.Where(a => a.At >= from.Value.Date);
        if (to.HasValue) x = x.Where(a => a.At < to.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(q)) x = x.Where(a => (a.EntityLabel != null && a.EntityLabel.Contains(q)) || (a.Field != null && a.Field.Contains(q)) || (a.OldValue != null && a.OldValue.Contains(q)) || (a.NewValue != null && a.NewValue.Contains(q)));
        return x;
    }

    public async Task<IActionResult> Index(string? entityType, int? entityId, string? user, DateTime? from, DateTime? to, string? q, bool csv = false)
    {
        var query = Filter(entityType, entityId, user, from, to, q).OrderByDescending(a => a.Id);
        if (csv)
        {
            var sb = new StringBuilder("﻿Thời điểm,Người thực hiện,Đối tượng,Mã,Số / tên,Hành động,Trường,Giá trị cũ,Giá trị mới,Mã yêu cầu\r\n");
            static string C(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
            foreach (var a in await query.Take(50_000).ToListAsync())
                sb.Append($"{C(a.At.ToString("dd/MM/yyyy HH:mm:ss"))},{C(a.UserName)},{C(a.EntityType)},{a.EntityId},{C(a.EntityLabel)},{a.Action},{C(a.Field)},{C(a.OldValue)},{C(a.NewValue)},{C(a.CorrelationId)}\r\n");
            return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"nhat-ky-thay-doi-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        }
        ViewBag.Types = await _db.AuditLogs.Select(a => a.EntityType).Distinct().OrderBy(t => t).ToListAsync();
        ViewBag.Total = await Filter(entityType, entityId, user, from, to, q).CountAsync();
        ViewBag.EntityType = entityType; ViewBag.EntityId = entityId; ViewBag.User = user; ViewBag.From = from; ViewBag.To = to; ViewBag.Q = q;
        ViewData["Title"] = "Nhật ký thay đổi dữ liệu";
        return View(await query.Take(MaxRows).ToListAsync());
    }
}
