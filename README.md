# حساب‌یار — نرم‌افزار حسابداری ساده (ویندوز و اندروید)

C# · .NET 9 · .NET MAUI · SQLite · MVVM · کاملاً آفلاین

## ساختار

```
HesabYar.sln
src/HesabYar.Core    منطق مالی، دیتابیس SQLite، بکاپ/بازیابی/ادغام، گزارش و خروجی (بدون وابستگی به UI)
src/HesabYar.App     برنامه MAUI: صفحات، ViewModelها، کنترل تاریخ شمسی، سرویس فایل برای ویندوز/اندروید
tests/HesabYar.Tests تست‌های xUnit روی Core (مانده حساب، فاکتور/پرداخت، پیوست‌ها، بکاپ، بازیابی، ادغام، تعارض، گزارش)
```

## پیش‌نیازها

- Visual Studio 2022 نسخه 17.12 یا بالاتر (یا 2026) با workload‌های «.NET Multi-platform App UI development» و «.NET desktop development»
- .NET 9 SDK
- برای اندروید: Android SDK (API 24 به بالا) که همراه workload نصب می‌شود
- نصب workload از خط فرمان: `dotnet workload install maui`

## اجرا

1. `HesabYar.sln` را در Visual Studio باز کنید.
2. برای ویندوز: پروژه `HesabYar.App` را Startup بگذارید، هدف `Windows Machine` را انتخاب و F5 بزنید.
3. برای اندروید: هدف `Android Emulator` یا گوشی متصل (USB debugging) را انتخاب و F5 بزنید.

## ساخت فقط برای ویندوز (بدون Android SDK)

اگر Android SDK نصب نیست و فقط نسخه ویندوز را می‌خواهید، در `src/HesabYar.App/HesabYar.App.csproj` مقدار `<WindowsOnly>false</WindowsOnly>` را به `true` تغییر دهید. برای اندروید باید Android SDK را از Visual Studio Installer (کامپوننت «Android SDK setup») یا از `Tools → Android → Android SDK Manager` نصب کنید.

## اجرای تست‌ها

```
dotnet test tests/HesabYar.Tests
```

## ساخت نسخه نهایی

**ویندوز** (فایل exe مستقل، بدون نیاز به نصب .NET یا Store):

```
dotnet publish src/HesabYar.App -f net9.0-windows10.0.19041.0 -c Release -r win-x64 --self-contained -o publish/windows
```

پوشه `publish/windows` را کپی کنید و `HesabYar.exe` را اجرا کنید.

**اندروید** (APK قابل نصب مستقیم):

```
dotnet publish src/HesabYar.App -f net9.0-android -c Release -p:AndroidPackageFormat=apk -o publish/android
```

فایل `*-Signed.apk` در پوشه خروجی را روی گوشی نصب کنید (نصب از منابع ناشناس باید مجاز باشد). برای انتشار در مارکت‌ها باید keystore شخصی بسازید و با پارامترهای `AndroidKeyStore`، `AndroidSigningKeyStore`، `AndroidSigningKeyAlias` و `AndroidSigningStorePass` امضا کنید.

## فونت فارسی

پوشه `src/HesabYar.App/Resources/Fonts` خالی است. برای ظاهر بهتر، `Vazirmatn-Regular.ttf` و `Vazirmatn-Bold.ttf` (مجوز آزاد) را دقیقاً با همین نام‌ها در همین پوشه بگذارید؛ ثبت فونت در `MauiProgram`، `Styles.xaml` و خروجی PDF از قبل انجام شده است. برای خروجی PDF در اندروید نیز وجود یک فونت فارسی ضروری است؛ بدون آن ممکن است حروف در PDF درست نمایش داده نشوند.

## کار با دو دستگاه

هر دستگاه دیتابیس مستقل دارد. روی دستگاه اول «تهیه بکاپ» بزنید، فایل `.zip` را با فلش/کابل/پیام‌رسان به دستگاه دوم ببرید و در آن «ادغام اطلاعات» را بزنید. رکوردها با GUID شناسایی می‌شوند؛ رکوردهای تکراری دوباره ثبت نمی‌شوند و اگر یک رکورد در هر دو دستگاه ویرایش شده باشد، در بخش «تعارض‌ها» برای انتخاب شما نگه داشته می‌شود. «بازیابی» کل اطلاعات فعلی را با بکاپ جایگزین می‌کند (پیش از آن یک بکاپ ایمنی خودکار گرفته می‌شود).

## تصمیم‌های فنی

- مبالغ به‌صورت عدد صحیح (تومان) ذخیره می‌شوند؛ هیچ ممیز شناوری وجود ندارد.
- تاریخ‌ها میلادی در دیتابیس و شمسی در UI؛ تبدیل فقط در `JalaliDateService`.
- همه محاسبه‌های مانده در `BalanceCalculator` و `LedgerService` انجام می‌شود تا داشبورد، فهرست و گزارش‌ها یکسان باشند.
- حذف نرم (`IsDeleted`)؛ «غیرفعال» فقط شخص را پنهان می‌کند و همه سوابق می‌ماند؛ «حذف کلی» شخص و همه اطلاعاتش را پاک می‌کند.
- دیتابیس با `PRAGMA user_version` نسخه‌بندی می‌شود (`Migrator`).
- فرمت بکاپ: zip شامل `database.db`، `attachments/` و `manifest.json` با هش SHA-256 برای اعتبارسنجی.

## نسخه ویندوز ۷ (WPF) / Windows 7 edition

`src/HesabYar.Wpf` is the same app for **Windows 7 SP1 and newer** (WPF on .NET Framework 4.8).
It shares `HesabYar.Core` (database, services, reports, backup) and the very same view models as the
MAUI app (they are linked, not copied), so both editions behave identically; only the screens are WPF.

- Build: open `HesabYar.sln`, set **HesabYar.Wpf** as startup project, build (Release) and publish the
  contents of `bin\Release\net48\` to the target PC (or wrap it with an installer such as Inno Setup).
- Fonts: the Vazirmatn `.ttf` files in `src/HesabYar.App/Resources/Fonts` are embedded automatically.
- Target PC needs: Windows 7 SP1, **.NET Framework 4.8**, and the *Visual C++ 2015-2022 Redistributable* (x86/x64)
  for the SQLite native library. Windows 7 also needs the SHA-2 update (KB4474419) to install some of these.
- Data lives in `%LocalAppData%\HesabYar`. Backup files are interchangeable with the Android / Windows 10 app.
- PDF export uses QuestPDF's native engine; if it cannot run on a given Windows 7 PC the app shows a message
  and Excel export (works everywhere) can be used instead.
