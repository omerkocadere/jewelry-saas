# KuyumSmart — Brand Kit

> Kaynak: **"AI Studio — Yeni Düzen Önerisi"** artifact'i. Değerler o artifact ile **birebir** aynıdır.
> Altın + slate palet, Outfit font, ışıklı sahne (stage) zemini.

---

## Font

```css
font-family: "Outfit", system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
```

- **Outfit** — tüm arayüz metni (başlık, etiket, buton, tablo, veri).
- Eyebrow/etiket: `11px · 700 · letter-spacing:.09em · UPPERCASE`.
- Rakamlar: `font-variant-numeric: tabular-nums`.

---

## Renk paleti

### Açık tema

| Token          | Hex / değer               | Kullanım                                 |
| -------------- | ------------------------- | ---------------------------------------- |
| `--gold`       | `#f2b749`                 | Marka altını — birincil aksiyon, aktif   |
| `--gold-600`   | `#d9961e`                 | Aktif metin, kredi sayısı, "Değiştir"    |
| `--gold-050`   | `#fffbf2`                 | Aktif çip/kart zemini                    |
| `--gold-100`   | `#fef2d6`                 | Aktif kenarlık / tint                    |
| `--gold-ink`   | `#5e3a06`                 | Altın üstü metin (buton yazısı)          |
| `--ink`        | `#0f172a`                 | Başlık / ana metin                       |
| `--ink-2`      | `#334155`                 | Etiket / label                           |
| `--muted`      | `#64748b`                 | İkincil metin                            |
| `--muted-2`    | `#94a3b8`                 | Eyebrow / placeholder                    |
| `--line`       | `#e2e8f0`                 | Kenarlık                                 |
| `--line-soft`  | `#eef2f7`                 | Yumuşak ayraç                            |
| `--bg`         | `#f1f5f9`                 | Sayfa zemini                             |
| `--rail` / `--panel` | `#ffffff`           | Rail / kart / panel zemini               |
| `--stage-a`    | `#10151d`                 | Sahne (sonuç) zemininin koyu ucu         |
| `--stage-b`    | `#1b2431`                 | Sahne zemininin aydınlık ucu             |
| `--stage-glow` | `rgba(242,183,73,.16)`    | Sahneye sızan sıcak ışık halesi          |
| `--shadow`     | `0 1px 2px rgba(15,23,42,.06), 0 8px 24px rgba(15,23,42,.06)` | Kart gölgesi |
| `--radius`     | `16px`                    | Kart / panel yarıçapı                    |

### Koyu tema

| Token          | Hex / değer               |
| -------------- | ------------------------- |
| `--bg`         | `#0b0f15`                 |
| `--rail`       | `#111826`                 |
| `--panel`      | `#131b29`                 |
| `--line`       | `#24303f`                 |
| `--line-soft`  | `#1b2432`                 |
| `--ink`        | `#f1f5f9`                 |
| `--ink-2`      | `#cbd5e1`                 |
| `--muted`      | `#94a3b8`                 |
| `--muted-2`    | `#64748b`                 |
| `--gold` / `--gold-600` | `#f2b749` / `#d9961e` (aynı) |
| `--gold-050`   | `#1e1808`                 |
| `--gold-100`   | `#2a2109`                 |
| `--gold-ink`   | `#0f172a`                 |
| `--shadow`     | `0 1px 2px rgba(0,0,0,.4), 0 10px 30px rgba(0,0,0,.45)` |

---

## Kilit reçeteler (artifact'ten)

- **Üret butonu:** `background: linear-gradient(180deg, #f2b749, #d9961e); color: #5e3a06;`
- **Sahne kartı zemini:** `radial-gradient(90% 70% at 50% 34%, #1b2431, #10151d 72%)` + altın saç-teli `inset 0 0 0 1px rgba(242,183,73,.22)` + `box-shadow: 0 24px 60px rgba(0,0,0,.4)`
- **Altın kuralı:** yalnız birincil aksiyon, aktif durum, marka işareti. Asla dekorasyon.

---

## Kopyala-yapıştır CSS

```css
:root {
  --gold: #f2b749; --gold-600: #d9961e; --gold-050: #fffbf2; --gold-100: #fef2d6; --gold-ink: #5e3a06;
  --ink: #0f172a; --ink-2: #334155; --muted: #64748b; --muted-2: #94a3b8;
  --line: #e2e8f0; --line-soft: #eef2f7; --bg: #f1f5f9; --rail: #ffffff; --panel: #ffffff;
  --stage-a: #10151d; --stage-b: #1b2431; --stage-glow: rgba(242,183,73,.16);
  --shadow: 0 1px 2px rgba(15,23,42,.06), 0 8px 24px rgba(15,23,42,.06);
  --radius: 16px;
}
:root[data-theme="dark"], .dark {
  --bg: #0b0f15; --rail: #111826; --panel: #131b29; --line: #24303f; --line-soft: #1b2432;
  --ink: #f1f5f9; --ink-2: #cbd5e1; --muted: #94a3b8; --muted-2: #64748b;
  --gold-050: #1e1808; --gold-100: #2a2109; --gold-ink: #0f172a;
  --shadow: 0 1px 2px rgba(0,0,0,.4), 0 10px 30px rgba(0,0,0,.45);
}
```
