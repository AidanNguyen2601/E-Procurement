-- Dọn dữ liệu do kiểm thử trình duyệt tạo ra (tiền tố E2E)
SET NOCOUNT ON;
DECLARE @pr TABLE (Id INT);
INSERT @pr SELECT Id FROM PurchaseRequests WHERE Title LIKE N'E2E %';
DELETE FROM Notifications WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM ApprovalHistories WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM PurchaseRequestLines WHERE PurchaseRequestId IN (SELECT Id FROM @pr);
DELETE FROM PurchaseRequests WHERE Id IN (SELECT Id FROM @pr);
DELETE FROM Items WHERE Code LIKE 'E2E-%';
PRINT 'đã dọn dữ liệu E2E';
