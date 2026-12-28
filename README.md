# Microsoft Teams Rooms — Bootable USB OS & Recovery Studio

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%2FServer%20x64-0078D4?style=flat-square&logo=windows)](https://github.com/AiBilouz/teams-rooms-usb-studio)
[![Framework](https://img.shields.io/badge/.NET-Framework%204.x%20(Zero%20Deps)-512BD4?style=flat-square)](https://github.com/AiBilouz/teams-rooms-usb-studio)
[![MTR Kit](https://img.shields.io/badge/MTRoW%20Kit-SRSDeploymentKit%205.7.112.0-5B5FC7?style=flat-square)](https://github.com/AiBilouz/teams-rooms-usb-studio)
[![License](https://img.shields.io/badge/License-MIT-10B981?style=flat-square)](LICENSE)

A standalone, zero-dependency native x64 Windows Studio (`TeamsRoomsUsbStudio.exe`, ~510 KB) that builds **bootable Microsoft Teams Rooms on Windows (MTRoW) USB keys** using Microsoft's official **SRSDeploymentKit 5.7.112.0** (`Microsoft.SkypeRoomSystem`, `Provisioning\11_25H2`, `ManagedRoomsInstaller.msi`, and all 17 certified OEM driver packs) — with both **Direct Live Portable USB OS** and **Official `CreateSrsMedia` Unattended Bare-Metal Installer USB** modes, Microsoft 365 Entra/Graph onboarding, post-flash USB management, and deep EFI/BCD/Rigel forensics verification.

![Stage 4 — Build Bootable MTR USB Key](docs/screenshots/04-build-usb-key.png)

---

## Key Capabilities

### Three Deployment Modes
1. **Direct Bootable MTR OS on USB *(Live Portable Windows-To-Go Appliance — Default)***
   - Partitions the target USB key as **GPT UEFI** (`300 MB FAT32 EFI` + `128 MB MSR` + `NTFS TeamsRoomOS`).
   - Applies **Windows 11 Enterprise** directly onto the USB via `dism.exe /Apply-Image` (no WinPE install step needed).
   - Batch-enables the 5 required **MTR 25H2 Kiosk Lockdown** features (`Client-DeviceLockdown`, `Client-EmbeddedLogon`, `Client-EmbeddedBootExp`, `Client-EmbeddedShellLauncher`, `Client-KeyboardFilter`) and prunes 9 non-appliance features offline.
   - Injects selected **Official Microsoft OEM Driver Packs** or custom local `.inf` drivers offline via `dism.exe /Add-Driver`.
   - Stages official **Rigel 5.7.112.0** (`Microsoft.SkypeRoomSystem`, `Provisioning\11_25H2`, `ManagedRoomsInstaller.msi`, `SkypeSettings.template.xml`, `OEMImaging.ps1`, `OEMFirstRun.ps1`).
   - **Hardens the offline `SYSTEM` registry hive for USB3/UASP boot**: `HiberbootEnabled=0`, `USBSTOR`/`UASPStor`/`USBXHCI`/`USBHUB3` BootStart, `BootDriverFlags=0x14`, and safely sequences `PortableOperatingSystem=0` pre-Sysprep → `1` post-Sysprep in `OEMFirstRun.ps1` so Sysprep never fails.
   - Writes **host-safe UEFI boot** (`bcdboot.exe /f UEFI /nofirmwaresync` so your admin PC's UEFI NVRAM boot order is never modified + removable fallback `\EFI\Boot\bootx64.efi` + `bootstatuspolicy ignoreallfailures`) and optional **SAN Policy 4 (`OfflineInternal`)** so booting the USB key on any PC leaves its internal SSD untouched.
   - *Recommended USB*: **64 GB+** USB 3.0/3.2 SSD or high-speed flash drive (32 GB minimum).

2. **Bootable Unattended MTR Installer USB *(Official `CreateSrsMedia.ps1` Bare-Metal Stick)***
   - **Single FAT32 (`<= 32 GB`) + DISM 2047 MB Split `sources\install.swm`** (official `CreateSrsMedia.ps1` layout for universal UEFI firmware compatibility) **or** **Dual-Partition GPT (1 GB FAT32 Boot + NTFS Data)**.
   - Works with Windows 11 Enterprise Evaluation, VLSC Enterprise, or OEM IoT Enterprise x64 ISOs (no rigid SHA-256 lockout).
   - Stages `$oem$\$1\Rigel`, `AutoUnattend_Files\DistShare\Out-of-Box Drivers`, root + inner recovery `AutoUnattend.xml` (with optional WinPE `LabConfig` TPM/SecureBoot/RAM bypass for lab hardware), `sources\EI.cfg`, and cleans `System Volume Information`.
   - Boot any certified MTR compute unit or bare-metal PC from USB to wipe Disk 0 and install MTR unattended.
   - *Recommended USB*: **16 GB–32 GB** USB flash drive.

3. **Bootable Unattended MTR ISO**
   - Masters a standalone UEFI/BIOS `.iso` via `oscdimg.exe` for Ventoy, Rufus, or archival storage.

### Built-In Safety & Resilience
- **Strict Non-System USB Guard**: Queries live OS storage state immediately prior to any `DiskPart` command and refuses to touch `IsSystem`, `IsBoot`, or internal `NVMe`/`SATA`/`SAS`/`RAID` disks.
- **Short-Path MSI Extraction (`C:\ProgramData\MtrUsb\Kit`)**: Automatically stages and unblocks `SRSDeploymentKit-5.7.112.0.msi` and OEM `.msi` driver packs in a short SYSTEM-accessible path — preventing Windows Installer `Error 1603` (`MAX_PATH > 260` or `Downloads` permission blocks) even when launched from deeply nested folders.
- **Strict Extracted Kit Integrity Check**: Verifies `FinalSetup.ps1`, `silent.xml`, and `Microsoft.SkypeTeam.RigelApp*.appx` (`>100 MB`) before reusing any cached kit; auto-purges partial caches from interrupted runs.
- **Zero-Duplication Kit Sharing**: Automatically discovers and reuses sibling `..\TeamsRoomsVMStudio\Prerequisites` if present, or downloads official signed Microsoft packages directly in Stage 1.

---

## Screenshots Walkthrough (All 7 Stages)

### Stage 1 — Host Readiness, Official MTR 5.7.112.0 Kit & Windows 11 ISO Downloader
Inspects elevation, native x64 DISM/DiskPart/BCDBoot/BCDEdit/Reg binaries, scratch disk headroom, shared/local Microsoft kit components, SHA-256 verification, and direct Windows 11 Enterprise Evaluation ISO streaming.

![Stage 1 — Readiness & Kit](docs/screenshots/01-readiness-and-kit.png)

### Stage 2 — OEM Room Hardware, 17 Certified Driver Packs & Live `SkypeSettings.xml`
Select certified OEM hardware presets, download & Authenticode-verify any of the **17 official Microsoft `SRSDeploymentKit` OEM driver packs** (Logitech, Lenovo, HP/Poly, Yealink, Crestron, Microsoft Surface Hub, Shure, MAXHUB, ViewSonic, Q-SYS) or add a custom local `.inf` driver folder, configure Teams Rooms policies, and export all 7 XML/PowerShell provisioning scripts.

![Stage 2 — Room & Drivers](docs/screenshots/02-room-and-drivers.png)

### Stage 3 — Microsoft 365 Entra ID Onboarding & Zero-Touch Room Sign-In
Sign in via OAuth2 Device Code to discover verified domains and Teams Rooms Pro/Basic licenses, provision and license a Room Resource Account in 1 click via Microsoft Graph, export the Exchange Online `AutoAccept` PowerShell script, and embed zero-touch credentials into `SkypeSettings.xml`.

![Stage 3 — M365 Onboarding](docs/screenshots/03-m365-onboarding.png)

### Stage 4 — Build Bootable MTR USB Key
Live eligible USB target selector (with optional Lab Mode for virtual `.vhdx` test USBs), Direct Live OS vs `CreateSrsMedia` Installer vs ISO mode selector, Sysprep policy, SAN Policy 4 host-disk shield, WIM/ESD edition inspector, live pre-flight summary, and destructive-erase confirmation dialog.

![Stage 4 — Build USB Key](docs/screenshots/04-build-usb-key.png)

### Stage 5 — Verification & Forensics Lab (HTML Scorecard)
Runs 3 automated suites:
1. **System & Kit Audit**: Native x64/Admin check, Microsoft Authenticode digital signature verification on `CreateSrsMedia.ps1`, `SRSDeploymentKit-5.7.112.0.msi`, and `ManagedRoomsInstaller.msi`, WIM edition inspection, strict XML DOM + PowerShell AST validation (`OEMImaging.ps1` / `OEMFirstRun.ps1` stdout contract), and TLS 1.2+ reachability to Entra, Graph & Teams Rooms Pro Portal.
2. **M365 Sign-In & MFA Pre-Flight**: Detects interactive MFA (`AADSTS50076`), Conditional Access blocks (`AADSTS53003`), expired passwords (`AADSTS50055`), and missing Teams Rooms Pro/Basic SKUs before booting hardware.
3. **Deep USB / ISO Forensics**: Mounts EFI read-only to verify `bootmgfw.efi`, removable fallback `bootx64.efi`, `BCD`, `ntoskrnl.exe` (or FAT32-safe `<2047 MB` split `install.swm`), `unattend.xml`/`AutoUnattend.xml`, `Rigel` 5.7.112.0 Appx, Pro Management Agent MSI, and hooks — exporting a standalone dark HTML scorecard.

![Stage 5 — Verification & Forensics Lab](docs/screenshots/05-verify-and-test.png)

### Stage 6 — USB Post-Flash Manager & Physical Boot Deck
Manage already-flashed MTR USB keys without rebuilding the entire 8 GB image: **Hot-Update `SkypeSettings.xml`** in 1 second, **Inject Extra `.inf` Drivers**, **Pull Boot & Sysprep Logs** (`OEMImaging.log`, `OEMFirstRun.log`, `PMPAgentInstall.log`, `Sysprep\Panther\setuperr.log`), create a **72 GB Virtual Test USB (`.vhdx`)** for dry-run testing, or **Safe Eject**.

![Stage 6 — USB Fleet & Boot Deck](docs/screenshots/06-usb-fleet-and-boot.png)

### Stage 7 — Microsoft 365 Cloud Portals & Live One-Touch Join Test Meeting
Quick-launch tiles for Teams Admin Center, Teams Rooms Pro Management Portal, Microsoft Intune/Entra ID, and M365 Resource Accounts — plus an instant Graph-powered Teams test meeting invite to verify One-Touch Join on your USB-booted room console.

![Stage 7 — Cloud Portals & Live Call](docs/screenshots/07-cloud-and-call.png)

---

## Supported Official OEM Driver Packs (17 Certified Kits)

Sourced directly from `SRSDeploymentKit-5.7.112.0.msi` (`Provisioning\11_25H2\config.json`):

| Vendor | Certified Compute / Kit | CLI `--driver-pack` ID |
| --- | --- | --- |
| **Logitech** | TEAMS-LOGNUC15CRKV7 / NUC13L3Kv5 / Entry-Level Small Room | `logitech-lognuc15`, `logitech-nuc13`, `logitech-entry` |
| **Lenovo** | ThinkSmart Tiny Kit / ThinkSmart One Pro | `lenovo-tiny`, `lenovo-onepro` |
| **HP / Poly** | Poly Studio G9 Plus / HP Presence Mini Conferencing PC | `poly-g9plus`, `hp-presence` |
| **Yealink** | Yealink MCore 4 | `yealink-mcore4` |
| **Crestron** | Crestron Collab Compute 110/120 | `crestron-cc110` |
| **Microsoft** | Surface Hub | `msft-surfacehub` |
| **Shure** | Shure Intellimix Room Kit | `shure-intellimix` |
| **MAXHUB** | XCore Kit / XCore Kit Pro / XBoard V7 / XBar W70 | `maxhub-xcore`, `maxhub-xcorepro`, `maxhub-xboardv7`, `maxhub-xbarw70` |
| **ViewSonic** | TeamJoin TRS10 | `viewsonic-trs10` |
| **Q-SYS** | RoomSuite Collaboration Bar | `qsys-roomsuite` |
| **Generic / Lab** | Windows Inbox Drivers + Custom Local `.inf` Folder | `none` (+ `--drivers-dir`) |

---

## Quick Start

### Option A — Download Prebuilt Binary (Fastest)
1. Download `TeamsRoomsUsbStudio.exe` (or `TeamsRoomsUsbStudio-v2.0.0-win-x64.zip`) from [**Releases**](https://github.com/AiBilouz/teams-rooms-usb-studio/releases/latest).
2. Extract to any local NTFS folder and run `TeamsRoomsUsbStudio.exe` as **Administrator**.
3. In **Stage 1**, click **Download Missing** to fetch the official signed Microsoft `SRSDeploymentKit-5.7.112.0.msi`, `ManagedRoomsInstaller.msi`, and `CreateSrsMedia.ps1`, and either click **Download ISO** or point to your own Windows 11 Enterprise / IoT Enterprise x64 ISO.
4. Plug in your USB key, open **Stage 4**, click **Rescan USB Drives**, choose your deployment mode, and click **INSTALL BOOTABLE MTR OS ONTO USB KEY**.

### Option B — Build From Source (Zero External Dependencies)
Requires only Windows 10/11/Server x64 (uses built-in `.NET Framework 4.x` `csc.exe` — no Visual Studio or NuGet required):
```cmd
git clone https://github.com/AiBilouz/teams-rooms-usb-studio.git
cd teams-rooms-usb-studio
build.bat
```
This compiles the standalone x64 executable `TeamsRoomsUsbStudio.exe` directly in the repository root.

---

## CLI Automation Reference

```powershell
# Inspect host readiness, official kit status & connected eligible USB drives
.\TeamsRoomsUsbStudio.exe --cli --status --prereqs --list-usb

# Run full Authenticode signature, WIM, XML DOM, PowerShell AST & cloud audit
.\TeamsRoomsUsbStudio.exe --cli --self-test

# List all 17 official Microsoft certified OEM driver packs
.\TeamsRoomsUsbStudio.exe --cli --list-drivers

# Build Direct Bootable MTR OS onto Physical USB Disk #1 (Live Portable Windows-To-Go)
.\TeamsRoomsUsbStudio.exe --cli --build-live-usb --disk 1 --confirm-erase --hostname MTR-USB01

# Build Official CreateSrsMedia Unattended Installer USB onto Disk #1 with Logitech drivers
.\TeamsRoomsUsbStudio.exe --cli --build-installer-usb --disk 1 --confirm-erase --driver-pack logitech-lognuc15

# Run deep EFI/BCD, OS/SWM & Rigel 5.7.112.0 forensics on USB Disk #1
.\TeamsRoomsUsbStudio.exe --cli --verify-usb 1

# Export all 7 XML & PowerShell provisioning scripts to a folder
.\TeamsRoomsUsbStudio.exe --cli --export-scripts .\exported-scripts
```

---

## Project Architecture

| File | Responsibility |
| --- | --- |
| `src/StudioModels.cs` | Strongly-typed models for USB disks, 17 OEM driver packs, build configs, M365 & verification reports |
| `src/PrerequisiteAndHostEngine.cs` | Host servicing checks, shared/local kit discovery, streaming HTTP downloader, WIM/ESD inspector & OEM driver pack manager |
| `src/UsbDiskEngine.cs` | Non-system USB enumeration, real-time safety guard, `SkypeSettings.xml` hot-updater, driver hot-injector, boot log collector, virtual test USB & safe eject |
| `src/UsbImageBuilderEngine.cs` | Direct Live USB OS engine, `CreateSrsMedia` split-`.swm` & dual-partition installer engine, short-path MSI extractor, offline registry hardening, host-safe `BCDBoot` & ISO mastering |
| `src/M365OnboardingEngine.cs` | Entra ID OAuth2 Device-Code sign-in, Graph room provisioning/licensing, Exchange AutoAccept script & live Teams meeting invite |
| `src/VerificationAndTestingEngine.cs` | System/Authenticode/XML/AST audit, M365 MFA/SKU pre-flight, deep USB/ISO forensics & HTML scorecard generator |
| `src/DiagnosticsAndResilience.cs` | Global exception shield, friendly AADSTS/USB/MSI error translator, space guard & retry helper |
| `src/SleekControls.cs` | Custom DPI-aware GDI+ Fluent dark controls (`FluentButton`, `FluentCard`, `FluentToggle`, `KpiMetricTile`, `WorkflowStepperBar`, `PortalLaunchTile`) |
| `src/StudioMainForm.cs` | Responsive 7-stage WinForms GUI with keyboard shortcuts (`F5`, `Ctrl+S`, `Ctrl+T`, `Ctrl+1..7`) |
| `src/Program.cs` | Dual GUI / full CLI entry point |

---

## Notice & Trademarks
Microsoft, Microsoft Teams, Microsoft Teams Rooms, Windows, and Entra are trademarks of the Microsoft group of companies. This open-source repository contains **only** the studio source code, build scripts, and documentation; all official Microsoft packages (`SRSDeploymentKit`, `ManagedRoomsInstaller`, `CreateSrsMedia.ps1`, Windows ADK, Windows 11 Enterprise media) and third-party drivers are downloaded directly from their official publishers at runtime.

## License
Released under the [MIT License](LICENSE).
