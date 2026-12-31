<p align="center">
  <img src="assets/banner.svg" alt="OpenCore Universal AutoBuilder Banner" width="100%"/>
</p>

> **Development preview** · [Automation guide (Spanish)](AUTOMATIZACIONES.es.md) · [Validation](VALIDACION.es.md). Downloads below refer to stable v2.2.0. The preview keeps the EFI beside the app and requires review for unverified hardware. Test on spare media only.

<p align="center">
  <strong>🇺🇸 English</strong> &nbsp;|&nbsp; <a href="README.es.md">🇲🇽 Español</a>
</p>

<p align="center">
  <a href="https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest"><img src="https://img.shields.io/github/v/release/alvanmarsel-prog/OpenCore-Universal-AutoBuilder?style=for-the-badge&color=0071C5" alt="Latest Release"/></a>
  <img src="https://img.shields.io/badge/OpenCore-1.0.8%20RELEASE-22c55e?style=for-the-badge" alt="OpenCore 1.0.8"/>
  <img src="https://img.shields.io/badge/macOS-Sequoia%2015.8.x-3b82f6?style=for-the-badge" alt="macOS Sequoia"/>
  <img src="https://img.shields.io/badge/Intel-6th%20to%2014th%20Gen-8b5cf6?style=for-the-badge" alt="Intel 6th-14th Gen"/>
  <img src="https://img.shields.io/badge/Validation-ocvalidate%201.0.8-f97316?style=for-the-badge" alt="ocvalidate"/>
</p>

---

### Stop spending 12 hours hand-editing `config.plist`.

**OpenCore Universal AutoBuilder** is a **100% deterministic, zero-AI, 1-click Hackintosh builder & macOS post-install auto-fixer** for **Intel 6th–14th Gen laptops, mini-PCs, and desktops** — built on the official **Dortania OpenCore Install Guide**, **OpenCore 1.0.8**, and **6 real-silicon reverse-engineering breakthroughs** (including **Tiger Lake HDMI Audio + S3 Sleep**, **AMFI-Safe VP9 8/10-bit HDR HW Decode**, **QuickSync HEVC 8/10-bit 4K HW Encode**, and **Native Thunderbolt 4 / USB4 via patched `OpenUSB4`**).

> **Zero black boxes. Zero guesswork.** Every generated `config.plist` is compiled deterministically from your real hardware inventory, stamped with a fresh `macserial.exe` SMBIOS, and **strictly verified by OpenCore's official `ocvalidate 1.0.8` before it touches your USB or SSD**.

---

## ⚡ Download — 1-Click Native Installers

Grab the latest ready-to-run executables from **[GitHub Releases](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest)**:

| OS | Download | What it does in 1 click |
|---|---|---|
| **Windows 10 / 11** | [`OpenCore-Universal-USB-Creator.exe`](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest/download/OpenCore-Universal-USB-Creator.exe) | Scans your exact PC hardware **+ live ACPI DSDT (`GetSystemFirmwareTable`)** *(or pick from 8 Offline Target PC Presets)* → compiles a tailored **OpenCore 1.0.8 EFI** with `#Revision` telemetry & aux tools → validates with `ocvalidate.exe` → generates unique SMBIOS (`macserial.exe`) → formats GPT+FAT32 USB → downloads **Sequoia 15 / Sonoma 14 / Ventura 13** from Apple with **cryptographic `CNKL` SHA-256 + RSA-2048 verification** → embeds **`Universal Hackintosh Installer.app`** *(also includes **"Export EFI Only"**)* |
| **macOS** | [`OpenCore-Universal-Installer-macOS.dmg`](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest/download/OpenCore-Universal-Installer-macOS.dmg) | **100% Zero-Python** native Cocoa/JXA app **`Universal Hackintosh Installer.app`** (works on fresh macOS without Xcode CLT): auto-detects Phase 1 / Phase 2 / Ready → installs your EFI to the exact APFS internal SSD **with 100 MB ESP space guard & Windows `EFI/Microsoft` preservation** → installs a **Zero-Python Post-OTA Auto-Patch Watcher** → includes **🔊 Automatic Audio `layout-id` Cycler**, **🌙 S3 Sleep Auto-Patcher**, **🖥 EDID RGB Fixer** & **🩺 Deep Universal Auditor** |

---

## ⚖️ How We Compare vs `OpenCorePkg` & `OpenCore-Legacy-Patcher`

| Dimension | [`acidanthera/OpenCorePkg`](https://github.com/acidanthera/OpenCorePkg) (`1.0.8`) | [`dortania/OpenCore-Legacy-Patcher`](https://dortania.github.io/OpenCore-Legacy-Patcher/) (`2.5.1+`) | **OpenCore Universal AutoBuilder (`v2.2.0`)** |
|---|:---:|:---:|:---:|
| **Target Hardware** | Generic bootloader & tools (`Sample.plist` only) | Genuine Apple Macs only (`Mac-*` board-IDs) | **Universal Intel 6th–14th Gen PCs** (Laptops / Mini-PCs / Desktops) |
| **Hardware & ACPI Detection** | Manual (`acdtinfo` / hand-built SSDTs) | `ioreg` + static Apple `smbios_data` | **Live Windows WMI + PCI + HDA/SST + DSDT ACPI + 8 Offline Presets** |
| **Recovery Integrity** | `macrecovery.py` (`CNKL` SHA-256 + Apple RSA-2048) | macOS host downloader | **Native C# `CNKL` SHA-256 + RSA-2048 + Sequoia/Sonoma/Ventura picker** |
| **UEFI Aux Drivers & Tools** | Ships `FirmwareSettingsEntry`, `ControlMsrE2`, `OpenShell` | Minimal Mac-only set | **Auto-bundled + wired** (`PureMinimal` + BIOS reboot + CFG Lock check + Shell) |
| **Broadcom Wi-Fi (14/15)** | Not included | `AMFIPass` + `LegacyWiFiCompat` + `IOSkywalkFamily` | **Auto-wired Pure-EFI Zero-SSV** when Broadcom is detected |
| **Build Telemetry** | None | `#Revision` + NVRAM `OCLP-Version` | **`#Revision` + NVRAM `AutoBuilder-Version` / `AutoBuilder-Profile`** |
| **Post-Install / Post-OTA** | None | ~500 MB Python app + KDK + SSV root-volume edits | **952 KB Zero-Python Cocoa/JXA `.app` + Zero-SSV + Post-OTA LaunchAgent** |
| **Intel 11th–14th Gen Xe & TB4** | Not supported | Not supported | **Custom `WhateverXe` (HDMI Audio/HEVC/VP9) + `OpenUSB4` Dual-NHI TB4** |

---

## 🔥 Why This Stands Out vs Manual Guides & Legacy Tools

| Capability | Manual Dortania | Typical Auto-Builders | **OpenCore Universal AutoBuilder** |
|---|:---:|:---:|:---:|
| Intel 6th–10th Gen (`WhateverGreen`) + 11th–14th Gen (`WhateverXe` / Hybrid) | Manual | Partial | ✅ **Automatic (6th → 14th Gen)** |
| **Tiger Lake HDMI Audio 48 kHz + Hotplug + S3** (`-wex-tgl-hdmi-audio`) | ❌ | ❌ | ✅ **Built-in (31 verified hooks)** |
| **QuickSync HEVC 8/10-bit 4K HW Encode + H.264 Pitch-Fix (17.9× sharper)** | ❌ | ❌ | ✅ **Built-in (`XeHEVCEncoder` + `#235`)** |
| **VP9 8-bit & 10-bit HDR HW Decode 100% AMFI-Safe (Safari intact)** | ❌ | ❌ | ✅ **Built-in (`-wex-vp9-vt` + `Gen12Vp9Decoder`)** |
| **Native Thunderbolt 4 / USB4 (40 Gb/s + `bridge0` + S3 Sleep)** | ❌ | ❌ | ✅ **Built-in (patched `OpenUSB4 v0.9.0`)** |
| **macOS Audio `layout-id` Auto-Tester & Cycler** | Manual reboots | ❌ | ✅ **1-Click Test Tone + Auto-Next Layout** |
| **Deterministic S3 Sleep/Wake Auto-Patcher + BIOS `powercfg /a` Check** | Manual | ❌ | ✅ **Built-in** |
| **Automatic YCbCr → RGB EDID Green-Tint Fixer** | Manual | ❌ | ✅ **1-Click Override Generator** |
| **Strict `ocvalidate 1.0.8` Verification Gate + Minimalist `PureMinimal` Theme** | Manual | Rare | ✅ **Mandatory on every single plist** |

---

## 🧠 How It Works (Deterministic 2-Stage Pipeline)

```mermaid
flowchart LR
    A["Windows 1-Click .exe"] --> B["Hardware Scanner<br/>WMI • PCI • HDA • PnP • powercfg /a"]
    B --> C["OpenCore 1.0.8 Compiler<br/>Dortania Rules • Kext Order • SSDTs"]
    C --> D["macserial + ocvalidate 1.0.8<br/>Zero-Error Gate"]
    D --> E["Bootable USB<br/>EFI + Sequoia Recovery + machine-profile.json"]
    E --> F["macOS 1-Click .app"]
    F --> G["Auto Phase 1 / Phase 2<br/>SSD EFI • Audio Cycler • S3 Fix • EDID RGB • Audit"]
```

---

## 💻 Supported Hardware Matrix (Intel 6th – 14th Generation)

Every profile below is **automatically self-tested in CI across `ChunklistVerifier` (CNKL + RSA-2048), 8 offline presets, and 12 real-world PC archetypes in Daily, Install, and Safe-VESA modes (36/36 plists, 0 errors with `ocvalidate 1.0.8` + full `.aml`/`.kext`/`.efi` verification)**:

| Intel Generation | Codename | Graphics Stack | SMBIOS | CPUID / Hybrid Handling |
|---|---|---|---|---|
| **6th Gen** | Skylake | `WhateverGreen` (KBL spoof for Sequoia) | `MacBookPro15,2` / `iMac19,1` | Native XCPM + Sequoia SMBIOS |
| **7th / 8th-R** | Kaby Lake | `WhateverGreen` | `MacBookPro15,2` / `iMac19,1` | Native XCPM + Sequoia SMBIOS |
| **8th / 9th Gen** | Coffee / Whiskey Lake | `WhateverGreen` | `MacBookPro15,2` / `iMac19,1` | `SSDT-AWAC` + `SSDT-PMC` |
| **10th Gen** | Comet Lake | `WhateverGreen` | `MacBookPro16,1` / `iMac20,1` | `SSDT-AWAC` |
| **10th Gen Mobile** | Ice Lake | `WhateverGreen` (`-igfxblr`) | `MacBookPro16,2` | `SSDT-AWAC` |
| **11th Gen Mobile/Mini** | **Tiger Lake (Iris Xe)** | **`WhateverXe 0.9.0` custom** (HDMI Audio + HEVC + VP9) | `MacBookPro16,2` | Ice Lake CPUID Spoof + `ProvideCurrentCpuInfo=True` |
| **11th Gen Desktop** | Rocket Lake | `WhateverGreen` (AMD dGPU) | `iMac20,1` / `MacPro7,1` | Comet Lake CPUID Spoof |
| **12th Gen Low-Power** | **Alder Lake-N / Twin Lake** | **`WhateverXe 0.9.0`** (`-wex-no-edp`) | `MacBookPro16,2` | Comet Lake CPUID Spoof |
| **12th–14th Gen** | **Alder / Raptor Lake** | `WhateverGreen` (AMD dGPU) or `WhateverXe` | `MacPro7,1` / `MacBookPro16,2` | CPUID Spoof + **`CpuTopologyRebuild`** |

### Automatic Peripheral & Subsystem Detection
- **Dedicated GPUs:** Supported AMD Polaris / Vega / Navi (`agdpmod=pikera`) auto-enabled; incompatible NVIDIA RTX/GTX/MX or unsupported AMD GPUs auto-disabled (`-wegnoegpu`) so your Intel iGPU runs cleanly.
- **Audio (`AppleALC`):** 21+ Realtek & Conexant codecs (`ALC255/256/257/269/285/287/289/294/295/298/887/892/897/1200/1220`, `CX2075x`, `CX8070`) with brand-prioritized `layout-id` candidates + **1-click interactive Audio Cycler in macOS**.
- **Touchpads:** Detects I2C HID (`VoodooI2C` + `VoodooI2CHID` + `SSDT-XOSI` in strict OpenCore load order), Synaptics SMBus (`VoodooSMBus` + `VoodooRMI`), or PS/2 (`VoodooPS2Controller`).
- **Networking & Bluetooth:** `IntelMausi` (1GbE), **`AppleIGC` (Intel I225-V / I226-V 2.5GbE)**, `RealtekRTL8111` (1GbE), `LucyRTL8125Ethernet` (2.5GbE), `AtherosE2200Ethernet`, `ForbiddenItlwm` + `IntelBluetoothFirmware` + `BlueToolFixup` + `BTLEAdvFixup`, and `BrcmPatchRAM3`.
- **Thunderbolt 4 / USB4:** Auto-detects Intel NHI PCI IDs (`9A1B`..`E434`, 11th–16th Gen) and bundles our S3/ICM/Dual-NHI patched **`OpenUSB4.kext`** (`MinKernel=24.0.0`, kill-switch `-openusb4_off`).
- **Storage & Card Readers:** `NVMeFix`, `PC711Probe` (SK hynix PC711), `RealtekCardReader` + `RealtekCardReaderFriend`, `GenesysSDHC`.
- **OEM Packs & Quirks:** Lenovo ThinkPad (`YogaSMC`, `SSDT-ECRW`), Dell, HP (`LapicKernelPanic=True`), ASUS, Acer, Generic Laptop & Desktop.

---

## 🔬 6 Real-Silicon Engineering Breakthroughs Built In

All patches live openly inside [`patches/`](patches/) for researchers and developers:

1. **Tiger Lake Native HDMI Audio (48 kHz) + Hotplug + S3 Sleep (`-wex-tgl-hdmi-audio`):** Solves `WhateverXe` `#124/#181/#283/#296/#348` via 31 `memcmp`-verified hooks on `AppleHDA` & `AppleIntelTGLGraphicsFramebuffer` with a dedicated 1024 B trampoline section (0 bytes from Lilu's pool) and clean PG3 S3 release/rearm.
2. **Native Thunderbolt 4 / USB4 Dual-NHI + Pure S3 Sleep (`OpenUSB4` + 5 custom patches):** Fixes `D3hot` early BAR0 readout, adds `discoverTRPBridges()` + LTR restore in Tiger Lake ICM mode, publishes/cleans downstream devices in *System Information*, drops `ForcePower` cleanly after `ICL_LC_GO2SX` for S3 sleep, and handles dual-NHI receptacle numbering.
3. **100% AMFI-Safe VP9 8-bit & 10-bit HDR HW Decode (`-wex-vp9-vt` + `Gen12Vp9Decoder`):** Per-process `IORegistryEntry::copyProperty` redirection exclusively for `VTDecoderXPCService` — **10/10 bit-exact MD5** on 8-bit NV12 and 10-bit HDR P010 while leaving **Safari (`WebKit.GPU`) 100% untouched**.
4. **HuC-Free QuickSync HEVC 8-bit & 10-bit Main10 4K HW Encode (`-wex-hevc-enc`):** Integrates [`moliyu/XeHEVCEncoder v0.2.0`](https://github.com/moliyu/XeHEVCEncoder) into the unified VA bundle (`165–251 fps` 1080p 8-bit, `87 fps` 10-bit HDR, 4K UHD).
5. **H.264 HW Bitrate & Sharpness Fix (`-wex-tglva-pitch-fix`, `WhateverXe #235`):** Fixes doubled `SurfacePitch`, cutting H.264 bitrate overshoot by **17.9×** (`414 KB → 23 KB` on 30-frame 1080p test).
6. **macOS Sequoia 15.8.x Stability (`SIGBUS` fix) + `PureMinimal` Bootloader Theme (`464 KB`):** Eliminates `APFS compressed data hash mismatch` in System Settings (`revpatch=sbvmm`, `revcpu=0`) and replaces heavy OpenCanopy themes with a crisp `#000000` black + pure-white Apple / Windows 11 theme.

---

## 🏆 Proven on Real Hardware (42/42 Live Audit Checks)

Looking for the dedicated, pre-tuned reference build for **Lenovo ThinkPad T14 Gen 2 Intel (`20W1`, i5-1145G7, Iris Xe, Dual NHI TB4)** where every single patch above was reverse-engineered and stress-tested?
👉 **[`alvanmarsel-prog/ThinkPad-T14-Gen2-Hackintosh-HDMI-Audio`](https://github.com/alvanmarsel-prog/ThinkPad-T14-Gen2-Hackintosh-HDMI-Audio)** (`Release v1.0.0`)

---

## 📁 Repository Structure

```text
OpenCore-Universal-AutoBuilder/
├── assets/             # Vector hero banner
├── engine/             # OpenCore 1.0.8 core, PureMinimal theme, hardware-db.json, config-base.plist, 17 SSDTs, core/custom kexts, tools
├── windows-creator/    # C# (.NET 4.8) 1-Click Windows Hardware Scanner + OpenCore Builder + USB Creator (.exe)
├── macos-app/          # 100% Zero-Python native macOS Cocoa/JXA (.app/.dmg) 1-Click Auto-Fixer, Audio Cycler, S3 Patcher, EDID Fixer & universal-audit.js
├── patches/            # Full source & diffs: Thunderbolt 4 (OpenUSB4), HDMI Audio (-wex-tgl-hdmi-audio), HEVC/VP9, WhateverXe
└── .github/workflows/  # Automated CI/CD building macOS .dmg (macos-15) + Windows .exe (windows-latest)
```

---

## 🤝 Credits & Open-Source Foundations

This project stands on the shoulders of the Hackintosh open-source community:
- **Dortania & Acidanthera** (`OpenCore`, `Lilu`, `VirtualSMC`, `WhateverGreen`, `AppleALC`, `RestrictEvents`, `HibernationFixup`, `RTCMemoryFixup`, `NVMeFix`, `BlueToolFixup`, `BrcmPatchRAM`, `Getting-Started-With-ACPI`).
- **[`b00t0x/WhateverXe`](https://github.com/b00t0x/WhateverXe)** & **`b00t0x/CpuTopologyRebuild`**.
- **[`yuanshuai2017/OpenUSB4`](https://github.com/yuanshuai2017/OpenUSB4)** (BSD-3-Clause) and contributors (`@qqaoshi888`, `@daliansky`, `@bmwisbmw`, `@yimaochem`).
- **[`moliyu/XeHEVCEncoder`](https://github.com/moliyu/XeHEVCEncoder)** (MIT) & **[`rodgod-rr/XeVP9`](https://github.com/rodgod-rr/XeVP9)** (MIT) / Intel `intel-media-driver` / Google `libvpx`.
- **`VoodooI2C`**, **`VoodooPS2`**, **`VoodooSMBus` / `VoodooRMI`**, **`Mieze`** (`RTL8111`, `LucyRTL8125`, `AtherosE2200`), **`USBToolBox`**, **`ForbiddenItlwm`**, **`BTLEAdvFixup`**, **`IntelSSTDMIC`**, **`RealtekCardReader`**, **`PC711Probe`**, and **`BrunoBBS`**.

---

<p align="center">
  If this saved you hours of troubleshooting, consider giving the repo a ⭐!
</p>
