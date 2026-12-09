<div dir="rtl" align="right">

<p align="center">
  <img src="MdViewer/Assets/app-icon.png" alt="MD Viewer Logo" width="136" height="136" />
</p>

<h1 align="center">MD Viewer — نمایشگر و مبدل حرفه‌ای مارک‌داون برای ویندوز</h1>

<p align="center">
  <b>نمایش چشم‌نواز فایل‌های Markdown با جداول پیشرفته، پیمایش زنده بین فایل‌های <code>.md</code>، چیدمان پیش‌فرض راست‌به‌چپ (RTL)، فونت توکار وزیرمتن با اعداد فارسی و ساخت کتابچه وب آفلاین تک‌فایلی</b>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%207%20%7C%208%20%7C%2010%20%7C%2011-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Windows" />
  <img src="https://img.shields.io/badge/.NET%20Framework-4.5-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET Framework 4.5" />
  <img src="https://img.shields.io/badge/Default%20Font-Vazirmatn%20(اعداد%20فارسی)-0D9488?style=for-the-badge" alt="Vazirmatn FD" />
  <img src="https://img.shields.io/badge/Layout-RTL%20%26%20LTR-0284C7?style=for-the-badge" alt="RTL & LTR" />
  <img src="https://img.shields.io/badge/Dependencies-Zero%20NuGet-059669?style=for-the-badge" alt="Zero Dependencies" />
</p>

---

## معرفی پروژه

**MD Viewer** یک اپلیکیشن دسکتاپ سریع، سبک و مدرن برای ویندوز است که دو نیاز کلیدی نویسندگان، برنامه‌نویسان و تیم‌های مستندسازی فارسی‌زبان و دوزبانه را در یک نرم‌افزار یکپارچه برطرف می‌کند:

1. **مطالعه و نمایش فوق‌العاده تمیز فایل‌های Markdown (`.md`)** با کیفیت صفحه‌آرایی وب، پشتیبانی کامل از جداول و پیمایش مستقیم لینک‌های بین اسناد (دقیقاً مانند یک مرورگر مستندات).
2. **تبدیل هوشمند یک فایل ایندکس مارک‌داون و تمام اسناد لینک‌شدهٔ آن به یک فایل `HTML` آفلاین تک‌فایلی** (قابل باز شدن روی موبایل، تبلت و کامپیوتر بدون نیاز به اینترنت، مجهز به هایلایت ۵ رنگ، کامنت‌گذاری، بوکمارک و جستجوی آنی).

این نرم‌افزار بر پایه **.NET Framework 4.5 (WPF)** و **بدون هیچ وابستگی خارجی (Zero NuGet Dependencies)** توسعه یافته است تا روی تمام نسخه‌های ویندوز با سرعت بالا و حجم بسیار کم اجرا و کامپایل شود.

---

## در یک نگاه: چرا MD Viewer؟

| قابلیت کلیدی | توضیح کاربردی |
| :--- | :--- |
| **راست‌به‌چپ پیش‌فرض (`RTL`) + دکمه `LTR`** | چیدمان پیش‌فرض ویژه متون فارسی طراحی شده و تنها با یک کلیک برای مستندات انگلیسی به چپ‌به‌راست تغییر می‌کند. |
| **فونت توکار وزیرمتن با اعداد فارسی** | فونت **Vazirmatn FD** داخل خود برنامه تعبیه شده است؛ حتی روی سیستم‌هایی که هیچ فونت فارسی نصب ندارند با بالاترین کیفیت دیده می‌شود. |
| **انتخاب آزادانه فونت و اندازه قلم** | بارگذاری خودکار تمام فونت‌های نصب‌شده در ویندوز (`IRANSans`, `Dana`, `Tahoma`, `Segoe UI`, ...) در نوار ابزار بالا همراه با بزرگ‌نمایی سریع. |
| **تبدیل هوشمند اعداد به فارسی (`۰-۹`)** | اعداد داخل متن و جدول‌ها خودکار فارسی می‌شوند، اما اعداد فنی داخل بلوک‌های کد (`` `code` `` و ` ``` `) دست‌نخورده و انگلیسی باقی می‌مانند. |
| **پیمایش واقعی لینک‌های `.md`** | کلیک روی لینک‌هایی مثل `[بخش بعد](02-guide.md#نصب)` بدون خروج از برنامه، همان فایل را باز کرده و با دکمه‌های **«→ قبلی / بعدی ←»** قابل پیمایش است. |
| **رندر یکپارچه با قالب `template.html`** | نمای زنده داخل برنامه دقیقاً همان قالب حرفه‌ای خروجی تک‌فایلی را استفاده می‌کند؛ تغییر فونت، اندازه قلم، جهت متن و پوسته **بدون رفرش و با حفظ اسکرول** اعمال می‌شود. |
| **رندر کامل GFM و جداول حرفه‌ای** | پشتیبانی از جداول با تراز ستون‌ها، چک‌لیست‌ها (`- [x]`), هشدارهای گیت‌هاب (`[!TIP]`, `[!WARNING]`), پانویس‌ها، متادیتای YAML و کپی کد. |
| **ساخت `HTML` آفلاین تک‌فایلی در یک کلیک** | تجمیع خودکار فایل اصلی و لینک‌های آن در یک فایل `.html` هم‌نام در کنار سورس با پشتیبانی از هایلایت، یادداشت‌گذاری و موبایل. |
| **بارگذاری زنده (`Live Reload`)** | اگر فایل `.md` را در VS Code، Obsidian یا Notepad++ ویرایش و ذخیره کنید، صفحه نمایش در لحظه به‌روزرسانی می‌شود. |

---

## بخش اول: امکانات نمایشگر دسکتاپ (MD Viewer)

### ۱. تایپوگرافی استاندارد فارسی و دوزبانه
- فونت پیش‌فرض **Vazirmatn (اعداد فارسی)** به صورت توکار در رابط کاربری و موتور رندر وب.
- امکان تغییر آنی فونت از منوی کشویی نوار ابزار و تنظیم سایز متن با دکمه‌های `A+` و `A-`؛ این تغییرات **بلافاصله و بدون بارگذاری مجدد صفحه** با حفظ موقعیت اسکرول و حالت ویرایش اعمال می‌شوند.
- تشخیص هوشمند بلوک‌های کد و نمایش خودکار آن‌ها به صورت چپ‌به‌راست (`LTR`) همراه با هایلایت نحوی و دکمه **«کپی کد»**.
- مجهز به **پوسته روشن (روز)** و **حالت شب (Dark Mode)** چشم‌نواز برای مطالعه طولانی‌مدت؛ دکمه تغییر پوسته هم در نوار ابزار و هم داخل خود صفحه (دکمه 🌙 در هدر قالب) موجود و با هم همگام است.

### ۱.۵ نمایش زنده دقیقاً با همان قالب `template.html`
فایل‌های `.md` داخل برنامه با همان قالب صفحه‌آرایی حرفه‌ای خروجی آفلاین تک‌فایلی رندر می‌شوند: **هدر ثابت**، کارت مرکزی سند، **نوار کناری داخلی** (فهرست مطالب + جستجوی زنده + برجسته‌سازی‌ها)، جدول‌های تراز‌شده، هایلایت پنج‌رنگ، یادداشت‌گذاری و خواندن «تا اینجا خوانده شد». لینک‌های `.md` داخل این قالب مستقیماً در خود برنامه باز می‌شوند و فایل‌های هم‌پوشه نیز در پایین فهرست مطالب قالب به‌صورت گروه «📁 فایل‌های همین پوشه» قابل پیمایش هستند. هر تغییری در `template.html` که در کنار `MdViewer.exe` قرار دارد، هم خروجی PDF/HTML و هم نمای زنده داخل برنامه را به‌روز می‌کند.

### ۲. پنل کناری بیرونی (۲ زبانه — تاشو، پیش‌فرض بسته)
نوار کناری قالب داخل سند (TOC داخلی) همیشه فعال است؛ پنل بیرونی برنامه فقط برای دسترسی سریع کمکی است و به‌صورت پیش‌فرض بسته است:
- **📁 فایل‌های هم‌پوشه**: نمایش تمام فایل‌های `.md` موجود در پوشه جاری برای جابه‌جایی سریع بین مستندات یک پروژه.
- **🕒 فایل‌های اخیر**: دسترسی سریع به آخرین اسناد بازشده.
- اگر فهرست سرفصل برنامه‌ای را هم بخواهید، از همان پنل تب «📑 سرفصل‌ها» استفاده کنید.

### ۳. راحتی کاربری در ویندوز
- پشتیبانی کامل از **کشیدن و رها کردن (Drag & Drop)** فایل مارک‌داون یا یک پوشه کامل به داخل پنجره برنامه.
- پشتیبانی از آرگومان خط فرمان برای تنظیم به عنوان برنامه پیش‌فرض ویندوز (**Open With -> MdViewer.exe**).
- امکان چاپ مستقیم یا ذخیره به صورت **PDF** از طریق کلید <kbd>Ctrl</kbd> + <kbd>P</kbd>.

---

## بخش دوم: مبدل هوشمند ایندکس MD به HTML آفلاین تک‌فایلی (`🔨 ساخت HTML آفلاین`)

با زدن دکمه **«🔨 ساخت HTML آفلاین»** در نوار بالا (یا کلید میانبر <kbd>Ctrl</kbd> + <kbd>E</kbd>)، می‌توانید یک مستند چندفایلی را به یک کتابچه وب مستقل و تک‌فایلی تبدیل کنید:

### نحوه کارکرد
1. **ذخیره خودکار کنار فایل سورس با همان نام**: نیازی به انتخاب مسیر خروجی نیست! اگر فایل `D:\Docs\README.md` باز باشد، خروجی دقیقاً در مسیر `D:\Docs\README.html` ساخته می‌شود.
2. **انتخاب حالت رهگیری لینک‌ها (با پیش‌نمایش زنده تعداد فایل‌ها)**:
   - **`all` (همه لینک‌ها — پیش‌فرض)**: فایل ایندکس + تمام فایل‌های `.md` لینک‌شده در ایندکس و فایل‌های بعدی را به صورت بازگشتی پیدا کرده و در یک فایل تجمیع می‌کند.
   - **`same_dir` (فقط همان پوشه)**: مانند حالت `all` لینک‌ها را دنبال می‌کند، اما فقط فایل‌های `.md` واقع در **همان پوشهٔ فایل ایندکس** را وارد خروجی می‌سازد.
   - **`single` (تک‌صفحه‌ای)**: بدون دنبال کردن لینک‌های دیگر، فقط همان فایل فعلی را به HTML آفلاین تبدیل می‌کند.
3. **قالب قابل سفارشی‌سازی `template.html` در کنار فایل‌های اصلی برنامه**:
   - فایل `template.html` مستقیماً در کنار `MdViewer.exe` قرار دارد؛ هر زمان بخواهید استایل، هدر، فوتر یا اسکریپت‌های خروجی را سفارشی کنید، کافی است همان `template.html` را ویرایش نمایید (یا از بخش «تنظیمات پیشرفته» قالب دیگری معرفی کنید).
   - موتور برنامه محتوای تبدیل‌شده را در جایگاه‌های `@@TITLE@@`، `@@TOC1@@`، `@@TOC2@@`، `@@SECTIONS@@` و شناسه یکتای `@@DOC_NS@@` تزریق می‌کند.
4. **امکانات تعاملی داخل فایل HTML خروجی (موبایل و دسکتاپ)**:
   - کاملاً آفلاین و تک‌فایلی (فونت وزیرمتن و تصاویر محلی به صورت `Base64` داخل خود فایل تعبیه می‌شوند).
   - جستجوی زنده در متن و فهرست مستندات + نوار پیشرفت مطالعه و کشوی موبایل.
   - قابلیت **هایلایت ۵ رنگ**، **افزودن کامنت روی هر بند**، نشان **«🔖 بعداً بخوانم»**، نشان **«✅ تا اینجا خوانده شد»** و **ویرایش دابل‌کلیک با ذخیره خودکار در `localStorage`** (با فضای نام مجزای `@@DOC_NS@@` برای هر سند).
   - در صورت قرار دادن فایل `mermaid.min.js` در کنار `template.html`، دیاگرام‌های Mermaid نیز به صورت خودکار داخل خروجی آفلاین اینلاین و رندر می‌شوند.

### استفاده از طریق خط فرمان (CLI)

علاوه بر محیط گرافیکی، می‌توانید در اسکریپت‌ها و پایپ‌لاین‌های مستندسازی از سوئیچ‌های خط فرمان استفاده کنید:

```bat
:: ساخت خودکار خروجی در کنار فایل اصلی (docs\README.html) با رهگیری همه لینک‌ها (all)
MdViewer.exe docs\README.md --export

:: رهگیری فقط فایل‌های هم‌پوشه (same_dir) و ذخیره در مسیر دلخواه
MdViewer.exe docs\README.md --export --discover same_dir -o out.html

:: تبدیل تک‌صفحه‌ای با قالب سفارشی
MdViewer.exe docs\README.md --export --discover single -t my-template.html

:: بررسی سلامت موتور نمایش زنده (تولید همان HTML داخل برنامه را به بیرون دامپ می‌کند)
MdViewer.exe docs\README.md --preview-check -o preview-check.html

:: بررسی رندر واقعی داخل WPF WebBrowser (IE11/Trident): استایل محاسبه‌شده و پیکسل‌های
:: رنگی هر عنصر <code> و اولین <mark> را در فایل خروجی می‌نویسد (برای عیب‌یابی CI)
MdViewer.exe docs\README.md --live-dom-check -o livedom.txt
```

---

## کلیدهای میانبر (Keyboard Shortcuts)

| کلید میانبر | عملکرد |
| :---: | :--- |
| <kbd>Ctrl</kbd> + <kbd>O</kbd> | باز کردن فایل مارک‌داون جدید |
| <kbd>Ctrl</kbd> + <kbd>E</kbd> | 🔨 باز کردن پنجره ساخت خروجی **HTML آفلاین تک‌فایلی** |
| <kbd>Ctrl</kbd> + <kbd>+</kbd> | بزرگ‌تر کردن اندازه فونت مطالعه |
| <kbd>Ctrl</kbd> + <kbd>-</kbd> | کوچک‌تر کردن اندازه فونت مطالعه |
| <kbd>Ctrl</kbd> + <kbd>0</kbd> | بازنشانی اندازه فونت به حالت استاندارد (۱۶ پیکسل) |
| <kbd>Ctrl</kbd> + <kbd>P</kbd> | چاپ سند یا ذخیره به صورت PDF |
| <kbd>Alt</kbd> + <kbd>Right</kbd> | بازگشت به سند مارک‌داون قبلی در تاریخچه پیمایش |
| <kbd>Alt</kbd> + <kbd>Left</kbd> | رفتن به سند مارک‌داون بعدی در تاریخچه پیمایش |
| <kbd>F5</kbd> | بازخوانی مجدد فایل جاری |

---

## راهنمای ساخت و اجرا (Build)

از آنجا که پروژه هیچ وابستگی به پکیج‌های خارجی ندارد و بر پایه `.NET Framework 4.5` است، روی هر ویندوزی در چند ثانیه کامپایل می‌شود:

### روش اول: اجرای اسکریپت یک‌کلیکی `build.bat`
کافی است روی فایل **`build.bat`** در ریشه مخزن دوبار کلیک کنید. این اسکریپت به طور خودکار `MSBuild` نصب‌شده روی ویندوز یا Visual Studio را پیدا کرده و نسخه نهایی را در مسیر زیر تولید می‌کند:

```text
MdViewer\bin\Release\MdViewer.exe
MdViewer\bin\Release\template.html
```

### روش دوم: Visual Studio یا دستور MSBuild
فایل `MdViewer.sln` را در **Visual Studio** باز کرده و روی `Start` کلیک کنید، یا در خط فرمان اجرا نمایید:

```bat
msbuild MdViewer.sln /p:Configuration=Release /p:Platform="Any CPU"
```

### روش سوم: دانلود مستقیم از GitHub Actions
در این مخزن گردش‌کار خودکار `.github/workflows/build-windows.yml` تنظیم شده است که با هر تغییر، نسخه پرتابل آماده اجرا (`MdViewer-Windows-net45.zip`) را در بخش **Actions -> Artifacts** گیت‌هاب تولید می‌کند.

---

## ساختار پوشه‌ها و معماری کدها

```text
mdViewer/
├── MdViewer.sln                           # فایل Solution ویژوال استودیو
├── build.bat                              # اسکریپت ساخت خودکار یک‌کلیکی روی ویندوز
├── .github/workflows/build-windows.yml    # ساخت خودکار فایل اجرایی در GitHub Actions
├── tools/check_embedded_js.py             # استخراج و اعتبارسنجی اسکریپت توکار نمایش زنده (ES5/IE11) با node --check
├── Samples/                               # مستندات نمونه فارسی با جدول و لینک‌های متقابل
│   ├── راهنمای-اصلی.md
│   ├── جداول-پیشرفته.md
│   └── معماری-و-امکانات.md
└── MdViewer/
    ├── MdViewer.csproj                    # پروژه WPF با هدف .NET Framework 4.5
    ├── template.html                      # قالب پیش‌فرض و قابل ویرایش HTML آفلاین (کنار فایل اصلی)
    ├── App.xaml / App.xaml.cs             # نقطه ورود برنامه، تم رابط کاربری و پردازشگر CLI
    ├── MainWindow.xaml / .cs              # پنجره اصلی نمایشگر، پنل کناری و تاریخچه پیمایش
    ├── ExportOfflineHtmlDialog.xaml / .cs # دیالوگ انتخاب حالت رهگیری لینک‌ها (all / same_dir / single)
    ├── Assets/
    │   ├── app.ico / app-icon.png         # آیکن چندرزولوشنه اختصاصی ویندوز (16px تا 256px)
    │   └── Fonts/                         # فونت‌های توکار Vazirmatn FD (اعداد فارسی) و استاندارد
    └── Core/
        ├── MarkdownParser.cs              # موتور پارسر کامل GFM بدون وابستگی خارجی
        ├── OfflineBundleExporter.cs       # خزنده لینک‌های مارک‌داون و سازنده خروجی تک‌فایلی آفلاین
        ├── HtmlDocumentBuilder.cs         # سازنده صفحه وب واکنش‌گرا برای نمایشگر داخلی
        ├── PersianDigitsHelper.cs         # مبدل هوشمند اعداد متن و جداول به فارسی با حفظ کدها
        ├── BrowserScriptBridge.cs         # پل ارتباطی COM برای باز کردن لینک‌های .md و کپی کد
        ├── BrowserEmulationHelper.cs      # فعال‌سازی رندر استاندارد IE11/Edge در رجیستری کاربر
        └── AppSettings.cs                 # ذخیره‌سازی تنظیمات فونت، سایز، پوسته و فایل‌های اخیر
```

---

## مجوز استفاده (License)

استفاده، ویرایش و انتشار این نرم‌افزار برای تمامی توسعه‌دهندگان و تیم‌های مستندسازی آزاد است. اگر این ابزار برایتان مفید بود، با دادن یک ⭐ (**Star**) در گیت‌هاب از پروژه حمایت کنید!

</div>

---

<div dir="ltr" align="left">

## English Summary

**MD Viewer** is a fast, zero-dependency Windows desktop application targeting **.NET Framework 4.5 (WPF)** designed for reading **Markdown (`.md`)** documents with a clean web-rendered layout, **RTL-first typography**, bundled **Vazirmatn (Persian Digits)** font, seamless **inter-document `.md` link navigation** (with Back/Forward history), and a built-in **Single-File Offline HTML Bundle Exporter** (`single` / `all` / `same_dir` link discovery modes using an editable `template.html` beside the executable).

The live desktop preview renders through the **same `template.html`** used by the offline exporter (fixed top header, TOC/search sidebar, highlight & annotation tooling), while font family, font size, direction (RTL/LTR), Persian digits and dark/light theme are applied **instantly in-place** via an ES5/IE11-compatible bridge script — no page reload, no scroll-position loss. The `--preview-check` CLI flag headlessly validates the generated live-viewer HTML (placeholder substitution, bridge presence, doc section markup) for CI pipelines. The companion `--live-dom-check` flag goes one step further: it renders the live-viewer HTML inside the real WPF `WebBrowser` control (IE11/Trident) and writes per-element diagnostics (innerText, computed color/background/font, bounding rect, plus a dark-pixel paint count captured via `WM_PRINT`) for inline `<code>` elements and the first `<mark>` to a text file — so font/rendering regressions can be caught without a display.

### Quick Build on Windows
Double-click `build.bat` or run:
```bat
msbuild MdViewer.sln /p:Configuration=Release /p:Platform="Any CPU"
```

</div>
