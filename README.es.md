<p align="center">
  <img src="assets/banner.svg" alt="OpenCore Universal AutoBuilder Banner" width="100%"/>
</p>

> **Versión en evaluación** · [Automatizaciones](AUTOMATIZACIONES.es.md) · [Validación](VALIDACION.es.md). Las descargas de abajo corresponden a v2.2.0 estable. Esta revisión mantiene la EFI junto a la app y exige revisar el hardware sin verificar. Usar solo medios de prueba.

<p align="center">
  <a href="README.md">🇺🇸 English</a> &nbsp;|&nbsp; <strong>🇲🇽 Español</strong>
</p>

<p align="center">
  <a href="https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest"><img src="https://img.shields.io/github/v/release/alvanmarsel-prog/OpenCore-Universal-AutoBuilder?style=for-the-badge&color=0071C5" alt="Latest Release"/></a>
  <img src="https://img.shields.io/badge/OpenCore-1.0.8%20RELEASE-22c55e?style=for-the-badge" alt="OpenCore 1.0.8"/>
  <img src="https://img.shields.io/badge/macOS-Sequoia%2015.8.x-3b82f6?style=for-the-badge" alt="macOS Sequoia"/>
  <img src="https://img.shields.io/badge/Intel-6ª%20a%2014ª%20Gen-8b5cf6?style=for-the-badge" alt="Intel 6th-14th Gen"/>
</p>

---

### Deja de perder 12 horas editando `config.plist` a mano.

**OpenCore Universal AutoBuilder** es un **creador de Hackintosh y autoparcheador de macOS en 1 solo clic, 100 % determinista (sin IA)** para **laptops, mini-PCs y desktops Intel de 6ª a 14ª generación**, basado en la guía oficial de **Dortania**, **OpenCore 1.0.8** y **6 logros reales de ingeniería inversa** (incluyendo **Audio HDMI + S3 en Tiger Lake**, **VP9 8/10-bit HDR por HW AMFI-Safe sin tocar Safari**, **HEVC 8/10-bit 4K HW Encode** y **Thunderbolt 4 / USB4 nativo con `OpenUSB4` parcheado**).

Cada `config.plist` generado a partir de tu hardware real se firma con un SMBIOS único (`macserial.exe`) y **pasa obligatoriamente por `ocvalidate 1.0.8` con 0 errores** antes de tocar tu USB o tu SSD.

---

## ⚡ Descargas Directas (1 Solo Clic)

Descarga los ejecutables listos para usar en **[GitHub Releases](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest)**:

| Sistema | Descarga | Qué automatiza en 1 clic |
|---|---|---|
| **Windows 10 / 11** | [`OpenCore-Universal-USB-Creator.exe`](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest/download/OpenCore-Universal-USB-Creator.exe) | Escanea tu hardware (WMI + PCI + HDA/SST + PnP + **DSDT ACPI en vivo** + `powercfg /a`) *(o elige entre 8 Presets offline para otra PC)* → compila un **EFI OpenCore 1.0.8 a medida** con `#Revision`, `FirmwareSettingsEntry`, `ControlMsrE2` y `OpenShell` → valida con `ocvalidate.exe` → genera SMBIOS único (`macserial.exe`) → formatea USB en GPT+FAT32 → descarga **Sequoia 15 / Sonoma 14 / Ventura 13** desde Apple con **verificación criptográfica `CNKL` SHA-256 + RSA-2048** → incluye **`Universal Hackintosh Installer.app`** *(también tiene botón **"Solo Exportar EFI"**)* |
| **macOS** | [`OpenCore-Universal-Installer-macOS.dmg`](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/releases/latest/download/OpenCore-Universal-Installer-macOS.dmg) | App nativa Cocoa/JXA **100 % Zero-Python** **`Universal Hackintosh Installer.app`** (funciona en macOS recién instalado sin Xcode CLT): detecta Fase 1 / Fase 2 / Listo, instala el EFI en el SSD APFS exacto **con guardián de espacio ESP y protegiendo Windows (`EFI/Microsoft`)**, activa un **Guardián Post-OTA estilo OCLP**, e incluye **🔊 Asistente Automático de Audio (`AppleALC` layout-id)**, **🌙 Autoparche S3**, **🖥 Fix EDID RGB (anti tinte verdoso)** y **🩺 Auditoría Universal (`universal-audit.js`)** |

---

## ⚖️ Comparativa vs `OpenCorePkg` y `OpenCore-Legacy-Patcher`

| Dimensión | [`OpenCorePkg`](https://github.com/acidanthera/OpenCorePkg) (`1.0.8`) | [`OpenCore-Legacy-Patcher`](https://dortania.github.io/OpenCore-Legacy-Patcher/) (`2.5.1+`) | **OpenCore Universal AutoBuilder (`v2.2.0`)** |
|---|:---:|:---:|:---:|
| **Hardware objetivo** | Bootloader genérico (`Sample.plist`) | Solo Macs reales (`Mac-*`) | **PCs Intel 6ª–14ª Gen** (laptops, mini-PCs, desktops) |
| **Detección y presets** | Manual (`acdtinfo` / SSDTs) | `ioreg` + tabla Apple | **WMI + PCI + HDA/SST + DSDT en vivo + 8 Presets offline** |
| **Integridad del Recovery** | `macrecovery.py` (`CNKL` + RSA-2048) | Descarga desde macOS | **Port C# nativo `CNKL` + RSA-2048 + Sequoia/Sonoma/Ventura** |
| **Drivers/Tools UEFI extra** | `FirmwareSettingsEntry`, `ControlMsrE2`, `OpenShell` | Mínimo para Mac | **Incluidos y configurados automáticamente (`PureMinimal`)** |
| **Wi-Fi Broadcom (14/15)** | No incluido | `AMFIPass` + `LegacyWiFiCompat` + `IOSkywalkFamily` | **Integrado Pure-EFI Zero-SSV (sin romper `/System`)** |
| **Telemetría de build** | Ninguna | `#Revision` + NVRAM `OCLP-Version` | **`#Revision` + NVRAM `AutoBuilder-Version` / `Profile`** |
| **Post-instalación / OTA** | Ninguna | App Python ~500 MB + KDK + parcheo SSV | **App Cocoa/JXA Zero-Python (952 KB) + Guardián Post-OTA** |
| **Intel Xe (11ª–14ª) + TB4** | No soportado | No soportado | **`WhateverXe` (HDMI/HEVC/VP9) + `OpenUSB4` Dual-NHI TB4** |

---

## 💻 Qué detecta y configura automáticamente

- **CPUs Intel 6ª–14ª Gen:** Skylake, Kaby Lake, Coffee/Whiskey Lake, Comet Lake, Ice Lake, **Tiger Lake**, Rocket Lake, **Alder Lake-N**, **Alder Lake Híbrido** y **Raptor Lake** (SMBIOS exacto, `Cpuid1Data`/`Cpuid1Mask`, `ProvideCurrentCpuInfo`, `CpuTopologyRebuild`).
- **Gráficos:** Elige automáticamente **`WhateverGreen`** (`AAPL,ig-platform-id` Dortania + `agdpmod=pikera` en AMD Polaris/Vega/Navi) o **`WhateverXe 0.9.0`** (con Audio HDMI + HEVC + H.264 Pitch-Fix + VP9 8/10-bit HDR) y desactiva NVIDIA/dGPUs incompatibles (`-wegnoegpu`).
- **Audio HDA (`AppleALC`):** 21+ códecs Realtek/Conexant con lista priorizada por marca y **asistente de prueba/rotación automática de `layout-id` en macOS**.
- **Touchpad:** Detecta I2C HID (`VoodooI2C`+`VoodooI2CHID`+`SSDT-XOSI`), Synaptics SMBus (`VoodooSMBus`+`VoodooRMI`) o PS/2 (`VoodooPS2Controller`).
- **Red y Bluetooth:** `IntelMausi`, `RealtekRTL8111`, `LucyRTL8125Ethernet` (2.5G), `AtherosE2200Ethernet`, `ForbiddenItlwm` + `IntelBluetoothFirmware` + `BlueToolFixup` + `BTLEAdvFixup` y `BrcmPatchRAM3`.
- **Thunderbolt 4 / USB4:** Detecta controladores NHI Intel (11ª–16ª Gen) e incluye **`OpenUSB4.kext` parcheado** con S3 puro (`-openusb4_off` como interruptor de emergencia).
- **Suspensión S3:** Verifica con `powercfg /a` desde Windows si tu BIOS soporta S3 o solo S0ix, y en macOS incluye diagnóstico + autoparche `pmset` S3.

---

## 🏆 Equipo de Referencia (42/42 Verificaciones en Verde)

¿Buscas el paquete dedicado y afinado específicamente para **Lenovo ThinkPad T14 Gen 2 Intel (`20W1`, Core i5-1145G7, Iris Xe, Dual NHI TB4)**?
👉 **[`alvanmarsel-prog/ThinkPad-T14-Gen2-Hackintosh-HDMI-Audio`](https://github.com/alvanmarsel-prog/ThinkPad-T14-Gen2-Hackintosh-HDMI-Audio)**

Consulta la documentación técnica completa, parches y créditos en [README.md](README.md).
