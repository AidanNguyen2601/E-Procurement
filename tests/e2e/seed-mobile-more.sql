-- Dữ liệu thử cho mobile-more.js (tiền tố E2E; cleanup.sql dọn). Mỗi loại chứng từ một dòng chờ duyệt.
SET NOCOUNT ON;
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
DECLARE @buyer INT = (SELECT Id FROM Users WHERE Username = 'buyer');
DECLARE @acct INT = (SELECT Id FROM Users WHERE Username = 'accountant');
DECLARE @contract INT = (SELECT TOP 1 Id FROM Contracts ORDER BY Id);
DECLARE @vendor INT = (SELECT TOP 1 VendorId FROM Contracts WHERE Id = @contract);
INSERT Payments (CompanyId, Number, Type, VendorId, Amount, PenaltyAmount, AdvanceDeduction, RetentionAmount, CreditDeduction, FctVatAmount, FctCitAmount, PitAmount, EarlyDiscountAmount, NetAmount, Status, RequestedById, RequestedAt, Note)
VALUES (1, 'E2E-TT-1', 2, @vendor, 5000000, 0, 0, 0, 0, 0, 0, 0, 0, 5000000, 1, @buyer, GETDATE(), N'E2E đề nghị thanh toán');
INSERT Invoices (CompanyId, Number, VendorId, PurchaseOrderId, InvoiceNo, InvoiceDate, DueDate, SubTotal, VatAmount, Total, Status, FromPortal, CreatedAt, MatchNote)
VALUES (1, 'E2E-HDN-1', (SELECT VendorId FROM PurchaseOrders WHERE Id = 1), 1, 'E2E-0001', GETDATE(), GETDATE(), 1000000, 100000, 1100000, 3, 0, GETDATE(), N'E2E lệch giá');
INSERT VendorBankChanges (VendorId, NewBankName, NewBankAccount, Reason, Status, RequestedById, RequestedAt, VerifiedById, VerifiedAt, VerifyNote, FileName, ContentType, Size, Data)
VALUES (@vendor, N'E2E Bank', 'E2E-0001', N'E2E đổi tài khoản', 2, @buyer, GETDATE(), @acct, GETDATE(), N'E2E đã gọi lại số có sẵn, đúng người', 'x.txt', 'text/plain', 1, 0x41);
INSERT ProcurementPlans (CompanyId, Year, Department, Status, CreatedById, CreatedAt, SubmittedAt) VALUES (1, 2099, N'E2E Phòng', 2, @buyer, GETDATE(), GETDATE());
INSERT ProcurementPlanLines (PlanId, Description, Quantity, EstimatedPrice, Quarter) VALUES (SCOPE_IDENTITY(), N'E2E máy in', 2, 3000000, 2);
-- hai dòng ngân sách riêng cho kiểm thử (không dựa vào Id có sẵn: cơ sở dữ liệu mới trên CI đánh số khác)
INSERT Budgets (CompanyId, Year, Department, Amount, CreatedAt, UpdatedAt) VALUES (1, 2099, N'E2E nguồn', 1000000, GETDATE(), GETDATE());
DECLARE @from INT = SCOPE_IDENTITY();
INSERT Budgets (CompanyId, Year, Department, Amount, CreatedAt, UpdatedAt) VALUES (1, 2099, N'E2E nhận', 1000000, GETDATE(), GETDATE());
DECLARE @to INT = SCOPE_IDENTITY();
INSERT BudgetTransfers (CompanyId, Number, FromBudgetId, ToBudgetId, Amount, Reason, Status, RequestedById, CreatedAt)
VALUES (1, 'E2E-CNS-1', @from, @to, 1000, N'E2E điều chuyển', 1, @buyer, GETDATE());
INSERT ContractAmendments (ContractId, Number, Description, ValueChange, Status, CreatedById, CreatedAt) VALUES (@contract, 'E2E-PL-1', N'E2E phụ lục tăng giá', 1000, 1, @buyer, GETDATE());
INSERT ContractSettlements (CompanyId, Number, ContractId, SettlementDate, Status, ContractValue, FinalValue, VatPercent, FinalGross, PriceAdjustment, PenaltyTotal, OtherDeduction, PaidTotal, RetentionHeld, AdvanceOutstanding, Balance, CreatedById, CreatedAt)
VALUES (1, 'E2E-QT-1', @contract, GETDATE(), 1, 1000, 1000, 10, 1100, 0, 0, 0, 0, 0, 0, 1100, @buyer, GETDATE());
INSERT ContractPriceAdjustments (Number, ContractId, Period, BaseAmount, Factor, Amount, Status, CreatedById, CreatedAt) VALUES ('E2E-DG-1', @contract, 'E2E Q1', 1000, 1.05, 50, 1, @buyer, GETDATE());
PRINT 'đã tạo dữ liệu thử cho mobile-more';
