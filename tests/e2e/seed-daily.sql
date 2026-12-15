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
-- DL3: đã nhận đủ, có hóa đơn đã khớp (thử giảm giá → ghi có); DL4: đã nhận đủ, hóa đơn đã thanh toán (thử tăng giá → hóa đơn điều chỉnh)
DECLARE @n INT = 3, @p INT, @l INT, @i INT;
WHILE @n <= 4
BEGIN
  INSERT PurchaseOrders (CompanyId, Number, VendorId, BuyerId, OrderDate, DeliveryDate, DeliveryAddress, VatPercent, SubTotal, VatAmount, Total, Status, CreatedAt, IssuedAt, Revision)
  VALUES (1, CONCAT('E2E-PO-DL', @n), @vendor, @approver, DATEADD(day, -30, GETDATE()), DATEADD(day, -10, CAST(GETDATE() AS date)), N'Kho E2E', 10, 1000000, 100000, 1100000, 6, GETDATE(), GETDATE(), 0);
  SET @p = SCOPE_IDENTITY();
  INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p, NULL, N'E2E Tủ hồ sơ', N'Cái', 10, 100000, 1000000, 10, 1);
  SET @l = SCOPE_IDENTITY();
  INSERT Invoices (CompanyId, Number, VendorId, PurchaseOrderId, InvoiceNo, InvoiceDate, DueDate, SubTotal, VatAmount, Total, Status, FromPortal, IsPriceAdjustment, CreatedAt)
  VALUES (1, CONCAT('E2E-HD-DL', @n), @vendor, @p, CONCAT('E2E-DL', @n), CAST(GETDATE() AS date), GETDATE(), 1000000, 100000, 1100000, CASE @n WHEN 3 THEN 2 ELSE 5 END, 0, 0, DATEADD(hour, -1, GETDATE()));
  SET @i = SCOPE_IDENTITY();
  INSERT InvoiceLines (InvoiceId, PurchaseOrderLineId, Quantity, UnitPrice, Amount) VALUES (@i, @l, 10, 100000, 1000000);
  SET @n += 1;
END
-- DL5: đơn nháp của người mua, dùng cho approval-flow.js
DECLARE @buyer INT = (SELECT Id FROM Users WHERE Username = 'buyer');
INSERT PurchaseOrders (CompanyId, Number, VendorId, BuyerId, OrderDate, DeliveryDate, DeliveryAddress, VatPercent, SubTotal, VatAmount, Total, Status, CreatedAt, Revision)
VALUES (1, 'E2E-PO-DL5', @vendor, @buyer, GETDATE(), DATEADD(day, 10, CAST(GETDATE() AS date)), N'Kho E2E', 10, 7000000, 700000, 7700000, 1, GETDATE(), 0);
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (SCOPE_IDENTITY(), NULL, N'E2E Máy chiếu', N'Cái', 1, 7000000, 7000000, 0, 1);
PRINT 'đã tạo dữ liệu thử luồng hằng ngày';
