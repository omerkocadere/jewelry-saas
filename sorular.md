# Sorular

Nasip abiye sorulacak, kod yazmadan önce iş bilgisi gereken açık sorular. Cevap geldikçe işaretlenip
ilgili kod/doküman güncellenir.

---

## 1. Hurda'da 24 ayar — 995 mi 999 mu? (2026-08-24, açık)

**Durum:** Gram Altın'ı (piyasadan alınan sertifikalı külçe) 995 milyem olarak düzelttik — gerçek
gram altın külçeleri (Darphane/GMR/İAR) 995 damgalı, "has altın" (999,9) referansından farklı bir
ürün. Bu değişiklik **sadece Gram Altın'ı** etkiledi.

**Soru:** Hurda ekranında birisi "24 ayar" seçtiğinde (mihenk/tahlil sonucu), kasaya yazılacak has
gram hesabı hangi milyemden gitmeli?

- **999 (mihenk sonucu ne çıkarsa)** — bugünkü davranış, dokunulmadı.
- **995 (Gram Altın'la aynı)** — eğer tezgahta "24 ayar" dendiğinde zaten hep 995 kastediliyorsa.

**Neden önemli:** Kasadaki has toplamı bu sayıdan etkileniyor — fiyatı etkilemiyor, ama vault
raporundaki has miktarı yanlış çıkabilir.

**Nerede:** `src/backend/Domain/Products/Karat.cs` → `KaratFineness.Karat24Fineness` (hurda hâlâ bunu
kullanıyor) vs `KaratFineness.GoldBar24KaratFineness` (Gram Altın'ın yeni sabiti).
