# KuyumSmart Navigation System - Developer Guide

## 🎨 Design Philosophy

**Premium Jewelry Store Aesthetic**

Beyaz tema seçildi çünkü:

- ✨ **Temizlik ve Kalite**: Lüks mağaza hissi (Tiffany, Cartier gibi)
- ✨ **Ürün Odaklı**: Altın ve mücevherlerin parlaklığı ön planda
- ✨ **Premium Marka İmajı**: Apple, Rolex tarzı kurumsal görünüm
- ✨ **Profesyonellik**: Modern SaaS platformları standardı (Stripe, Vercel)

---

## 📐 Component Structure

```
NavSidebarComponent
│
├── Topbar (Fixed, Always Visible)
│   ├── Logo Area [256px expanded / 64px collapsed]
│   │   ├── 💎 Diamond Icon (amber-500)
│   │   ├── "KuyumSmart" Text (surface-900)
│   │   └── Toggle Button (with rotation animation)
│   │
│   └── User Section (Right)
│       ├── 🔔 Notification Bell (with badge counter)
│       └── User Profile (avatar + name + role badge)
│
├── Desktop Sidebar (>= 1024px)
│   ├── Navigation Menu
│   │   └── Menu Items (amber active state)
│   └── Logout Button (red accent)
│
└── Mobile Drawer (< 1024px)
    ├── Custom Header (logo)
    ├── Navigation Menu (same styling as desktop)
    └── Custom Footer (logout button)
```

---

## 🎨 Color System

### Primary (Amber - Jewelry Theme)

```typescript
amber-50  : #FFFBEB  → Active menu background (soft, elegant)
amber-400 : #FBBF24  → Avatar gradient start
amber-500 : #F59E0B  → Logo icon, primary brand color
amber-600 : #D97706  → Role badge, avatar gradient end
amber-700 : #B45309  → Active menu text (high contrast)
```

**Why Amber?** Represents gold and jewelry - perfect for kuyumculuk sektörü.

### Surface (Clean White/Gray)

```typescript
surface-0   : #FFFFFF  → Main backgrounds (topbar, sidebar)
surface-50  : #FAFAFA  → Body background, subtle hover
surface-100 : #F5F5F5  → Interactive hover states
surface-200 : #E5E5E5  → ALL borders (consistency!)
surface-700 : #404040  → Default text color
surface-900 : #171717  → Emphasized text (headings, user name)
```

**Why White?** Maximum readability, premium feel, product-focused design.

### Semantic

```typescript
red-50  : #FEF2F2  → Logout hover background
red-500 : #EF4444  → Notification badge
red-600 : #DC2626  → Logout text/icon
```

---

## 🧩 Key Features

### 1. User Avatar with Initials

```typescript
getUserInitials(): string {
  const name = this.userFullName();
  if (name) {
    const parts = name.trim().split(' ');
    if (parts.length >= 2) {
      return (parts[0][0] + parts.at(-1)![0]).toUpperCase(); // "Ali Yılmaz" → "AY"
    }
    return parts[0].substring(0, 2).toUpperCase(); // "Ali" → "AL"
  }
  const email = this.userEmail();
  return email ? email.substring(0, 2).toUpperCase() : 'U'; // Fallback
}
```

**Style**: Amber gradient (`from-amber-400 to-amber-600`) + white text

### 2. Responsive Behavior

| Screen Size           | Behavior                                         |
| --------------------- | ------------------------------------------------ |
| **Desktop** (≥1024px) | Fixed sidebar, toggle = collapse to icons (64px) |
| **Mobile** (<1024px)  | Overlay drawer, toggle = open/close              |

**Auto-close on mobile**: When user clicks a menu item, drawer closes automatically.

### 3. Menu Active State

```html
routerLinkActive="bg-primary-50 text-primary-700 shadow-sm"
```

**Visual**: Soft amber background (via primary token) + subtle shadow = clean, modern indicator

**Icon Color**: Separate `routerLinkActive="text-primary"` on `<i>` element for independent control

### 4. Smooth Transitions

```css
transition-all duration-200  /* All interactions: 200ms */
```

**Fast & Responsive**: Modern SaaS standard (Stripe, Linear use 150-250ms)

---

## 📝 File Structure

```
shared/components/navigation/
├── nav-sidebar/
│   ├── nav-sidebar.ts         → Component logic
│   └── nav-sidebar.html       → Template
├── nav.store.ts               → Shared state (signals)
└── constants/
    └── menu-items.ts          → Menu factory functions
```

---

## 🔧 How to Add a New Menu Item

**1. Open:** `shared/constants/menu-items.ts`

**2. Add to array:**

```typescript
export function getMenuItems(session: SessionStore): NavMenuItem[] {
  const items: NavMenuItem[] = [
    { label: 'Ana Sayfa', icon: 'pi pi-home', routerLink: '/home' },
    { label: 'Ürünler', icon: 'pi pi-box', routerLink: '/products' },

    // 👇 NEW ITEM
    { label: 'Satışlar', icon: 'pi pi-shopping-cart', routerLink: '/sales' },
  ];
  // ...
}
```

**3. Done!** Item will appear in both mobile and desktop automatically.

---

## 🎯 Styling Patterns

### Notification Button Pattern (Native HTML)

```html
<button
  type="button"
  class="w-9 h-9 rounded-lg flex items-center justify-center 
         text-surface-600 hover:bg-surface-100 hover:text-surface-900 
         transition-colors"
>
  <i class="pi pi-bell text-lg"></i>
</button>
```

### Toggle Button Pattern (PrimeNG)

```html
<button
  type="button"
  (click)="toggleSidebar()"
  class="cursor-pointer w-8 h-8 rounded-lg flex items-center justify-center 
         text-surface-600 hover:bg-surface-100 hover:text-surface-900 
         transition-all duration-200 absolute -right-4 
         bg-surface-0 border border-surface-200 shadow-sm"
  [class.rotate-180]="toggleRotation()"
>
  <i class="pi pi-chevron-left text-sm"></i>
</button>
```

**Note**: Notification bell native HTML (lightweight), toggle button da native (rotation animation için).

### Menu Item Pattern

```html
<a
  [routerLink]="item.routerLink"
  routerLinkActive="bg-primary-50 text-primary-700 shadow-sm"
  class="flex items-center gap-3 p-3 rounded-lg
         text-surface-700 hover:bg-surface-50"
>
  <i [class]="item.icon + ' text-lg shrink-0'" routerLinkActive="text-primary"></i>
  <span class="font-medium text-sm">{{ item.label }}</span>
</a>
```

**Key Changes:**

- `bg-primary-50` ve `text-primary-700` → PrimeNG theme token'ları (amber-50, amber-700 yerine)
- `shadow-sm` → Aktif item için subtle shadow
- `shrink-0` → İkon sabit kalır sidebar daraldığında
- `routerLinkActive="text-primary"` → İkon rengi ayrı kontrol ediliyor

---

## ♿ Accessibility

- ✅ **ARIA Labels**: `<nav aria-label="Ana navigasyon">`
- ✅ **Keyboard Navigation**: Tab through all interactive elements
- ✅ **Focus States**: Visible on all buttons/links
- ✅ **Tooltips**: When sidebar collapsed (title attribute)
- ✅ **Semantic HTML**: `<nav>`, `<button>`, `<a>` tags
- ✅ **Contrast Ratios**: WCAG AA compliant (minimum 4.5:1)

---

## 🧪 Testing Checklist

### Desktop

- [ ] Topbar beyaz arkaplan, amber logo ✅
- [ ] Sidebar başlangıçta açık (256px)
- [ ] Toggle → sidebar daraltılır (64px, sadece ikonlar)
- [ ] Active route → amber arkaplan + sol border
- [ ] Hover → hafif gri arkaplan
- [ ] Avatar → baş harfler + amber gradient

### Mobile

- [ ] Toggle → drawer açılır (280px)
- [ ] Header → logo ve "KuyumSmart" yazısı
- [ ] Menu → desktop ile aynı stil
- [ ] Tıklama → drawer kapanır otomatik
- [ ] Footer → çıkış butonu kırmızı

---

## 🚀 Performance

- **Native HTML Buttons**: PrimeNG button'larından daha hafif
- **Minimal DOM**: Gereksiz wrapper'lar kaldırıldı
- **CSS Transitions**: JS animation'dan daha performanslı
- **Signal-based State**: RxJS'den daha hızlı reaktivite

---

## 💡 Design Decisions

### Button Strategy: Hybrid Approach

**PrimeNG Buttons (p-button):**

- ✅ Logout buttons (consistent severity/styling)
- ✅ Primary action buttons (theme integration)

```html
<p-button
  label="Çıkış Yap"
  icon="pi pi-sign-out"
  severity="secondary"
  text="true"
  styleClass="w-full hover:bg-red-50 hover:text-red-600"
/>
```

**Native HTML Buttons:**

- ✅ Notification bell (custom badge styling)
- ✅ Toggle button (rotation animation + absolute positioning)

```html
<button class="w-9 h-9 rounded-lg ...">
  <i class="pi pi-bell"></i>
  <span class="badge">3</span>
</button>
```

**Avantajlar**: PrimeNG için consistency, native için special cases (animations, custom layouts)

### Neden 200ms Transition?

- **< 150ms**: Çok hızlı, kullanıcı görmeyebilir
- **200ms**: Sweet spot - modern ve smooth ✅
- **300ms+**: Yavaş, eski hissi veriyor

---

## 🔮 Future Enhancements

### Planlananlar

- [ ] User profile dropdown (Settings, Help, Logout)
- [ ] Notification center panel (click bell → show list)
- [ ] Dark mode toggle (for users who prefer)
- [ ] Breadcrumbs in topbar
- [ ] Search bar integration
- [ ] Multi-level navigation (sub-menus)

### Implementasyon Önerileri

**User Dropdown:**

```typescript
// PrimeNG OverlayPanel veya Menu kullan
<p-overlayPanel #userPanel>
  <div class="flex flex-col gap-2 p-2">
    <a routerLink="/profile">Profil</a>
    <a routerLink="/settings">Ayarlar</a>
    <button (click)="logout()">Çıkış</button>
  </div>
</p-overlayPanel>
```

**Dark Mode:**

```typescript
// Tailwind v4 dark mode + signal-based toggle
darkMode = signal(false);

toggleTheme() {
  this.darkMode.update(v => !v);
  document.documentElement.classList.toggle('dark');
}
```

---

## 📚 Related Files

- **Component**: `nav-sidebar/nav-sidebar.ts` + `.html`
- **Store**: `navigation/nav.store.ts`
- **Constants**: `constants/menu-items.ts`
- **Global Styles**: `src/styles.css`
- **Theme Config**: `app.config.ts` (KuyumPreset with amber primary)

---

## 🎯 Summary

**What We Built:**

- ✨ Premium beyaz tema (lüks mağaza hissi)
- 🟡 Amber brand colors (altın/mücevher teması)
- 📱 Responsive (mobile drawer + desktop sidebar)
- ♿ Accessible (WCAG AA)
- 🚀 Performant (native HTML, signals)
- 🎨 Consistent (unified design language)

**Result:** Enterprise-grade SaaS navigation that feels premium, clean, and professional - perfect for a jewelry management platform.

---

**Last Updated**: December 2025  
**Status**: ✅ Production Ready  
**Framework**: Angular 21 + PrimeNG 20.3 + Tailwind CSS v4
