using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The index audit (#239, spec §9.5). Six indexes go: five that a key already leading with <c>TenantId</c> makes
    /// redundant, and one no statement can read. <c>IX_TrackedOrders_TenantId_CustomerKey</c> gains <c>Number</c>, so
    /// the duplicate rule reads its orders from that index alone. Index changes only.
    /// </summary>
    /// <remarks>
    /// <para>A drop meets all five conditions: (1) no code reader; (2) 0 reads in PROD's Query Store plans, the 30 days
    /// to 2026-10-29 (<c>tools/index-usage</c>), statistics updates (StatMan) not counted as reads; (3) not unique;
    /// (4) not pinned by name in code or tests; (5) not the index of a foreign key whose parent the code hard-deletes.
    /// Replays ran on KuyumSmartTest: a statement's logical reads before, and after a <c>DROP INDEX</c> inside a
    /// transaction that was rolled back.</para>
    /// <code>
    /// Index                                                  1 2              3 4 5 Verdict
    /// IX_AiStudioInspirationFavorites_TenantId               ✓ 0              ✓ ✓ ✓ drop: PK (TenantId, InspirationId)
    /// IX_CounterpartyTags_TenantId                           ✓ 0              ✓ ✓ ✓ drop: AK (TenantId, Id)
    /// IX_ProductCodeCounters_TenantId                        ✓ not on PROD    ✓ ✓ ✓ drop: PK (TenantId, CategoryId)
    /// IX_SaleDocumentCounters_TenantId                       ✓ not on PROD    ✓ ✓ ✓ drop: PK (TenantId, Year)
    /// IX_TrackedOrderCounters_TenantId                       ✓ not on PROD    ✓ ✓ ✓ drop: PK (TenantId)
    /// IX_AiStudioAssetEvents_EventType_CreativeDirectionKey  ✓ 0              ✓ ✓ ✓ drop: nothing filters EventType;
    ///                                                                         the stats query replays 14→14, 2→2
    /// IX_TrackedOrders_TenantId_CustomerKey                  ✗ 3,240 reads    ✓ ✓ ✓ keep, INCLUDE Number: the 5,000,
    ///     20,000 and 80,000-order tenants of DuplicatePlanStabilityTests read 705→692, 2,922→2,882, 13,839→13,520
    ///     pages under their own plans, and 1.96×, 1.00×, 0.92× of that under other tenants' plans
    /// </code>
    /// <para>The convention no longer adds <c>IsDeleted</c> indexes, and all twelve stay, declared in their
    /// configurations. Seven because a statement reads more without them (replay: Tenants 2→3, AiStudioAssets 6→332
    /// for a tenant and 2→332 for the platform, Products 17→80, Stores 2→3, AspNetUsers 2→6, AiStudioInspirations
    /// 2→45, Vaults 2→3). Five wait for the audit 30 days after release: Counterparties, CurrentAccounts and
    /// TransferRequests, whose tenant counts can intersect them with a TenantId index now that the filter is an
    /// equality; CounterpartyNotes and CounterpartyTags, renamed on 2026-10-08, whose earlier PROD plans carry the
    /// old names.</para>
    /// <para>Judged 30 days after release, for want of PROD history (created or re-keyed by Task 8, on a table Task 8
    /// put under the tenant filter, led by <c>TenantId</c> and so newly seekable, created after 2026-09-27, or renamed
    /// since). Six of them have a code reader and only StatMan reads on PROD: Products_TenantId_CreatedBy,
    /// _TenantId_LastModified, _TenantId_LastModifiedBy, _TenantId_MeasurementValue, _TenantId_StoreId and
    /// SaleDocuments_TenantId_CounterpartyId_OccurredAt. All IX_: AiStudioAssetEvents_TenantId; AiStudioJobs_TenantId;
    /// AspNetUsers_TenantId, _TenantId_StoreId; Counterparties_IsDeleted, _TenantId_Created, _TenantId_FullName;
    /// CounterpartyMeasurements_TenantId; CounterpartyNotes_CounterpartyId_Created, _IsDeleted, _TenantId;
    /// CounterpartySpecialDates_CounterpartyId_Kind, _TenantId_Month_Day; CounterpartyTagLinks_CounterpartyTagId,
    /// _TenantId_CounterpartyId, _TenantId_CounterpartyTagId; CounterpartyTags_IsDeleted;
    /// CurrentAccountBalances_TenantId; CurrentAccountEntries_IdentityVerificationId, _TenantId, _VaultId;
    /// CurrentAccounts_IsDeleted, _TenantId; FreezeListMatches_CounterpartyId, _TenantId_Status_Created;
    /// FreezeListScreenings_CounterpartyId, _TenantId_CounterpartyId_ScreenedAt, _VersionId;
    /// FreezeListStatuses_LastRescannedVersionId; IdentityVerifications_CounterpartyId,
    /// _TenantId_CounterpartyId_VerifiedAt; InventoryStockDetails_ProductId, _TenantId_InventoryStockId;
    /// InventoryStockParticipants_TenantId_InventoryStockId, _UserId;
    /// InventoryStockProductSnapshots_TenantId_InventoryStockId; InventoryStocks_TenantId_Created,
    /// _TenantId_StoreId_Created; Invoices_TenantId_InvoiceNumberReversed, _TenantId_IssuedAt,
    /// _TenantId_LiveNotRecorded, _TenantId_Mode_AttemptedAt, _TenantId_Mode_UnhandledClosures;
    /// OrderCatalogProductGroups_TenantId_GroupId, _TenantId_ProductId; OrderCatalogProducts_KindId;
    /// OrderProductGroups_KindId; PriceScreens_StoreId, _TenantId_StoreId; ProductImages_TenantId_ProductId;
    /// Products_TenantId_CreatedBy, _TenantId_LastModified, _TenantId_LastModifiedBy, _TenantId_MeasurementValue,
    /// _TenantId_StoreId; SaleDocumentItems_GoldCoinId, _TenantId_SaleDocumentId; SaleDocumentTenders_GoldCoinId,
    /// _SettlementVaultId, _TenantId_SaleDocumentId_TenderKind; SaleDocuments_CounterpartyId, _IdentityVerificationId,
    /// _TenantId_CounterpartyId_OccurredAt; StockPurchaseLines_TenantId_StockPurchaseId; StockPurchases_CounterpartyId,
    /// _StoreId, _TenantId_CounterpartyId, _TenantId_OccurredAt, _VaultId;
    /// SubscriptionPeriods_PeriodEnd_GracePeriodEnd, _TenantId_SubscriptionId;
    /// TrackedOrderCalls_TenantId_TrackedOrderId; TrackedOrderEvents_TenantId_TrackedOrderId;
    /// TransferRequestItems_ProductId, _TenantId_TransferRequestId; TransferRequests_IsDeleted, _TenantId_Created,
    /// _TenantId_SourceStoreId, _TenantId_TargetStoreId; VaultBalances_TenantId; VaultCountLines_TenantId;
    /// VaultCounts_TenantId; VaultMovements_TenantId, _VaultId_ActorId_OccurredAt_Id,
    /// _VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id; VaultTransactions_TenantId; VaultTransferItems_TenantId;
    /// VaultTransfers_TenantId; VaultUsers_TenantId_VaultId, _UserId; Vaults_TenantId_StoreId.</para>
    /// <para>Re-checked then too, read on PROD only under the old filter, whose readers may move to a TenantId-led or
    /// Task 8 index: AiStudioAssets_JobId; AiStudioJobs_Created; InventoryStockProductSnapshots_InventoryStockId_Kind;
    /// Invoices_SaleDocumentId; Payments_SubscriptionPeriodId; ProductImages_ProductId_DisplayOrder;
    /// Products_CategoryId, _Code, _Created, _LastModified, _StoreId, _TrashedAt; SaleDocumentItems_ProductId;
    /// SubscriptionPeriods_SubscriptionId_PeriodEnd; TrackedOrderLineChoices_Field_Value_TenantId;
    /// TrackedOrderLines_CatalogProductId, _ProductionStageId; TrackedOrders_CustomerId. That run also judges every
    /// other non-unique index its CSV shows unread.</para>
    /// <para>Kept this round whatever their reads: the indexes EF's foreign-key convention creates, since the fluent
    /// API has no per-key opt-out (IX_CreditTransactions_LotId and IX_TenantCoinRates_GoldCoinId meet the five
    /// otherwise). The route for the 30-day run is a ForeignKeyIndexConvention subclass whose CreateIndex returns null
    /// for the named foreign keys, put in place of the built-in one in ConfigureConventions.</para>
    /// </remarks>
    public partial class IndexAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_TrackedOrders_TenantId_CustomerKey", table: "TrackedOrders");

            migrationBuilder.DropIndex(name: "IX_TrackedOrderCounters_TenantId", table: "TrackedOrderCounters");

            migrationBuilder.DropIndex(name: "IX_SaleDocumentCounters_TenantId", table: "SaleDocumentCounters");

            migrationBuilder.DropIndex(name: "IX_ProductCodeCounters_TenantId", table: "ProductCodeCounters");

            migrationBuilder.DropIndex(name: "IX_CounterpartyTags_TenantId", table: "CounterpartyTags");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioInspirationFavorites_TenantId",
                table: "AiStudioInspirationFavorites"
            );

            migrationBuilder.DropIndex(
                name: "IX_AiStudioAssetEvents_EventType_CreativeDirectionKey",
                table: "AiStudioAssetEvents"
            );

            migrationBuilder
                .CreateIndex(
                    name: "IX_TrackedOrders_TenantId_CustomerKey",
                    table: "TrackedOrders",
                    columns: new[] { "TenantId", "CustomerKey" }
                )
                .Annotation(
                    "SqlServer:Include",
                    new[] { "Kind", "Status", "DuplicateDismissedAt", "OrderedAt", "Channel", "CustomerId", "Number" }
                );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_TrackedOrders_TenantId_CustomerKey", table: "TrackedOrders");

            migrationBuilder
                .CreateIndex(
                    name: "IX_TrackedOrders_TenantId_CustomerKey",
                    table: "TrackedOrders",
                    columns: new[] { "TenantId", "CustomerKey" }
                )
                .Annotation(
                    "SqlServer:Include",
                    new[] { "Kind", "Status", "DuplicateDismissedAt", "OrderedAt", "Channel", "CustomerId" }
                );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderCounters_TenantId",
                table: "TrackedOrderCounters",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentCounters_TenantId",
                table: "SaleDocumentCounters",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ProductCodeCounters_TenantId",
                table: "ProductCodeCounters",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyTags_TenantId",
                table: "CounterpartyTags",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioInspirationFavorites_TenantId",
                table: "AiStudioInspirationFavorites",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssetEvents_EventType_CreativeDirectionKey",
                table: "AiStudioAssetEvents",
                columns: new[] { "EventType", "CreativeDirectionKey" }
            );
        }
    }
}
