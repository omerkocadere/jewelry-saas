# Sorular

Nasip abiye sorulacak, kod yazmadan önce iş bilgisi gereken açık sorular. Cevap geldikçe işaretlenip
ilgili kod/doküman güncellenir.

---

## 1. Hurda'da 24 ayar — 995 mi 999 mu? (2026-08-24 soruldu, 2026-09-02 kapandı)

**Cevap: 995, ve metalin şekline bakılmaksızın.** Tezgahta "24 ayar" denince kastedilen 995'tir;
999,9 rafineri referansıdır, burada hiçbir şey o milyemden işlem görmez. Hurda, sertifikalı külçe ve
mamul ürün artık tek sabiti kullanıyor.

**Sonuç:** `Karat24Fineness` 0,995 oldu. Yalnızca külçe için tutulan `GoldBar24KaratFineness` sabiti
ve `GetBarFineness` yardımcısı sarmaladıkları bir fark kalmadığı için silindi — külçe ile hurda aynı
milyemi paylaşıyor. Gümüş 999 kendi değerinde kaldı: aynı enum'da yan yana duran iki damga birbirine
benziyor ve dört milyem uzaklar.

**Ne bozulmuştu:** Ayrı kaldıkları iki hafta boyunca aynı on gram için kasa 9,950 derken onu dolduran
fiş 9,990 diyordu. Kasa her okumada yeniden hesapladığı için kendi kendine düzeliyor; fiş tabloları
sorgu hızı için saklıyor, o yüzden `20260902202108_TwentyFourKaratIs995` göçü onları da yeniden yazdı.
Para rakamları oynamadı: kâr `kitap değeri − ödenen` ve ikisi de mağazanın kendi alış milyeminden
geliyor, ayardan değil.
