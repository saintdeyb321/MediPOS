using System.Text.Json;
using MediPOS.Application.Modules.Reporting.Operational;
using MediPOS.Application.Tenancy;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Branches;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Catalog.OfficialCuration;
using MediPOS.Domain.Modules.Catalog.OfficialImport;
using MediPOS.Domain.Modules.Catalog.OfficialRefresh;
using MediPOS.Domain.Modules.Catalog.ProductImport;
using MediPOS.Domain.Modules.Commissions;
using MediPOS.Domain.Modules.ElectronicDocuments;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Notifications;
using MediPOS.Domain.Modules.OfflineSync;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Domain.Modules.Purchasing.Ubl;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.Domain.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.Transfers;
using MediPOS.Infrastructure.Modules.AuditSupport.Persistence;
using MediPOS.Infrastructure.Modules.Branches.Persistence.Configurations;
using MediPOS.Infrastructure.Modules.Cash.Persistence;
using MediPOS.Infrastructure.Modules.Catalog.OfficialCuration;
using MediPOS.Infrastructure.Modules.Catalog.OfficialImport;
using MediPOS.Infrastructure.Modules.Catalog.OfficialRefresh;
using MediPOS.Infrastructure.Modules.Catalog.Persistence.Configurations;
using MediPOS.Infrastructure.Modules.Commissions.Persistence;
using MediPOS.Infrastructure.Modules.ElectronicDocuments;
using MediPOS.Infrastructure.Modules.IdentityAccess.Persistence.Configurations;
using MediPOS.Infrastructure.Modules.Inventory.Persistence;
using MediPOS.Infrastructure.Modules.Inventory.Persistence.Configurations;
using MediPOS.Infrastructure.Modules.Notifications.Persistence;
using MediPOS.Infrastructure.Modules.OfflineSync.Persistence;
using MediPOS.Infrastructure.Modules.Purchasing.Persistence.Configurations;
using MediPOS.Infrastructure.Modules.Purchasing.Ubl;
using MediPOS.Infrastructure.Modules.SalesPos.Persistence;
using MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence.Configurations;
using MediPOS.Infrastructure.Modules.Transfers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Persistence;

public sealed partial class MediPosDbContext(DbContextOptions<MediPosDbContext> options, ITenantDataContext tenantContext) : DbContext(options)
{
    internal string? RecoverableWriteKind { get; set; }
    internal bool RecoverableWriteActive => RecoverableWriteKind is not null;
    internal OperationReceiptRow? PendingImportReceipt { get; set; }
    internal (Guid JobId, Guid ActorId)? InterruptedImportRecovery { get; set; }
    private bool _officialCatalogWrites;
    private int _officialCurationWrites;
    private int _officialRefreshWrites;
    internal void AllowOfficialCatalogRefreshWrites(bool publisher) => _officialRefreshWrites = publisher ? 2 : 1;
    internal void AllowOfficialCatalogCurationWrites(bool publisher) => _officialCurationWrites = publisher ? 2 : 1;
    internal void AllowOfficialCatalogWrites() => _officialCatalogWrites = true;
    public Guid? SelectedTenantId => tenantContext.TenantId;
    public void SelectTenant(Guid tenantId) => tenantContext.SelectTenant(tenantId);

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(new TenantConnectionInterceptor(tenantContext), new TenantCommandInterceptor(tenantContext));
    }

    public DbSet<SupplierUblImport> SupplierUblImports => Set<SupplierUblImport>();
    public DbSet<SupplierUblImportLine> SupplierUblImportLines => Set<SupplierUblImportLine>();
    public DbSet<SupplierUblPurchaseLineLink> SupplierUblPurchaseLineLinks => Set<SupplierUblPurchaseLineLink>();
    public DbSet<ElectronicDocument> ElectronicDocuments => Set<ElectronicDocument>();
    public DbSet<ElectronicDocumentSeries> ElectronicDocumentSeries => Set<ElectronicDocumentSeries>();
    public DbSet<ElectronicDocumentAttempt> ElectronicDocumentAttempts => Set<ElectronicDocumentAttempt>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SyncDevice> SyncDevices => Set<SyncDevice>();
    public DbSet<SyncEvent> SyncEvents => Set<SyncEvent>();
    public DbSet<OfflineSaleConflict> OfflineSaleConflicts => Set<OfflineSaleConflict>();
    public DbSet<NotificationReadState> NotificationReadStates => Set<NotificationReadState>();
    public DbSet<License> Licenses => Set<License>();
    public DbSet<LicenseChange> LicenseChanges => Set<LicenseChange>();
    public DbSet<LegalEntity> LegalEntities => Set<LegalEntity>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<EmployeeInvitation> EmployeeInvitations => Set<EmployeeInvitation>();
    public DbSet<MembershipBranch> MembershipBranches => Set<MembershipBranch>();
    public DbSet<WorkSchedule> WorkSchedules => Set<WorkSchedule>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<CashTransfer> CashTransfers => Set<CashTransfer>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<SalePayment> SalePayments => Set<SalePayment>();
    public DbSet<SalePaymentReversal> SalePaymentReversals => Set<SalePaymentReversal>();
    public DbSet<TenantCommissionSettings> TenantCommissionSettings => Set<TenantCommissionSettings>();
    public DbSet<CommissionRule> CommissionRules => Set<CommissionRule>();
    public DbSet<CommissionEntry> CommissionEntries => Set<CommissionEntry>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<OfficialCatalogImportBatch> OfficialCatalogImportBatches => Set<OfficialCatalogImportBatch>();
    public DbSet<OfficialCatalogStagingRow> OfficialCatalogStagingRows => Set<OfficialCatalogStagingRow>();
    public DbSet<OfficialCatalogCuration> OfficialCatalogCurations => Set<OfficialCatalogCuration>();
    public DbSet<OfficialCatalogRevision> OfficialCatalogRevisions => Set<OfficialCatalogRevision>();
    public DbSet<OfficialCatalogPublication> OfficialCatalogPublications => Set<OfficialCatalogPublication>();
    public DbSet<OfficialCatalogPlatformAudit> OfficialCatalogPlatformAudits => Set<OfficialCatalogPlatformAudit>();
    public DbSet<OfficialCatalogRefresh> OfficialCatalogRefreshes => Set<OfficialCatalogRefresh>();
    public DbSet<OfficialCatalogVersionHistory> OfficialCatalogVersionHistories => Set<OfficialCatalogVersionHistory>();
    public DbSet<GlobalProduct> GlobalProducts => Set<GlobalProduct>();
    public DbSet<MedicineProfile> MedicineProfiles => Set<MedicineProfile>();
    public DbSet<BusinessProduct> BusinessProducts => Set<BusinessProduct>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();
    public DbSet<ImportRowResult> ImportRowResults => Set<ImportRowResult>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchasePayment> PurchasePayments => Set<PurchasePayment>();
    public DbSet<PurchaseLine> PurchaseLines => Set<PurchaseLine>();
    public DbSet<StockIntake> StockIntakes => Set<StockIntake>();
    public DbSet<StockIntakeLine> StockIntakeLines => Set<StockIntakeLine>();

    public DbSet<InventoryOpening> InventoryOpenings => Set<InventoryOpening>();
    public DbSet<InventoryOpeningLine> InventoryOpeningLines => Set<InventoryOpeningLine>();
    public DbSet<InventoryLot> InventoryLots => Set<InventoryLot>();
    public DbSet<BranchProductStockThreshold> BranchProductStockThresholds => Set<BranchProductStockThreshold>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<TransferLine> TransferLines => Set<TransferLine>();
    public DbSet<TransferEvent> TransferEvents => Set<TransferEvent>();
    public DbSet<PurchaseTransferReservation> PurchaseTransferReservations => Set<PurchaseTransferReservation>();
    public DbSet<TransferLotAllocation> TransferLotAllocations => Set<TransferLotAllocation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new OperationReceiptConfiguration());
        modelBuilder.Entity<OperationReceiptRow>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.HasPostgresExtension("public", "pg_trgm");
        modelBuilder.HasPostgresExtension("public", "unaccent");
        modelBuilder.HasDbFunction(typeof(OperationalReportMoney).GetMethod(nameof(OperationalReportMoney.LotCapital))!)
            .HasName("report_lot_capital4").HasSchema("public");
        modelBuilder.ApplyConfiguration(new ElectronicDocumentConfiguration());
        modelBuilder.ApplyConfiguration(new ElectronicDocumentSeriesConfiguration());
        modelBuilder.ApplyConfiguration(new ElectronicDocumentAttemptConfiguration());
        modelBuilder.ApplyConfiguration(new TenantConfiguration());
        modelBuilder.ApplyConfiguration(new MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence.TenantCreationReceiptConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationConfiguration());
        modelBuilder.ApplyConfiguration(new SyncDeviceConfiguration());
        modelBuilder.ApplyConfiguration(new SyncEventConfiguration());
        modelBuilder.ApplyConfiguration(new BranchCatalogSyncStateConfiguration());
        modelBuilder.ApplyConfiguration(new BranchCatalogChangeConfiguration());
        modelBuilder.ApplyConfiguration(new OfflineSaleConflictConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationReadStateConfiguration());
        modelBuilder.ApplyConfiguration(new LicenseConfiguration());
        modelBuilder.ApplyConfiguration(new LicenseChangeConfiguration());
        modelBuilder.ApplyConfiguration(new LegalEntityConfiguration());
        modelBuilder.ApplyConfiguration(new BranchConfiguration());
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new InitialOwnerInvitationConfiguration());
        modelBuilder.Entity<InitialOwnerInvitation>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.ApplyConfiguration(new MembershipConfiguration());
        modelBuilder.ApplyConfiguration(new EmployeeInvitationConfiguration());
        modelBuilder.ApplyConfiguration(new MembershipBranchConfiguration());
        modelBuilder.ApplyConfiguration(new WorkScheduleConfiguration());
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
        modelBuilder.ApplyConfiguration(new CashSessionConfiguration());
        modelBuilder.ApplyConfiguration(new CashTransferConfiguration());
        modelBuilder.ApplyConfiguration(new SaleLineConfiguration());
        modelBuilder.ApplyConfiguration(new SaleConfiguration());
        modelBuilder.ApplyConfiguration(new SalePaymentConfiguration());
        modelBuilder.ApplyConfiguration(new SalePaymentReversalConfiguration());
        modelBuilder.ApplyConfiguration(new TenantCommissionSettingsConfiguration());
        modelBuilder.ApplyConfiguration(new CommissionRuleConfiguration());
        modelBuilder.ApplyConfiguration(new CommissionEntryConfiguration());
        modelBuilder.ApplyConfiguration(new BranchProductStockThresholdConfiguration());
        modelBuilder.ApplyConfiguration(new CategoryConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogBatchConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogStagingConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogCurationConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogRevisionConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogPublicationConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogPlatformAuditConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogRefreshConfiguration());
        modelBuilder.ApplyConfiguration(new OfficialCatalogVersionHistoryConfiguration());
        modelBuilder.ApplyConfiguration(new GlobalProductConfiguration());
        modelBuilder.ApplyConfiguration(new MedicineProfileConfiguration());
        modelBuilder.ApplyConfiguration(new BusinessProductConfiguration());
        modelBuilder.ApplyConfiguration(new MediPOS.Infrastructure.Modules.Catalog.Persistence.Configurations.ProductUnitConfiguration());
        modelBuilder.ApplyConfiguration(new ImportJobConfiguration());
        modelBuilder.ApplyConfiguration(new ImportRowResultConfiguration());

        modelBuilder.ApplyConfiguration(new SupplierUblImportConfiguration());
        modelBuilder.ApplyConfiguration(new SupplierUblImportLineConfiguration());
        modelBuilder.ApplyConfiguration(new SupplierUblPurchaseLineLinkConfiguration());
        modelBuilder.ApplyConfiguration(new SupplierConfiguration());

        modelBuilder.ApplyConfiguration(new PurchaseConfiguration());
        modelBuilder.ApplyConfiguration(new PurchasePaymentConfiguration());

        modelBuilder.ApplyConfiguration(new PurchaseLineConfiguration());
        var stockIntakeConfiguration = new StockIntakeConfiguration();
        modelBuilder.ApplyConfiguration<StockIntake>(stockIntakeConfiguration);
        modelBuilder.ApplyConfiguration<StockIntakeLine>(stockIntakeConfiguration);

        modelBuilder.ApplyConfiguration<InventoryOpening>(new InventoryOpeningConfiguration());
        modelBuilder.ApplyConfiguration<InventoryOpeningLine>(new InventoryOpeningConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryLotConfiguration());

        modelBuilder.ApplyConfiguration(new StockMovementConfiguration());
        modelBuilder.ApplyConfiguration(new TransferConfiguration());
        modelBuilder.ApplyConfiguration(new PurchaseTransferReservationConfiguration());
        modelBuilder.ApplyConfiguration(new TransferLineConfiguration());
        modelBuilder.ApplyConfiguration(new TransferEventConfiguration());
        modelBuilder.ApplyConfiguration(new TransferLotAllocationConfiguration());

        modelBuilder.Entity<ElectronicDocument>().HasQueryFilter(v => SelectedTenantId.HasValue && v.TenantId == SelectedTenantId);
        modelBuilder.Entity<ElectronicDocumentSeries>().HasQueryFilter(v => SelectedTenantId.HasValue && v.TenantId == SelectedTenantId);
        modelBuilder.Entity<ElectronicDocumentAttempt>().HasQueryFilter(v => SelectedTenantId.HasValue && v.TenantId == SelectedTenantId);
        // Context properties are evaluated per query, rather than captured into the cached EF model.
        modelBuilder.Entity<Notification>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<SyncDevice>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<OfflineSaleConflict>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<BranchCatalogSyncState>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<BranchCatalogChange>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<SyncEvent>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<NotificationReadState>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        // User is global. Tenant is a platform root; its administration requires a separate authorized boundary.
        modelBuilder.Entity<License>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<LicenseChange>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<LegalEntity>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<Branch>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<Membership>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<EmployeeInvitation>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<MembershipBranch>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<WorkSchedule>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<AuditLog>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<CashSession>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<Sale>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<SaleLine>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<SalePayment>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<SalePaymentReversal>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<TenantCommissionSettings>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<CommissionRule>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<CommissionEntry>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<BusinessProduct>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<SupplierUblImport>().HasQueryFilter(v => SelectedTenantId.HasValue && v.TenantId == SelectedTenantId);
        modelBuilder.Entity<SupplierUblImportLine>().HasQueryFilter(v => SelectedTenantId.HasValue && v.TenantId == SelectedTenantId);
        modelBuilder.Entity<SupplierUblPurchaseLineLink>().HasQueryFilter(v => SelectedTenantId.HasValue && v.TenantId == SelectedTenantId);
        modelBuilder.Entity<Supplier>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<Purchase>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<PurchasePayment>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<PurchaseLine>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<InventoryOpening>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<InventoryOpeningLine>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<InventoryLot>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<StockIntake>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<StockIntakeLine>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<BranchProductStockThreshold>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<StockMovement>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<Transfer>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<CashTransfer>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<TransferLine>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<TransferEvent>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<PurchaseTransferReservation>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<TransferLotAllocation>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<ProductUnit>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<ImportJob>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
        modelBuilder.Entity<ImportRowResult>().HasQueryFilter(value => SelectedTenantId.HasValue && value.TenantId == SelectedTenantId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateLicenseHistory();
        ValidateSyncWrites();
        if (ChangeTracker.Entries().Any(entry => entry.Entity is BranchCatalogSyncState or BranchCatalogChange && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Catalog sync history is maintained by PostgreSQL source triggers.");
        ValidateNotificationHistory();
        ValidateAuditHistory();
        ValidateStockHistory();
        ValidateImportHistory();
        ValidateCashWrites();
        ValidateSaleWrites();
        ValidateSaleConfirmations();
        ValidateSaleVoids();
        ValidateStockBalances();
        ValidateTransferWrites();
        ValidateCashTransferWrites();
        ValidateCommissionWrites();
        ValidateStockThresholdWrites();
        ValidateElectronicDocumentWrites();
        ValidateSupplierUblWrites();
        ValidateTenantWrites();
        // Audit guards compare xmin with the outer transaction ID. EF's implicit savepoint
        // would write a subtransaction xmin. Explicit use-case savepoints remain available;
        // failed use cases must still roll back/dispose their owning transaction.
        var automaticSavepoints = Database.AutoSavepointsEnabled;
        Database.AutoSavepointsEnabled = false;
        try { return base.SaveChanges(acceptAllChangesOnSuccess); }
        finally { Database.AutoSavepointsEnabled = automaticSavepoints; }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateLicenseHistory();
        ValidateSyncWrites();
        if (ChangeTracker.Entries().Any(entry => entry.Entity is BranchCatalogSyncState or BranchCatalogChange && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Catalog sync history is maintained by PostgreSQL source triggers.");
        ValidateNotificationHistory();
        ValidateAuditHistory();
        ValidateStockHistory();
        ValidateImportHistory();
        ValidateCashWrites();
        ValidateSaleWrites();
        ValidateSaleConfirmations();
        ValidateSaleVoids();
        ValidateStockBalances();
        ValidateTransferWrites();
        ValidateCashTransferWrites();
        ValidateCommissionWrites();
        ValidateStockThresholdWrites();
        ValidateElectronicDocumentWrites();
        ValidateSupplierUblWrites();
        ValidateTenantWrites();
        var automaticSavepoints = Database.AutoSavepointsEnabled;
        Database.AutoSavepointsEnabled = false;
        try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false); }
        finally { Database.AutoSavepointsEnabled = automaticSavepoints; }
    }

    private void ValidateLicenseHistory()
    {
        if (ChangeTracker.Entries<LicenseChange>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("License change history is append-only.");
        }
    }

    private void ValidateNotificationHistory()
    {
        if (ChangeTracker.Entries<Notification>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted) ||
            ChangeTracker.Entries<NotificationReadState>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Notifications and membership read history are append-only.");
    }

    private void ValidateAuditHistory()
    {
        if (ChangeTracker.Entries<AuditLog>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Audit history is append-only.");
    }

    private void ValidateStockHistory()
    {
        if (ChangeTracker.Entries<StockMovement>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Stock movement history is append-only.");
    }

    private void ValidateImportHistory()
    {
        if (ChangeTracker.Entries<ImportRowResult>().Any(value => value.State is EntityState.Modified or EntityState.Deleted) ||
            ChangeTracker.Entries<ImportJob>().Any(value => value.State == EntityState.Deleted ||
                (value.State == EntityState.Modified && value.Property(job => job.Status).OriginalValue != ImportJobStatus.Processing)))
            throw new InvalidOperationException("Import outcomes and finished jobs preserve their history.");
        var completed = ChangeTracker.Entries<ImportJob>()
            .Where(value => value.State == EntityState.Modified && value.Entity.Status == ImportJobStatus.Completed)
            .Select(value => value.Entity).ToArray();
        var summaries = ChangeTracker.Entries<AuditLog>().Where(value => value.State == EntityState.Added &&
            value.Entity.Action == AuditAction.CatalogProductsImported).Select(value => value.Entity).ToArray();
        if ((completed.Length > 0 || summaries.Length > 0) && (Database.CurrentTransaction is null ||
            completed.Any(job => summaries.Count(audit => audit.EntityId == job.Id && audit.TenantId == job.TenantId &&
                audit.ActorId == job.ActorId) != 1) ||
            summaries.Any(audit => !completed.Any(job => job.Id == audit.EntityId && job.TenantId == audit.TenantId))))
            throw new InvalidOperationException("Import completion and its single summary audit require one transaction.");

        var interrupted = ChangeTracker.Entries<AuditLog>().Where(value => value.State == EntityState.Added &&
            value.Entity.Action == AuditAction.CatalogProductImportInterrupted).Select(value => value.Entity).ToArray();
        if (InterruptedImportRecovery is null && interrupted.Length == 0) return;
        if (InterruptedImportRecovery is not { } recovery || Database.CurrentTransaction is null || interrupted.Length != 1)
            throw new InvalidOperationException("Interrupted import recovery requires its single audit in the same transaction.");
        var failed = ChangeTracker.Entries<ImportJob>().SingleOrDefault(value => value.State == EntityState.Modified && value.Entity.Id == recovery.JobId);
        var audit = interrupted[0];
        if (failed is null || failed.Entity.Status != ImportJobStatus.Failed || failed.Entity.CompletedAt != audit.OccurredAt ||
            failed.Entity.TenantId != audit.TenantId || audit.EntityId != recovery.JobId || audit.ActorId != recovery.ActorId ||
            failed.Properties.Any(value => value.IsModified && value.Metadata.Name is not
                (nameof(ImportJob.Status) or nameof(ImportJob.CompletedAt) or nameof(ImportJob.ValidRows) or nameof(ImportJob.ImportedRows) or nameof(ImportJob.InvalidRows))))
            throw new InvalidOperationException("The interrupted import audit must match the failed job and recovery actor.");
        using var before = JsonDocument.Parse(audit.BeforeJson ?? "{}");
        using var after = JsonDocument.Parse(audit.AfterJson ?? "{}");
        if (before.RootElement.GetProperty("status").GetString() != "processing" || after.RootElement.GetProperty("status").GetString() != "failed" ||
            after.RootElement.GetProperty("totalRows").GetInt32() != failed.Entity.TotalRows ||
            after.RootElement.GetProperty("importedRows").GetInt32() != failed.Entity.ImportedRows ||
            after.RootElement.GetProperty("invalidRows").GetInt32() != failed.Entity.InvalidRows)
            throw new InvalidOperationException("Interrupted import audit must describe its terminal counters.");
    }

    private void ValidateCashWrites()
    {
        foreach (var entry in ChangeTracker.Entries<CashSession>())
        {
            if (entry.State == EntityState.Deleted || (entry.State == EntityState.Modified &&
                (entry.Property(session => session.Status).OriginalValue != CashSessionStatus.Open || entry.Entity.Status != CashSessionStatus.Closed ||
                    entry.Properties.Any(property => property.IsModified && property.Metadata.Name is not
                        (nameof(CashSession.Status) or nameof(CashSession.ClosedAt) or nameof(CashSession.ClosedByActorId) or nameof(CashSession.CountedCashAmount) or nameof(CashSession.ExpectedCashAmount) or nameof(CashSession.CashDifference))))))
                throw new InvalidOperationException("Cash opening ownership/history and closed reconciliation are immutable; only Open -> Closed is permitted.");
        }
        var sessions = ChangeTracker.Entries<CashSession>().Where(value => value.State == EntityState.Added).Select(value => value.Entity).ToArray();
        var audits = ChangeTracker.Entries<AuditLog>().Where(value => value.State == EntityState.Added &&
            value.Entity.Action == AuditAction.CashSessionOpened).Select(value => value.Entity).ToArray();
        if ((sessions.Length > 0 || audits.Length > 0) && (Database.CurrentTransaction is null ||
            sessions.Any(session => session.Status != CashSessionStatus.Open || session.ClosedAt.HasValue || session.ClosedByActorId.HasValue || session.CountedCashAmount.HasValue ||
                session.ExpectedCashAmount.HasValue || session.CashDifference.HasValue || audits.Count(audit =>
                audit.EntityId == session.Id && audit.TenantId == session.TenantId && audit.ActorId == session.OpenedByActorId &&
                audit.OccurredAt == session.OpenedAt) != 1) ||
            audits.Any(audit => !sessions.Any(session => session.Id == audit.EntityId && session.TenantId == audit.TenantId &&
                session.OpenedByActorId == audit.ActorId && session.OpenedAt == audit.OccurredAt))))
            throw new InvalidOperationException("Cash opening and its single matching audit require one transaction.");
        var closed = ChangeTracker.Entries<CashSession>().Where(entry => entry.State == EntityState.Modified && entry.Entity.Status == CashSessionStatus.Closed).Select(entry => entry.Entity).ToArray();
        var closingAudits = ChangeTracker.Entries<AuditLog>().Where(entry => entry.State == EntityState.Added && entry.Entity.Action == AuditAction.CashSessionClosed).Select(entry => entry.Entity).ToArray();
        if ((closed.Length > 0 || closingAudits.Length > 0) && (Database.CurrentTransaction is null ||
            closingAudits.Any(audit => !closed.Any(session => session.Id == audit.EntityId && session.TenantId == audit.TenantId))))
            throw new InvalidOperationException("Cash close and audit require one explicit transaction.");
        foreach (var session in closed)
        {
            session.ValidateClosed();
            var own = closingAudits.Where(audit => audit.EntityId == session.Id && audit.TenantId == session.TenantId).ToArray();
            if (own.Length != 1 || own[0].ActorId != session.ClosedByActorId || own[0].OccurredAt != session.ClosedAt)
                throw new InvalidOperationException("Cash close requires exactly one audit matching actor and time.");
        }
    }

    private void ValidateSaleWrites()
    {
        var sales = ChangeTracker.Entries<Sale>().Where(value => value.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        var lines = ChangeTracker.Entries<SaleLine>().Where(value => value.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if ((sales.Length != 0 || lines.Length != 0) && Database.CurrentTransaction is null)
            throw new InvalidOperationException("Sale writes require an explicit transaction.");
        foreach (var entry in sales)
        {
            if (entry.State == EntityState.Deleted || (entry.State == EntityState.Added &&
                (entry.Entity.Status != SaleStatus.Draft || entry.Entity.ConfirmedAt.HasValue || entry.Entity.VoidedAt.HasValue || entry.Entity.VoidedByActorId.HasValue || entry.Entity.VoidReason is not null)))
                throw new InvalidOperationException("Sales must start as drafts and preserve history.");
            if (entry.State != EntityState.Modified) continue;
            var original = entry.Property(sale => sale.Status).OriginalValue;
            var transitionAllowed = original switch
            {
                SaleStatus.Draft => entry.Entity.Status is SaleStatus.Draft or SaleStatus.Confirmed,
                SaleStatus.Confirmed => entry.Entity.Status == SaleStatus.Voided,
                _ => false,
            };
            if (!transitionAllowed || entry.Property(sale => sale.BranchId).IsModified || entry.Property(sale => sale.SellerMembershipId).IsModified ||
                entry.Property(sale => sale.CashSessionId).IsModified || (original == SaleStatus.Confirmed && entry.Properties.Any(property => property.IsModified &&
                    property.Metadata.Name is not (nameof(Sale.Status) or nameof(Sale.UpdatedAt) or nameof(Sale.VoidedAt) or nameof(Sale.VoidedByActorId) or nameof(Sale.VoidReason)))))
                throw new InvalidOperationException("Only the void transition may change confirmed history; ownership and snapshots are immutable.");
        }
        if (lines.Any(line => !ChangeTracker.Entries<Sale>().Any(parent => parent.Entity.Id == line.Entity.SaleId &&
            parent.Entity.TenantId == line.Entity.TenantId && parent.Entity.Status == SaleStatus.Draft)))
            throw new InvalidOperationException("Line writes require their tracked draft; confirmed lines are immutable.");
        if (ChangeTracker.Entries<SalePayment>().Any(value => value.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Payments preserve their confirmation history.");
        if (ChangeTracker.Entries<SalePaymentReversal>().Any(value => value.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Payment reversals are append-only.");
    }

    private void ValidateSaleConfirmations()
    {
        var sales = ChangeTracker.Entries<Sale>().Where(entry => entry.State == EntityState.Modified &&
            entry.Property(sale => sale.Status).OriginalValue == SaleStatus.Draft && entry.Entity.Status == SaleStatus.Confirmed).Select(entry => entry.Entity).ToArray();
        var payments = ChangeTracker.Entries<SalePayment>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity).ToArray();
        var movements = ChangeTracker.Entries<StockMovement>().Where(entry => entry.State == EntityState.Added && entry.Entity.MovementType == StockMovementType.Sale)
            .Select(entry => entry.Entity).ToArray();
        var audits = ChangeTracker.Entries<AuditLog>().Where(entry => entry.State == EntityState.Added && entry.Entity.Action == AuditAction.SaleConfirmed)
            .Select(entry => entry.Entity).ToArray();
        if (sales.Length + payments.Length + movements.Length + audits.Length == 0) return;
        if (Database.CurrentTransaction is null || payments.Any(payment => !sales.Any(sale => sale.Id == payment.SaleId && sale.TenantId == payment.TenantId)) ||
            movements.Any(movement => !sales.Any(sale => sale.TenantId == movement.TenantId && sale.BranchId == movement.BranchId &&
                sale.Lines.Any(line => line.Id == movement.SourceSaleLineId && line.BusinessProductId == movement.BusinessProductId))) ||
            audits.Any(audit => !sales.Any(sale => sale.Id == audit.EntityId && sale.TenantId == audit.TenantId)))
            throw new InvalidOperationException("Sale payments, consumptions and audit require their tracked confirmation transaction.");
        foreach (var sale in sales)
        {
            var ownPayments = payments.Where(payment => payment.SaleId == sale.Id && payment.TenantId == sale.TenantId).ToArray();
            try { sale.ValidateForCheckout(); sale.ValidatePayments(ownPayments); }
            catch (Exception error) when (error is ArgumentException or ArithmeticException)
            { throw new InvalidOperationException("Confirmation must preserve valid snapshots and exact payments.", error); }
            var ownAudits = audits.Where(audit => audit.EntityId == sale.Id && audit.TenantId == sale.TenantId).ToArray();
            if (ownAudits.Length != 1 || ownAudits[0].OccurredAt != sale.ConfirmedAt)
                throw new InvalidOperationException("A confirmation requires its single matching audit.");
            foreach (var line in sale.Lines)
            {
                var consumed = 0m;
                foreach (var movement in movements.Where(movement => movement.SourceSaleLineId == line.Id && movement.TenantId == sale.TenantId))
                {
                    if (movement.QuantityDeltaBase >= 0 || movement.SourcePurchaseLineId.HasValue || movement.ReversesStockMovementId.HasValue || movement.Reason is not null ||
                        movement.ActorId != ownAudits[0].ActorId || movement.OccurredAt != sale.ConfirmedAt)
                        throw new InvalidOperationException("Sale consumptions must match the confirmation actor/time.");
                    consumed = StockQuantity.Add(consumed, -movement.QuantityDeltaBase);
                }
                if (consumed != line.BaseQuantity) throw new InvalidOperationException("Each confirmed line requires its exact full stock consumption.");
            }
        }
    }

    private void ValidateSaleVoids()
    {
        var sales = ChangeTracker.Entries<Sale>().Where(entry => entry.State == EntityState.Modified &&
            entry.Property(sale => sale.Status).OriginalValue == SaleStatus.Confirmed && entry.Entity.Status == SaleStatus.Voided).Select(entry => entry.Entity).ToArray();
        var payments = ChangeTracker.Entries<SalePaymentReversal>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity).ToArray();
        var movements = ChangeTracker.Entries<StockMovement>().Where(entry => entry.State == EntityState.Added && entry.Entity.MovementType == StockMovementType.SaleReversal)
            .Select(entry => entry.Entity).ToArray();
        var audits = ChangeTracker.Entries<AuditLog>().Where(entry => entry.State == EntityState.Added && entry.Entity.Action == AuditAction.SaleVoided).Select(entry => entry.Entity).ToArray();
        if (sales.Length + payments.Length + movements.Length + audits.Length == 0) return;
        if (Database.CurrentTransaction is null || payments.Any(payment => !sales.Any(sale => sale.Id == payment.SaleId && sale.TenantId == payment.TenantId)) ||
            movements.Any(movement => !sales.Any(sale => sale.TenantId == movement.TenantId && sale.BranchId == movement.BranchId && sale.Lines.Any(line => line.Id == movement.SourceSaleLineId))) ||
            audits.Any(audit => !sales.Any(sale => sale.Id == audit.EntityId && sale.TenantId == audit.TenantId)))
            throw new InvalidOperationException("Reversals and audit require their tracked sale void in one transaction.");
        foreach (var sale in sales)
        {
            var originals = ChangeTracker.Entries<SalePayment>().Where(entry => entry.State == EntityState.Unchanged && entry.Entity.TenantId == sale.TenantId && entry.Entity.SaleId == sale.Id)
                .Select(entry => entry.Entity).ToArray();
            var lineIds = sale.Lines.Select(line => line.Id).ToArray();
            var consumptions = ChangeTracker.Entries<StockMovement>().Where(entry => entry.State == EntityState.Unchanged && entry.Entity.TenantId == sale.TenantId &&
                entry.Entity.MovementType == StockMovementType.Sale && entry.Entity.SourceSaleLineId.HasValue && lineIds.Contains(entry.Entity.SourceSaleLineId.Value)).Select(entry => entry.Entity).ToArray();
            try
            {
                SaleVoidHistory.ValidateReversals(sale, originals, consumptions, payments.Where(payment => payment.SaleId == sale.Id && payment.TenantId == sale.TenantId).ToArray(),
                    movements.Where(movement => movement.TenantId == sale.TenantId && movement.SourceSaleLineId.HasValue && lineIds.Contains(movement.SourceSaleLineId.Value)).ToArray());
            }
            catch (Exception error) when (error is ArgumentException or ArithmeticException or InvalidOperationException)
            { throw new InvalidOperationException("Void must exactly compensate all original effects.", error); }
            var ownAudits = audits.Where(audit => audit.EntityId == sale.Id && audit.TenantId == sale.TenantId).ToArray();
            if (ownAudits.Length != 1 || ownAudits[0].ActorId != sale.VoidedByActorId || ownAudits[0].OccurredAt != sale.VoidedAt)
                throw new InvalidOperationException("Void requires its single matching audit.");
        }
    }

    private void ValidateStockBalances()
    {
        if (ChangeTracker.Entries<InventoryOpening>().Any(e => e.State is EntityState.Modified or EntityState.Deleted) ||
            ChangeTracker.Entries<InventoryOpeningLine>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Opening documents and lines are immutable.");
        if (ChangeTracker.Entries<InventoryLot>().Any(e => e.State == EntityState.Deleted || (e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(InventoryLot.QuantityAvailableBase) &&
                !(_purchaseReservationWrite && p.Metadata.Name == nameof(InventoryLot.ReservedQuantityBase))))))
            throw new InvalidOperationException("Lot ownership, provenance and receipt snapshots are immutable.");
        if (ChangeTracker.Entries<PurchaseTransferReservation>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted ||
            entry.State == EntityState.Added && !_purchaseReservationWrite))
            throw new InvalidOperationException("Purchase transfer reservations are append-only.");
        var movements = ChangeTracker.Entries<StockMovement>().Where(value => value.State == EntityState.Added).Select(value => value.Entity).ToArray();
        var lots = ChangeTracker.Entries<InventoryLot>().Where(value => value.State != EntityState.Detached).ToArray();
        var changed = lots.Where(value => value.State == EntityState.Added || value.Property(lot => lot.QuantityAvailableBase).IsModified).ToArray();
        if (movements.Length == 0 && changed.Length == 0) return;
        if (Database.CurrentTransaction is null) throw new InvalidOperationException("Balance and movement writes require one explicit transaction.");
        foreach (var movement in movements)
        {
            if (!lots.Any(value => value.Entity.Id == movement.InventoryLotId))
                throw new InvalidOperationException("A movement requires its tracked lot balance.");
        }
        foreach (var entry in lots.Where(value => changed.Contains(value) || movements.Any(movement => movement.InventoryLotId == value.Entity.Id)))
        {
            var lot = entry.Entity;
            var expected = entry.State == EntityState.Added ? 0m : entry.Property(value => value.QuantityAvailableBase).OriginalValue;
            var receipts = movements.Where(value => value.InventoryLotId == lot.Id).ToArray();
            foreach (var movement in receipts)
            {
                if (movement.TenantId != lot.TenantId || movement.BranchId != lot.BranchId || movement.BusinessProductId != lot.BusinessProductId ||
                    (movement.MovementType == StockMovementType.PurchaseReceipt && movement.SourcePurchaseLineId != lot.SourcePurchaseLineId) ||
                    (movement.MovementType == StockMovementType.Opening && (!lot.SourceOpeningLineId.HasValue || lot.SourceTransferLotAllocationId.HasValue || entry.State != EntityState.Added)) ||
                    (movement.MovementType == StockMovementType.Intake && (!lot.SourceIntakeLineId.HasValue || lot.SourceTransferLotAllocationId.HasValue || entry.State != EntityState.Added)))
                    throw new InvalidOperationException("Movement ownership must match the lot.");
                expected = StockQuantity.Add(expected, movement.QuantityDeltaBase);
            }
            if (receipts.Length == 0 || lot.QuantityAvailableBase != expected || expected < 0)
                throw new InvalidOperationException("Every balance change requires its matching movement delta.");
        }
    }

    internal void AddAudit(AuditLog audit, Guid tenantId, AuditAction action, Guid entityId)
    {
        ValidateAudit(audit, tenantId, action, entityId);
        AuditLogs.Add(audit);
    }

    internal void ValidateAudit(AuditLog audit, Guid tenantId, AuditAction action, Guid entityId)
    {
        SelectTenant(tenantId);
        if (audit.TenantId != tenantId || audit.Action != action || audit.EntityId != entityId)
            throw new InvalidOperationException("Audit metadata must match the business mutation.");
    }

    private bool _purchaseReservationWrite;
    internal async Task SavePurchaseReservationsAsync(CancellationToken token)
    {
        if (Database.CurrentTransaction is null || _purchaseReservationWrite)
            throw new InvalidOperationException("Reservation changes require their transaction.");
        _purchaseReservationWrite = true;
        try { await SaveAuditedChangesAsync(token).ConfigureAwait(false); }
        finally { _purchaseReservationWrite = false; }
    }

    internal async Task SaveAuditedChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A failed operation must not leave staged audit/business entries for a later SaveChanges.
            // Provisioning callers also dispose their outer transaction, rolling back bulk statements.
            ChangeTracker.Clear();
            throw;
        }
    }

    private void ValidateTenantWrites()
    {
        ValidateInvitationWrites();
        if (ChangeTracker.Entries<OperationReceiptRow>().Any(e => e.State is EntityState.Modified or EntityState.Deleted || e.State == EntityState.Added && !RecoverableWriteActive && PendingImportReceipt != e.Entity))
            throw new InvalidOperationException("Operation receipts are append-only and require their coordinator.");
        foreach (var entry in ChangeTracker.Entries().Where(value => value.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (_officialRefreshWrites != 0)
            {
                var append = entry.State == EntityState.Added && entry.Entity is OfficialCatalogVersionHistory or OfficialCatalogPlatformAudit;
                var review = _officialRefreshWrites == 1 && entry.Entity is OfficialCatalogRefresh && entry.State is EntityState.Added or EntityState.Modified;
                var apply = _officialRefreshWrites == 2 && entry.Entity is OfficialCatalogRefresh && entry.State == EntityState.Modified &&
                    entry.Properties.Where(property => property.IsModified).All(property => property.Metadata.Name is
                        nameof(OfficialCatalogRefresh.Status) or nameof(OfficialCatalogRefresh.Version) or nameof(OfficialCatalogRefresh.AppliedProductVersion) or
                        nameof(OfficialCatalogRefresh.AppliedByActorId) or nameof(OfficialCatalogRefresh.AppliedAtUtc));
                var metadata = _officialRefreshWrites == 2 && entry.Entity is GlobalProduct && entry.State == EntityState.Modified &&
                    entry.Properties.Where(property => property.IsModified).All(property => property.Metadata.Name is
                        nameof(GlobalProduct.Name) or nameof(GlobalProduct.BrandOrLaboratory) or nameof(GlobalProduct.CategoryId));
                if (!append && !review && !apply && !metadata) throw new InvalidOperationException("Official refresh cannot change staging, clinical data or commercial records.");
                continue;
            }
            if (entry.Entity is OfficialCatalogRefresh or OfficialCatalogVersionHistory)
                throw new InvalidOperationException("Official refresh writes require the dedicated platform boundary.");
            if (entry.Entity is OfficialCatalogImportBatch or OfficialCatalogStagingRow)
            {
                if (!_officialCatalogWrites || entry.State == EntityState.Deleted || entry.Entity is OfficialCatalogStagingRow && entry.State == EntityState.Modified)
                    throw new InvalidOperationException("Official staging writes require the dedicated platform import boundary; source history is immutable.");
            }
            else if (_officialCatalogWrites) throw new InvalidOperationException("The staging boundary cannot modify commercial or published catalog data.");
            if (entry.Entity is OfficialCatalogCuration or OfficialCatalogRevision or OfficialCatalogPublication or OfficialCatalogPlatformAudit)
            {
                if (_officialCurationWrites == 0 || entry.State == EntityState.Deleted ||
                    entry.Entity is not OfficialCatalogCuration && entry.State != EntityState.Added ||
                    _officialCurationWrites == 1 && entry.Entity is OfficialCatalogPublication)
                    throw new InvalidOperationException("Curation requires a dedicated platform boundary and append-only history.");
            }
            else if (_officialCurationWrites != 0 && !(_officialCurationWrites == 2 && entry.State == EntityState.Added &&
                entry.Entity is GlobalProduct or MedicineProfile or MedicineData))
                throw new InvalidOperationException("Catalog curation cannot modify staging, commercial data or existing global products.");
            Guid? tenantId = entry.Entity switch
            {
                OperationReceiptRow value => value.TenantId,
                License value => value.TenantId,
                Notification value => value.TenantId,
                SyncDevice value => value.TenantId,
                SyncEvent value => value.TenantId,
                BranchCatalogSyncState value => value.TenantId,
                BranchCatalogChange value => value.TenantId,
                OfflineSaleConflict value => value.TenantId,
                NotificationReadState value => value.TenantId,
                LicenseChange value => value.TenantId,
                LegalEntity value => value.TenantId,
                Branch value => value.TenantId,
                Membership value => value.TenantId,
                EmployeeInvitation value => value.TenantId,
                InitialOwnerInvitation value => value.TenantId,
                MembershipBranch value => value.TenantId,
                WorkSchedule value => value.TenantId,
                AuditLog value => value.TenantId,
                CashSession value => value.TenantId,
                CashTransfer value => value.TenantId,
                Sale value => value.TenantId,
                SaleLine value => value.TenantId,
                SalePayment value => value.TenantId,
                SalePaymentReversal value => value.TenantId,
                TenantCommissionSettings value => value.TenantId,
                CommissionRule value => value.TenantId,
                CommissionEntry value => value.TenantId,
                BusinessProduct value => value.TenantId,
                SupplierUblImport value => value.TenantId,
                SupplierUblImportLine value => value.TenantId,
                SupplierUblPurchaseLineLink value => value.TenantId,
                Supplier value => value.TenantId,
                Purchase value => value.TenantId,
                PurchasePayment value => value.TenantId,
                PurchaseLine value => value.TenantId,
                InventoryOpening value => value.TenantId,
                InventoryOpeningLine value => value.TenantId,
                InventoryLot value => value.TenantId,
                BranchProductStockThreshold value => value.TenantId,
                StockMovement value => value.TenantId,
                Transfer value => value.TenantId,
                TransferLine value => value.TenantId,
                TransferEvent value => value.TenantId,
                PurchaseTransferReservation value => value.TenantId,
                TransferLotAllocation value => value.TenantId,
                ProductUnit value => value.TenantId,
                ImportJob value => value.TenantId,
                ElectronicDocument value => value.TenantId,
                ElectronicDocumentSeries value => value.TenantId,
                ElectronicDocumentAttempt value => value.TenantId,
                ImportRowResult value => value.TenantId,
                _ => null,
            };
            if (!tenantId.HasValue)
                continue;
            if (!SelectedTenantId.HasValue || tenantId != SelectedTenantId ||
                (entry.State != EntityState.Added && entry.Property("TenantId").OriginalValue is Guid original && original != SelectedTenantId))
                throw new InvalidOperationException("Private writes must belong to the selected tenant; tenant ownership is immutable.");
        }
        // Table-split medicine columns are private when their owner is a BusinessProduct.
        // An owned-only mutation must still validate both original and current owner tenant.
        foreach (var entry in ChangeTracker.Entries<MedicineData>().Where(value => value.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var ownership = entry.Metadata.FindOwnership()!;
            if (ownership.PrincipalEntityType.ClrType != typeof(BusinessProduct))
                continue;
            var ownerId = (Guid)entry.Property(ownership.Properties[0].Name).CurrentValue!;
            var owner = ChangeTracker.Entries<BusinessProduct>().SingleOrDefault(value => value.Entity.Id == ownerId);
            if (owner is null || !SelectedTenantId.HasValue || owner.Entity.TenantId != SelectedTenantId ||
                owner.Property(value => value.TenantId).OriginalValue != SelectedTenantId)
                throw new InvalidOperationException("Private medicine data must belong to the selected tenant.");
        }
    }
}
