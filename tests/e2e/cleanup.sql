-- Dọn dữ liệu do kiểm thử trình duyệt tạo ra (tiền tố E2E)
SET NOCOUNT ON;
DECLARE @pr TABLE (Id INT);
INSERT @pr SELECT Id FROM PurchaseRequests WHERE Title LIKE N'E2E %';
DELETE FROM Notifications WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM ApprovalHistories WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM DocumentSignatures WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM PurchaseRequestLines WHERE PurchaseRequestId IN (SELECT Id FROM @pr);
DELETE FROM PurchaseRequests WHERE Id IN (SELECT Id FROM @pr);
DELETE FROM Items WHERE Code LIKE 'E2E-%';
PRINT 'đã dọn dữ liệu E2E';
-- Người dùng và cờ bắt đổi mật khẩu do kiểm thử mật khẩu tạo ra
DELETE FROM UserEntities WHERE UserId IN (SELECT Id FROM Users WHERE Username = 'e2e.pwd');
DELETE FROM Notifications WHERE UserId IN (SELECT Id FROM Users WHERE Username = 'e2e.pwd');
DELETE FROM Users WHERE Username = 'e2e.pwd';
UPDATE Users SET MustChangePassword = 0 WHERE MustChangePassword = 1;
UPDATE AppSettings SET Value = JSON_MODIFY(Value, '$.PasswordMaxAgeDays', 0) WHERE [Key] LIKE 'security%' AND ISJSON(Value) = 1;
PRINT 'đã dọn dữ liệu mật khẩu E2E';
-- Dữ liệu nhập Excel của kiểm thử (hợp đồng, PO, tồn kho)
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%');
DELETE FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%';
DELETE FROM ServiceEntryLines WHERE ServiceEntryId IN (SELECT Id FROM ServiceEntries WHERE Number LIKE 'E2E-NT-%');
DELETE FROM ServiceEntries WHERE Number LIKE 'E2E-NT-%';
DELETE FROM ContractObligations WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM ContractKpiReadings WHERE KpiId IN (SELECT k.Id FROM ContractKpis k JOIN Contracts c ON c.Id = k.ContractId WHERE c.Number LIKE 'E2E-HD-%');
DELETE FROM ContractKpis WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM ContractMilestones WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM ContractGuarantees WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM ContractClauses WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM ContractPriceAdjustments WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM ContractPriceIndices WHERE ContractId IN (SELECT Id FROM Contracts WHERE Number LIKE 'E2E-HD-%');
DELETE FROM Contracts WHERE Number LIKE 'E2E-HD-%';
DELETE FROM ItemStockPolicies WHERE ItemId IN (SELECT Id FROM Items WHERE Code = 'IT-MON-24') AND Note IS NULL AND Opening = 250;
-- NCC thử đăng ký qua cổng (tìm theo email của tài khoản cổng HOẶC mã số thuế thử, để dọn được cả khi lần dọn trước dang dở)
DECLARE @e2eVendor TABLE (Id INT);
INSERT @e2eVendor SELECT VendorId FROM VendorUsers WHERE Email = 'e2e.ncc@example.vn';
INSERT @e2eVendor SELECT Id FROM Vendors WHERE TaxCode = '0999888777' AND Id NOT IN (SELECT Id FROM @e2eVendor);
DELETE FROM VendorRiskSnapshots WHERE VendorId IN (SELECT Id FROM @e2eVendor);   -- tác vụ nền chụp điểm rủi ro cho NCC mới đăng ký
DELETE FROM VendorEvaluations WHERE VendorId IN (SELECT Id FROM @e2eVendor);
DELETE FROM VendorFinancials WHERE VendorId IN (SELECT Id FROM @e2eVendor);
DELETE FROM VendorCategories WHERE VendorId IN (SELECT Id FROM @e2eVendor);
DELETE FROM VendorDocuments WHERE VendorId IN (SELECT Id FROM @e2eVendor);
DELETE FROM VendorUsers WHERE VendorId IN (SELECT Id FROM @e2eVendor);
DELETE FROM Vendors WHERE Id IN (SELECT Id FROM @e2eVendor);
PRINT 'đã dọn NCC thử';

-- Bố cục Dashboard và báo cáo do kiểm thử tạo
DELETE FROM DashboardLayouts WHERE UserId IN (SELECT Id FROM Users WHERE Username IN ('buyer', 'requester', 'admin')) OR Role IN ('Requester', 'Buyer');
DELETE FROM ReportDefinitions WHERE Name LIKE N'E2E %';
PRINT 'đã dọn Dashboard E2E';
-- Phiên điện thoại và tài khoản tạm của kiểm thử
DELETE FROM MobileSessions WHERE Device = 'e2e' OR UserId IN (SELECT Id FROM Users WHERE Username LIKE 'e2e.mob%');
DELETE FROM UserEntities WHERE UserId IN (SELECT Id FROM Users WHERE Username LIKE 'e2e.mob%');
DELETE FROM Notifications WHERE UserId IN (SELECT Id FROM Users WHERE Username LIKE 'e2e.mob%');
DELETE FROM Users WHERE Username LIKE 'e2e.mob%';
