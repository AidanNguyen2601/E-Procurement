-- Dữ liệu thử cho daily.js (tiền tố E2E; cleanup.sql dọn): hai đơn đã gửi cho NCC có tài khoản cổng ncc1@ncc-mau.vn.
SET NOCOUNT ON;
DELETE FROM PurchaseOrderChangeLines WHERE PurchaseOrderChangeId IN (SELECT c.Id FROM PurchaseOrderChanges c JOIN PurchaseOrders p ON p.Id = c.PurchaseOrderId WHERE p.Number LIKE 'E2E-PO-DL%');
DELETE FROM PurchaseOrderChanges WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%';
DECLARE @vendor INT = (SELECT TOP 1 VendorId FROM VendorUsers WHERE Email = 'ncc1@ncc-mau.vn');
DECLARE @approver INT = (SELECT Id FROM Users WHERE Username = 'approver');
-- DL1: đã gửi, NCC đã xác nhận, chưa giao
INSERT PurchaseOrders (CompanyId, Number, VendorId, BuyerId, OrderDate, DeliveryDate, DeliveryAddress, VatPercent, SubTotal, VatAmount, Total, Status, CreatedAt, IssuedAt, VendorConfirmedAt, VendorPromisedDate, Revision)
VALUES (1, 'E2E-PO-DL1', @vendor, @approver, GETDATE(), DATEADD(day, 10, CAST(GETDATE() AS date)), N'Kho E2E', 10, 1500000, 150000, 1650000, 4, GETDATE(), GETDATE(), GETDATE(), DATEADD(day, 10, CAST(GETDATE() AS date)), 0);
DECLARE @p1 INT = SCOPE_IDENTITY();
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p1, NULL, N'E2E Ghế xoay', N'Cái', 10, 100000, 1000000, 0, 1);
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p1, NULL, N'E2E Bàn gấp', N'Cái', 5, 100000, 500000, 0, 2);
-- DL2: đã nhận 4/10, NCC không giao nốt
INSERT PurchaseOrders (CompanyId, Number, VendorId, BuyerId, OrderDate, DeliveryDate, DeliveryAddress, VatPercent, SubTotal, VatAmount, Total, Status, CreatedAt, IssuedAt, Revision)
VALUES (1, 'E2E-PO-DL2', @vendor, @approver, DATEADD(day, -30, GETDATE()), DATEADD(day, -10, CAST(GETDATE() AS date)), N'Kho E2E', 10, 1000000, 100000, 1100000, 5, GETDATE(), GETDATE(), 0);
DECLARE @p2 INT = SCOPE_IDENTITY();
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p2, NULL, N'E2E Đèn bàn', N'Cái', 10, 100000, 1000000, 4, 1);
PRINT 'đã tạo dữ liệu thử luồng hằng ngày';
