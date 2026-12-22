# Moliyaviy Ko‘makchi 1.4.0 — xarajat diagrammalarini tekshirish

## Build

PowerShell terminalida loyiha papkasiga o'tib:

```powershell
dotnet build .\MyFinance.csproj -c Debug
```

## Interfeysni tekshirish

1. MyFinance ilovasini oching va PIN bilan kiring.
2. **Xarajatlar** bo'limiga o'ting.
3. Quyidagi uchta diagramma ko'rinishini tekshiring:
   - Kategoriyalar bo'yicha — doira/halqa diagramma, jami summa va foizlar.
   - Oylar bo'yicha — oxirgi olti oyning ustunli diagrammasi.
   - Kunlik xarajatlar — chiziqli diagramma.
4. Davr filtrida Hafta, Oy, 3 oy, 6 oy, Yil va Barcha vaqtni tanlab, kategoriya hamda kunlik diagrammalar yangilanishini tekshiring.
5. Maxsusni tanlab, boshlanish va tugash sanasini belgilang, so'ng Yangilashni bosing.
6. Xarajat qo'shish/tahrirlash/o'chirishdan keyin diagrammalar avtomatik yangilanishini tekshiring.
7. Hisobotlar bo'limida xarajat jadvali, CSV, Excel, PDF/chop etish va audit tarixi saqlanganini tekshiring.

## Ma'lumotlar xavfsizligi

- Ushbu reliz ma'lumotlar bazasi sxemasini o'zgartirmaydi.
- Diagrammalar faqat mavjud xarajat yozuvlarini o'qiydi.
- Sinov vaqtida yangi yozuv qo'shish shart emas. Agar qo'shib sinasangiz, bu haqiqiy MyFinance balansiga ta'sir qilishi mumkin.
- Ilova avvalgidek `%LOCALAPPDATA%\MyFinance` ma'lumotlar bazasidan foydalanadi.
