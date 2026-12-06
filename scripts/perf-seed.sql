-- Sinh dữ liệu khối lượng lớn để đo hiệu năng: nhân bản các dòng sẵn có trong bảng chứng từ (số chứng từ PERF-xxxxxx).
-- Dùng:  sqlcmd -C -I -S <server> -U sa -P <pw> -d EPROC_DB -i scripts/perf-seed.sql -v N=30000
-- Dọn:   sqlcmd ... -i scripts/perf-clean.sql
SET NOCOUNT ON;
DECLARE @N INT = $(N);
DECLARE @targets TABLE (tbl SYSNAME, numcol SYSNAME NULL);
INSERT @targets VALUES ('PurchaseOrders','Number'), ('PurchaseRequests','Number'), ('Invoices','Number'), ('AuditLogs','UserName');
-- Bản sao là chứng từ độc lập: bỏ các liên kết chéo (nếu giữ nguyên, hàng chục nghìn PO cùng trỏ vào vài chục PR / gói, không giống dữ liệu thật)
DECLARE @unlink TABLE (tbl SYSNAME, col SYSNAME);
INSERT @unlink VALUES ('PurchaseRequests','PackageId'), ('PurchaseRequests','ContractId'), ('PurchaseRequests','Method'),   -- Method = NULL để bước nâng cấp dữ liệu cũ khi khởi động (EnsureLegacyAsync) không sinh gói cho từng PR đo
  ('PurchaseOrders','PurchaseRequestId'), ('PurchaseOrders','RfqId'), ('PurchaseOrders','PackageId'), ('PurchaseOrders','DirectAwardId'), ('PurchaseOrders','ContractId'), ('PurchaseOrders','ReferencePoId');
DECLARE @tbl SYSNAME, @num SYSNAME, @cols NVARCHAR(MAX), @sel NVARCHAR(MAX), @sql NVARCHAR(MAX);
DECLARE c CURSOR FOR SELECT tbl, numcol FROM @targets;
OPEN c; FETCH NEXT FROM c INTO @tbl, @num;
WHILE @@FETCH_STATUS = 0
BEGIN
  IF OBJECT_ID(@tbl) IS NULL BEGIN PRINT 'bỏ qua ' + @tbl; FETCH NEXT FROM c INTO @tbl, @num; CONTINUE; END
  SELECT @cols = STRING_AGG(CAST(QUOTENAME(c.name) AS NVARCHAR(MAX)), ',') ,
         @sel  = STRING_AGG(CAST(CASE WHEN c.name = @num THEN '''PERF-''+RIGHT(''000000''+CAST(t.rn AS varchar(10)),6)' WHEN u.col IS NOT NULL THEN 'NULL' ELSE 's.' + QUOTENAME(c.name) END AS NVARCHAR(MAX)), ',')
  FROM sys.columns c LEFT JOIN @unlink u ON u.tbl = @tbl AND u.col = c.name WHERE c.object_id = OBJECT_ID(@tbl) AND c.is_identity = 0 AND c.is_computed = 0 AND c.system_type_id <> 189;
  SET @sql = N'WITH t AS (SELECT TOP (@N) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) rn FROM sys.all_objects a CROSS JOIN sys.all_objects b),
     s AS (SELECT *, ROW_NUMBER() OVER (ORDER BY (SELECT 1)) - 1 AS _r FROM ' + QUOTENAME(@tbl) + N' WHERE ' + ISNULL(QUOTENAME(@num) + N' NOT LIKE ''PERF-%''', '1=1') + N'),
     k AS (SELECT COUNT(*) c FROM s)
     INSERT ' + QUOTENAME(@tbl) + N' (' + @cols + N') SELECT ' + @sel + N' FROM t CROSS JOIN k JOIN s ON s._r = t.rn % k.c WHERE k.c > 0';
  BEGIN TRY EXEC sp_executesql @sql, N'@N INT', @N = @N; PRINT @tbl + ': +' + CAST(@@ROWCOUNT AS varchar(20)); END TRY
  BEGIN CATCH PRINT @tbl + ': LỖI ' + ERROR_MESSAGE(); END CATCH
  FETCH NEXT FROM c INTO @tbl, @num;
END
CLOSE c; DEALLOCATE c;

-- Dòng hàng cho các PO đo (mỗi PO đo lấy dòng của một PO gốc theo vòng) để các báo cáo chi tiêu / GRNI có dữ liệu
;WITH src AS (SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) - 1 AS r FROM PurchaseOrders WHERE Number NOT LIKE 'PERF-%'), k AS (SELECT COUNT(*) c FROM src)
INSERT PurchaseOrderLines (PurchaseOrderId, ItemId, Description, Unit, Quantity, UnitPrice, Amount, ReceivedQuantity, SortOrder)
SELECT np.Id, l.ItemId, l.Description, l.Unit, l.Quantity, l.UnitPrice, l.Amount, l.ReceivedQuantity, l.SortOrder
FROM PurchaseOrders np CROSS JOIN k
JOIN src s ON s.r = CAST(SUBSTRING(np.Number, 6, 10) AS INT) % k.c
JOIN PurchaseOrderLines l ON l.PurchaseOrderId = s.Id
WHERE np.Number LIKE 'PERF-%' AND k.c > 0;
PRINT 'PurchaseOrderLines: +' + CAST(@@ROWCOUNT AS varchar(20));
