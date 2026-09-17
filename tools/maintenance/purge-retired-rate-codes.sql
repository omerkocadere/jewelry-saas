/* =============================================================================
   ExchangeRates'ten artik okunmayan sarrafiye kotasyonlarini parti parti siler.
   -----------------------------------------------------------------------------
   NE ICIN. Sikke artik kiracinin has carpanindan (TenantCoinRates, yoksa
   katalogdaki has) x has altin kuruyla fiyatlaniyor; saglayicinin TL/adet
   sikke kotasyonlarini hicbir sey okumuyor ve kodlari CurrencyCode'dan cikti.
   Uygulama bu satirlara takilmaz (her okuma SQL'de bilinen kodlara filtreli),
   yani bu bir temizlik, bir onarim degil.

   NEDEN MIGRATION'DA DEGIL. Tek DELETE milyonlarca satirlik tabloda migration
   transaction'i boyunca tabloyu kilitlerdi; tezgah o tablodan fiyat okuyor.

   PARTI. Her parti tek DELETE, yani kendi kisa transaction'i. Varsayilan 4000:
   SQL Server tek ifade bir tabloda / index'te 5000 kilide ulasinca tabloyu
   kilitler (lock escalation) - 4000 onun altinda kalir. Partiler arasi kisa bir
   bekleme yazici ve tezgah okumalari araya girsin diye.

   DURDURULABILIR, TEKRAR CALISTIRILABILIR. Ctrl+C yalnizca o anki partiyi geri
   alir; bitenler kalir. Ikinci kosu kalan ne varsa onu siler, yoksa 0 der.

   DIS YAZICI. Tabloyu dolduran SQL job bu kodlari yazmaya devam ediyorsa
   silme bitince yeni satirlar gelir. Son parti tam dolmazsa dongu durur ve
   kalan sayiyi basar; yazici durdurulana kadar ara ara tekrar kosulabilir.

   DEGISKENLER (run-purge-retired-rate-codes.ps1 verir):
     $(ExpectedDb)  KuyumSmartTest ya da KuyumSmart - baglanilan veritabani
                    bununla ayni olmali
     $(BatchSize)   parti basina en fazla satir (1-4999)
     $(PauseMs)     partiler arasi bekleme, milisaniye (0-60000)
     $(CountOnly)   1 ise yalnizca sayar, hicbir sey silmez
   ========================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* --- Bariyer: yanlis veritabanina yazma ------------------------------------ */
DECLARE @Db sysname = DB_NAME();  /* RAISERROR argumana fonksiyon cagrisi kabul etmiyor. */
DECLARE @ExpectedDb sysname = N'$(ExpectedDb)';

IF @ExpectedDb NOT IN (N'KuyumSmartTest', N'KuyumSmart')
BEGIN
    RAISERROR (N'DURDURULDU: beklenen veritabani taninmiyor: %s', 16, 1, @ExpectedDb);
    RETURN;
END;

IF @Db <> @ExpectedDb
BEGIN
    RAISERROR (N'DURDURULDU: %s bekleniyordu, bagli olunan veritabani: %s', 16, 1, @ExpectedDb, @Db);
    RETURN;
END;

DECLARE @BatchSize int = $(BatchSize);
DECLARE @PauseMs int = $(PauseMs);
DECLARE @CountOnly bit = $(CountOnly);

IF @BatchSize NOT BETWEEN 1 AND 4999 OR @PauseMs NOT BETWEEN 0 AND 60000
BEGIN
    RAISERROR (N'DURDURULDU: parti 1-4999 satir, bekleme 0-60000 ms olmali.', 16, 1);
    RETURN;
END;

DECLARE @Pause datetime = DATEADD(millisecond, @PauseMs, CAST(0 AS datetime));

/* --- Mevcut durum ---------------------------------------------------------- */
/* CurrencyCode ismi saklar. Liste CurrencyCode'dan cikarilan 12 sikke uyesi. */
DECLARE @Before int = (
    SELECT COUNT(*) FROM ExchangeRates
    WHERE CurrencyCode IN (N'CEYREK_ESKI', N'CEYREK_YENI', N'YARIM_ESKI', N'YARIM_YENI', N'TAM_ESKI', N'TAM_YENI',
                           N'ATA_ESKI', N'ATA_YENI', N'GREMSE_ESKI', N'GREMSE_YENI', N'ATA5_ESKI', N'ATA5_YENI')
);
DECLARE @Others int = (SELECT COUNT(*) FROM ExchangeRates) - @Before;

RAISERROR (N'Veritabani %s: silinecek sikke satiri %d, dokunulmayacak satir %d.', 0, 1, @Db, @Before, @Others) WITH NOWAIT;

IF @CountOnly = 1
BEGIN
    RAISERROR (N'Yalnizca sayim - hicbir sey silinmedi.', 0, 1) WITH NOWAIT;
    RETURN;
END;

/* --- Parti parti sil ------------------------------------------------------- */
DECLARE @Batch int = 0;
DECLARE @Deleted int;
DECLARE @Total int = 0;
DECLARE @Left int;

WHILE 1 = 1
BEGIN
    DELETE TOP (@BatchSize) FROM ExchangeRates
    WHERE CurrencyCode IN (N'CEYREK_ESKI', N'CEYREK_YENI', N'YARIM_ESKI', N'YARIM_YENI', N'TAM_ESKI', N'TAM_YENI',
                           N'ATA_ESKI', N'ATA_YENI', N'GREMSE_ESKI', N'GREMSE_YENI', N'ATA5_ESKI', N'ATA5_YENI');

    SET @Deleted = @@ROWCOUNT;

    IF @Deleted = 0
        BREAK;

    SET @Batch += 1;
    SET @Total += @Deleted;
    SET @Left = CASE WHEN @Before > @Total THEN @Before - @Total ELSE 0 END;

    RAISERROR (N'Parti %d: %d satir silindi (toplam %d, baslangica gore kalan %d).', 0, 1, @Batch, @Deleted, @Total, @Left) WITH NOWAIT;

    /* Tam dolmayan parti tablonun bosaldigini gosterir; yazicinin bu arada
       ekledigi birkac satir icin sonsuza dek donulmez. */
    IF @Deleted < @BatchSize
        BREAK;

    IF @PauseMs > 0
        WAITFOR DELAY @Pause;
END;

/* --- Sonuc ----------------------------------------------------------------- */
DECLARE @After int = (
    SELECT COUNT(*) FROM ExchangeRates
    WHERE CurrencyCode IN (N'CEYREK_ESKI', N'CEYREK_YENI', N'YARIM_ESKI', N'YARIM_YENI', N'TAM_ESKI', N'TAM_YENI',
                           N'ATA_ESKI', N'ATA_YENI', N'GREMSE_ESKI', N'GREMSE_YENI', N'ATA5_ESKI', N'ATA5_YENI')
);
DECLARE @OthersAfter int = (SELECT COUNT(*) FROM ExchangeRates) - @After;

RAISERROR (N'Bitti: %d parti, %d satir silindi. Kalan sikke satiri %d, diger satir %d.', 0, 1, @Batch, @Total, @After, @OthersAfter) WITH NOWAIT;

IF @After > 0
    RAISERROR (N'Kalan satirlar silme sirasinda yazildi: dis yazici bu kodlari hala yaziyor. Daha sonra tekrar kos.', 0, 1) WITH NOWAIT;
