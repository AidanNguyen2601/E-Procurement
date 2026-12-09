-- Dữ liệu thử cho mobile-receiving.js (tiền tố E2E; cleanup.sql dọn): hai hàng có mã vạch, hai đơn đã gửi NCC đang chờ nhận.
SET NOCOUNT ON;
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%');
DELETE FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%';
DELETE FROM Items WHERE Code LIKE 'E2E-RC-%';
DECLARE @cat INT = (SELECT TOP 1 Id FROM Categories ORDER BY Id);
DECLARE @vendor INT = (SELECT TOP 1 Id FROM Vendors ORDER BY Id);
DECLARE @approver INT = (SELECT Id FROM Users WHERE Username = 'approver');
INSERT Items (Code, Name, CategoryId, Unit, ReferencePrice, IsActive, InspectOnReceipt, Barcode) VALUES ('E2E-RC-1', N'E2E Giấy A4', @cat, N'Ram', 70000, 1, 0, 'E2E8934000001');
DECLARE @i1 INT = SCOPE_IDENTITY();
INSERT Items (Code, Name, CategoryId, Unit, ReferencePrice, IsActive, InspectOnReceipt, Barcode) VALUES ('E2E-RC-2', N'E2E Bút bi', @cat, N'Hộp', 50000, 1, 0, 'E2E8934000002');
DECLARE @i2 INT = SCOPE_IDENTITY();
INSERT PurchaseOrders (CompanyId, Number, VendorId, BuyerId, OrderDate, DeliveryDate, VatPercent, SubTotal, VatAmount, Total, Status, CreatedAt)
VALUES (1, 'E2E-PO-RC1', @vendor, @approver, DATEADD(day, -10, GETDATE()), DATEADD(day, -2, GETDATE()), 10, 1000000, 100000, 1100000, 4, GETDATE());
DECLARE @p1 INT = SCOPE_IDENTITY();
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p1, @i1, N'E2E Giấy A4', N'Ram', 5, 70000, 350000, 0, 1);
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p1, @i2, N'E2E Bút bi', N'Hộp', 3, 50000, 150000, 0, 2);
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p1, NULL, N'E2E Dịch vụ giao hàng', N'Lần', 1, 500000, 500000, 0, 3);
INSERT PurchaseOrders (CompanyId, Number, VendorId, BuyerId, OrderDate, DeliveryDate, VatPercent, SubTotal, VatAmount, Total, Status, CreatedAt)
VALUES (1, 'E2E-PO-RC2', @vendor, @approver, GETDATE(), DATEADD(day, 5, GETDATE()), 10, 70000, 7000, 77000, 4, GETDATE());
DECLARE @p2 INT = SCOPE_IDENTITY();
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder) VALUES (@p2, @i1, N'E2E Giấy A4', N'Ram', 1, 70000, 70000, 0, 1);
