Sekiro Co-op Hub — بستهٔ قابل حمل نسخهٔ بتا 0.1.0
================================================

این بسته همهٔ چیزهایی را دارد که برای بازی co-op سکیرو لازم است:
  - خود لانچر (SekiroCoopHub.exe) — نیازی به نصب .NET ندارد
  - me3 (پوشهٔ me3) — ابزاری که ماد را داخل بازی تزریق می‌کند
  - ماد رسمی Sekiro Together 1.0.11-beta (پوشهٔ mod) — همان ZIP رسمی، با هش تأییدشده

راه‌اندازی (فقط یک بار برای هر کامپیوتر)
----------------------------------------
1) همهٔ فایل‌های این ZIP را در یک پوشهٔ دائمی از حالت فشرده خارج کنید
   (مثلاً D:\SekiroCoopHub). بسته را مستقیم از داخل ZIP اجرا نکنید.
2) SekiroCoopHub.exe را اجرا کنید.
3) Game Settings → پوشهٔ بازی را انتخاب کنید (پوشه‌ای که sekiro.exe دارد).
   نسخهٔ کرک‌شده خودکار شناسایی می‌شود و Steam لازم نیست.
4) Mod Manager → دکمهٔ «Install release ZIP» → فایل
   mod\sekiro-together-v1.0.11-beta.zip را انتخاب کنید.
   لانچر هش آرشیو و DLL را با نسخهٔ رسمی مقایسه می‌کند.
5) me3 خودکار پیدا می‌شود (پوشهٔ me3 کنار لانچر). اگر پیدا نشد، در Mod Manager
   دکمهٔ «Choose me3.exe» را بزنید و me3\bin\me3.exe را انتخاب کنید.
6) Host Game یا Join Game → رمز مشترک را وارد کنید → Save → Launch.

نکته‌های مهم
------------
- سیوهای بازی هیچ‌وقت بازنویسی نمی‌شوند. لانچر فقط آن‌ها را می‌خواند و پشتیبان می‌گیرد.
- هر دو بازیکن باید همان رمز و همان تنظیمات را داشته باشند.
- easy_talk_prompt پیش‌فرض 0 است؛ این رفع باگ «پرامپت گفتگو» در نسخهٔ 1.0.11-beta است.
- native_session روی نسخهٔ کرک‌شده خودکار 0 می‌شود (این نسخه‌ها SteamClient023 ندارند).
- پس از اولین بارگذاری سیو، برای گرفتن آیتم‌های co-op، بت معبد متروکه را روشن کنید:
  Kindred Bell (میزبان) / Kindred Charm (مهمان) / Severed Thread (خروج).

مجوزها
------
متن مجوز me3 در پوشهٔ me3 و مجوز ماد در فایل LICENSE.txt داخل ZIP ماد است.
توضیحات کامل: THIRD-PARTY-NOTICES.txt

English quick start
-------------------
Extract the whole archive to a permanent folder and run SekiroCoopHub.exe.
In Game Settings select the folder that contains sekiro.exe, then install
mod\sekiro-together-v1.0.11-beta.zip from Mod Manager. me3 is found
automatically next to the launcher. Prepare Host Game or Join Game and launch.
Saves are never overwritten; the launcher only reads and backs them up.
