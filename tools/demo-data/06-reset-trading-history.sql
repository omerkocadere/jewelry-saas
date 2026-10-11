/*
    Bir tenant'in ALIM-SATIM GECMISINI siler: fisler, karlari ve faturalari, mal alislari,
    kasa islemleri ve hareketleri, cari hareketler ve bakiyeler. Tenant hic islem yapmamis gibi kalir.

    DOKUNULMAZ: urunler, urun gorselleri, musteriler ve cari hesaplari, AI Studio, magazalar, kasalar,
    kasa yetkileri, hasa donusum carpanlari (altin, gumus kulce, sarrafiye) ve gunun has
    fiyati, banka hesaplari, kart komisyonlari, abonelik, kullanicilar, kategoriler,
    envanter sayimlari, transfer talepleri.

    FISLE SATILMIS URUNLER RAFA DONER. Fisi silinmis bir urun "satildi" isaretli
    kalirsa vitrinde gorunmez ve hicbir fis onu aciklamaz - uygulamanin iptal akisinin
    yaptigi seyin (Product.ReturnToStock) aynisi burada elle yapiliyor.

    FISSIZ SATILMIS URUNLER SATILMIS KALIR. Bugun her satis bir fisle olur; fissiz satilmis
    parca, bu kural gelmeden once (hizli satis ya da duzenleme ekrani fis kesmeden satarken)
    satilmis isaretlenmistir. O satisin tek kaydi urunun kendi damgasidir ve bu script onu
    silmez. Rafa dondurseydi, gercekte satilmis bir parca vitrine geri dusurdu.

    CARI HESAPLAR KALIR, hareketleri ve bakiyeleri gider. Hesap musteriyle birlikte acilir
    (CreateCounterpartyCommand) ve kredi limitini tasir; tahsilat, ekstre ve limit ekranlari
    hesabi olmayan musteriyi "bulunamadi" diye reddeder. Musteri kalip hesabi gitseydi,
    reset sonrasi hicbir musteriye tahsilat girilemezdi.

    BILDIRIMLER DE GIDER. Hepsi silinen fis ve transferleri isaret ediyor; kalsalardi
    tiklandiginda hicbir yere gitmeyen satirlar olurlardi.

    IKI BARIYER: bu dosya hedef veritabanini ve tenant adini kendisi dogrular; onu
    calistiran run-*.ps1 .env'deki baglantiyi ayrica dogrular. Ikisi birden
    degistirilmedikce yanlis hedefe gidilemez. Tenant bu dosyada sabittir: runner
    tenant secmez, sectirseydi ekranda baska tenant sayilip burada 1 silinirdi.

    TEK TRANSACTION. Herhangi bir adim duserse hicbiri kalmaz.
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @TenantId int = 1;
DECLARE @ExpectedDb sysname = N'KuyumSmartTest';
DECLARE @ExpectedTenant nvarchar(200) = N'Goldman';

-- ── Bariyer 1: veritabani ───────────────────────────────────────────────────
IF DB_NAME() <> @ExpectedDb
BEGIN
    RAISERROR(N'DURDURULDU: bu script yalnizca %s uzerinde calisir, su an %s.', 16, 1, @ExpectedDb, @@SERVERNAME);
    RETURN;
END;

-- ── Bariyer 2: tenant ───────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM Tenants WHERE Id = @TenantId AND Name = @ExpectedTenant)
BEGIN
    RAISERROR(N'DURDURULDU: %d numarali tenant %s degil.', 16, 1, @TenantId, @ExpectedTenant);
    RETURN;
END;

BEGIN TRANSACTION;

-- ── Fisin sattigi parcalar ──────────────────────────────────────────────────
-- Fisler silinmeden once not edilir; asagida rafa yalnizca bunlar doner. Iptal
-- edilmis fisin parcasi iptal aninda zaten rafa donmustur, o yuzden sayilmaz.
DECLARE @SoldOnAFis TABLE (ProductId int PRIMARY KEY);
INSERT INTO @SoldOnAFis (ProductId)
SELECT DISTINCT i.ProductId
FROM SaleDocumentItems i
INNER JOIN SaleDocuments d ON d.Id = i.SaleDocumentId
WHERE d.TenantId = @TenantId AND d.CancelledAt IS NULL AND i.ProductId IS NOT NULL;

-- ── Fisler ──────────────────────────────────────────────────────────────────
-- Satirlarin kendi TenantId'si yok; belgeden gidiliyor.
DELETE p FROM SaleDocumentProfits p
    INNER JOIN SaleDocuments d ON d.Id = p.SaleDocumentId
    WHERE d.TenantId = @TenantId;

DELETE t FROM SaleDocumentTenders t
    INNER JOIN SaleDocuments d ON d.Id = t.SaleDocumentId
    WHERE d.TenantId = @TenantId;

DELETE i FROM SaleDocumentItems i
    INNER JOIN SaleDocuments d ON d.Id = i.SaleDocumentId
    WHERE d.TenantId = @TenantId;

-- Fisin faturasi fise bagli (FK); fisten once gider. ikas siparis faturalari (SaleDocumentId NULL)
-- fis gecmisi degildir ve kalir: silinirse o siparisler yeniden kesilmeye acik hale gelir.
-- Ayarlari (InvoicingSettings) kalir.
DELETE FROM Invoices WHERE TenantId = @TenantId AND SaleDocumentId IS NOT NULL;

DELETE FROM SaleDocuments WHERE TenantId = @TenantId;

-- Fis numarasi sayaci da sifirlanir; yoksa yeni tenant 2026-00024'ten baslar.
DELETE FROM SaleDocumentCounters WHERE TenantId = @TenantId;

-- ── Mal alislari ────────────────────────────────────────────────────────────
-- Tedarikciden agirlikla alinan mal: cekmeceye giren miktar ve cariye yazilan borc asagida
-- silinen kasa ve cari kayitlaridir; belgenin kendisi kalsaydi hicbir hareketi aciklamazdi.
DELETE l FROM StockPurchaseLines l
    INNER JOIN StockPurchases p ON p.Id = l.StockPurchaseId
    WHERE p.TenantId = @TenantId;
DELETE FROM StockPurchases WHERE TenantId = @TenantId;

-- ── Kasa ────────────────────────────────────────────────────────────────────
DELETE FROM VaultTransferItems WHERE TenantId = @TenantId;
DELETE FROM VaultTransfers     WHERE TenantId = @TenantId;
DELETE FROM VaultCountLines    WHERE TenantId = @TenantId;
DELETE FROM VaultCounts        WHERE TenantId = @TenantId;
-- Hareket, bagli oldugu islemden once gider (FK).
DELETE FROM VaultMovements     WHERE TenantId = @TenantId;
DELETE FROM VaultTransactions  WHERE TenantId = @TenantId;
DELETE FROM VaultBalances      WHERE TenantId = @TenantId;

-- ── Cari ────────────────────────────────────────────────────────────────────
-- Hesaplarin kendisi kalir (basliktaki CARI HESAPLAR KALIR); yalnizca hareketleri ve
-- bakiyeleri gider. Bakiye satiri olmayan hesap sifir borclu okunur.
DELETE FROM CurrentAccountEntries  WHERE TenantId = @TenantId;
DELETE FROM CurrentAccountBalances WHERE TenantId = @TenantId;

-- ── Bildirimler ─────────────────────────────────────────────────────────────
DELETE FROM Notifications WHERE TenantId = @TenantId;

-- ── Fisle satilmis urunler rafa doner (Product.ReturnToStock ile ayni alanlar)
UPDATE Products
SET State              = 1,      -- ProductState.Active
    SoldPrice          = NULL,
    SoldCurrencyCode   = NULL,
    SoldAt             = NULL,
    SoldByUserId       = NULL,
    SoldByUserFullName = NULL,
    -- Satisin muhurledigi has. Kalirsa parca raftadir ama bir satisin hasini tasir;
    -- bir sonraki satista da eski rakam okunur.
    SoldFineValue      = NULL
WHERE TenantId = @TenantId
  AND SoldAt IS NOT NULL
  AND Id IN (SELECT ProductId FROM @SoldOnAFis);

COMMIT TRANSACTION;

-- ── Sonuc ───────────────────────────────────────────────────────────────────
SELECT 'SaleDocuments          ' + CAST(COUNT(*) AS varchar(10)) FROM SaleDocuments WHERE TenantId = @TenantId;
SELECT 'Invoices (fis)         ' + CAST(COUNT(*) AS varchar(10)) FROM Invoices WHERE TenantId = @TenantId AND SaleDocumentId IS NOT NULL;
SELECT 'StockPurchases         ' + CAST(COUNT(*) AS varchar(10)) FROM StockPurchases WHERE TenantId = @TenantId;
SELECT 'SaleDocumentCounters   ' + CAST(COUNT(*) AS varchar(10)) FROM SaleDocumentCounters WHERE TenantId = @TenantId;
SELECT 'VaultTransactions      ' + CAST(COUNT(*) AS varchar(10)) FROM VaultTransactions WHERE TenantId = @TenantId;
SELECT 'VaultMovements         ' + CAST(COUNT(*) AS varchar(10)) FROM VaultMovements WHERE TenantId = @TenantId;
SELECT 'VaultBalances          ' + CAST(COUNT(*) AS varchar(10)) FROM VaultBalances WHERE TenantId = @TenantId;
SELECT 'VaultTransfers         ' + CAST(COUNT(*) AS varchar(10)) FROM VaultTransfers WHERE TenantId = @TenantId;
SELECT 'VaultCounts            ' + CAST(COUNT(*) AS varchar(10)) FROM VaultCounts WHERE TenantId = @TenantId;
SELECT 'CurrentAccountEntries  ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccountEntries WHERE TenantId = @TenantId;
SELECT 'CurrentAccountBalances ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccountBalances WHERE TenantId = @TenantId;
SELECT 'Notifications          ' + CAST(COUNT(*) AS varchar(10)) FROM Notifications WHERE TenantId = @TenantId;
SELECT '';
SELECT 'Urunler (duruyor)      ' + CAST(COUNT(*) AS varchar(10)) FROM Products WHERE TenantId = @TenantId;
SELECT 'Fissiz satilmis urun   ' + CAST(COUNT(*) AS varchar(10)) FROM Products WHERE TenantId = @TenantId AND SoldAt IS NOT NULL;
SELECT 'Musteriler (duruyor)   ' + CAST(COUNT(*) AS varchar(10)) FROM Counterparties WHERE TenantId = @TenantId;
SELECT 'Cari hesap (duruyor)   ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccounts WHERE TenantId = @TenantId;
SELECT 'Kasalar (duruyor)      ' + CAST(COUNT(*) AS varchar(10)) FROM Vaults WHERE TenantId = @TenantId;
SELECT 'AI Studio (duruyor)    ' + CAST(COUNT(*) AS varchar(10)) FROM AiStudioAssets WHERE TenantId = @TenantId;
