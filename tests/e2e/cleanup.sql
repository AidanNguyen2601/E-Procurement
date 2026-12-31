-- Dọn dữ liệu do kiểm thử trình duyệt tạo ra (tiền tố E2E)
SET NOCOUNT ON;
-- chi phí mua hàng, tài sản, hóa đơn XML gửi qua cổng (ops.js)
DELETE FROM ApprovalHistories WHERE DocumentType = 25 AND DocumentId IN (SELECT Id FROM LandedCosts WHERE Note = 'E2E');
DELETE FROM LandedCostLines WHERE LandedCostId IN (SELECT Id FROM LandedCosts WHERE Note = 'E2E');
DELETE FROM LandedCosts WHERE Note = 'E2E';
DELETE FROM ApprovalHistories WHERE DocumentType = 26 AND DocumentId IN (SELECT Id FROM FixedAssets WHERE Name LIKE 'E2E%');
DELETE FROM FixedAssetEvents WHERE FixedAssetId IN (SELECT Id FROM FixedAssets WHERE Name LIKE 'E2E%');
DELETE FROM FixedAssets WHERE Name LIKE 'E2E%';
DELETE FROM ApprovalHistories WHERE DocumentType = 7 AND DocumentId IN (SELECT Id FROM Invoices WHERE InvoiceNo LIKE 'E2EX%');
DELETE FROM InvoiceLines WHERE InvoiceId IN (SELECT Id FROM Invoices WHERE InvoiceNo LIKE 'E2EX%');
DELETE FROM Invoices WHERE InvoiceNo LIKE 'E2EX%';
DECLARE @pr TABLE (Id INT);
INSERT @pr SELECT Id FROM PurchaseRequests WHERE Title LIKE N'E2E %';
DELETE FROM PrSchedules WHERE SourceRequestId IN (SELECT Id FROM @pr);
DELETE FROM ApprovalTasks WHERE (DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr)) OR (DocumentType = 2 AND DocumentId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%'));
DELETE FROM ApprovalFlowSteps WHERE ApprovalFlowId IN (SELECT Id FROM ApprovalFlows WHERE Name LIKE N'E2E %');
DELETE FROM ApprovalFlows WHERE Name LIKE N'E2E %';
DELETE FROM Attachments WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM VendorCreditNotes WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM ApprovalHistories WHERE DocumentType = 7 AND DocumentId IN (SELECT i.Id FROM Invoices i JOIN PurchaseOrders p ON p.Id = i.PurchaseOrderId WHERE p.Number LIKE 'E2E-PO-DL%');
DELETE FROM InvoiceLines WHERE InvoiceId IN (SELECT i.Id FROM Invoices i JOIN PurchaseOrders p ON p.Id = i.PurchaseOrderId WHERE p.Number LIKE 'E2E-PO-DL%');
DELETE FROM Invoices WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM PurchaseOrderChangeLines WHERE PurchaseOrderChangeId IN (SELECT c.Id FROM PurchaseOrderChanges c JOIN PurchaseOrders p ON p.Id = c.PurchaseOrderId WHERE p.Number LIKE 'E2E-PO-%');
DELETE FROM PurchaseOrderChanges WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%');
DELETE FROM Notifications WHERE DocumentType = 2 AND DocumentId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM ApprovalHistories WHERE DocumentType = 2 AND DocumentId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM DocumentSignatures WHERE DocumentType = 2 AND DocumentId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-DL%');
DELETE FROM Notifications WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM ApprovalHistories WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM DocumentSignatures WHERE DocumentType = 1 AND DocumentId IN (SELECT Id FROM @pr);
DELETE FROM PurchaseRequestLines WHERE PurchaseRequestId IN (SELECT Id FROM @pr);
DELETE FROM PurchaseRequests WHERE Id IN (SELECT Id FROM @pr);
PRINT 'đã dọn dữ liệu E2E';
-- Người dùng và cờ bắt đổi mật khẩu do kiểm thử mật khẩu tạo ra
DELETE FROM UserEntities WHERE UserId IN (SELECT Id FROM Users WHERE Username = 'e2e.pwd');
DELETE FROM Notifications WHERE UserId IN (SELECT Id FROM Users WHERE Username = 'e2e.pwd');
DELETE FROM Users WHERE Username = 'e2e.pwd';
UPDATE Users SET MustChangePassword = 0 WHERE MustChangePassword = 1;
UPDATE AppSettings SET Value = JSON_MODIFY(Value, '$.PasswordMaxAgeDays', 0) WHERE [Key] LIKE 'security%' AND ISJSON(Value) = 1;
PRINT 'đã dọn dữ liệu mật khẩu E2E';
-- Dữ liệu nhập Excel của kiểm thử (hợp đồng, PO, tồn kho)
DELETE FROM GoodsReceiptLines WHERE PurchaseOrderLineId IN (SELECT l.Id FROM PurchaseOrderLines l JOIN PurchaseOrders p ON p.Id = l.PurchaseOrderId WHERE p.Number LIKE 'E2E-PO-%');
DELETE FROM GoodsReceipts WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%');
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%');
DELETE FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-%';
DELETE FROM Items WHERE Code LIKE 'E2E-%';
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
-- Chứng từ thử của mobile-more.js
DELETE FROM ApprovalHistories WHERE (DocumentType = 8 AND DocumentId IN (SELECT Id FROM Payments WHERE Number = 'E2E-TT-1')) OR (DocumentType = 7 AND DocumentId IN (SELECT Id FROM Invoices WHERE Number = 'E2E-HDN-1'))
  OR (DocumentType = 16 AND DocumentId IN (SELECT Id FROM VendorBankChanges WHERE NewBankAccount = 'E2E-0001')) OR (DocumentType = 9 AND DocumentId IN (SELECT Id FROM ProcurementPlans WHERE Year = 2099))
  OR (DocumentType = 21 AND DocumentId IN (SELECT Id FROM BudgetTransfers WHERE Number = 'E2E-CNS-1'));
DELETE FROM Payments WHERE Number = 'E2E-TT-1';
DELETE FROM Invoices WHERE Number = 'E2E-HDN-1';
DELETE FROM VendorBankChanges WHERE NewBankAccount = 'E2E-0001';
DELETE FROM ProcurementPlanLines WHERE PlanId IN (SELECT Id FROM ProcurementPlans WHERE Year = 2099);
DELETE FROM ProcurementPlans WHERE Year = 2099;
DELETE FROM BudgetTransfers WHERE Number = 'E2E-CNS-1';
DELETE FROM Budgets WHERE Year = 2099 AND Department LIKE N'E2E %';
DELETE FROM ContractAmendments WHERE Number = 'E2E-PL-1';
DELETE FROM ContractSettlements WHERE Number = 'E2E-QT-1';
DELETE FROM ContractPriceAdjustments WHERE Number = 'E2E-DG-1';
DELETE FROM MobileErrorReports WHERE Message LIKE 'E2E %';
DELETE FROM ApprovalDelegations WHERE Reason = N'E2E delegation';
PRINT 'đã dọn chứng từ thử mobile-more';
DELETE FROM ApprovalHistories WHERE Comment LIKE N'E2E mobile-more%';
DELETE FROM DocumentSignatures WHERE UserAgent LIKE N'%Playwright%' AND DocumentType IN (6, 7, 8, 9, 16);
UPDATE Users SET FailedLogins = 0, LockoutEnd = NULL WHERE Username = 'director';
-- nhận hàng bằng quét mã (mobile-receiving.js)
DELETE FROM QualityInspectionLines WHERE QualityInspectionId IN (SELECT Id FROM QualityInspections WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%'));
DELETE FROM QualityInspections WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%');
DELETE FROM GoodsReceiptLines WHERE GoodsReceiptId IN (SELECT Id FROM GoodsReceipts WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%'));
DELETE FROM GoodsReceipts WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%');
DELETE FROM ApprovalHistories WHERE DocumentType = 2 AND DocumentId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%');
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%');
DELETE FROM PurchaseOrders WHERE Number LIKE 'E2E-PO-RC%';
DELETE FROM Items WHERE Code LIKE 'E2E-RC-%' OR Code LIKE 'E2E-BC-%';
PRINT 'đã dọn dữ liệu thử nhận hàng';
-- chia kết quả chào giá (split-award.js): RFQ tự tạo và các đơn sinh ra từ đó
DECLARE @rfq TABLE (Id INT); INSERT @rfq SELECT Id FROM Rfqs WHERE Title LIKE N'E2E chia %' OR Title LIKE N'Bổ sung: E2E %';
DELETE FROM RfqRemainders WHERE RfqId IN (SELECT Id FROM @rfq);
DELETE FROM RfqAwards WHERE RfqId IN (SELECT Id FROM @rfq);
UPDATE Rfqs SET ParentRfqId = NULL WHERE Id IN (SELECT Id FROM @rfq);
DECLARE @rpo TABLE (Id INT); INSERT @rpo SELECT Id FROM PurchaseOrders WHERE RfqId IN (SELECT Id FROM @rfq);
DELETE FROM Notifications WHERE (DocumentType = 2 AND DocumentId IN (SELECT Id FROM @rpo)) OR (DocumentType = 3 AND DocumentId IN (SELECT Id FROM @rfq));
DELETE FROM ApprovalHistories WHERE (DocumentType = 2 AND DocumentId IN (SELECT Id FROM @rpo)) OR (DocumentType = 3 AND DocumentId IN (SELECT Id FROM @rfq));
DELETE FROM DocumentSignatures WHERE DocumentType = 3 AND DocumentId IN (SELECT Id FROM @rfq);
DELETE FROM PurchaseOrderLines WHERE PurchaseOrderId IN (SELECT Id FROM @rpo);
DELETE FROM PurchaseOrders WHERE Id IN (SELECT Id FROM @rpo);
DELETE FROM VendorQuoteTiers WHERE VendorQuoteLineId IN (SELECT q.Id FROM VendorQuoteLines q JOIN RfqVendors v ON v.Id = q.RfqVendorId WHERE v.RfqId IN (SELECT Id FROM @rfq));
DELETE FROM VendorSubmissions WHERE RfqVendorId IN (SELECT Id FROM RfqVendors WHERE RfqId IN (SELECT Id FROM @rfq));
DELETE FROM VendorQuoteLines WHERE RfqVendorId IN (SELECT Id FROM RfqVendors WHERE RfqId IN (SELECT Id FROM @rfq));
DELETE FROM RfqVendors WHERE RfqId IN (SELECT Id FROM @rfq);
DELETE FROM RfqLines WHERE RfqId IN (SELECT Id FROM @rfq);
DELETE FROM Rfqs WHERE Id IN (SELECT Id FROM @rfq);
PRINT 'đã dọn RFQ chia kết quả';

-- Kho và kiểm kê của ops.js
DECLARE @wh TABLE (Id INT); INSERT @wh SELECT Id FROM Warehouses WHERE Code LIKE 'E2E-%';
IF EXISTS (SELECT 1 FROM @wh) BEGIN
  DECLARE @st TABLE (Id INT); INSERT @st SELECT Id FROM Stocktakes WHERE WarehouseId IN (SELECT Id FROM @wh);
  DELETE FROM Notifications WHERE DocumentType = 23 AND DocumentId IN (SELECT Id FROM @st);
  DELETE FROM ApprovalHistories WHERE DocumentType = 23 AND DocumentId IN (SELECT Id FROM @st);
  DELETE FROM DocumentSignatures WHERE DocumentType = 23 AND DocumentId IN (SELECT Id FROM @st);
  DECLARE @tr TABLE (Id INT); INSERT @tr SELECT Id FROM StockTransfers WHERE FromWarehouseId IN (SELECT Id FROM @wh) OR ToWarehouseId IN (SELECT Id FROM @wh);
  DELETE FROM StockMovements WHERE TransferId IN (SELECT Id FROM @tr);
  DELETE FROM StockTransferLines WHERE StockTransferId IN (SELECT Id FROM @tr);
  DELETE FROM StockTransfers WHERE Id IN (SELECT Id FROM @tr);
  DELETE FROM StockMovements WHERE StocktakeId IN (SELECT Id FROM @st) OR WarehouseId IN (SELECT Id FROM @wh);
  DELETE FROM StocktakeLines WHERE StocktakeId IN (SELECT Id FROM @st);
  DELETE FROM Stocktakes WHERE Id IN (SELECT Id FROM @st);
  DELETE FROM WarehouseStockLevels WHERE WarehouseId IN (SELECT Id FROM @wh);
  DECLARE @wr TABLE (Id INT); INSERT @wr SELECT Id FROM StockRequests WHERE WarehouseId IN (SELECT Id FROM @wh);
  DELETE FROM StockMovements WHERE StockRequestId IN (SELECT Id FROM @wr);
  DELETE FROM Notifications WHERE DocumentType = 24 AND DocumentId IN (SELECT Id FROM @wr);
  DELETE FROM ApprovalHistories WHERE DocumentType = 24 AND DocumentId IN (SELECT Id FROM @wr);
  DELETE FROM DocumentSignatures WHERE DocumentType = 24 AND DocumentId IN (SELECT Id FROM @wr);
  DELETE FROM StockRequestLines WHERE StockRequestId IN (SELECT Id FROM @wr);
  DELETE FROM StockRequests WHERE Id IN (SELECT Id FROM @wr);
  DELETE FROM Warehouses WHERE Id IN (SELECT Id FROM @wh);
  PRINT 'đã dọn kho E2E';
END

-- Phiếu cấp phát và chuyển kho của ops.js
DECLARE @sr TABLE (Id INT); INSERT @sr SELECT Id FROM StockRequests WHERE Purpose = N'E2E cấp phát';
DELETE FROM StockMovements WHERE StockRequestId IN (SELECT Id FROM @sr);
DELETE FROM Notifications WHERE DocumentType = 24 AND DocumentId IN (SELECT Id FROM @sr);
DELETE FROM ApprovalHistories WHERE DocumentType = 24 AND DocumentId IN (SELECT Id FROM @sr);
DELETE FROM DocumentSignatures WHERE DocumentType = 24 AND DocumentId IN (SELECT Id FROM @sr);
DELETE FROM StockRequestLines WHERE StockRequestId IN (SELECT Id FROM @sr);
DELETE FROM StockRequests WHERE Id IN (SELECT Id FROM @sr);

-- Khóa sổ kho của ops.js
DELETE FROM InventoryCloseLines WHERE InventoryCloseId IN (SELECT Id FROM InventoryCloses WHERE Note = N'E2E');
DELETE FROM InventoryCloses WHERE Note = N'E2E';

DELETE FROM StockMovements WHERE Note = N'E2E khóa sổ';

-- ngôn ngữ email của NCC mẫu mà ops.js đổi thử
UPDATE Vendors SET MailLanguage = NULL WHERE Id = 4 AND MailLanguage = 'en';

-- trường tùy biến và ghi chú bước gói thầu mà lowcode.js tạo
DELETE FROM CustomFieldValues WHERE FieldId IN (SELECT Id FROM CustomFields WHERE Label LIKE N'%E2E%');
DELETE FROM CustomFields WHERE Label LIKE N'%E2E%';
DELETE FROM ProcessStepRecords WHERE Note LIKE N'%E2E%';
