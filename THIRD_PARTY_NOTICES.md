# PMK Mobile Tool - third-party components and licences

**Status: reviewed 2026-11-26 for 7.3.11.** Every open-source component in the package now has its licence
text in `licenses\`, an entry in this file, and a source route in `licenses\SOURCE-OFFER.txt`. The vendor
and OEM binaries are listed separately in section 3, where the honest answer is still "no licence found".

Two rules govern this file:

1. **Only what can be pointed at is written down as a licence.** A licence is stated when the component's own
   repository or the binary's own text says so. Everything else says what is missing instead of guessing.
2. **The shipped package is the unit of review.** PMK's redistributing a file is different from the operator
   downloading that file onto a shop PC, because the obligations differ.

---

## 1. GPL isolation: PotatoNV and the Kirin path

`Potato.Fastboot.dll` and `Potato.ImageFlasher.dll` come from
[PotatoNV](https://github.com/mashed-potatoes/PotatoNV) and are **GPL-3.0**. A program that links them is a
combined work with GPL code, whatever its own licence says. Until 7.3.10 PMKUnlocker.exe referenced them
directly, which put the whole closed-source program under the GPL - a licence PMK cannot meet for the rest
of the tool.

7.3.11 fixes that by moving the only code that touches them into **`PMKPotatoBridge.exe`**, a separately
built GPL-3.0 program:

- the bridge links the PotatoNV DLLs and performs the unlock (upload images, wait for fastboot, write
  FBLOCK/WVLOCK/USRKEY, return the unlock code);
- PMKUnlocker starts it as a separate process with a request JSON file and reads a one-record-per-line
  `LOG|`/`PROG|`/`RESULT|` protocol (documented in `PMKPotatoBridge\README.md`);
- the bridge's complete source ships in `licenses\sources\PMKPotatoBridge\`, and its licence text is
  `licenses\GPL-3.0.txt`.

Nothing in PMKUnlocker links GPL code now. `PMKUnlocker.csproj` carries no reference to the Potato
assemblies; they are copied next to the bridge as data, and a shop may replace them with its own builds.

`LibUsbDotNet.LibUsbDotNet.dll` (LGPL-3.0) stays referenced by the app because `SamsungSoftBrick.cs` uses it.
The LGPL permits that for a dynamically loaded, replaceable DLL, which is what shipping it as a plain file
next to the exe gives you.

## 2. Open-source components shipped in the package

| Component | Where | Licence | Obligations PMK meets | Notice |
|---|---|---|---|---|
| PotatoNV (`Potato.Fastboot.dll`, `Potato.ImageFlasher.dll`) | package root, loaded only by the bridge | GPL-3.0 | shipped unmodified; complete source of the only program that links it; source offer for the DLLs | `licenses\NOTICE-potatonv.txt` |
| PMKPotatoBridge | package root | GPL-3.0-or-later (PMK's own GPL code) | source ships with the binary | `licenses\sources\PMKPotatoBridge\` |
| LibUsbDotNet | package root | LGPL-3.0 | unmodified, replaceable DLL, notice | `licenses\NOTICE-libusbdotnet.txt` |
| libusb 1.0 (32-bit root, 64-bit `spd\`) | root, `spd\` | LGPL-2.1-or-later | unmodified, replaceable DLL, notice | `licenses\NOTICE-libusb.txt` |
| mtkclient (`mtk.exe` + `payloads\`) | `tools\mtkclient\` | GPL-3.0 | separate process (aggregation, not linking); exact revision and every patch recorded; source offered | `licenses\NOTICE-mtkclient.txt` |
| spd_dump (`spd_dump.exe`) | `spd\` | The Unlicense (public domain) | none; PMK built it from a pinned revision and kept the source route | `licenses\NOTICE-spd_dump.txt` |
| Heimdall (`heimdall.exe`) | `samsung\` | MIT | notice text travels with the binary | `licenses\NOTICE-heimdall.txt` |
| Android platform-tools (`adb.exe`, `fastboot.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`) | package root | Apache-2.0 | licence text and Google's copyright kept | `licenses\NOTICE-platform-tools.txt` |
| .NET 10 runtime (`server\coreclr.dll`, `hostfxr.dll`, `System.*.dll`, `Microsoft.AspNetCore.*.dll`) | `server\` (self-contained licence server) | MIT | notice; the runtime ships because publishing self-contained avoids a .NET install step | `licenses\NOTICE-dotnet.txt` |
| .NET 8 Desktop Runtime (x86) | not shipped | MIT | installed by the operator or by Microsoft's installer; the installer checks for it | `licenses\NOTICE-dotnet.txt` |

### The Unisoc PAC path needs no third-party unpacker

`spd_dump.exe` is built by PMK from [iocodev/spd_dump](https://github.com/iocodev/spd_dump) at commit
`23c5ab21` with w64devkit 2.11.0 (see `licenses\NOTICE-spd_dump.txt` for the exact command). The
Spreadtrum PAC container is unpacked by PMK's own reader, `src\Spreadtrum\PacExtractor.cs` - the layout was
learned from [pacextractor](https://github.com/rifsxd/pacextractor) (Apache-2.0), but no pacextractor code or
binary is shipped (`licenses\NOTICE-pac-format.txt`). `unpac.exe` is neither used nor shipped: the Unisoc
`unpac` builds available upstream carry no licence and a different command line, so relying on them was a
licensing and a support risk at once.

## 3. Vendor and OEM material PMK cannot license (UNRESOLVED)

These files are in the package, PMK has no licence for them, and PMK does not claim one. Possession is not
permission to redistribute. Read `licenses\NOTICE-vendor-blobs.txt` before copying this folder to another
PC - it lists the options in order of preference (operator supplies them, vendor permission, or knowingly
keep shipping).

| What | Where | Status |
|---|---|---|
| `fh_loader.exe`, `QSaharaServer.exe` | package root | Qualcomm host tools, no licence text in the binaries |
| MTK DA/auth catalog, mtkclient DA payloads | `mtk\loaders\`, `tools\mtkclient\payloads\` | vendor download agents; the mtkclient *client* is GPL-3.0, these images are not its code |
| Qualcomm firehose loaders (1,062 files) | `edl\loaders\` | vendor-signed images |
| Samsung service files | `samsung\` | OEM material |
| KernelSU manager, DirtyFrag, GhostLock payloads | `exploits\payloads\` | community projects with their own terms and their own trust story; PMK installs them on a customer phone |
| Huawei driver package | `huawei-drivers\` | vendor driver, installed on the operator's PC |

`integrity.json` pins the SHA-256 of every one of these files, `dependency-lock.json` records their state,
and `release-check.json` keeps `vendorBlobRedistributionResolved = false` until this section changes. That is
deliberate: the release gate should not pretend the question is answered.

## 4. Operator-supplied, not redistributed

| Component | How it is used |
|---|---|
| Python 3 + `edl.py` (bkerler/edl) | optional; the QC tab speaks Sahara/firehose itself and does not need them |
| Microsoft .NET 8 Desktop Runtime (x86) | installed separately; the installer checks for it |
| Vendor drivers (MTK VCOM, Qualcomm, Samsung, Huawei) | installed by the operator |

## 5. Build-time tools (not redistributed)

| Tool | Use | Note |
|---|---|---|
| .NET SDK 8 (and 10 for the server) | build | Microsoft SDK terms |
| Inno Setup 6 | installer | `scripts\build_installer.ps1` records `compilerReportedNonCommercialOnly` when the compiler prints its "non-commercial use only" banner; check the edition's licence before selling the installer |
| w64devkit 2.11.0 (GCC) | builds `spd_dump.exe` | public-domain/MinGW licences; the binary's provenance is in `NOTICE-spd_dump.txt` |
| PowerShell 5.1 | build/integrity scripts | OS component |

## 6. PMK's own code and data

- `PMKUnlocker.exe`, `PMKLicenseServer.exe` and the PMK-authored libraries are proprietary; their terms are
  the `LICENSE` file at the repository root, shipped as `LICENSE.txt`.
- `pmk_devices.json`, `pmk_models.json`, `pmk_codenames.json`, `pmk_qc_loaders.json`,
  `pmk_mtk_devices.json` and the `exploits\profiles` measurements are PMK-compiled data: the collection is
  PMK's, the underlying facts belong to nobody. Keep each file's provenance note.
- `bundled-tools\integrity.json` and `dependency-lock.json` are part of the build contract, not a licence
  statement: they lock bytes, not permissions.

## 7. Keeping this true

Adding or replacing a component means all five of these, in the same commit:

1. put its licence text in `licenses\` (or say in the notice why there is none);
2. add `licenses\NOTICE-<component>.txt` with origin, version, what was changed and where the source is;
3. add the row to section 2 (or 3);
4. add the file to `scripts\release_preflight.ps1` and `scripts\check_release.ps1`;
5. run `scripts\make_tool_integrity.ps1`, update `dependency-lock.json`, then rebuild and run
   `PMKUnlocker.exe --self-check` on the packaged folder.

If a component is GPL and the app is not, it goes behind a separate process like `PMKPotatoBridge` - not
into a `Reference`.
