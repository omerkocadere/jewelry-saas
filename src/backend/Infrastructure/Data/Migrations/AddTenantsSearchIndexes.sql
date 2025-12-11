-- Migration: Add optimized indexes for Tenants search queries
-- Purpose: Improve performance for GetAllTenants filtering and sorting
USE KuyumSmart;

GO
-- ============================================================
-- Index 1: Covering index for IsActive filter + sort by Created
-- Includes Name and ContactEmail for LIKE searches without key lookup
-- ============================================================
CREATE NONCLUSTERED INDEX IX_Tenants_IsActive_Created_Includes ON dbo.Tenants (IsActive ASC, Created DESC) INCLUDE (Name, ContactEmail, Description, ContactPhone, IsDeleted)
WITH      (
          FILLFACTOR = 90, -- Leave 10% space for updates
          SORT_IN_TEMPDB = OFF,
          ONLINE = OFF,
          ALLOW_ROW_LOCKS = ON,
          ALLOW_PAGE_LOCKS = ON
          );

GO
-- ============================================================
-- Index 2: Covering index for default sort (Created DESC)
-- Useful when no IsActive filter is applied
-- ============================================================
CREATE NONCLUSTERED INDEX IX_Tenants_Created_Includes ON dbo.Tenants (Created DESC, IsDeleted ASC) INCLUDE (Name, ContactEmail, IsActive, Description, ContactPhone)
WITH      (FILLFACTOR = 90, SORT_IN_TEMPDB = OFF, ONLINE = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON);

GO
-- ============================================================
-- Index 3: Optimize Name searches (most common search)
-- Supports LIKE 'prefix%' efficiently
-- ============================================================
CREATE NONCLUSTERED INDEX IX_Tenants_Name_Includes ON dbo.Tenants (Name ASC, IsDeleted ASC) INCLUDE (IsActive, ContactEmail, Description, ContactPhone, Created)
WITH      (FILLFACTOR = 90, SORT_IN_TEMPDB = OFF, ONLINE = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON);

GO
-- ============================================================
-- OPTIONAL: For large datasets (1M+ rows), consider Full-Text Search
-- Uncomment if SearchTerm performance becomes an issue
-- ============================================================
-- CREATE FULLTEXT CATALOG TenantsCatalog AS DEFAULT;
-- GO
-- 
-- CREATE FULLTEXT INDEX ON dbo.Tenants (Name, ContactEmail, Description)
-- KEY INDEX PK_Tenants
-- ON TenantsCatalog
-- WITH CHANGE_TRACKING AUTO;
-- GO
-- ============================================================
-- Performance Notes:
-- ============================================================
-- 1. LIKE '%term%' (contains) cannot use indexes efficiently
--    - For small datasets (<100K), index scan is acceptable
--    - For large datasets, consider Full-Text Search above
-- 
-- 2. LIKE 'term%' (starts with) uses indexes efficiently
--    - Consider changing UI to prefix search if performance is critical
-- 
-- 3. Covering indexes eliminate key lookups
--    - Query returns all needed columns from index
--    - Faster than index seek + key lookup pattern
-- 
-- 4. IsActive is highly selective (usually 90%+ active)
--    - Including it in index reduces rows scanned
-- 
-- 5. Created DESC is default sort
--    - Most queries will use this sort order
--    - Index stores data in this order for fast retrieval
-- ============================================================
-- Verify indexes created
SELECT    i.name AS IndexName,
          i.type_desc AS IndexType,
          CAST(ROUND(SUM(ps.used_page_count) * 8 / 1024.0, 2) AS DECIMAL(10, 2)) AS IndexSizeMB,
          i.fill_factor AS FillFactor
FROM      sys.indexes i
INNER     JOIN sys.dm_db_partition_stats ps ON i.object_id = ps.object_id
AND       i.index_id = ps.index_id
WHERE     i.object_id = OBJECT_ID ('dbo.Tenants')
AND       i.name LIKE 'IX_Tenants_%'
GROUP BY  i.name,
          i.type_desc,
          i.fill_factor
ORDER BY  i.name;

GO