# Signal Forms Geçişi

> **Kapsam:** Frontend (Angular 22) — `shared/forms/` ve form içeren her bileşen
>
> **Dosyalar:** `shared/forms/{validators,submit-to-api,field-error,validation-message}.ts`
>
> **Durum:** **Geçiş tamamlandı** — 33 bileşen Signal Forms, `FormGroup` sıfır · Son güncelleme: 2026-08-08

---

## Neden Bu Doküman Var

Geçiş bitti; bu dosya artık bir yol haritası değil, bir **karar kaydı**. Kapanmış kararları
kanıtlarıyla tutuyor ki aynı sorular yeniden tartışılmasın — özellikle `requiredWhenTouched`
kapısı ve `[formField]`'ın hangi native nitelikleri kendi yazdığı (NG8022).

Silinen reactive-forms kalıntıları: `controlSignal`, `rawValueSignal` (`core/utils/form.utils.ts`
artık yalnızca `isFilterValueActive` tutuyor), `ReactiveFieldErrors`, `LegacyValidationMessage`.

---

## Kapanmış Kararlar

Bunlar kaynaktan doğrulandı. Yeniden türetmeye çalışma; aşağıdaki referansları oku.

### 1. PrimeNG desteği beklemeye gerek yok

Vaktiyle "PrimeNG Signal Forms desteklemiyor, 22.0.1'i bekle" diye bir kayıt vardı. **Yanlıştı** —
22.0.1 hiç yayınlanmadı ve PrimeNG desteği zaten gerekmiyor. Angular'ın `FormField` direktifi bir
CVA köprüsü taşıyor (`cvaControlCreate` + `ɵselectValueAccessor`), yani `[formField]` her PrimeNG
kontrolünü zaten uyguladığı `ControlValueAccessor` üzerinden sürüyor.

[primefaces/discussions#4648](https://github.com/orgs/primefaces/discussions/4648)'in gerçek içeriği
çalışma zamanı değil, paylaşılan input isimlerinde (`pattern`, `min`, `max`) **tip çakışmasıydı** —
22.0.0'da düzeldi.

### 2. `required` her zaman `touched`'a kapılanır

`@shared/forms`'tan **`requiredWhenTouched`** kullan, çıplak `required` değil.

PrimeNG `p-invalid`'i doğrudan `invalid()`'den boyar ve bunu **bilerek** yapar. v20 migration
rehberi `invalid` prop'unu tam da bu yüzden getirmiş; eski dahili stili şöyle tarif ediyor:

> *"opinionated as it is specifically for invalid and dirty states, ignoring other potential UX
> requirements like touched/untouched or form submit"*

Yani bir kontrolün **ne zaman** geçersiz göründüğüne karar vermek uygulamanın işi. Çıplak `required`
kullanırsan, kullanıcının daha yeni açtığı formdaki her boş kutu kırmızı çıkar.

**Sadece `required` bu kapıya ihtiyaç duyar.** Diğer tüm yerleşik doğrulayıcılar boş değerde erken
çıkıyor (`email`, `minLength`, `maxLength` hepsi `if (isEmpty(ctx.value())) return undefined` ile
başlıyor), yani tek bir tuşa basılmadan başarısız olabilen kural `required`.

**Submit zayıflamıyor:** `submit()` geçerliliği okumadan önce kökte `markAsTouched()` çağırıyor, o da
`structure.children()` üzerinde özyineleniyor — dokunulmamış boş alan touched olur, geçersiz olur ve
submit'i engeller. Üç referans sayfada tarayıcıda ölçüldü.

`matches` gibi çapraz alan kuralları da boşluğu `required`'a bırakır; yoksa üstteki şifreyi yazmak
alttaki dokunulmamış onay alanını kırmızıya çevirir.

### 3. `effect` yerine `linkedSignal`

Dialog'un açılışta sıfırlanması, dışarıdan gelen veriyle yeniden tohumlanması — hepsi `linkedSignal`.
Angular birebir şunu istiyor: *"avoid using effects for propagation of state changes."*

`source`'un yanı sıra **`computation` içinde okunan sinyaller de bağımlılık olur** —
`consumerBeforeComputation` hem `source()` hem `computation()`'dan önce çağrılıyor. Yani üç ayrı
girdiden sıfırlanmak için `combineLatest` kurmaya gerek yok.

**Ama `linkedSignal` yarısını yapar.** Değeri sıfırlar; `touched`/`dirty` alan düğümlerinde yaşar ve
dialog'u aşar. Ölçüldü: boş submit → İptal → tekrar aç, ve form dört "zorunludur" mesajıyla açılıyor.
`FieldState.reset()` bunun belgelenmiş karşılığı: *"Resets the touched and dirty state of the field
and its descendants. Note this does not change the data model."*

**Bunu hiçbir dialog elle çağırmaz.** `ResetOnDialogClose` (`@shared/forms`) Angular'ın kendi
`FormRoot`'u ile **aynı seçiciye** (`form[formRoot]`) bağlanıyor; çevresinde bir `p-dialog` varsa
onun `onHide`'ına abone oluyor, yoksa hiçbir şey yapmıyor. Bileşende ne metot var ne şablon bağlaması.

`onHide`, İptal düğmesi değil — çıkış yolu bir tane değil (başarılı kayıt, Escape, arka plana
tıklama). `onShow` da olmaz: o giriş animasyonundan **sonra** çalışır, yani bayat kırmızı mesajlar
150 ms ekranda kalır. `onHide` çıkış animasyonundan sonra çalıştığı için bir sonraki açılış ilk
karesinden temiz.

> **Sıfırlamadan önce odağı bırakmak gerekiyor.** Bu bir PrimeNG hatası değil, iki doğru davranışın
> çarpışması:
>
> - PrimeNG açılışta ilk alana odaklanıyor (`focusOnShow`, varsayılan açık), kapanışta odağı bırakıyor.
> - Angular `blur`'de alanı `touched` işaretliyor.
>
> İkisi de tek başına doğru. Çarpışmanın sebebi **bizim** kararımız: `requiredWhenTouched` ile kırmızıyı
> `touched`'a bağladık, dolayısıyla kimsenin elle yapmadığı bir odak değişimi "kullanıcı bu alandan
> çıktı" diye okunuyor.
>
> `blur()` satırı devre dışı bırakılıp zamanlandı: `onHide` çalışıyor, `reset` tutuyor, **2.7 ms sonra**
> alan blur atıyor — eleman hâlâ DOM'a bağlı, yani bu *sökülme* değil, teardown'ın odağı bırakması — ve
> `touched` geri geliyor. Sonuç: boş formda tüm "zorunludur" mesajları. Direktif odağı önce bıraktığı
> için son sözü `reset` söylüyor. `[focusOnShow]="false"` de çözerdi, ama klavye kullanıcısı forma
> düşmezdi.

### 3b. Dialog mount şekli sorunu çözmez

`tenant-category-settings` dialogu `@if` ile mount ediyor, yani kapanışta yok ediliyor ve durum
kendiliğinden gidiyor. Ama bu **ebeveynin** tercihi: aynı dialogu sürekli mount eden ikinci bir çağrı
yeri sorunu geri getirir. Koruma bileşenin kendisinde durur — direktif tam olarak bunu yapıyor.

Ölçüldü ayrıca: form elemanı dialog kapanınca DOM'dan çıkıyor ama **aynı eleman** geri geliyor
(`el1 === el2`). Yani Angular projeksiyonu yeniden kurmuyor; açılış başına çalışan bir yaşam döngüsü
kancası yok, direktifin dialoga bağlanması şart.

### 4. Çağrı yerleri Orval'a taşındı

Bu madde kapandı: emekli NSwag çıktısı `core/api/api-client.ts` son 20 çağrı yeriyle birlikte
silindi. Artık taşınacak bir çağrı kalmadı — tek istemci Orval.

### 5. Deprecated `[loading]`

`pButton`'daki `[loading]` v22'de deprecated:

> *"Manage loading state with native `disabled` and a child spinner; this input will be removed in a
> future release."*

Yerine `[disabled]="form().submitting()"` + koşullu spinner ikonu. **Uygulama genelinde hâlâ 31
dosyada 47 kullanım var** — her bileşen kendi sırası geldiğinde çevriliyor. `shared/ui/filter-panel`
ve `app.html` hiçbir formun parçası değil, o ikisi bu sıraya girmiyor.

---

## Ev Düzeni

| İhtiyaç | Kullan |
| ------- | ------ |
| Zorunlu alan | `requiredWhenTouched(path.x)` |
| Koşullu kural | `{ when: ctx => … }` / `applyWhen` |
| Alan kilitleme | `disabled(path, { when })`, `readonly`, `hidden` |
| Çapraz alan | `validate(path, ctx => …)` / `validateTree` |
| Tekrarlayan kural kümesi | `schema()` + `apply()` |
| Yazılabilir + kaynaktan sıfırlanan durum | `linkedSignal` |
| Dialog kapanınca `touched`/`dirty` | otomatik — `ResetOnDialogClose`, elle çağrı **yok** |
| Şablon bağlamaları | `imports: [SIGNAL_FORM]` — parçaları tek tek alma |
| Yükleme durumu | `form().submitting()` — ayrı `loading` sinyali **yok** |
| Sunucu hatası | `submitToApi` |

`SIGNAL_FORM` = `[FormRoot, FormField, FieldError, ResetOnDialogClose]`. Tek sembol olmasının sebebi
sonuncusu: kendi bağlaması olmayan, sessizce çalışan bir direktif; ayrı ayrı import edilseydi
unutulduğunda hiçbir şey patlamaz, dialog sadece bayat kırmızı mesajlarla açılırdı. Formun zaten
alamayacağı `FormRoot`/`FormField` ile aynı pakette gelmesi bunu imkânsız kılıyor.

**Görünürlüğü ve zorunluluğu tek kural yönetsin.** Bir alan yalnızca bazı durumlarda görünüyor ve o
durumlarda zorunluysa, iki ayrı koşul yazma — `hidden` zaten doğrulamayı da kapatıyor:
`shouldSkipValidation = hidden() || disabled() || readonly() || isOrphaned()`
(`_validation_errors-chunk.mjs:778`). Angular'ın kendi dokümanı da şablonu bu bayrağa bağlamayı
öneriyor.

```ts
hidden(path.storeId, { when: ({ valueOf }) => !isStoreScoped(valueOf(path.role)) });
requiredWhenTouched(path.storeId);
```

```html
@if (!userForm.storeId().hidden()) { … }
```

`user-form-dialog`'da ölçüldü: rol `TenantAdmin`'e dönünce alan kayboluyor **ve** boş kalmasına
rağmen `invalid` olmaktan çıkıyor; geri dönünce ikisi de geri geliyor. Eski hali `valueChanges` +
`setValidators`/`clearValidators` + `setValue(null)` idi.

Şablon: `<form [formRoot]="f">` + `[formField]="f.alan"`, her input altında
`<app-field-error [field]="f.alan" [label]="…">`, formun sonunda kök `<app-field-error [field]="f" />`.

**Footer'daki submit butonu:** `p-dialog` footer'ı `<form>`'un dışına yansıtıyor. Butonu iç içe
koymak yerine `form="formId"` ile ilişkilendir — native submit olayı korunur, `FormRoot` da ona
bağlı (`form[formRoot]`, host listener `submit`).

**Etiketler:** `<label for>` yalnızca etiketlenebilir elemanlara bağlanır. `p-inputnumber` için
`inputId` kullan (gerçek bir `<input>`'a düşer). `p-select` ve `p-selectbutton` odak rolünü bir
`<span>`'e koyuyor (`primeng-select.mjs:1734` — `[attr.id]="inputId()" role="combobox"` bir
`<span>`'de), dolayısıyla `for` oraya bağlanmaz:

- Düz etiket → `<span id>` + `ariaLabelledBy`.
- `p-floatlabel` içinde → etiket `<label>` olmak **zorunda** (float CSS'i `.p-floatlabel label`
  seçiyor). O zaman `inputId` + `<label id for>` + `ariaLabelledBy` üçlüsü: `for` linter'ın istediği
  ilişkiyi ve gerçek bir hedefi verir, erişilebilir adı `ariaLabelledBy` taşır. Tarayıcıda doğrulandı
  — a11y ağacında `combobox "Rol"` görünüyor.

PrimeNG'nin kendi floatlabel örneği yalnızca `inputId` + `for` kullanıyor; o kombinasyon erişilebilir
ad üretmiyor, örneği olduğu gibi kopyalama.

---

## Açık Karar — Sonra Bakılacak

**Soru:** Submit sonrası akış her formda tekrar ediyor. Ortaklaştırılmalı mı?

Bugünkü şekil:

```ts
const failure = await submitToApi(field, (o) => this.api.x(command, o));
if (failure) return failure;

this.toast.success(…);
this.visible.set(false);
this.saved.emit();
return undefined;
```

Alternatif, `submitToApi`'ye `onSuccess` eklemek:

```ts
return submitToApi(field, (o) => this.api.x(command, o), () => {
  this.toast.success(…);
  this.visible.set(false);
  this.saved.emit();
});
```

**Neden şimdi yapılmadı:** tekrar eden kısım gerçekte **tek satır**; değişen kısım ondan sonrası ve
çok değişiyor. Bugüne kadar yazılan altı formdan yalnızca ikisi birebir aynı:

| Bileşen | Başarıdan sonra |
| ------- | --------------- |
| `login` | `submitToApi` hiç yok — `AuthManager` üzerinden |
| `register` | turnstile sıfırla → giriş yap → yönlendir (kendi try/catch'i) |
| `user-profile` (profil) | toast + `refreshSession` |
| `user-profile` (şifre) | toast + **logout** |
| `mark-as-sold-dialog` | toast + kapat + emit |
| `category-margin-edit-dialog` | toast + kapat + emit |

Ayrıca `frontend.md`'nin kendi kuralı bir engel: *"Whatever runs after a successful submit — a
navigation, a session refresh — belongs in its own try/catch. `FormRoot.onSubmit` calls `submit()`
without awaiting or catching."* Başarı işi helper'a taşınırsa o garantiyi helper üstlenmeli, ve
`register`/`user-profile` gibi kendi catch davranışı olanlar orada tuhaflaşır.

**Ne zaman tekrar bakılacak:** 3-4 dialog daha geçtikten sonra. O noktada varyasyonlar tahmin değil
veri olur ve doğru şekil görünür. Şimdi soyutlamak kalan 20 bileşeni tahmin etmek olurdu.

> **Not — `ConfirmDialogHelper` bunun alternatifi değil.** O, alanı olmayan "emin misin?" komutları
> için: hatayı genel toast'a atar. Formda backend "profitMargin geçersiz" derse o mesajın ilgili
> kutunun altına düşmesi gerekiyor; toast bunu yapamaz. İkisi farklı işler, `removeOverride`'ın
> `confirmRemove` kullanması doğru.

---

## Kalan İş

**Geçmiş olanlar (17):** `login` · `register` · `user-profile` (2 form) ·
`mark-as-sold-dialog` · `category-margin-edit-dialog` · `reset-password-dialog` ·
`user-form-dialog` · `shared/forms/*` · `inventory-scan-list` · `inventory-scan-report` ·
`qr-scan-start` · `products-trash` · `product-list` · `product-form-dialog`

**Kalan 10 bileşen:**

```
features/admin/subscription/subscription-view/credit-wallet/credit-wallet.ts
features/admin/subscription/subscription-view/subscription-view.ts
features/ai-studio/library/ai-studio-library.ts
features/platform/shortcode-utility/shortcode-utility.ts
features/platform/subscription-plans/subscription-plans.ts
features/platform/tenants/create-tenant-dialog/create-tenant-dialog.ts
features/platform/tenants/tenant-form-dialog/tenant-form-dialog.ts
features/platform/tenants/tenants.ts
features/platform/users/platform-user-management.ts
features/platform/users/super-admin-form-dialog/super-admin-form-dialog.ts
```

**Filtre formu deseni — `inventory-scan-list` referans**

`TableState` **değişmedi**. `connectSource({ criteria })` düz bir `Signal` alıyor, dolayısıyla Signal
Forms modelinin kendisi o Signal:

```ts
private static defaults() { return { storeId: null as number | null, statuses: [] as Status[] }; }
private readonly criteria = signal(Klass.defaults());
protected readonly filterForm = form(this.criteria);      // filtrede validator yok
// connectSource({ criteria: this.criteria, clear: () => this.criteria.set(Klass.defaults()), … })
```

`defaults()` sabit değil **fabrika** — `clear` sonucu doğrudan modele veriyor, paylaşılan bir nesne
olsa temizlenen diziler bir sonraki ekranla aliaslanırdı. `rawValueSignal`/`controlSignal` bu
ekranlardan tamamen kalktı; `controlSignal(x)` yerine düz `computed(() => this.criteria().x)`.

Yarım seçilmiş tarih aralığı (`p-datepicker` ilk tıkta `[start, null]` yayıyor) modelde kalır ama
sorguya gitmez: `criteria` bu durumda `filters` üzerinden bir `computed` olur ve `completeRangeOnly`
(`@shared/utils/date-range`) ile süzülür.

> **`maxlength`/`min`/`max` şablonda derleme hatası.** `[formField]` bu özellikleri kendi yazıyor —
> `NG8022: Binding to '[attr.maxlength]' is not allowed on nodes using the '[formField]' directive`.
> Native cap'i yazan şey `maxLength()` / `min()` / `max()` şema kuralıdır, şablon değil.

**Bir filtre, iki widget.** `p-select [multiple]` `number[]` yazarken autocomplete tek id yazıyor;
`[formField]` bu iki tipi köprüleyemez. Hem seçim hem unwrap tek bileşende:
`<app-user-filter [field]="filterForm.createdByUserIds" …>`
(`@features/products/user-filter/user-filter`). Alanı input olarak geçirmek güvenli — `FormField`
üst formdan hiçbir şey enjekte etmiyor, alanı yalnızca `field` input'undan alıyor — ve
`field().value` bir `ModelSignal` olduğu için unwrap'i bileşen kendi içinde yapıyor.

Hangi widget'ın çıkacağına `injectTenantUsers` karar veriyor
(`@features/products/user-filter/tenant-users`): `LookupData` kullanıcı listesini **yalnızca
`canManageStore()`** rolleri için önyüklüyor, o yüzden kapı `canManageStore() ||
selectedTenantId() !== null`. Bu tek yerde durmalı — `product-list` ve `product-trash` kendi
kopyalarını taşıdıkları sürece `!isSuperAdmin()` ve `isTenantAdmin()` diye ayrışmışlardı, yani
StoreStaff bir ekranda boş multiselect, StockOfficer diğerinde gereksiz autocomplete görüyordu.

**Dialog modeli tek bir korumadan beslenir.** `p-dialog` kapanış animasyonu boyunca içeriğini mount
tutuyor, kapanış ise resource'u idle yapıyor — ham `productData`'dan tohumlanan her şey çıkışta
gözle görülür şekilde boşalır. `product-form-dialog` bunu bir kez çözüyor: `editing` adlı korumalı
bir `linkedSignal`, hem form modelini hem görsel şeridini besliyor. Görsel şeridi artık `viewChild` +
imperatif `loadExistingImages()` değil, `[existingImages]` input'u + çocukta `linkedSignal` — o
sayede bu dosyada `effect()` kalmadı.

**Geçiş bitince silinecek:** `shared/forms/reactive-field-errors.ts` +
`shared/forms/reactive-validation-message.ts` (4 kullanıcı kaldı, hepsi `platform/`) ·
`form.utils.ts`'ten `controlSignal` + `rawValueSignal` (3 kullanıcı: `ai-studio-library`,
`tenants`, `platform-user-management`).

~~`date-range-binding.ts`~~ **silindi** — `product-list` son kullanıcısıydı, o geçince öksüz kaldı.

> Bu ikisi bir `legacy/` klasöründe **değil**, `shared/forms/` içinde düz duruyor. Karantina klasörü
> ölmesi gerekeni yaşatır; adın kendisi hangi API'ye hizmet ettiğini söylesin yeter. `Reactive` öneki
> aynı zamanda `ReactiveFieldErrors` ile Signal Forms'un `FieldError`'ını tek harf farkla
> karıştırılmaktan kurtarıyor.
**`isFilterValueActive` KALIR** — `TableState` rozet sayımında kullanıyor.

~~`shared/validators/match-validator.ts`~~ **silindi** — `reset-password-dialog` son kullanıcısıydı,
geçince öksüz kaldı. Bir yardımcı bu şekilde ölü düşerse geçiş sonuna bırakma, o an sil.

---

## Her Bileşende Çalıştırılacak

`modernize` skill'i (Angular şemaları → PrimeNG `validate_usage` → dört genişlikte tarayıcı →
simplify), sonra:

```powershell
cd src/angular
npm run build      # şablonları ngtsc derler — DÜZ `tsc` şablonlara HİÇ bakmaz
npm run lint
npx ng test --watch=false
```

Tarayıcıda her form için: boş aç → **hiçbir alan kırmızı olmamalı**; submit → **engellenmeli** ve
mesajlar çıkmalı; bir alana girip çık → sadece o alan kırmızı olmalı. Genişlikler: 360 · 768 · 1280 ·
1920, her birinde `scrollWidth - clientWidth === 0` ve 24px altı dokunma hedefi yok.
