SET NOCOUNT ON;
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'PERF-%');
DELETE FROM PurchaseOrders WHERE Number LIKE 'PERF-%';
DELETE FROM PurchaseRequests WHERE Number LIKE 'PERF-%';
DELETE FROM Invoices WHERE Number LIKE 'PERF-%';
DELETE FROM AuditLogs WHERE UserName LIKE 'PERF-%';
PRINT 'đã dọn PERF-*';
