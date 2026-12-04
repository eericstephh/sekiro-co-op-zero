<div align="center">

<img src="docs/banner.jpg" alt="Sekiro Co-op Zero — Moonlit Ronin, Castle of Snow" width="100%">

# Sekiro Co-op Zero

**یک لانچر ویندوزی برای بازی دو نفره در Sekiro — با یک کلیک هاست/جوین روی ZeroTier**

[English](#english) · [فارسی](#فارسی)

![Version](https://img.shields.io/badge/version-0.2.1-b3261e)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)
![License](https://img.shields.io/badge/license-MIT-2f6f4e)

</div>

> [!IMPORTANT]
> This is a **fan-made, unofficial beta**. It configures the [Sekiro Co-op](https://github.com/Tihvert/sekiro-coop) mod and launches the game; it does not add multiplayer by itself. Back up your saves anyway.

---

# English

## What this is

Sekiro Co-op Zero is a Windows launcher for the **Sekiro Co-op** mod. It removes the error-prone setup around the mod:

- installs the bundled **Sekiro Co-op `1.0.11-beta`** mod automatically on first launch (no manual file copying);
- checks the game, the mod and the loader before launching;
- writes only the mod settings the mod itself documents;
- prepares a **host** or **join** profile (password, player name, player limit, transport, address);
- starts the game through [me3](https://github.com/garyttierney/me3) with the right profile;
- finds other launchers on the same ZeroTier network and shows a **Join** button for each host;
- reads the mod's own log and reports only what it can prove.

**What it is not:** a mod, a game patch, an item cheat, a lobby/cloud service, or a replacement for the in-game overlay. The overlay inside the game is the only authority on whether a session exists.

> Independent project. Not affiliated with FromSoftware, Activision, or the Sekiro Co-op author.

## Features

| Area | What it does |
| --- | --- |
| **Home** | One-tap ZeroTier connect, network and IP, transport/relay readout, online hunters, discovered hosts with a **Join this world** button, and a cracked-build compatibility card. |
| **Presence** | Every launcher announces itself on the same ZeroTier network over UDP `28110`. Hosts publish their join address; peers expire when they stop announcing. The co-op password is **never** broadcast. Works in the background, so a host stays visible on any page. |
| **Host** | Player name, shared password, player limit (2–6), ZeroTier/LAN UDP transport, adapter, port (`28100` default), and a copyable join code. |
| **Join** | Direct `IP:port` or join code, recent hosts, and address validation. Hostnames are rejected because the mod does not accept them. |
| **Mod Manager** | Installs the bundled official release, verifies the archive and DLL by SHA-256, and keeps versioned installs you can switch without deleting anything. |
| **Cracked builds** | Detects the mod's exact `68,005,144`-byte `sekiro.exe` gate and can apply a **hash-verified, reversible** patch to `sekiro_coop.dll` for repacked 1.06 executables. A backup is kept and **Restore** is one click. |
| **Network** | Classifies adapters (LAN, ZeroTier, VPN), recommends a reachable address, explains firewall rules, and runs a local UDP bind test. |
| **Game Settings** | Detects the installation, Steam manifest and executable metadata; edits the mod INI with timestamped backups. |
| **Logs** | Launcher log with search/export, plus a read-only tail of the mod log. Passwords are redacted. |
| **Safety** | DPAPI-protected settings, no telemetry, no cloud calls, and a save-privacy contract enforced in code. |
| **UI** | Japanese-inspired theme (sumi ink, washi paper, aged gold, vermilion) with a custom multi-size icon. |

## Requirements

- **Windows 10 or 11, 64-bit.**
- **Sekiro: Shadows Die Twice, version 1.06.** A Steam install needs Steam running; a game folder Steam does not manage can be selected manually — the launcher injects the mod the same way.
- **[.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)** — the portable package is framework-dependent. The installer carries its own runtime.
- **[ZeroTier One](https://www.zerotier.com/download/)** — recommended for internet co-op. All players must join the **same** ZeroTier network.
- **The co-op mod** — bundled inside the portable package and installed automatically. You do not need to download it separately.

The mod accepts **2–6 players**. Two players is the well-tested path; the mod author states 3+ parties are unit-tested only.

## Download and first run

1. Download **`SekiroCoopZero-0.2.1-win-x64.zip`** from [Releases](../../releases).
2. **Extract the whole folder** somewhere permanent (do not run it from inside the ZIP, and do not put it inside the game folder).
3. Run **`SekiroCoopZero.exe`**. On SmartScreen: **More info → Run anyway**.
4. On the first launch the launcher installs the bundled mod into `%LOCALAPPDATA%\SekiroCoopHub\mods` and verifies it.
5. If Windows Firewall asks, **Allow** on **Private** networks. The launcher also creates a rule for UDP `28100` and `28110`; the first time this needs one **UAC** confirmation.
6. In **Game Settings**, point the launcher at your Sekiro folder if it was not detected.

> The launcher never modifies or syncs your normal save (`S0000.sl2`). The co-op save the game writes (`S0000.coop.sl2`) belongs to the game.

## ZeroTier setup (all players)

ZeroTier puts every player on one virtual LAN, so the mod's UDP traffic needs **no router port forwarding**.

1. Install **ZeroTier One** and open it from the system tray.
2. Join the **same network ID** on every PC (the host's network, or a public one — see the Iranian guide below).
3. Wait until ZeroTier shows **OK / Connected** and gives each PC a `192.168.x.x` or `10.x.x.x` address.
4. Open the launcher → **Home**. The ZeroTier card should show **Connected**, the network ID and your IP. If the service is stopped, press **Connect** and accept the administrator prompt once.
5. Make sure every player is on the **same** network. Different networks cannot see each other.

### Iranian players — using Bazitory ZeroTier servers

If you are in Iran, or you are playing while normal international access is limited, use the public **ZeroTier servers from [Bazitory (بازی‌طوری)](https://bazitory.com/zerotier)**. Bazitory provides ZeroTier connection servers specifically for playing LAN-style games during internet outages or on the national network.

1. Open **[bazitory.com/zerotier](https://bazitory.com/zerotier)**.
2. In the **سرورها (servers)** list, copy one public network ID — for example **`BAZITORY.COM_01`**, `_02` or `_03`. Each player must join the **same** server.
3. In the ZeroTier tray icon choose **Join Network…**, paste the ID and confirm.
4. Wait for the status to become **OK** and note the assigned IP.
5. In the launcher **Home**, confirm the ZeroTier card is **Connected** and shows that IP.

Useful Bazitory links:

- ZeroTier servers and client download: <https://bazitory.com/zerotier>
- Control panel: <https://panel.bazitory.com>
- FAQ and troubleshooting: <https://bazitory.com/faq>

Bazitory is an independent community service. This project is not affiliated with it and does not control its servers or availability.

## Host a session

1. Open **Host Game**.
2. Set a **player name**, a **shared password** (an empty password disables co-op), and the **player limit** (2–6).
3. Keep the transport on **ZeroTier / LAN (UDP)** and the port on **`28100`**. Let the launcher pick the ZeroTier adapter (it prefers it automatically).
4. Press **Save host setup**, then **Launch host session**.
5. In game, rest at the **Dilapidated Temple** idol and ring the **Kindred Bell**.
6. Stay in the game. Other launchers on the same ZeroTier network will see your host and show **Join this world**.

## Join a session

1. Open **Join Game** (or press **Join this world** on the Home card).
2. Enter the **same password** and your player name.
3. Use the host's ZeroTier IP and port, or paste the join code (`192.168.x.x:28100`).
4. Press **Save join setup**, then **Launch and join**.
5. In game, rest at the idol and use the **Kindred Charm**.

| Item | Used by | Purpose |
| --- | --- | --- |
| **Kindred Bell** | Host | Opens the world. Ring it before companions use the Charm. |
| **Kindred Charm** | Joiner | Joins the host's world. |
| **Severed Thread** | Everyone | Leaves the session cleanly. |

The mod grants these items after the intro; the launcher cannot create or inject them.

## Leaving a session

1. Joiners use the **Severed Thread** first.
2. The host uses it last.
3. Quit from the game menu.

## Cracked / repacked 1.06 builds

The mod refuses to run on a `sekiro.exe` whose size is not exactly **`68,005,144`** bytes, which is common with repacks. The launcher:

- shows the exact size gate in the **Cracked-build compatibility** card;
- applies the known compatibility patch **only** to the official `sekiro_coop.dll` (matched by SHA-256), never to an unknown DLL;
- verifies the patched hash, keeps a `.official-backup`, and offers **Restore**;
- applies the patch automatically at launch when the executable size differs, so you do not have to hunt for the button.

This patch only relaxes the size check inside the mod. It does not patch the game executable and does not bypass any DRM. If the game build is not 1.06, replace the executable with a clean 1.06 one.

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| Launcher does not start | Install the **.NET 8 Desktop Runtime (x64)**. |
| No host appears on Home | Both players must be on the **same ZeroTier network**; allow the launcher through Windows Firewall; wait a few seconds. |
| Host card appears but Join fails | Same password, same port (`28100`), and a reachable host IP. Try reconnecting ZeroTier. |
| `mod is off` / `Wrong Sekiro version` | Open **Home → Cracked-build compatibility** and apply the patch, or use a clean 1.06 `sekiro.exe`. |
| Companion cannot see NPC dialogue | Known limitation of the mod, not the launcher. |
| Item drops differ per player | Known limitation of the mod. |
| Attack/movement sounds are local only | Known limitation of the mod. |
| Some boss fights reject extra players | Known limitation of the mod. |

The last four rows are limitations of **Sekiro Co-op `1.0.11-beta`** itself. The launcher only prepares, launches and observes; it cannot change in-game synchronization.

## What the launcher refuses to do

- Bypass DRM, licenses or protection, or patch game executables.
- Inject or edit items, item IDs or inventory state.
- Fabricate lobbies, players or connection states.
- Report a session as connected without mod-log evidence.
- Print passwords into logs or diagnostics.

## Where data lives

| Item | Location |
| --- | --- |
| Launcher settings (DPAPI, current user) | `%APPDATA%\SekiroCoopHub\settings.dat` |
| Logs | `%LOCALAPPDATA%\SekiroCoopHub\logs` |
| Backups | `%LOCALAPPDATA%\SekiroCoopHub\backups` |
| Installed mod + me3 profile | `%LOCALAPPDATA%\SekiroCoopHub\mods` |
| Mod log (read-only) | `%LOCALAPPDATA%\sekiro-coop\log.txt` |

The mod stores its password in plain text inside its own INI. Keep that folder private and treat exported diagnostics as sensitive.

## Build from source

Requires the **.NET 8 SDK** on Windows.

> The source tree does not include the third-party binaries (me3 and the mod). A source build compiles and runs, but the automatic mod install needs the release package, or those files copied into `src/SekiroCoopHub.Presentation/Resources`.

```powershell
git clone https://github.com/eericstephh/sekiro-co-op-zero.git
cd sekiro-co-op-zero
dotnet build SekiroCoopHub.sln -c Release
dotnet test tests/SekiroCoopHub.Tests/SekiroCoopHub.Tests.csproj
dotnet run --project src/SekiroCoopHub.Presentation/SekiroCoopHub.Presentation.csproj
```

To build the Windows packages (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
powershell -ExecutionPolicy Bypass -File installer/build-installer.ps1
powershell -ExecutionPolicy Bypass -File installer/build-portable.ps1
```

## Repository layout

```
src/                 six projects: Core, Networking, ModIntegration, Infrastructure, ViewModels, Presentation
tests/               xUnit suite
docs/                architecture, installation, mod integration, testing
installer/           Inno Setup script and packaging scripts
Directory.Build.props central version and compiler settings
SekiroCoopHub.sln    solution
```

## Credits and legal

- **[Sekiro Co-op](https://github.com/Tihvert/sekiro-coop)** by Tihvert — the co-op mod (MIT). The portable package bundles its official `1.0.11-beta` release under that license; the source repository does not contain game or mod binaries.
- **[me3](https://github.com/garyttierney/me3)** by Gary Tierney — the mod loader (MIT / Apache-2.0).
- **Bazitory (بازی‌طوری)** — independent ZeroTier community service for players in Iran.
- **Sekiro: Shadows Die Twice** is a trademark of FromSoftware, published by Activision. This project ships no game assets or executables.
- This project is unofficial and not affiliated with or endorsed by any of the above. It is released under the [MIT License](LICENSE).

---

<div dir="rtl" align="right">

# فارسی

## این برنامه چیست؟

**Sekiro Co-op Zero** یک لانچر ویندوزی برای ماد **Sekiro Co-op** است. کارش این است که دردسر راه‌اندازی این ماد را حذف کند:

- ماد **Sekiro Co-op نسخهٔ `1.0.11-beta`** را بار اول خودکار نصب می‌کند (لازم نیست فایل یا پوشه‌ای را دستی کپی کنی)؛
- قبل از اجرا، بازی، ماد و لودر را بررسی می‌کند؛
- فقط همان تنظیماتی را می‌نویسد که خود ماد معرفی کرده است؛
- پروفایل **هاست** یا **جوین** می‌سازد (پسورد، نام بازیکن، تعداد بازیکن، نوع اتصال، آدرس)؛
- بازی را با پروفایل درست از طریق [me3](https://github.com/garyttierney/me3) اجرا می‌کند؛
- لانچرهای دیگر روی همان شبکهٔ ZeroTier را پیدا می‌کند و کنار هر هاست دکمهٔ **Join** می‌گذارد؛
- لاگ خود ماد را می‌خواند و فقط چیزی را گزارش می‌کند که قابل اثبات باشد.

**این برنامه چه چیزی نیست:** ماد، پچ بازی، تقلب آیتم، سرویس لابی/ابری، یا جایگزین اورلی داخل بازی نیست. تنها مرجع اینکه یک نشست واقعاً برقرار است، اورلی داخل بازی است.

> پروژه‌ای مستقل و غیررسمی است؛ وابسته به FromSoftware، Activision یا سازندهٔ ماد نیست.

## امکانات

| بخش | کار |
| --- | --- |
| **Home** | اتصال یک‌کلیکی به ZeroTier، نمایش شبکه و IP، وضعیت اتصال، لیست بازیکنان آنلاین، هاست‌های پیدا‌شده با دکمهٔ **Join this world** و کارت سازگاری نسخهٔ کرک‌شده. |
| **Presence** | هر لانچر روی همان شبکهٔ ZeroTier با UDP `28110` خودش را اعلام می‌کند. هاست آدرس جوین را منتشر می‌کند و بازیکن خارج‌شده بعد از چند ثانیه حذف می‌شود. پسورد coop **هرگز** broadcast نمی‌شود. این کار در پس‌زمینه ادامه دارد، پس هاست لازم نیست صفحهٔ Home را باز نگه دارد. |
| **Host** | نام بازیکن، پسورد مشترک، سقف بازیکن (۲ تا ۶)، اتصال ZeroTier/LAN با UDP، انتخاب آداپتر، پورت (پیش‌فرض `28100`) و کد جوین قابل کپی. |
| **Join** | آدرس مستقیم `IP:port` یا کد جوین، هاست‌های اخیر و اعتبارسنجی آدرس. چون ماد نام دامنه را قبول نمی‌کند، فقط IP پذیرفته می‌شود. |
| **Mod Manager** | نسخهٔ رسمی همراه برنامه را نصب و آرشیو و DLL را با SHA-256 بررسی می‌کند؛ نسخه‌های قبلی هم می‌مانند تا بدون حذف چیزی جابه‌جا شوی. |
| **نسخهٔ کرک‌شده** | همان شرط دقیق **`68,005,144` بایت** برای `sekiro.exe` را نشان می‌دهد و می‌تواند پچ سازگاری را فقط روی `sekiro_coop.dll` رسمی (با تطبیق هش) بزند. پچ **برگشت‌پذیر** است، بکاپ می‌گیرد و دکمهٔ **Restore** دارد. |
| **Network** | نوع آداپترها (LAN، ZeroTier، VPN) را تشخیص می‌دهد، آدرس مناسب را پیشنهاد می‌دهد، قانون فایروال را توضیح می‌دهد و تست محلی UDP انجام می‌دهد. |
| **Game Settings** | نصب بازی، فایل Steam و مشخصات فایل اجرایی را جدا نشان می‌دهد؛ ویرایشگر INI با بکاپ زمان‌دار دارد. |
| **Logs** | لاگ لانچر با جست‌وجو و خروجی، به‌همراه نمایش فقط‌خواندنی لاگ ماد. پسوردها حذف می‌شوند. |
| **ایمنی** | تنظیمات با DPAPI محافظت می‌شود، هیچ تلمتری یا تماس ابری ندارد و قرارداد حفظ سیو در کد اعمال شده است. |
| **ظاهر** | تم الهام‌گرفته از ژاپن (مرکب سیاه، کاغذ واشی، طلای کهنه، قرمز شُو) با آیکون اختصاصی چنداندازه. |

## پیش‌نیازها

- **ویندوز ۱۰ یا ۱۱، ۶۴ بیتی.**
- **Sekiro: Shadows Die Twice نسخهٔ ۱.۰۶.** اگر نسخهٔ استیم است، Steam باید باز باشد. پوشه‌ای که Steam مدیریت نمی‌کند را هم می‌توان دستی انتخاب کرد؛ ماد به همان روش تزریق می‌شود.
- **[.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)** — نسخهٔ پرتابل به آن نیاز دارد. نسخهٔ نصبی runtime خودش را دارد.
- **[ZeroTier One](https://www.zerotier.com/download/)** — برای بازی آنلاین پیشنهاد می‌شود. همهٔ بازیکن‌ها باید به **یک شبکهٔ** ZeroTier وصل باشند.
- **ماد coop** — داخل بستهٔ پرتابل هست و خودکار نصب می‌شود؛ لازم نیست جدا دانلودش کنی.

ماد از **۲ تا ۶ بازیکن** پشتیبانی می‌کند. حالت دو نفره بهترین حالت تست‌شده است؛ به گفتهٔ سازندهٔ ماد، گروه‌های ۳ نفره و بیشتر فقط تست واحد شده‌اند.

## دانلود و اولین اجرا

1. فایل **`SekiroCoopZero-0.2.1-win-x64.zip`** را از [Releases](../../releases) دانلود کن.
2. **کل پوشه را اکسترکت کن** در یک مسیر ثابت (از داخل ZIP اجرا نکن و داخل پوشهٔ بازی نگذار).
3. **`SekiroCoopZero.exe`** را اجرا کن. اگر SmartScreen آمد: **More info → Run anyway**.
4. بار اول، لانچر ماد همراه را در `%LOCALAPPDATA%\SekiroCoopHub\mods` نصب و بررسی می‌کند.
5. اگر Windows Firewall پرسید، روی شبکهٔ **Private** گزینهٔ **Allow** را بزن. لانچر خودش هم یک قانون برای UDP `28100` و `28110` می‌سازد؛ بار اول یک تأیید **UAC** لازم است.
6. اگر بازی خودکار پیدا نشد، در **Game Settings** پوشهٔ Sekiro را انتخاب کن.

> لانچر هیچ‌وقت سیو معمولی‌ات (`S0000.sl2`) را تغییر نمی‌دهد یا sync نمی‌کند. سیو coop که خود بازی می‌نویسد (`S0000.coop.sl2`) مال بازی است، نه لانچر.

## راه‌اندازی ZeroTier (برای همهٔ بازیکن‌ها)

ZeroTier همهٔ بازیکن‌ها را در یک LAN مجازی قرار می‌دهد، پس ترافیک UDP ماد **به port forwarding روی روتر نیاز ندارد**.

1. **ZeroTier One** را نصب کن و از سینی سیستم بازش کن.
2. روی **همهٔ کامپیوترها** به **یک network ID** وصل شو (شبکهٔ هاست یا یکی از سرورهای عمومی — بخش ایرانی‌ها را ببین).
3. صبر کن تا ZeroTier وضعیت **OK / Connected** بگیرد و به هر سیستم یک آدرس `192.168.x.x` یا `10.x.x.x` بدهد.
4. لانچر → **Home**. کارت ZeroTier باید **Connected**، شناسهٔ شبکه و IP تو را نشان بدهد. اگر سرویس خاموش بود، **Connect** را بزن و یک‌بار تأیید Administrator بده.
5. مطمئن شو همه روی **همان** شبکه‌اند؛ شبکه‌های مختلف همدیگر را نمی‌بینند.

### کاربران ایرانی — استفاده از سرورهای ZeroTier سایت بازی‌طوری

اگر در ایران هستی، یا وقتی دسترسی اینترنت بین‌الملل محدود است بازی می‌کنی، از سرورهای عمومی **ZeroTier سایت [بازی‌طوری (Bazitory)](https://bazitory.com/zerotier)** استفاده کن. بازی‌طوری سرورهای اتصال ZeroTier را مخصوص بازی‌های LAN در شرایط قطعی اینترنت یا اینترنت ملی ارائه می‌دهد.

1. صفحهٔ **[bazitory.com/zerotier](https://bazitory.com/zerotier)** را باز کن.
2. در فهرست **سرورها**، یکی از شناسه‌های عمومی را کپی کن — مثلاً **`BAZITORY.COM_01`**، `_02` یا `_03`. **همهٔ بازیکن‌ها باید همان سرور را انتخاب کنند.**
3. روی آیکون ZeroTier در سینی سیستم **Join Network…** را بزن، شناسه را بچسبان و تأیید کن.
4. صبر کن وضعیت **OK** شود و IP اختصاص‌داده‌شده را ببین.
5. در **Home** لانچر مطمئن شو کارت ZeroTier **Connected** است و همان IP را نشان می‌دهد.

لینک‌های مفید بازی‌طوری:

- سرورهای ZeroTier و دانلود کلاینت: <https://bazitory.com/zerotier>
- پنل: <https://panel.bazitory.com>
- سوالات پرتکرار و رفع مشکل: <https://bazitory.com/faq>

بازی‌طوری یک سرویس مستقل و مردمی است؛ این پروژه وابسته به آن نیست و کنترلی روی سرورها یا در دسترس بودنش ندارد.

## هاست شدن

1. صفحهٔ **Host Game** را باز کن.
2. **نام بازیکن**، **پسورد مشترک** (پسورد خالی یعنی coop خاموش) و **سقف بازیکن** (۲ تا ۶) را بگذار.
3. نوع اتصال را روی **ZeroTier / LAN (UDP)** و پورت را روی **`28100`** نگه دار. بگذار لانچر خودش آداپتر ZeroTier را انتخاب کند.
4. **Save host setup** و بعد **Launch host session** را بزن.
5. داخل بازی، کنار بت **Dilapidated Temple** استراحت کن و **Kindred Bell** را بزن.
6. داخل بازی بمان. بقیهٔ لانچرها روی همان شبکهٔ ZeroTier هاست تو را می‌بینند و دکمهٔ **Join this world** نمایش داده می‌شود.

## جوین شدن

1. صفحهٔ **Join Game** را باز کن (یا روی کارت Home دکمهٔ **Join this world** را بزن).
2. **همان پسورد** و نام بازیکن را وارد کن.
3. IP و پورت ZeroTier هاست را بزن، یا کد جوین (`192.168.x.x:28100`) را بچسبان.
4. **Save join setup** و بعد **Launch and join** را بزن.
5. داخل بازی، کنار بت استراحت کن و **Kindred Charm** را استفاده کن.

| آیتم | برای | کار |
| --- | --- | --- |
| **Kindred Bell** | هاست | دنیا را باز می‌کند. قبل از استفادهٔ همراه‌ها از Charm باید زده شود. |
| **Kindred Charm** | جوینر | به دنیای هاست وصل می‌شود. |
| **Severed Thread** | همه | خروج تمیز از نشست. |

این آیتم‌ها را خود ماد بعد از مقدمهٔ بازی می‌دهد؛ لانچر نمی‌تواند بسازد یا تزریق کند.

## خروج از نشست

1. اول جوینرها **Severed Thread** را بزنند.
2. آخر از همه هاست بزند.
3. از منوی بازی خارج شو.

## نسخهٔ کرک‌شده / رپک ۱.۰۶

ماد روی `sekiro.exe`ی که حجمش دقیقاً **`68,005,144` بایت** نباشد اجرا نمی‌شود و این با رپک‌ها رایج است. لانچر:

- همان شرط حجم را در کارت **Cracked-build compatibility** نشان می‌دهد؛
- پچ سازگاری را **فقط** روی `sekiro_coop.dll` رسمی (با تطبیق SHA-256) می‌زند، نه روی DLL ناشناس؛
- هش نتیجه را بررسی می‌کند، فایل `.official-backup` نگه می‌دارد و **Restore** دارد؛
- موقع لانچ، اگر حجم exe فرق داشته باشد، پچ را خودکار می‌زند.

این پچ فقط شرط حجم داخل ماد را آسان می‌کند؛ exe بازی را تغییر نمی‌دهد و هیچ DRM را دور نمی‌زند. اگر نسخهٔ بازی ۱.۰۶ نیست، باید exe سالم ۱.۰۶ جایگزین شود.

## رفع مشکل

| نشانه | راه‌حل |
| --- | --- |
| لانچر باز نمی‌شود | **.NET 8 Desktop Runtime (x64)** را نصب کن. |
| هیچ هاستی در Home نیست | هر دو نفر باید روی **همان شبکهٔ ZeroTier** باشند؛ لانچر را در فایروال ویندوز مجاز کن؛ چند ثانیه صبر کن. |
| هاست دیده می‌شود ولی Join نمی‌گیرد | پسورد، پورت (`28100`) و قابل‌دسترس بودن IP هاست را چک کن؛ ZeroTier را دوباره وصل کن. |
| `mod is off` یا `Wrong Sekiro version` | **Home → Cracked-build compatibility** را باز کن و پچ را بزن، یا از `sekiro.exe` سالم ۱.۰۶ استفاده کن. |
| جوینر دیالوگ NPC را نمی‌بیند | محدودیت خود ماد است، نه لانچر. |
| دراپ آیتم‌ها برای هر بازیکن فرق دارد | محدودیت خود ماد است. |
| صدای حمله/حرکت فقط برای خود بازیکن می‌آید | محدودیت خود ماد است. |
| بعضی باس‌ها بازیکن اضافه قبول نمی‌کنند | محدودیت خود ماد است. |

چهار مورد آخر مربوط به خود **Sekiro Co-op `1.0.11-beta`** است؛ لانچر فقط آماده‌سازی، اجرا و مشاهده می‌کند و روی همگام‌سازی داخل بازی کنترلی ندارد.

## چیزهایی که لانچر انجام نمی‌دهد

- دور زدن DRM، لایسنس یا محافظت، یا پچ کردن فایل اجرایی بازی.
- تزریق یا ویرایش آیتم، شناسهٔ آیتم یا موجودی.
- ساختن لابی، بازیکن یا وضعیت اتصال الکی.
- اعلام «وصل شد» بدون شاهد در لاگ ماد.
- نوشتن پسورد در لاگ یا خروجی تشخیصی.

## محل ذخیرهٔ داده‌ها

| مورد | مسیر |
| --- | --- |
| تنظیمات لانچر (DPAPI، کاربر فعلی) | `%APPDATA%\SekiroCoopHub\settings.dat` |
| لاگ‌ها | `%LOCALAPPDATA%\SekiroCoopHub\logs` |
| بکاپ‌ها | `%LOCALAPPDATA%\SekiroCoopHub\backups` |
| ماد نصب‌شده و پروفایل me3 | `%LOCALAPPDATA%\SekiroCoopHub\mods` |
| لاگ ماد (فقط خواندنی) | `%LOCALAPPDATA%\sekiro-coop\log.txt` |

ماد پسورد را به‌صورت متن ساده در INI خودش نگه می‌دارد. آن پوشه را خصوصی نگه دار و خروجی‌های تشخیصی را محرمانه بدان.

## ساخت از سورس

به **.NET 8 SDK** روی ویندوز نیاز دارد.

> مخزن سورس باینری‌های شخص ثالث (me3 و ماد) را ندارد. بیلد از سورس کامپایل و اجرا می‌شود، ولی نصب خودکار ماد به بستهٔ ریلیز نیاز دارد، یا باید آن فایل‌ها را در `src/SekiroCoopHub.Presentation/Resources` قرار بدهی.

```powershell
git clone https://github.com/eericstephh/sekiro-co-op-zero.git
cd sekiro-co-op-zero
dotnet build SekiroCoopHub.sln -c Release
dotnet test tests/SekiroCoopHub.Tests/SekiroCoopHub.Tests.csproj
dotnet run --project src/SekiroCoopHub.Presentation/SekiroCoopHub.Presentation.csproj
```

برای ساخت بستهٔ ویندوز (نیازمند [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
powershell -ExecutionPolicy Bypass -File installer/build-installer.ps1
powershell -ExecutionPolicy Bypass -File installer/build-portable.ps1
```

## ساختار مخزن

```
src/                 شش پروژه: Core, Networking, ModIntegration, Infrastructure, ViewModels, Presentation
tests/               تست‌های xUnit
docs/                معماری، نصب، یکپارچگی ماد، تست
installer/           اسکریپت Inno Setup و بسته‌بندی
Directory.Build.props نسخهٔ مرکزی و تنظیمات کامپایلر
SekiroCoopHub.sln    solution
```

## اعتبارها و حقوق

- **[Sekiro Co-op](https://github.com/Tihvert/sekiro-coop)** ساختهٔ Tihvert — ماد coop (MIT). بستهٔ پرتابل نسخهٔ رسمی `1.0.11-beta` را طبق همان لایسنس همراه دارد؛ مخزن سورس هیچ فایل بازی یا باینری ماد را شامل نمی‌شود.
- **[me3](https://github.com/garyttierney/me3)** ساختهٔ Gary Tierney — لودر ماد (MIT / Apache-2.0).
- **بازی‌طوری (Bazitory)** — سرویس مستقل و مردمی ZeroTier برای بازیکنان ایران.
- **Sekiro: Shadows Die Twice** علامت تجاری FromSoftware و منتشرشده توسط Activision است. این پروژه هیچ فایل بازی یا اجرایی همراه ندارد.
- این پروژه غیررسمی است و وابسته به هیچ‌کدام از موارد بالا نیست. تحت [لایسنس MIT](LICENSE) منتشر می‌شود.

</div>
