## 1.5.3 — Foreground-only

- The app no longer starts with Windows or runs reminder checks through Task Scheduler.
- Closing the main window exits the app; data is encrypted and persisted after each database transaction and again on close.
- Existing reminder entries remain stored; notifications are checked only while the app is open.

# Moliyaviy Ko‘makchi 1.5.1 — Light / Dark Theme Update

**Tagline:** Pul boshqaruvida aqlli yordamchi.

Windows ilovasining ichki assembly, shifrlangan ma’lumotlar papkasi va eski backup nomlari moslik uchun `MyFinance` nomida qoladi.

Windows uchun shaxsiy moliya va xarajatlarni boshqarish dasturi.

## Texnologiyalar

- C# / WPF / .NET 10 (`net10.0-windows`)
- SQLite (`Microsoft.Data.Sqlite`)
- Ma'lumotlar bazasi va zaxiralar uchun AES-256-GCM
- Windows foydalanuvchi profiliga bog'langan kalit himoyasi (DPAPI)
- 4 raqamli PIN: PBKDF2 asosidagi hash va noto'g'ri urinishlardan keyin vaqtinchalik bloklash

## 1.0.1 build tuzatishlari

- WPF va Windows Forms birgalikda ishlatilganda yuzaga kelgan `Application`, `Panel`, `Button` va `ComboBox` nomlar to'qnashuvi to'liq nomlar bilan bartaraf etildi.
- Loyiha faqat ko'rib chiqilgan 8 ta C# manba faylini kompilyatsiya qiladi. Eski ZIP arxivdan qolib ketgan `.cs` fayllar `Expense` kabi takroriy turlarni keltirib chiqarmaydi.
- .NET 10 ichida avtomatik mavjud bo'lgan `System.Security.Cryptography.ProtectedData` paketga havolasi olib tashlandi; ortiqcha `NU1510` ogohlantirishi yo'qolishi kerak.

## VS Code orqali ochish va ishga tushirish

1. Windows 10/11 kompyuteriga .NET 10 SDK o'rnating.
2. VS Code ichida Microsoft `C# Dev Kit` extension'ini o'rnating.
3. ZIP arxivni `D:\Projects\Moliyaviy-Komakchi-1.5.1-test` ichiga oching. `MyFinance.csproj` bevosita shu papkada bo‘lishi kerak.
4. VS Code'da `D:\Projects\Moliyaviy-Komakchi-1.5.1-test` papkasini oching. Asosiy eski loyiha papkasini ustidan yozmang.
5. VS Code terminalida `Docs\Build-1.5.1.ps1` skriptini bajaring.
6. Xavfsiz test rejimida ochish uchun `Docs\Run-Isolated-1.5.1.ps1` ni ishga tushiring. Oddiy `dotnet run` izolyatsiyasiz ishlatilsa, ilova asl `%LOCALAPPDATA%\MyFinance` bazasini ochadi.

## Windows EXE yaratish

```powershell
dotnet publish .\MyFinance.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Tayyor executable:

```text
bin\Release\net10.0-windows\win-x64\publish\MyFinance.exe
```

`--self-contained true` sababli tayyor EXE boshqa Windows kompyuterda .NET Runtime alohida o'rnatilmagan holatda ham ishlashi uchun mo'ljallangan. Arxitektura `win-x64`.

## Saqlash joylari

- Shifrlangan ma'lumotlar bazasi: `%LOCALAPPDATA%\MyFinance\Data\myfinance.db.enc`
- Windows DPAPI kalit materiallari: `%LOCALAPPDATA%\MyFinance\Security\`
- Zaxiralar va tiklash paketi: `%USERPROFILE%\Documents\MyFinance Backup\`
- Zaxira fayllari: `.mfbak`
- Tiklash paketi: `MyFinance-Recovery.mfr`

Ilk ishga tushishda 4 xonali PIN yaratiladi. Ilova yangi shifrlash kaliti yaratgan birinchi ishga tushishda 32 belgili tiklash kalitini ko'rsatadi. Uni xavfsiz saqlang va `MyFinance-Recovery.mfr` paketidan boshqa joyda saqlang. Kalit va paketni bitta papkada yoki bitta qurilmada saqlash tiklash imkoniyatini pasaytiradi.

### Eski 0.2.x versiyadan ko'chirish

Ilova eski `%LOCALAPPDATA%\MyFinance\Data\myfinance.db` faylini topsa, uni yangi shifrlangan saqlash formatiga ko'chiradi. Eski xarajatlar tarixi saqlanadi, lekin tarixiy yozuvlar joriy hisob balansini orqaga qarab kamaytirmasligi uchun ular `AffectsBalance=0` bilan ko'chiriladi. Birinchi ishga tushgandan keyin Hisoblar bo'limida hozirgi haqiqiy naqd pul va karta qoldiqlarini boshlang'ich balans sifatida kiriting yoki tegishli hisobni to'ldiring.

## Asosiy imkoniyatlar

- O‘zbek (lotin) interfeysi, UZS valyutasi va Moliyaviy Ko‘makchi navy/emerald dizayni; 1.5.1 dan boshlab kunduzgi va tungi rejim mavjud.
- Dashboard: sof mablag‘, oylik daromad, oylik xarajat, tejash darajasi, so‘nggi kirim/xarajat operatsiyalari, jamg‘arma maqsadlari va budjet holati.
- Daromadlarni qo‘shish, tahrirlash va o‘chirish; daromad tanlangan hisob balansini oshiradi.
- Xarajatlarni qo‘shish, tahrirlash, tasdiqlab o‘chirish; hisob, kategoriya, to‘lov usuli, sana va izoh.
- Global qidiruv.
- Cheklanmagan nomli hisob/karta qo'shish, boshlang'ich balans, hisobni to'ldirish, yashirish/faollashtirish va hisob harakatlari tarixi.
- Kategoriyalarni yaratish, nom/rang/ikonkasini o'zgartirish, yashirish va qayta faollashtirish. Eski xarajatlar tarixi o'chirilmaydi.
- Umumiy va kategoriya bo'yicha oylik budjet, mustaqil ogohlantirish foizi. Budjetdan oshgan xarajat to'silmaydi, ogohlantiriladi.
- Olingan va berilgan qarzlar, qarzga qo'shimcha tranche, har bir tranche uchun foizsiz/yillik/bir martalik shartlar, qisman/to'liq to'lov va foizdan keyin asosiy qarzni kamaytirish.
- Bank kreditlari: annuitet/differensial jadval, reja va muddatidan oldin to'lov, muddatni qisqartirish yoki oylik to'lovni kamaytirish.
- Olingan qarz/kredit tanlangan hisobga qo'shiladi; berilgan qarz tanlangan hisobdan ayriladi. Bular daromad/xarajatning oddiy yozuvi sifatida emas, qarz/majburiyat sifatida yuritiladi. Kredit foizi va olingan foizli qarz bo'yicha to'langan foiz xarajatlar hisobotida ko'rsatiladi.
- Eslatmalar va takroriy daromad/xarajat rejalari: reja bog‘langan eslatmani yangilaydi; rejalashtirilgan moliyaviy yozuv faqat foydalanuvchi tasdiqlagandan keyin yaratiladi.
- Windows System Tray, Windows bilan birga ishga tushish va Task Scheduler orqali davriy eslatma tekshiruvi.
- Jamg‘arma maqsadlari: maqsad summasi, muddat, qo‘shilmalar va progress; qo‘shilmalar hisob balansini avtomatik o‘zgartirmaydi.
- Kunlik/haftalik/oylik/yillik xarajat hisoboti; kategoriya doira diagrammasi, so‘nggi 6 oy ustunli diagrammasi va kunlik xarajat chizig‘i faqat Xarajatlar bo‘limida. Excel (`.xlsx`) va chop etish oynasi orqali PDF (Microsoft Print to PDF) chiqarish.
- Har bir moliyaviy yozuv bo'yicha audit tarixi.
- Kunlik va dasturdan to'liq chiqish oldidan zaxira; oxirgi 30 zaxira saqlanadi; zaxiradan tiklashda joriy nusxa oldindan saqlanadi.

## Muhim ishlash va xavfsizlik eslatmalari

1. Windows bildirishnomasi chiqishi uchun laptop yoqilgan va Windows foydalanuvchisi tizimga kirgan bo'lishi kerak. Laptop o'chirilgan yoki foydalanuvchi tizimdan chiqqan vaqtda kelgan eslatma keyingi tizimga kirish/ilova ishga tushishida qayta tekshiriladi.
2. System Tray'ga yashirish — ilovani butunlay yopish emas. To'liq chiqish uchun tray belgisidagi menyudan `Butunlay chiqish` ni tanlang.
3. Windows Task Scheduler siyosati yoki tashkilot cheklovi vazifa yaratishga to'sqinlik qilishi mumkin. Bunday holatda ilova ochiq turganida ichki eslatma tekshiruvi davom etadi; pastki holat satrida vazifa holati ko'rsatiladi.
4. AES-256-GCM bilan saqlash vaqtida DB va zaxira fayllari shifrlangan. SQLite bilan ishlash va zaxira olish jarayonida qisqa muddatli vaqtinchalik ochiq DB nusxasi `%TEMP%` ichida yoziladi va dastur uni o'chirishga urinadi. SSD/NTFS'da o'chirish fizik jihatdan xavfsiz yo'q qilishni kafolatlamaydi.
5. DPAPI himoyasi joriy Windows foydalanuvchi profiliga bog'langan. Profil yo'qolsa yoki boshqa Windows foydalanuvchisiga o'tilsa, alohida saqlangan tiklash kaliti va `.mfr` paketi zarur. Ularning ikkalasini alohida joylarda saqlang.
6. Kredit foizi va jadvali hisob-kitob uchun taxminiy. Kunlik hisoblashda APR/365, jadvalda oylik APR/12 yaqinlashtirishi ishlatiladi. Bank shartnomasi va bank bergan to'lov jadvali MyFinance taxminidan ustun.
7. Odamlar o'rtasidagi foizli qarz hisoblash qoidasi foydalanuvchi kiritgan yillik yoki bir martalik shartlar asosida ishlaydi; bu yuridik yoki moliyaviy maslahat emas.
8. Hisoblar orasida pul o‘tkazish moduli ataylab kiritilmagan. Daromadlar alohida Kirimlar bo‘limida qayd etiladi; hisobni to‘ldirish esa daromad emas, balans tuzatishi sifatida yuritiladi.
9. PDF eksport Windows print dialog'ini ochadi. PDF fayl olish uchun `Microsoft Print to PDF` ni tanlang.

## Sinov holati

Paketda XAML/XML tuzilma, event handlerlari, SQLite sxema/migratsiya va ma'lumotlar yaxlitligi statik tekshirildi. Ushbu paket yaratilgan muhitda Windows WPF uchun .NET SDK mavjud bo'lmagani sababli `dotnet build` va haqiqiy Windows UI ishga tushirishini bu yerda bajarib bo'lmadi. Birinchi marta Windows'da `dotnet build -c Release` va `dotnet run` bilan tekshiring.


## Build fix 1.0.2

This release disables SDK-generated implicit usings to prevent WPF/Windows Forms namespace collisions. `GlobalUsings.cs` imports only common System namespaces. Windows Forms tray APIs are referenced through the `Forms` alias, and WPF alignment enums are fully qualified where they are shadowed by Window properties.


## Ishga tushirish diagnostikasi

Agar ilova ishga tushishda xato bersa, to‘liq exception va stack trace `%LOCALAPPDATA%\MyFinance\startup-error.txt` fayliga yoziladi. Xatolik oynasida bosqich va log manzili ko‘rsatiladi.

## 1.0.3 diagnostika

Agar ishga tushishda xato bo‘lsa, to‘liq exception/stack trace `%LOCALAPPDATA%\MyFinance\startup-error.txt` fayliga yoziladi. Xatolik oynasida qaysi ishga tushish bosqichida xato yuz bergani ko‘rsatiladi. Ushbu logni texnik yordamga yuborish mumkin; unda moliyaviy jadval ma’lumotlari ataylab yozilmaydi.


## UI refresh 1.1.0

- Simplified spacing, navigation, cards, input controls and data tables while retaining the existing finance modules.
- Tab pages use the available window width; dark input and dropdown styling is consistent.
- Short fade/slide page transitions and button hover effects are included.
- No database schema or financial calculation changes are included in this UI release.


## UI bug-fix 1.1.1

- ComboBox'larda hisob, kategoriya, qarz va kredit nomlari to'g'ri ko'rsatilishi uchun display binding yangilandi.
- DatePicker maydoni va kalendari yagona qoramtir dizaynga o'tkazildi.
- Interfeys tili Uzbek (Latin) qilib belgilandi.
- Bosh sahifa shakli va kartalari mavjud oynaning butun kengligidan foydalanadi.
- Ma'lumotlar bazasi, moliyaviy hisob-kitoblar, PIN, shifrlash va backup logikasi o'zgartirilmagan.


## 1.3.0 — Xarajatlar diagrammalari

- Xarajatlar bo‘limiga kategoriya donut, so‘nggi 6 oy ustunli va kunlik chiziqli diagrammalari qo‘shildi.
- Diagrammalar haqiqiy xarajat yozuvlaridan hisoblanadi va xarajatlar yangilanganda qayta chiziladi.
- Davr filtrlari: hafta, oy, 3 oy, 6 oy, yil, barcha vaqt va maxsus sana.
- Boshqa moliyaviy bo‘limlarga diagramma qo‘shilmadi. Ma’lumotlar bazasi sxemasi o‘zgarmaydi.


## 1.4.0 — Moliyaviy Ko‘makchi dashboard va daromadlar

- Integrate the Moliyaviy Ko‘makchi name, geometric brand symbol, dark navy/emerald palette and design tokens.
- Add an income ledger register and account-linked income entries. Income records affect the selected account balance.
- Add savings goal creation, contributions, progress and archive state. Contributions are tracking-only and do not affect account balances.
- Dashboard now shows net worth, monthly income, monthly expenses, savings rate, recent transactions, goal progress and budget status.
- Additive SQLite schema only; existing DB path, encrypted storage, key entropy, PIN security and backup format retained.
- Expense charts continue to use expense rows only and remain in the Expenses section.


## Brand assetlar

- `Assets/Brand/moliyaviy-komakchi-primary.svg` / `-dark.png` — gorizontal asosiy logo (dark surface).
- `Assets/Brand/moliyaviy-komakchi-primary-light.svg` / `-light.png` — light surface uchun gorizontal logo.
- `Assets/Brand/moliyaviy-komakchi-primary-monochrome-*.svg` — navy, white va emerald bir rangli variantlar.
- `Assets/Brand/moliyaviy-komakchi-secondary-vertical.svg` / `.png` — vertikal logo.
- `Assets/Brand/moliyaviy-komakchi-symbol.svg` / `-512.png` — mustaqil belgi.
- `Assets/Brand/MoliyaviyKomakchi.ico` — Windows app icon.
- `Assets/Brand/design-tokens.json` va `.css` — rang, tipografiya, spacing, komponent va motion tokenlari.
- `DESIGN-SYSTEM.md` — ishlab chiquvchi uchun qo‘llanma.

## Windows terminal flash troubleshooting

See `Docs/TERMINAL-FLASH-FIX.md`. Version 1.4.2 registers the generated WinExe apphost (`MyFinance.exe`) for Windows startup and the one-minute reminder task, avoiding console flashes from `dotnet.exe`.

## 1.5.0 — Rejalashtirish va bank ko‘chirmasi (asosiy preview)

- **Takroriy rejalashtirish:** kunlik/haftalik/oylik/yillik daromad va xarajat rejalari, boshlanish/keyingi/tugash sanasi, oy oxiri sanasini saqlovchi AnchorDay logikasi, pauza va faollashtirish. Hech qanday tranzaksiya foydalanuvchi tasdiqlashisiz avtomatik yozilmaydi. Rejaga bog‘langan eslatma yaratiladi va keyingi sanaga yangilanadi.
- **Pul oqimi prognozi:** 30/90/180/365 kun; faol takroriy rejalar va mavjud bank krediti jadvaliga asoslangan taxminiy umumiy balans, prognoz minimumi va uning sanasi. Hisoblash yo‘li kredit foizlarini yashirincha bazaga oldindan yozmaydi.
- **Budjet sur'ati:** kunlik qolgan limit, oy oxiri xarajat taxmini va reja/tezlashgan/limitdan oshgan holati.
- **Bank CSV importi:** CSV preview, Uzbek/English/Russian sarlavha aliaslari, qator validatsiyasi, bank operatsiya ID bo‘lsa ishonchli ID-fingerprint. Bank ID yo‘q bo‘lsa haqiqiy bir xil xaridlarni yo‘qotmaslik uchun qator-raqamli fallback fingerprint ishlatiladi (bank eksport qatorlari tartibi o‘zgarsa qayta importni foydalanuvchi nazorat qilishi kerak). Mavjud ledger faqat summa/sana/hisob bilan birga aynan mos, bo‘sh bo‘lmagan tavsif topilganda tasdiqlanadi; boshqa ehtimoliy mosliklar xavfsiz ravishda qo‘lda tekshirishga qoldiriladi.
- **Tranzaksiyalar CSV eksporti:** barcha mavjud daromad/xarajatlar Excel uchun UTF-8 BOM bilan eksport qilinadi.
- **Kategoriya qoidalari:** tavsif matniga qarab yangi CSV importlar uchun kategoriya taklifi; qoida faolligi va ustuvorligi saqlanadi.
- **Ledger solishtiruvi:** account history ichida bank bilan tasdiqlangan yoki tekshirilmagan holat ko'rsatiladi.
- **Migratsiya:** yangi jadvallar `CREATE TABLE IF NOT EXISTS` bilan qo'shiladi; eski `AccountTransactions` jadvaliga `IsReconciled` ustuni faqat mavjud bo'lmasa qo'shiladi. Zaxiradan tiklash ham yangi sxemani qayta qo'llaydi.

## 1.5.1 — Tungi va kunduzgi rejim

- Sozlamalarda **Tungi rejim** va **Kunduzgi rejim** tugmalari mavjud; ranglar darhol almashadi.
- Tungi rejim asl deep-navy / emerald palitrasini saqlaydi. Kunduzgi rejim oq kartalar, och kulrang fon, navy matn va kontrastli emerald aksentlardan foydalanadi.
- MainWindow, Rejalashtirish oynasi, DataGrid, ComboBox popup, DatePicker popup, PIN oynalari va kod orqali yaratiladigan dashboard/chart elementlari bir xil palitraga moslashadi.
- Tanlov `ui-theme.txt` faylida ilovaning faol ma'lumotlar profilida saqlanadi. Bu faylda faqat `Dark` yoki `Light` qiymati bo'ladi; PIN, kalit, balans va moliyaviy yozuvlar yo'q.
- Mavzu sozlamasi mavjud SQLite sxemasini, AES-GCM shifrlashni, DPAPI kalitini, PINni, backup formatini yoki Task Scheduler sozlamalarini o'zgartirmaydi.
- Asl profil va izolyatsiyalangan test profili o'z mavzu sozlamalarini alohida saqlaydi.

To‘liq vizual qabul sinovi: `Docs/1.5.1-THEME-TEST.md`.

### 1.5.0 cheklovlari

Bu 1.5.0 sinov incrementi. Split transactions, ko'p valyuta, chek/OCR va cloud/AI sinxronlash ushbu buildga kiritilmagan: bular joriy UZS ledger va maxfiylik arxitekturasini kattaroq o'zgartirishni talab qiladi. Ularni keyingi versiyalarda alohida migratsiya va qabul sinovi bilan amalga oshirish lozim.

### Windows sinov

`Docs/Build-1.5.1.ps1` restore va Debug build qiladi. `Docs/Run-Isolated-1.5.1.ps1` esa alohida test ma'lumotlar bazasida ishga tushiradi; u mavjud MyFinance bazasi, Windows startup registry va `MyFinanceReminder` vazifasiga tegmaydi. To'liq qabul sinovlari `Docs/1.5.0-TEST.md` da.

Ushbu paket tayyorlangan muhitda Windows WPF SDK mavjud emas; shu sababli Windows build va interaktiv runtime sinovlari foydalanuvchi Windows qurilmasida hali bajarilishi kerak.
