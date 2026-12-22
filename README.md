<p align="center"><img src="logo-256.png" width="96" alt="PC Verdict logo"></p>

<h1 align="center">PC Verdict</h1>

<p align="center">
Check a used Windows PC before you buy it.<br>
Hardware details, stress tests, a guided checklist and a report you can share.
</p>

<p align="center"><a href="https://github.com/Meshoooooz/pc-verdict/releases/latest"><b>⬇ Download for Windows</b></a></p>

![The Full Test page after the automatic checks](docs/full-test.png)

## What it checks

**Automatic checks**: pick the **Light** test (about 2 minutes) or the **Heavy** test (long stress tests, about 10 minutes or more).

- Windows activation, and whether the PC is locked to a company or school (Autopilot, MDM, domain, work account)
- Drivers and devices
- Battery health: how much of its original capacity is left
- Disk health (wear, temperature, errors, hours powered on), a surface scan and a speed test
- Memory (RAM) test
- Processor stress test that watches for overheating
- Graphics card, with a 3D stress test
- Screen resolution: whether the screen runs at its full (native) resolution
- Wi-Fi, Bluetooth and internet

**Checks you do with the app's help**: screen quality (colors, dead pixels, 4K video), keyboard (every key), touchpad and mouse, speakers and microphone, camera, charger, battery runtime, USB and other ports, and the physical condition.

**The report** shows the verdict, every result and the hardware details. Save it as a PDF, a picture or a web page and send it to the buyer.

![Choosing the Light or Heavy test](docs/choose-test.png)

![The 3D stress test](docs/3d-test.png)

## Install

1. Download **PCVerdict-Setup.exe** from the [latest release](https://github.com/Meshoooooz/pc-verdict/releases/latest).
2. Run it and press **Install**.

Windows may show *"Windows protected your PC"* because the app isn't signed: choose **More info › Run anyway**.

No install wanted? Download **PCVerdict.exe** from the same release and run it directly, for example from a USB stick on the PC you're checking. It comes without the 4K test video.

PC Verdict asks for administrator rights each time it opens: it needs them to read the disk's health and to scan the disk.

**Needs** Windows 10 or 11. Nothing else to install.

## 4K test video

The setup installs a 4K test video for the Display page: a colorful macaw parrot clip (3840 × 2160, 20 seconds, 33 MB) from [Mixkit](https://mixkit.co), under the [Mixkit Stock Video Free License](https://mixkit.co/license/), re-encoded to a smaller file. Press **Play 4K video** on the Display page.

To test with other videos, put them in the `Videos` folder inside the install folder, or press **Choose another…**. The portable `PCVerdict.exe` comes without the video: choose any video when the app asks, or put videos in a `Videos` folder next to it.

## Build it yourself

No Visual Studio needed: the scripts use the C# compiler that comes with Windows.

```powershell
.\build.ps1                   # PCVerdict.exe
.\tools\make-test-video.ps1   # setup\video: the 4K test video the setup installs (downloads the Mixkit clip, about 95 MB)
.\setup\build-setup.ps1       # dist\PCVerdict-Setup.exe (builds the app first)
.\tools\make-icon.ps1         # PCVerdict.ico and the logo pictures, drawn from Logo.cs
```

## Command line

```powershell
PCVerdict.exe /auto "C:\Reports\report"           # runs the automatic checks, saves report.pdf, .png and .html
PCVerdict.exe /auto "C:\Reports\report" /heavy    # the same with the Heavy test
```

## بالعربي

**PC Verdict** برنامج لويندوز لفحص اللابتوب أو الكمبيوتر المستعمل قبل الشراء. يعرض مواصفات الجهاز ويختبر بنفسه البطارية والهارد والرامات والمعالج وكارت الشاشة والواي فاي، ثم يرشدك خطوة بخطوة لفحص الشاشة والكيبورد والتاتش باد والسماعات والكاميرا والمنافذ. وفي النهاية يعطيك تقريرًا تحفظه PDF أو صورة وترسله للمشتري.

حمّل **PCVerdict-Setup.exe** من [آخر إصدار](https://github.com/Meshoooooz/pc-verdict/releases/latest).

---

Made by [Glow Digital](https://www.glowdigital.me).
