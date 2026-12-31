using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

public class EProcDbContext : DbContext
{
    private readonly ICurrentEntity? _entity;
    public EProcDbContext(DbContextOptions<EProcDbContext> options, ICurrentEntity? entity = null) : base(options) { _entity = entity; }

    /// <summary>Xem hợp nhất mọi pháp nhân (hoặc không có ngữ cảnh pháp nhân: tác vụ nền, cổng nhà cung cấp, kiểm thử)</summary>
    private bool FilterAll => _entity == null || _entity.All;
    private int FilterCompanyId => _entity?.Id ?? 0;
    /// <summary>Phạm vi pháp nhân cho truy vấn SQL thô (báo cáo động) – cùng quy tắc với query filter; null = toàn tập đoàn</summary>
    public int? RawSqlCompanyId => FilterAll ? null : FilterCompanyId;
    public DbSet<LegalEntity> LegalEntities => Set<LegalEntity>();
    public DbSet<UserEntity> UserEntities => Set<UserEntity>();


    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<CriteriaSet> CriteriaSets => Set<CriteriaSet>();
    public DbSet<CriteriaItem> CriteriaItems => Set<CriteriaItem>();
    public DbSet<CriteriaSetField> CriteriaSetFields => Set<CriteriaSetField>();
    public DbSet<FormTemplate> FormTemplates => Set<FormTemplate>();
    public DbSet<PackageMember> PackageMembers => Set<PackageMember>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<VendorCategory> VendorCategories => Set<VendorCategory>();
    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
    public DbSet<PurchaseRequestLine> PurchaseRequestLines => Set<PurchaseRequestLine>();
    public DbSet<Rfq> Rfqs => Set<Rfq>();
    public DbSet<RfqLine> RfqLines => Set<RfqLine>();
    public DbSet<RfqVendor> RfqVendors => Set<RfqVendor>();
    public DbSet<RfqAward> RfqAwards => Set<RfqAward>();
    public DbSet<VendorEmail> VendorEmails => Set<VendorEmail>();
    public DbSet<ReportSubscription> ReportSubscriptions => Set<ReportSubscription>();
    public DbSet<RfqRemainder> RfqRemainders => Set<RfqRemainder>();
    public DbSet<VendorQuoteTier> VendorQuoteTiers => Set<VendorQuoteTier>();
    public DbSet<VendorQuoteLine> VendorQuoteLines => Set<VendorQuoteLine>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<VendorEvaluation> VendorEvaluations => Set<VendorEvaluation>();
    public DbSet<ApprovalHistory> ApprovalHistories => Set<ApprovalHistory>();
    public DbSet<DirectAward> DirectAwards => Set<DirectAward>();
    public DbSet<DirectAwardLine> DirectAwardLines => Set<DirectAwardLine>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Tender> Tenders => Set<Tender>();
    public DbSet<TenderLine> TenderLines => Set<TenderLine>();
    public DbSet<TenderBidder> TenderBidders => Set<TenderBidder>();
    public DbSet<TenderBidLine> TenderBidLines => Set<TenderBidLine>();
    public DbSet<TenderCommitteeMember> TenderCommitteeMembers => Set<TenderCommitteeMember>();
    public DbSet<TenderScore> TenderScores => Set<TenderScore>();
    public DbSet<TenderClarification> TenderClarifications => Set<TenderClarification>();
    public DbSet<TenderComplaint> TenderComplaints => Set<TenderComplaint>();
    public DbSet<TenderQuestion> TenderQuestions => Set<TenderQuestion>();
    public DbSet<TenderNegotiation> TenderNegotiations => Set<TenderNegotiation>();
    public DbSet<TenderAppraisal> TenderAppraisals => Set<TenderAppraisal>();
    public DbSet<ProcessStepRecord> ProcessStepRecords => Set<ProcessStepRecord>();
    public DbSet<CustomField> CustomFields => Set<CustomField>();
    public DbSet<CustomFieldValue> CustomFieldValues => Set<CustomFieldValue>();
    public DbSet<ProcurementPackage> ProcurementPackages => Set<ProcurementPackage>();
    public DbSet<BoqItem> BoqItems => Set<BoqItem>();
    public DbSet<BoqVersion> BoqVersions => Set<BoqVersion>();
    public DbSet<BoqAcceptance> BoqAcceptances => Set<BoqAcceptance>();
    public DbSet<BoqAcceptanceLine> BoqAcceptanceLines => Set<BoqAcceptanceLine>();
    public DbSet<SelectionPlan> SelectionPlans => Set<SelectionPlan>();
    public DbSet<Prequalification> Prequalifications => Set<Prequalification>();
    public DbSet<PrequalificationCriterion> PrequalificationCriteria => Set<PrequalificationCriterion>();
    public DbSet<PrequalificationApplication> PrequalificationApplications => Set<PrequalificationApplication>();
    public DbSet<PrequalificationScore> PrequalificationScores => Set<PrequalificationScore>();
    public DbSet<PrequalificationDocument> PrequalificationDocuments => Set<PrequalificationDocument>();
    public DbSet<PriceRecord> PriceRecords => Set<PriceRecord>();
    public DbSet<StandardPriceList> StandardPriceLists => Set<StandardPriceList>();
    public DbSet<StandardPriceLine> StandardPriceLines => Set<StandardPriceLine>();
    public DbSet<OrgUnit> OrgUnits => Set<OrgUnit>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<ContractLine> ContractLines => Set<ContractLine>();
    public DbSet<ReportDefinition> ReportDefinitions => Set<ReportDefinition>();
    public DbSet<CatalogEntry> CatalogEntries => Set<CatalogEntry>();
    public DbSet<AccountingBatch> AccountingBatches => Set<AccountingBatch>();
    public DbSet<GlossaryChange> GlossaryChanges => Set<GlossaryChange>();
    public DbSet<DashboardLayout> DashboardLayouts => Set<DashboardLayout>();
    public DbSet<UserGridPref> UserGridPrefs => Set<UserGridPref>();
    public DbSet<PurchaseOrderChange> PurchaseOrderChanges => Set<PurchaseOrderChange>();
    public DbSet<PurchaseOrderChangeLine> PurchaseOrderChangeLines => Set<PurchaseOrderChangeLine>();
    public DbSet<PrSchedule> PrSchedules => Set<PrSchedule>();
    public DbSet<ApprovalFlow> ApprovalFlows => Set<ApprovalFlow>();
    public DbSet<ApprovalFlowStep> ApprovalFlowSteps => Set<ApprovalFlowStep>();
    public DbSet<ApprovalTask> ApprovalTasks => Set<ApprovalTask>();
    public DbSet<MobileSession> MobileSessions => Set<MobileSession>();
    public DbSet<MobileErrorReport> MobileErrorReports => Set<MobileErrorReport>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<ApprovalLimit> ApprovalLimits => Set<ApprovalLimit>();
    public DbSet<ApprovalDelegation> ApprovalDelegations => Set<ApprovalDelegation>();
    public DbSet<VendorUser> VendorUsers => Set<VendorUser>();
    public DbSet<VendorDocument> VendorDocuments => Set<VendorDocument>();
    public DbSet<VendorSubmission> VendorSubmissions => Set<VendorSubmission>();
    public DbSet<PoShipment> PoShipments => Set<PoShipment>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ContractAmendment> ContractAmendments => Set<ContractAmendment>();
    public DbSet<ContractAmendmentLine> ContractAmendmentLines => Set<ContractAmendmentLine>();
    public DbSet<ContractMilestone> ContractMilestones => Set<ContractMilestone>();
    public DbSet<ContractGuarantee> ContractGuarantees => Set<ContractGuarantee>();
    public DbSet<ContractSettlement> ContractSettlements => Set<ContractSettlement>();
    public DbSet<ContractPriceIndex> ContractPriceIndices => Set<ContractPriceIndex>();
    public DbSet<ContractPriceAdjustment> ContractPriceAdjustments => Set<ContractPriceAdjustment>();
    public DbSet<TenderBidderPartner> TenderBidderPartners => Set<TenderBidderPartner>();
    public DbSet<TenderRequirement> TenderRequirements => Set<TenderRequirement>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SavingsEntry> SavingsEntries => Set<SavingsEntry>();
    public DbSet<ClauseTemplate> ClauseTemplates => Set<ClauseTemplate>();
    public DbSet<ContractClause> ContractClauses => Set<ContractClause>();
    public DbSet<ContractObligation> ContractObligations => Set<ContractObligation>();
    public DbSet<ContractKpi> ContractKpis => Set<ContractKpi>();
    public DbSet<ContractKpiReading> ContractKpiReadings => Set<ContractKpiReading>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<ItemStockPolicy> ItemStockPolicies => Set<ItemStockPolicy>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<Stocktake> Stocktakes => Set<Stocktake>();
    public DbSet<StocktakeLine> StocktakeLines => Set<StocktakeLine>();
    public DbSet<MobileRequestLog> MobileRequestLogs => Set<MobileRequestLog>();
    public DbSet<InventoryClose> InventoryCloses => Set<InventoryClose>();
    public DbSet<LandedCost> LandedCosts => Set<LandedCost>();
    public DbSet<LandedCostLine> LandedCostLines => Set<LandedCostLine>();
    public DbSet<FixedAsset> FixedAssets => Set<FixedAsset>();
    public DbSet<FixedAssetEvent> FixedAssetEvents => Set<FixedAssetEvent>();
    public DbSet<InventoryCloseLine> InventoryCloseLines => Set<InventoryCloseLine>();
    public DbSet<WarehouseStockLevel> WarehouseStockLevels => Set<WarehouseStockLevel>();
    public DbSet<StockRequest> StockRequests => Set<StockRequest>();
    public DbSet<StockRequestLine> StockRequestLines => Set<StockRequestLine>();
    public DbSet<ChannelLog> ChannelLogs => Set<ChannelLog>();
    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();
    public DbSet<LegalProvision> LegalProvisions => Set<LegalProvision>();
    public DbSet<PackageField> PackageFields => Set<PackageField>();
    public DbSet<LegalDocumentField> LegalDocumentFields => Set<LegalDocumentField>();
    public DbSet<LegalFile> LegalFiles => Set<LegalFile>();
    public DbSet<LegalRelation> LegalRelations => Set<LegalRelation>();
    public DbSet<Auction> Auctions => Set<Auction>();
    public DbSet<AuctionInvitee> AuctionInvitees => Set<AuctionInvitee>();
    public DbSet<AuctionBid> AuctionBids => Set<AuctionBid>();
    public DbSet<SourcingEvent> SourcingEvents => Set<SourcingEvent>();
    public DbSet<SourcingQuestion> SourcingQuestions => Set<SourcingQuestion>();
    public DbSet<SourcingInvitee> SourcingInvitees => Set<SourcingInvitee>();
    public DbSet<SourcingAnswer> SourcingAnswers => Set<SourcingAnswer>();
    public DbSet<VendorFinancial> VendorFinancials => Set<VendorFinancial>();
    public DbSet<VendorRiskSnapshot> VendorRiskSnapshots => Set<VendorRiskSnapshot>();
    public DbSet<VendorBankChange> VendorBankChanges => Set<VendorBankChange>();
    public DbSet<ConflictInterest> ConflictInterests => Set<ConflictInterest>();
    public DbSet<VendorReturn> VendorReturns => Set<VendorReturn>();
    public DbSet<VendorReturnLine> VendorReturnLines => Set<VendorReturnLine>();
    public DbSet<VendorCreditNote> VendorCreditNotes => Set<VendorCreditNote>();
    public DbSet<QualityInspection> QualityInspections => Set<QualityInspection>();
    public DbSet<QualityInspectionLine> QualityInspectionLines => Set<QualityInspectionLine>();
    public DbSet<QualityInspectionPhoto> QualityInspectionPhotos => Set<QualityInspectionPhoto>();
    public DbSet<VendorComplaint> VendorComplaints => Set<VendorComplaint>();
    public DbSet<BudgetTransfer> BudgetTransfers => Set<BudgetTransfer>();
    public DbSet<WithholdingRule> WithholdingRules => Set<WithholdingRule>();
    public DbSet<ServiceEntry> ServiceEntries => Set<ServiceEntry>();
    public DbSet<DataProcessingActivity> DataProcessingActivities => Set<DataProcessingActivity>();
    public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();
    public DbSet<DataSubjectRequest> DataSubjectRequests => Set<DataSubjectRequest>();
    public DbSet<DataBreach> DataBreaches => Set<DataBreach>();
    public DbSet<CaSignature> CaSignatures => Set<CaSignature>();
    public DbSet<KraljicOverride> KraljicOverrides => Set<KraljicOverride>();
    public DbSet<RfxTemplate> RfxTemplates => Set<RfxTemplate>();
    public DbSet<RfxTemplateItem> RfxTemplateItems => Set<RfxTemplateItem>();
    public DbSet<TrustedCa> TrustedCas => Set<TrustedCa>();
    public DbSet<DocComment> DocComments => Set<DocComment>();
    public DbSet<DocWatch> DocWatches => Set<DocWatch>();
    public DbSet<SavedFilter> SavedFilters => Set<SavedFilter>();
    public DbSet<ServiceEntryLine> ServiceEntryLines => Set<ServiceEntryLine>();
    public DbSet<AnomalyReview> AnomalyReviews => Set<AnomalyReview>();
    public DbSet<BackupLog> BackupLogs => Set<BackupLog>();
    public DbSet<TenderBidderCapability> TenderBidderCapabilities => Set<TenderBidderCapability>();
    public DbSet<ApiClient> ApiClients => Set<ApiClient>();
    public DbSet<ProcurementPlan> ProcurementPlans => Set<ProcurementPlan>();
    public DbSet<ProcurementPlanLine> ProcurementPlanLines => Set<ProcurementPlanLine>();
    public DbSet<DocumentSignature> DocumentSignatures => Set<DocumentSignature>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ApplyEntityScope(modelBuilder);
        // phiếu nhận đã hủy không xuất hiện ở bất kỳ truy vấn nào (trừ khi IgnoreQueryFilters)
        modelBuilder.Entity<GoodsReceipt>().HasQueryFilter(e => (FilterAll || e.CompanyId == FilterCompanyId) && e.CancelledAt == null);
        modelBuilder.Entity<GoodsReceiptLine>().HasQueryFilter(l => l.GoodsReceipt!.CancelledAt == null);
        modelBuilder.Entity<LandedCost>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        modelBuilder.Entity<LandedCost>().HasOne(x => x.CancelledBy).WithMany().HasForeignKey(x => x.CancelledById);
        modelBuilder.Entity<LandedCost>().HasIndex(x => x.GoodsReceiptId);
        modelBuilder.Entity<FixedAsset>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        modelBuilder.Entity<FixedAsset>().HasOne(x => x.Holder).WithMany().HasForeignKey(x => x.HolderId);
        modelBuilder.Entity<FixedAsset>().HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        modelBuilder.Entity<FixedAsset>().HasIndex(x => x.GoodsReceiptLineId);
        modelBuilder.Entity<FixedAssetEvent>().HasOne(x => x.Holder).WithMany().HasForeignKey(x => x.HolderId);
        modelBuilder.Entity<FixedAssetEvent>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        modelBuilder.Entity<AppUser>().HasIndex(x => x.Username).IsUnique();
        modelBuilder.Entity<UserEntity>().HasIndex(x => new { x.UserId, x.CompanyId }).IsUnique();
        modelBuilder.Entity<LegalEntity>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<ApprovalLimit>().HasIndex(x => new { x.CompanyId, x.Type, x.Department });
        modelBuilder.Entity<Category>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Item>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Item>().HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] IS NOT NULL");
        modelBuilder.Entity<Vendor>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Vendor>().HasIndex(x => x.TaxCode).IsUnique();
        modelBuilder.Entity<VendorCategory>().HasIndex(x => new { x.VendorId, x.CategoryId }).IsUnique();
        modelBuilder.Entity<PurchaseRequest>().HasIndex(x => x.Number).IsUnique();
        // Chỉ mục theo trạng thái cho các màn hình đếm / lọc chờ xử lý (Dashboard, Hộp duyệt, Gói mua sắm) – tránh quét toàn bảng khi dữ liệu lớn
        modelBuilder.Entity<PurchaseRequest>().HasIndex(x => new { x.Status, x.CreatedAt });
        modelBuilder.Entity<PurchaseRequest>().HasOne(x => x.AssignedBuyer).WithMany().HasForeignKey(x => x.AssignedBuyerId);
        modelBuilder.Entity<Category>().HasOne(x => x.DefaultBuyer).WithMany().HasForeignKey(x => x.DefaultBuyerId);
        modelBuilder.Entity<PurchaseOrder>().HasIndex(x => new { x.Status, x.DeliveryDate });
        modelBuilder.Entity<PurchaseOrder>().HasIndex(x => new { x.Status, x.OrderDate });
        modelBuilder.Entity<Invoice>().HasIndex(x => new { x.Status, x.InvoiceDate });
        modelBuilder.Entity<Rfq>().HasIndex(x => x.Status);
        modelBuilder.Entity<Tender>().HasIndex(x => x.Status);
        modelBuilder.Entity<DirectAward>().HasIndex(x => x.Status);
        modelBuilder.Entity<Rfq>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<RfqVendor>().HasIndex(x => new { x.RfqId, x.VendorId }).IsUnique();
        modelBuilder.Entity<RfqAward>().HasIndex(x => new { x.RfqId, x.Round, x.RfqLineId, x.VendorId }).IsUnique();
        modelBuilder.Entity<VendorEmail>().HasIndex(x => new { x.Key, x.ToEmail }).IsUnique().HasFilter("[Key] IS NOT NULL");
        modelBuilder.Entity<VendorEmail>().HasIndex(x => new { x.Status, x.CreatedAt });
        modelBuilder.Entity<ReportSubscription>().HasIndex(x => new { x.UserId, x.IsActive });
        modelBuilder.Entity<VendorEmail>().HasIndex(x => new { x.DocumentType, x.DocumentId });
        modelBuilder.Entity<RfqRemainder>().HasOne(x => x.Rfq).WithMany(r => r.Remainders).HasForeignKey(x => x.RfqId);
        modelBuilder.Entity<RfqRemainder>().HasOne(x => x.FollowUpRfq).WithMany().HasForeignKey(x => x.FollowUpRfqId);
        modelBuilder.Entity<Rfq>().HasOne(x => x.ParentRfq).WithMany().HasForeignKey(x => x.ParentRfqId);
        modelBuilder.Entity<VendorQuoteTier>().HasIndex(x => new { x.VendorQuoteLineId, x.MinQuantity }).IsUnique();
        modelBuilder.Entity<PurchaseOrder>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<GoodsReceipt>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<ApprovalHistory>().HasIndex(x => new { x.DocumentType, x.DocumentId });
        modelBuilder.Entity<DirectAward>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<Attachment>().HasIndex(x => new { x.DocumentType, x.DocumentId });
        modelBuilder.Entity<Tender>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<TenderBidder>().HasIndex(x => new { x.TenderId, x.VendorId }).IsUnique();
        modelBuilder.Entity<TenderCommitteeMember>().HasIndex(x => new { x.TenderId, x.UserId }).IsUnique();
        modelBuilder.Entity<TenderScore>().HasIndex(x => new { x.TenderBidderId, x.MemberUserId }).IsUnique();
        modelBuilder.Entity<TenderQuestion>().HasIndex(x => new { x.TenderId, x.ClarificationId });
        modelBuilder.Entity<ProcurementPackage>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<ProcurementPackage>().HasMany(x => x.PurchaseRequests).WithOne(p => p.Package).HasForeignKey(p => p.PackageId);
        modelBuilder.Entity<SelectionPlan>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<SelectionPlan>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        modelBuilder.Entity<SelectionPlan>().HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedById);
        modelBuilder.Entity<TenderAppraisal>().HasOne(x => x.Appraiser).WithMany().HasForeignKey(x => x.AppraiserId);
        modelBuilder.Entity<TenderAppraisal>().HasOne(x => x.AssignedBy).WithMany().HasForeignKey(x => x.AssignedById);
        modelBuilder.Entity<VendorSubmission>().HasIndex(x => new { x.DirectAwardId, x.IsLatest });
        modelBuilder.Entity<Prequalification>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<Prequalification>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        modelBuilder.Entity<Prequalification>().HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedById);
        modelBuilder.Entity<PrequalificationApplication>().HasIndex(x => new { x.PrequalificationId, x.VendorId }).IsUnique();
        modelBuilder.Entity<PrequalificationScore>().HasIndex(x => new { x.ApplicationId, x.CriterionId }).IsUnique();
        modelBuilder.Entity<PriceRecord>().HasIndex(x => new { x.ItemId, x.PriceDate });
        modelBuilder.Entity<StandardPriceList>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<StandardPriceList>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        modelBuilder.Entity<StandardPriceList>().HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedById);
        modelBuilder.Entity<StandardPriceLine>().HasIndex(x => new { x.ListId, x.ItemId }).IsUnique();
        modelBuilder.Entity<OrgUnit>().HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        modelBuilder.Entity<OrgUnit>().HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
        modelBuilder.Entity<OrgUnit>().HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId);
        modelBuilder.Entity<Category>().HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId);
        modelBuilder.Entity<CriteriaItem>().HasOne(x => x.CriteriaSet).WithMany(x => x.Items).HasForeignKey(x => x.CriteriaSetId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CriteriaSetField>().HasOne(x => x.CriteriaSet).WithMany(x => x.Fields).HasForeignKey(x => x.CriteriaSetId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CriteriaSetField>().HasIndex(x => new { x.CriteriaSetId, x.Field }).IsUnique();
        modelBuilder.Entity<ProcessStepRecord>().HasIndex(x => new { x.DocumentType, x.DocumentId, x.StepKey }).IsUnique();
        modelBuilder.Entity<CustomField>().HasIndex(x => new { x.Target, x.SortOrder });
        modelBuilder.Entity<CustomFieldValue>().HasIndex(x => new { x.FieldId, x.RecordId }).IsUnique();
        modelBuilder.Entity<CustomFieldValue>().HasIndex(x => new { x.Target, x.RecordId });
        modelBuilder.Entity<BoqItem>().HasOne(x => x.Package).WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<BoqItem>().HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BoqVersion>().HasIndex(x => new { x.PackageId, x.Number }).IsUnique();
        modelBuilder.Entity<BoqAcceptance>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<AuditLog>().HasIndex(x => new { x.EntityType, x.EntityId, x.At });
        modelBuilder.Entity<AuditLog>().HasIndex(x => x.At);
        modelBuilder.Entity<ExchangeRate>().HasIndex(x => new { x.Currency, x.Date }).IsUnique();
        modelBuilder.Entity<ClauseTemplate>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<WebhookDelivery>().HasIndex(x => new { x.Status, x.NextAttemptAt });
        modelBuilder.Entity<ItemStockPolicy>().HasIndex(x => new { x.CompanyId, x.ItemId }).IsUnique();
        modelBuilder.Entity<StockMovement>().HasIndex(x => new { x.ItemId, x.Date });
        modelBuilder.Entity<StockMovement>().HasIndex(x => x.WarehouseId);
        modelBuilder.Entity<Warehouse>().HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        modelBuilder.Entity<Warehouse>().HasIndex(x => new { x.CompanyId, x.IsDefault }).IsUnique().HasFilter("[IsDefault] = 1");
        modelBuilder.Entity<StockTransfer>().HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        modelBuilder.Entity<Stocktake>().HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        modelBuilder.Entity<Stocktake>().HasIndex(x => new { x.WarehouseId, x.Status });
        // mỗi lô một dòng; HasFilter(null): dòng không ghi lô cũng chỉ được một lần
        modelBuilder.Entity<StocktakeLine>().HasIndex(x => new { x.StocktakeId, x.ItemId, x.LotNo, x.LotExpiry }).IsUnique().HasFilter(null);
        modelBuilder.Entity<MobileRequestLog>().HasIndex(x => new { x.UserId, x.Key }).IsUnique();
        modelBuilder.Entity<MobileRequestLog>().HasIndex(x => x.CreatedAt);
        modelBuilder.Entity<InventoryClose>().HasIndex(x => new { x.CompanyId, x.PeriodEnd });
        modelBuilder.Entity<InventoryCloseLine>().HasIndex(x => new { x.InventoryCloseId, x.ItemId }).IsUnique();
        modelBuilder.Entity<WarehouseStockLevel>().HasIndex(x => new { x.WarehouseId, x.ItemId }).IsUnique();
        modelBuilder.Entity<StockRequest>().HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        modelBuilder.Entity<StockRequest>().HasIndex(x => new { x.Status, x.Department });
        modelBuilder.Entity<StockTransfer>().HasOne(x => x.FromWarehouse).WithMany().HasForeignKey(x => x.FromWarehouseId);
        modelBuilder.Entity<StockTransfer>().HasOne(x => x.ToWarehouse).WithMany().HasForeignKey(x => x.ToWarehouseId);
        modelBuilder.Entity<ChannelLog>().HasIndex(x => x.At);
        modelBuilder.Entity<LegalDocument>().HasIndex(x => x.Number);
        modelBuilder.Entity<LegalDocument>().HasIndex(x => new { x.Type, x.Status });
        modelBuilder.Entity<LegalProvision>().HasIndex(x => x.DocumentId);
        modelBuilder.Entity<PackageField>().HasIndex(x => new { x.PackageId, x.Field }).IsUnique();
        modelBuilder.Entity<PackageField>().HasIndex(x => x.Field);
        modelBuilder.Entity<PackageField>().HasOne(x => x.Package).WithMany(p => p.ExtraFields).HasForeignKey(x => x.PackageId);
        modelBuilder.Entity<LegalDocumentField>().HasIndex(x => new { x.DocumentId, x.Field }).IsUnique();
        modelBuilder.Entity<LegalDocumentField>().HasOne(x => x.Document).WithMany(d => d.Fields).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LegalDocumentField>().HasIndex(x => x.Field);
        modelBuilder.Entity<LegalRelation>().HasIndex(x => new { x.FromId, x.ToId, x.Kind }).IsUnique();
        modelBuilder.Entity<LegalRelation>().HasOne(x => x.From).WithMany().HasForeignKey(x => x.FromId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LegalRelation>().HasOne(x => x.To).WithMany().HasForeignKey(x => x.ToId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Auction>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<AuctionInvitee>().HasIndex(x => new { x.AuctionId, x.VendorId }).IsUnique();
        modelBuilder.Entity<AuctionBid>().HasIndex(x => new { x.AuctionId, x.VendorId, x.PlacedAt });
        modelBuilder.Entity<SourcingEvent>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<SourcingInvitee>().HasIndex(x => new { x.EventId, x.VendorId }).IsUnique();
        modelBuilder.Entity<SourcingAnswer>().HasIndex(x => new { x.InviteeId, x.QuestionId }).IsUnique();
        modelBuilder.Entity<VendorFinancial>().HasIndex(x => new { x.VendorId, x.Year }).IsUnique();
        modelBuilder.Entity<VendorRiskSnapshot>().HasIndex(x => new { x.VendorId, x.ComputedAt });
        modelBuilder.Entity<VendorBankChange>().HasIndex(x => new { x.VendorId, x.Status });
        modelBuilder.Entity<AnomalyReview>().HasIndex(x => x.Key).IsUnique();
        modelBuilder.Entity<ConflictInterest>().HasIndex(x => new { x.UserId, x.VendorId, x.IsActive });
        modelBuilder.Entity<VendorReturn>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<VendorReturn>().HasIndex(x => new { x.PurchaseOrderId, x.Status });
        modelBuilder.Entity<VendorCreditNote>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<VendorCreditNote>().HasIndex(x => new { x.VendorId, x.Status });
        modelBuilder.Entity<VendorCreditNote>().HasIndex(x => new { x.VendorId, x.CreditNoteNo });
        modelBuilder.Entity<QualityInspection>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<QualityInspection>().HasIndex(x => x.GoodsReceiptId).IsUnique();
        modelBuilder.Entity<QualityInspection>().HasIndex(x => new { x.VendorId, x.Status });
        modelBuilder.Entity<VendorComplaint>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<BudgetTransfer>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<BudgetTransfer>().HasIndex(x => x.Status);
        modelBuilder.Entity<ServiceEntry>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<DataSubjectRequest>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<DataSubjectRequest>().HasIndex(x => new { x.Status, x.DueAt });
        modelBuilder.Entity<DataBreach>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<ConsentRecord>().HasIndex(x => new { x.SubjectType, x.SubjectId });
        modelBuilder.Entity<CaSignature>().HasIndex(x => new { x.DocumentType, x.DocumentId });
        modelBuilder.Entity<TrustedCa>().HasIndex(x => x.Thumbprint).IsUnique();
        modelBuilder.Entity<KraljicOverride>().HasIndex(x => x.CategoryName).IsUnique();
        modelBuilder.Entity<RfxTemplate>().HasIndex(x => new { x.Kind, x.Name });
        modelBuilder.Entity<ServiceEntry>().HasIndex(x => new { x.ContractId, x.Status });
        modelBuilder.Entity<DocComment>().HasIndex(x => new { x.DocumentType, x.DocumentId });
        modelBuilder.Entity<DocWatch>().HasIndex(x => new { x.UserId, x.DocumentType, x.DocumentId }).IsUnique();
        modelBuilder.Entity<SavedFilter>().HasIndex(x => new { x.UserId, x.Area, x.Name }).IsUnique();
        modelBuilder.Entity<VendorComplaint>().HasIndex(x => new { x.VendorId, x.Status });
        modelBuilder.Entity<SavingsEntry>().HasIndex(x => new { x.PackageId, x.Type });
        modelBuilder.Entity<BoqAcceptance>().HasMany(x => x.Lines).WithOne(l => l.Acceptance).HasForeignKey(l => l.AcceptanceId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<BoqAcceptanceLine>().HasIndex(x => new { x.AcceptanceId, x.ContractLineId }).IsUnique();
        modelBuilder.Entity<BoqItem>().HasIndex(x => new { x.PackageId, x.ParentId, x.SortOrder });
        modelBuilder.Entity<PackageMember>().HasIndex(x => new { x.PackageId, x.UserId }).IsUnique();
        modelBuilder.Entity<Contract>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<CatalogEntry>().HasIndex(x => new { x.Type, x.Name }).IsUnique();
        modelBuilder.Entity<Notification>().HasIndex(x => new { x.UserId, x.ReadAt });
        modelBuilder.Entity<Budget>().HasIndex(x => new { x.CompanyId, x.Year, x.Department, x.CategoryId }).IsUnique();
        modelBuilder.Entity<ApprovalDelegation>().HasIndex(x => new { x.ToUserId, x.StartDate, x.EndDate });
        modelBuilder.Entity<VendorUser>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<VendorDocument>().HasIndex(x => new { x.VendorId, x.ExpiryDate });
        modelBuilder.Entity<VendorSubmission>().HasIndex(x => new { x.RfqVendorId, x.IsLatest });
        modelBuilder.Entity<VendorSubmission>().HasIndex(x => new { x.TenderBidderId, x.IsLatest });
        modelBuilder.Entity<PoShipment>().HasIndex(x => x.PurchaseOrderId);
        modelBuilder.Entity<Invoice>().ToTable("Invoices");
        modelBuilder.Entity<InvoiceFile>().ToTable("Invoices");
        modelBuilder.Entity<Invoice>().HasOne(x => x.Attachment).WithOne().HasForeignKey<InvoiceFile>(f => f.Id);
        modelBuilder.Entity<Invoice>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<AccountingBatch>().HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        modelBuilder.Entity<GlossaryChange>().HasIndex(x => new { x.Kind, x.Key, x.At });
        modelBuilder.Entity<GlossaryChange>().HasIndex(x => x.At);
        modelBuilder.Entity<DashboardLayout>().HasIndex(x => new { x.UserId, x.CompanyId }).IsUnique().HasFilter("[UserId] IS NOT NULL");
        modelBuilder.Entity<DashboardLayout>().HasIndex(x => new { x.Role, x.CompanyId }).IsUnique().HasFilter("[Role] IS NOT NULL");
        modelBuilder.Entity<UserGridPref>().HasIndex(x => new { x.UserId, x.Key }).IsUnique();
        modelBuilder.Entity<PurchaseOrderChange>().HasIndex(x => new { x.PurchaseOrderId, x.Revision }).IsUnique();
        // mỗi đơn chỉ một điều chỉnh chờ duyệt, kể cả khi hai người bấm cùng lúc
        modelBuilder.Entity<PurchaseOrderChange>().HasIndex(x => x.PurchaseOrderId).IsUnique().HasFilter("[Status] = 1").HasDatabaseName("IX_PurchaseOrderChanges_OnePending");
        modelBuilder.Entity<PrSchedule>().HasIndex(x => new { x.IsActive, x.NextRunDate });
        modelBuilder.Entity<ApprovalFlow>().HasIndex(x => new { x.DocumentType, x.IsActive });
        modelBuilder.Entity<ApprovalTask>().HasIndex(x => new { x.DocumentType, x.DocumentId, x.Round });
        modelBuilder.Entity<ApprovalTask>().HasIndex(x => new { x.Status, x.DocumentType, x.Approver });
        modelBuilder.Entity<ApprovalTask>().HasIndex(x => new { x.Status, x.DueAt });
        modelBuilder.Entity<Invoice>().HasOne<AccountingBatch>().WithMany().HasForeignKey(x => x.AccountingBatchId);
        modelBuilder.Entity<Payment>().HasOne<AccountingBatch>().WithMany().HasForeignKey(x => x.AccountingBatchId);
        modelBuilder.Entity<VendorCreditNote>().HasOne<AccountingBatch>().WithMany().HasForeignKey(x => x.AccountingBatchId);
        modelBuilder.Entity<ApiClient>().HasIndex(x => x.KeyHash).IsUnique();
        modelBuilder.Entity<MobileSession>().HasIndex(x => x.TokenHash).IsUnique();
        modelBuilder.Entity<MobileSession>().HasIndex(x => x.UserId);
        modelBuilder.Entity<MobileSession>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        modelBuilder.Entity<DocumentSignature>().HasIndex(x => new { x.DocumentType, x.DocumentId });
        modelBuilder.Entity<ProcurementPlan>().HasIndex(x => new { x.CompanyId, x.Year, x.Department }).IsUnique();
        modelBuilder.Entity<ProcurementPlan>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        modelBuilder.Entity<ProcurementPlan>().HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById);
        modelBuilder.Entity<Invoice>().HasIndex(x => new { x.VendorId, x.InvoiceNo, x.Series });
        modelBuilder.Entity<Payment>().HasIndex(x => x.Number).IsUnique();
        modelBuilder.Entity<Payment>().HasIndex(x => new { x.Status, x.RequestedAt });
        modelBuilder.Entity<Payment>().HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedById);
        modelBuilder.Entity<Payment>().HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById);
        modelBuilder.Entity<Payment>().HasOne(x => x.PaidBy).WithMany().HasForeignKey(x => x.PaidById);
        modelBuilder.Entity<ApprovalDelegation>().HasOne(x => x.FromUser).WithMany().HasForeignKey(x => x.FromUserId);
        modelBuilder.Entity<ApprovalDelegation>().HasOne(x => x.ToUser).WithMany().HasForeignKey(x => x.ToUserId);
        modelBuilder.Entity<Notification>().HasIndex(x => new { x.UserId, x.Key }).IsUnique().HasFilter("[Key] IS NOT NULL");

        // Chứng từ mua sắm không được xóa dây chuyền
        foreach (var fk in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;
    }

    // ===== Holding nhiều pháp nhân: lọc theo pháp nhân đang làm việc, tự gán và bảo vệ khi lưu =====
    private static readonly System.Reflection.MethodInfo ScopeMethod = typeof(EProcDbContext).GetMethod(nameof(ScopeFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    private void ApplyEntityScope(ModelBuilder modelBuilder)
    {
        foreach (var t in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).Where(c => typeof(IEntityScoped).IsAssignableFrom(c)).ToList())
            ScopeMethod.MakeGenericMethod(t).Invoke(this, new object[] { modelBuilder });
        modelBuilder.Entity<ApprovalLimit>().HasQueryFilter(e => FilterAll || e.CompanyId == 0 || e.CompanyId == FilterCompanyId);
    }

    private void ScopeFilter<T>(ModelBuilder modelBuilder) where T : class, IEntityScoped
        => modelBuilder.Entity<T>().HasQueryFilter(e => FilterAll || e.CompanyId == FilterCompanyId);

    private void StampAndGuardEntities()
    {
        // đề nghị vừa được duyệt: ghi thời điểm duyệt, tự giao cho người mua phụ trách nhóm hàng (trước khi gán pháp nhân cho thông báo mới)
        EProcurement.Web.Infrastructure.BuyerAssignment.OnApproved(this);
        var work = _entity?.WorkId ?? EProcurement.Web.Infrastructure.LegalEntities.RootId;
        foreach (var e in ChangeTracker.Entries<IEntityScoped>())
        {
            if (e.State == EntityState.Added && e.Entity.CompanyId == 0) e.Entity.CompanyId = work;
            else if ((e.State == EntityState.Modified || e.State == EntityState.Deleted) && _entity is { All: false, Id: not null } && e.Entity.CompanyId != _entity.Id)
                throw new InvalidOperationException("Chứng từ thuộc pháp nhân khác – không thao tác được ở pháp nhân đang chọn.");
        }
        foreach (var e in ChangeTracker.Entries<ApprovalLimit>())
            if (e.State == EntityState.Added && _entity is { All: false, Id: not null } && e.Entity.CompanyId == 0) e.Entity.CompanyId = _entity.Id.Value;
        // sau khi gán pháp nhân: chứng từ mới mới biết thuộc kỳ khóa sổ của pháp nhân nào
        if (!BypassInventoryLock) EProcurement.Web.Infrastructure.InventoryLock.Guard(this);
    }

    /// <summary>Bỏ qua khóa sổ kho (chỉ cho nạp / gỡ dữ liệu mẫu)</summary>
    public bool BypassInventoryLock { get; set; }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) { StampAndGuardEntities(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) { StampAndGuardEntities(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
}

/// <summary>Sinh số chứng từ theo mẫu (mặc định PR-2026-0001); mẫu chỉnh tại Thiết lập → Mã tự sinh</summary>
public static class DocNumbers
{
    /// <summary>Mẫu đánh số hiện hành (nạp lúc khởi động và khi lưu thiết lập)</summary>
    public static EProcurement.Web.Infrastructure.NumberingSettings Rules { get; set; } = new();

    /// <summary>Số kế tiếp cho loại chứng từ <paramref name="key"/> (tiền tố mặc định: PR, PO, HD…)</summary>
    public static async Task<string> NextAsync(IQueryable<string> existing, string key, DateTime? date = null) => (await NextManyAsync(existing, key, 1, date))[0];

    /// <summary>Nhiều số kế tiếp, để lưu các chứng từ cùng loại trong một lần</summary>
    public static async Task<List<string>> NextManyAsync(IQueryable<string> existing, string key, int count, DateTime? date = null)
    {
        var (head0, digits) = HeadOf(key, date ?? DateTime.Today);
        var head = (EProcurement.Web.Infrastructure.LegalEntities.NumberPrefix.Value ?? "") + head0;
        var n = await existing.CountAsync(x => x.StartsWith(head)) + 1;
        var res = new List<string>();
        while (res.Count < count)
        {
            string no;
            do no = head + n++.ToString().PadLeft(digits, '0'); while (await existing.AnyAsync(x => x == no));
            res.Add(no);
        }
        return res;
    }

    public static (string Head, int Digits) HeadOf(string key, DateTime date)
    {
        var rule = Rules.Rules.FirstOrDefault(r => r.Key == key);
        var code = Rules.Codes.TryGetValue(key, out var c) && !string.IsNullOrWhiteSpace(c) ? c : key;
        var pattern = rule?.Pattern ?? EProcurement.Web.Infrastructure.NumberingSettings.DefaultPattern;
        return (EProcurement.Web.Infrastructure.NumberingSettings.Head(pattern, code, date), rule?.Digits ?? 4);
    }
}
