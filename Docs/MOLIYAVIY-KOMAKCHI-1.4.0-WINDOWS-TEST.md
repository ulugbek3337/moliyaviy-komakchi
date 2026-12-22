# Moliyaviy Ko‘makchi 1.4.0 — Windows sinov rejasi

## 1. Build

```powershell
dotnet restore
dotnet build .\MyFinance.csproj -c Debug
```

## 2. Birinchi ishga tushirish

- Oldingi Moliyaviy Ko‘makchi / MyFinance nusxasini System Tray menyusidan butunlay yoping.
- Ilovani `dotnet run` yoki Debug output orqali ishga tushiring.
- PIN oynasiga kiring va Dashboard ochilishini tekshiring.
- Bu versiya avvalgi `%LOCALAPPDATA%\MyFinance` ma’lumotlar papkasidan foydalanadi. Birinchi ishga tushirishda `Incomes`, `SavingsGoals`, `SavingsContributions` jadvallari qo‘shiladi; mavjud jadvallar o‘chirilmaydi.

## 3. Dashboard

- Sof mablag‘, oylik daromad, oylik xarajat va tejash darajasi ko‘rinadi.
- Daromad va xarajatlar so‘nggi operatsiyalar ro‘yxatida turi bilan ajratiladi.
- Jamg‘arma maqsadlari va joriy oy budjet progressi ko‘rinadi.
- Dashboard’da daromad diagrammasi yo‘q; diagrammalar Xarajatlar bo‘limida qoladi.

## 4. Daromad hisob-kitobi

- Kirimlar bo‘limida test uchun daromad manbasi, summa, sana va hisob tanlang.
- Saqlashdan keyin tanlangan hisob balansi daromad summasiga oshganini tekshiring.
- Daromadni tahrirlab, summa yoki hisobni o‘zgartiring; eski ledger yozuvi yangilanganini tekshiring.
- Daromadni o‘chiring va hisob balansi qayta hisoblanganini tekshiring.

## 5. Jamg‘arma maqsadlari

- Yangi maqsad va maqsad summasini kiriting.
- Maqsadga qo‘shilma kiriting va progress foizi oshganini tekshiring.
- Shu amalda hisob/karta balansi o‘zgarmasligi kerak: bu relizda jamg‘arma qo‘shilmalari maqsad kuzatuvi hisoblanadi, haqiqiy hisoblararo pul ko‘chirish emas.
- Maqsadni arxivlash va qayta faollashtirishni tekshiring.

## 6. Xarajatlar diagrammalari

- Kategoriya donut diagrammasi, oylik ustunli va kunlik chiziqli diagramma haqiqiy xarajat yozuvlaridan yangilanishini tekshiring.
- Davr filtrlarini o‘zgartiring; maxsus sana oralig‘ida boshlanish sanasi tugash sanasidan keyin bo‘lmasin.
- Daromad, hisob to‘ldirish, qarz asosiy summasi va kredit asosiy summasi xarajat diagrammalariga kirmasligi kerak.

## 7. Regression va xavfsizlik

- PIN kirish va PIN o‘zgartirish.
- Mavjud hisoblar, xarajatlar, kategoriyalar, budjetlar, qarzlar, kreditlar va eslatmalar.
- Zaxira yaratish va zaxiradan tiklash (faqat alohida sinov nusxasida).
- System Tray, butunlay chiqish va qayta ishga tushirish.

## Muhim

Bu reliz asosiy eski loyiha papkasining ustidan yozilmasin. Avval alohida test papkasida Build va runtime sinovlarini bajaring. Ilova avvalgi MyFinance shifrlangan ma’lumotlar papkasidan foydalanadi; shuning uchun ishlab chiqish sinovlarida haqiqiy ma’lumotlarni o‘zgartirmang yoki avval shifrlangan zaxira oling.


## Build fix update — 1.4.1

A WPF XAML content-model error in the Dashboard budget panel was fixed by placing the heading row and `BudgetProgressItems` inside one `StackPanel` child of the `Border`. Rebuild the extracted source with:

```powershell
dotnet build .\MyFinance.csproj -c Debug
```
