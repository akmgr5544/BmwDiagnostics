# BMW Diagnostic & Coding Software Ecosystem: Research Report

*Prepared 2026-11-21 to inform the design of a modern, cross-platform alternative (.NET / Rider / macOS-first).*

> **How to read this.** Claims with a URL were checked against that source during this research. Claims marked **[CK]** are community knowledge: well established in enthusiast circles (bimmerforums, bimmerpost, e90post, mhhauto) but not confirmed against a primary source in this pass. Treat [CK] numbers (file sizes, version cut-overs) as approximate and verify them before relying on them in product decisions. Many forum sites block automated fetching, so forum evidence here often comes from search-result excerpts.

---

## 0. Executive summary

- BMW's toolchain grew in **three generations**, and each has its own transport, protocol and data format:
  1. **E-series (≈1995–2013):** EDIABAS + SGBD (`.prg`/`.grp`) + INPA / Tool32 / NCS Expert / WinKFP. Transport is K-line (DS2/KWP2000) and, from ~2007, D-CAN (KWP2000 over CAN, "BMW-FAST"). Cable: FTDI-based K+DCAN.
  2. **F-series (2008/2010–2019) and early G-series:** E-Sys + PSdZ/PSdZData (FA/SVT/CAFD/NCD; VO and FDL coding) plus ISTA. Transport is **ENET** (100BASE-TX on the OBD port, BMW **HSFZ** framing on TCP 6801) carrying **UDS (ISO 14229)**.
  3. **G-series later I-steps, I-series and "Neue Klasse" (NA, 2025+):** ISTA 4.x + ICOM Next. Transport moves to **DoIP (ISO 13400)**, increasingly with TLS and certificates. Coding data is signed on BMW's backend (**"Secure Coding" / NCD 2.0**), features are unlocked by **FSC/SFA tokens**, and DMEs since 06/2020 are hard-locked.
- The **dealer tool, ISTA**, is Windows-only, .NET-based and heavy: BMW asks for 250 GB free disk ([BMW system requirements](https://bmwtechinfo.bmwgroup.com/assets/system_requirements.pdf); [AOS technical requirements](https://aos.bmwgroup.com/technical-requirements)). Independent shops get legal access through a paid **AOS** subscription, priced in an in-portal price list ([AOS terms](https://aos.bmwgroup.com/terms-of-use)). Most enthusiasts instead run **leaked** copies through "ICOM emulator" loaders over cheap ENET/K+DCAN cables.
- Users' main complaints: Windows-only tooling, very large downloads, data-version mismatches (E-Sys ↔ PSdZData, ISTA ↔ SDP), ICOM/network setup, cryptic errors, token hacks for E-Sys, and FDL coding that needs expert knowledge. Mobile apps (BimmerCode, BimmerLink, Carly) fixed usability but are closed, narrow in scope, and increasingly blocked on new G/NA cars.
- **Open-source building blocks exist.** EdiabasLib (GPL-3, .NET, includes a BEST/2 interpreter and HSFZ/DoIP/K+DCAN support), Deep OBD, python-udsoncan (MIT), Scapy's HSFZ module, and the EdiabasX reverse-engineering docs. Note that EdiabasLib's GPL-3 licence affects any closed-source product that links it.
- **Legal posture.** Interoperability and repair are increasingly protected: in the EU by Reg. 2018/858 Annex X as amended by Delegated Reg. **2026/699**, plus the CJEU *Carglass* ruling C-296/22; in the US by the DMCA §1201 repair exemption renewed in 2024. **Redistributing BMW's SGBDs, PSdZData, ISTA databases or tokens is not protected.** Build clean-room: your own protocol stack, user-supplied or self-authored data, and no bundled BMW files.

---

## 1. Protocol & hardware primer

| Layer | E-series (old) | E-series (≈2007+) | F-series / early G | Late G / I / NA |
|---|---|---|---|---|
| Physical | K-line (ISO 9141-ish), 20-pin round connector pre-~2001, then OBD-II | D-CAN on OBD pins 6/14 | 100BASE-TX Ethernet on OBD pins 3/11/12/13, activated via pin 8 [CK] | Ethernet (DoIP) |
| Diag protocol | **DS2**, DS1, KWP2000 (ISO 14230) | **KWP2000 over CAN ("BMW-FAST")** | **UDS ISO 14229** over HSFZ (also UDS on CAN behind the gateway) | **UDS over DoIP ISO 13400**, TLS/certificates on newest platforms |
| Interface | K+DCAN USB cable (FTDI FT232RL), ADS/OPS, ICOM via K-line | K+DCAN cable (switch or pin 7/8 bridge selects K vs D-CAN) | ENET cable (no driver needed), ICOM A2/A3/Next | ICOM Next (official); ENET cable / DoIP adapters for some functions |
| BMW software | EDIABAS + INPA/Tool32/NCS Expert/WinKFP; ISTA-D for diagnosis; ISTA-P/Progman for programming | same | E-Sys, ISTA 4 | ISTA 4 (+ backend: secure coding, certificates, tokens) |

Sources: EdiabasLib protocol list (D-CAN, BMW-FAST, KWP-2000, DS2, DS1, Concept 1–3) ([github.com/uholeschak/ediabaslib](https://github.com/uholeschak/ediabaslib)); cable roles ([ohptools: K-Line vs K+DCAN vs ENET](https://ohptools.com/blogs/news/which-cable-to-use-for-bmw-coding-k-line-k-dcan-or-enet), which notes ENET needs no driver while K+DCAN needs the FTDI VCP driver).

**HSFZ (BMW's pre-DoIP Ethernet transport).** TCP port **6801** carries diagnostics and **6811** carries control/vehicle identification. Frames have a 4-byte length, a 2-byte control/type, then 1-byte source and target addresses. Tester address is `0xF1`, ECUs are `0x10–0xEF`, and `0xDF` is functional. **Correction from our own car (F36, 2026-11-30):** ECUs also sit below `0x10` (`0x01`, the airbag unit, and `0x0D`), so probe `0x01–0xEF`. The car also accepted tester `0xF4`. See `docs/notes/fault-scan-findings.md`. Message type `0x01` is a diagnostic request and `0x11` a vehicle-ID response. The gateway (ZGW) usually sits on a link-local 169.254.x.x address. HSFZ needs no routing activation, unlike DoIP. Sources: [EdiabasX XEnet32 analysis](https://emdzej.github.io/ediabasx-docs/reference/interfaces/xenet32-analysis.html), [Quantex HSFZ notes](https://quantexlab.com/en/develop/elm327_hsfz.html), [Scapy HSFZ module](https://scapy.readthedocs.io/en/stable/api/scapy.contrib.automotive.bmw.hsfz.html).

**DoIP (ISO 13400-2).** UDP/TCP 13400: vehicle announcement/identification, then routing activation, then diagnostic messages with 2-byte logical addresses. ISO 13400-2:2019 adds TLS (port 3496). EdiabasLib exposes DoIP tester/gateway addresses in its config ([EdiabasLib.config docs](https://github.com/uholeschak/ediabaslib/blob/master/docs/EdiabasLib.config_file.md)). Deep OBD's May 2026 release added **"DoIP certificate import"** ([APKPure listing](https://apkpure.net/deep-obd/de.holeschak.bmw_deep_obd)). That strongly suggests newest BMW gateways require certificate-authenticated DoIP, so plan for TLS and client certificates from day one.

---

## 2. Tool-by-tool analysis

### 2.1 EDIABAS (Elektronische Diagnose Basissystem)
- **Purpose:** The runtime layer underneath almost every BMW tool. It loads ECU description files (**SGBD**) and executes named **jobs** against an interface.
- **SGBD files:** `.prg` files are compiled jobs for one ECU variant. `.grp` files are group files that identify the variant and dispatch to the right `.prg`. Both are compiled bytecode for a VM. They are authored in **BEST/2** (source `.b2v`/`.b2s`) and compiled by BMW's compiler. Reverse-engineered opcode and VM docs: [EdiabasX BEST/1/2 interpreter & opcodes](https://emdzej.github.io/ediabasx-docs/reference/interfaces/xenet32-analysis.html) (see the site navigation).
- **BEST/1 vs BEST/2 [CK]:** BEST/1 is the INPA scripting language (`.ips` source compiled to `.ipo`). BEST/2 describes ECU communication inside SGBDs.
- **API (`api32.dll`) [CK]:** `apiInit/apiInitExt`, `apiJob(ecu, job, params, resultFilter)`, `apiState` (busy/ready/error), `apiResultSets`, `apiResultText/Int/Real/Binary`, `apiErrorCode/Text`, `apiEnd`. Results come back as result sets of named fields such as `JOB_STATUS`, `F_ORT_TEXT` and `STAT_*_WERT`. Error codes `IFH-xxxx` (interface) and `EDIABAS_SYS-xxxx` / `NET-xxxx` are notoriously cryptic.
- **Configuration [CK]:** `EDIABAS.INI` sets `Interface = STD:OBD` (K+DCAN), `ENET`, or `REMOTE`/ICOM. `OBD.ini` sets the COM port. Users routinely have to edit COM port numbers and latency settings by hand ([guide excerpt](https://www.scribd.com/document/661730764/INPA-F-HOW-TO-INSTALL)).
- **Chassis:** E, F and G (ISTA still uses EDIABAS/SGBD internally for many jobs).
- **OS:** Windows (32-bit legacy DLLs).
- **Licensing:** Proprietary BMW/Softing software. Circulates widely in leaked "BMW Standard Tools" packages.
- **Pain points:** 32-bit DLL hell, INI editing, COM-port and latency fiddling, opaque error codes.

### 2.2 INPA
- **Purpose:** Interactive diagnostic scripts for engineering and factory use, mostly E-series. Shows live values, status, and component activations. Scripts are BEST/1 `.ipo`.
- **Chassis:** E-series, with limited F-series support through later script packs.
- **Interface:** K+DCAN (`STD:OBD`), with ENET for F-series.
- **Pain points:** German-language scripts, ancient UI, mismatched script/SGBD versions ("SGBD not found" / "IFH-0009"), Windows XP/7-era installers ([INPA manual](https://www.scribd.com/document/661730508/INPA-MANUAL)).

### 2.3 Tool32
- **Purpose:** Low-level SGBD browser. Load any `.prg`, list its jobs and arguments, run them and see the raw result sets. It is the power tool for adaptations and resets.
- **Chassis:** E/F/G, anything with an SGBD.
- **Pain points:** Needs knowledge of job names and argument formats. Offers no safety rails.

### 2.4 NCS Expert
- **Purpose:** E-series **coding**: reads vehicle order (ZCS/FA), writes coding to ECUs from the **SP-Daten** "daten" files. It produces `FSW_PSW.TRC` (function/parameter words) and `NETTODAT.TRC` (raw coding bytes) trace files that users edit and write back as `.MAN` files.
- **Chassis:** E-series.
- **Interface/protocol:** K+DCAN; DS2/KWP2000/BMW-FAST via EDIABAS.
- **Data:** SP-Daten [CK: a few hundred MB per chassis set; versions up to the high 60s].
- **Pain points:** Profiles (`Expertmode`, revtor profile), a cryptic job menu, editing `.MAN` files in Notepad, and German keyword names such as `LED_TFL_AKTIV`.
- Vendor summary: "NCS Expert – Coding for E-series modules; WinKFP – Firmware flashing" ([bimmergroup KDCAN page](https://ie.bimmergroup.com/KDCAN)).

### 2.5 NCS Dummy (revtor, freeware)
- **Purpose:** A front end that "takes the expert out of NCS Expert". It decodes trace files into readable parameters, shows option values, and decompiles/modifies NCS Expert data files ([bimmerforums thread](https://www.bimmerforums.com/forum/showthread.php?p=19766272)).
- **Requirements:** Needs NCS Expert and its daten files; it has no data of its own.
- **Pain points:** Mismatched daten versions, stale `FSW_PSW.MAN` files carried over between cars, and the wrong module picked from a trace (fixed with "Filter Modules by Trace File").
- **Lesson:** Community tools succeed by **putting a readable UI over opaque BMW data**.

### 2.6 WinKFP
- **Purpose:** E-series ECU **flash programming** from SP-Daten (`.0pa`/`.0da` files) [CK]. Requires a stable power supply, and a failed flash can brick the module.
- **Chassis/interface:** E-series via K+DCAN/ICOM.

### 2.7 BMW Coding Tool (community)
- **Purpose [CK]:** A small community utility that unpacks and updates SP-Daten into the NCS Expert/WinKFP/EDIABAS folders (`ecu`, `sgdat`, `daten`). It fixes the "SP-Daten install" step. Mentioned alongside NCS Expert/Dummy/Tool32/WinKFP in E-series bundles ([ohptools NCS guide](https://ohptools.com/blogs/news/how-to-code-your-bmw-with-ncs-expert-and-ncs-dummy)).

### 2.8 E-Sys (+ PSdZ / PSdZData)
- **Purpose:** The F/G-series engineering tool for **coding** and **flashing**. Java application; the core is **PSdZ** (Programmier-System-dienstleistungs-Zentrale).
- **Key concepts [CK, consistent with BMW training ST406 "Coding & Programming"]** ([BMW technical training PDF](https://bmwtechinfo.bmwgroup.com/tech_training_manual/ST406%20Coding%20&%20Programming.pdf); [archive copy of 05d Coding & Programming](https://archive.org/download/BMWTechnicalTrainingDocuments/ST050%20Technical%20Systems/05d_Coding%20and%20Programming.pdf)):
  - **FA** (*Fahrzeugauftrag*, vehicle order): type key, build date, and SALAPA option codes (`$xxx`), plus E-words and HO-words.
  - **FP** (*Fahrzeugprofil*): the vehicle profile derived from the FA.
  - **SVT** (*Steuergeräte-Verbau-Tabelle*): the installed-ECU table. SVT-IST is actual, SVT-SOLL is target.
  - **CAFD**: coding data file per ECU, from PSdZData. **NCD**: net coding data (the actual bytes) computed from CAFD + FA.
  - **VO coding**: change the FA (add/remove option codes), then recode the ECU so the CAFD logic recomputes its values. This is the "safe" way.
  - **FDL coding** (*Funktions-Daten-Liste*): edit individual parameters in an NCD (for example `LIGHT_WELCOME = aktiv`), then write back. It needs knowledge of German parameter names and their dependencies.
  - **EST token**: E-Sys requires an expert token for full features. The community uses "E-Sys Launcher" (TokenMaster) to generate one. Later versions needed a VM with a backdated clock ([tokenmaster.blogspot.com](https://tokenmaster.blogspot.com/2015/07/e-sys-launcher-c157-f999etc.html); [Scribd beginners guide](https://www.scribd.com/document/398754320/Beginners-Guide-Coding)).
  - From PSdZData ~54.2, BMW **stripped descriptive text** from CAFD/FAFP files. FDL coding got harder, and launchers re-inject the text ([search summary of guides](https://www.scribd.com/document/314730338/Beginners-Guide-for-Coding)).
- **Data size [CK]:** PSdZData **"Lite"** (coding only, no flash binaries) is roughly 1–5 GB. **"Full"** (with flash files) is roughly 30–100+ GB and grows with each I-step. The full set is needed only for flashing.
- **Interfaces:** ENET cable (direct HSFZ) or ICOM.
- **Chassis:** F, G and I01/I12. Late G I-steps with secure coding are restricted.
- **OS:** Windows (Java). Runs in a Windows VM on macOS.
- **Licensing:** BMW engineering tool, not sold to the public. Leaked versions plus third-party tokens.
- **Pain points:** Matching E-Sys and PSdZData versions, token hacks, Java memory limits (32-bit JRE capped at ~1.8 GB; see the TokenMaster blog), cryptic `C065`/`C103`-style errors [CK], "Code Default Values" that can brick features, and the need to understand FA/VO/FDL.

### 2.9 ISTA (ISTA+, ISTA-D, ISTA-P, internal name "Rheingold")
- **History [CK]:** **ISTA/D** (diagnosis, internal code name *Rheingold*) replaced DIS/GT1 around 2008–2010. **ISTA/P** (programming) replaced Progman/SSS. **ISTA 4.x** (≈2017–2018 onward) merged programming for F/G/I into ISTA ("ISTA+"). ISTA/P remains for E-series programming. **WebISTA** and AOS online variants also exist ([go4trans OSS listing: "ISTA, ISTA/P, WebISTA, KSD2"](https://go4trans.com/online-service-system-oss)).
- **Purpose:** The full dealer workshop system: vehicle test, fault memory with guided test plans (ABL), wiring diagrams, component locations, service functions (CBS reset, battery registration, adaptations), and programming/coding to the I-step.
- **Chassis:** E-series (diagnosis), F, G, I and NA.
- **OS & hardware (official):** Windows 10 Pro/Enterprise 64-bit, Windows 7 no longer permitted, 2.2 GHz dual-core, 4 GB RAM, **250 GB free on C:**, 1280×1024. ICOM Next is recommended, and ICOM must connect over LAN ([BMW system requirements PDF](https://bmwtechinfo.bmwgroup.com/assets/system_requirements.pdf); [AOS technical requirements](https://aos.bmwgroup.com/technical-requirements)).
- **Architecture/data [CK]:** A .NET WPF application. It uses EDIABAS and SGBDs for ECU communication and PSdZ for programming. Its knowledge base lives in SQLite databases (`SQLiteDBs\DiagDocDb.sqlite`, `xmlvalueprimitive_<LANG>.sqlite`, and others), which community reports describe as password-protected. These hold test modules, fault-code text, documents and translations. Full SDP/PSdZData programming data runs to 100+ GB; the diagnosis-only install is around 22–30 GB per language, per community guides ([techroute66 ISTA guide](https://techroute66.com/?p=1107)).
- **Interfaces:** ICOM A/A2/A3/ICOM Next (official). Enthusiasts use ENET or K+DCAN through "ICOM emulator" loaders. EdiabasLib's `api32.dll` replacement is reported to work with Rheingold ([EdiabasLib README](https://github.com/uholeschak/ediabaslib)), and loader guides exist ([bmwicomscan blog](https://bmwicomscan.blogspot.com/2017/11/how-to-setup-bmw-istap-loader-for-icom.html)).
- **Licensing:** Dealers get it through the BMW network. **Independent operators** register at **aos.bmwgroup.com**, pay per a price list available in the portal, in euros ([AOS terms](https://aos.bmwgroup.com/terms-of-use)), and use an Independent Operator manual ([ISTA user manual for IO, DE](https://onl-osmc-b2i.bmwgroup.com/static/ista/ISTA_UserManual_Independent_Operators_de-DE.pdf)). Leaked "ISTA+ standalone" builds with patched licence checks circulate widely.
- **Pain points (evidence):**
  - ICOM disconnects mid-test after updates ([diag.net](https://diag.net/discussion/szbowj43femyqyz7inmlwbq8z4)).
  - "A connection to the vehicle interface could not be established due to a network error" ([bimmerevo help](https://bimmerevo.tawk.help/article/a-connection-to-the-vehicle-interface-could-not-be-established-due-to-a-network-error); [bimmerpost thread](https://g05.bimmerpost.com/beta/showthread/1887689/ista-no-communincation?p=28782004)).
  - Installer failures (`0x80240017`, missing .NET, "drive letter or UNC path not available") ([bimmerpost](https://g42.bimmerpost.com/forums/showthread.php?p=28143908)).
  - Integration-level downloads failing ([diag.net](https://diag.net/discussion/sjrvocie6byhjvfkxod9fgq5vi)).
  - DHCP/IP mismatches with ICOM ([tahoeyukonforum](https://tahoeyukonforum.com/threads/solved-bmw-icom-next-cannot-connect-to-e-sys.151015)).
  - BMW's own bulletin tells techs to install ISTA ≥ 4.31 for connectivity issues on older cars ([NHTSA TSB MC-10215750](https://static.nhtsa.gov/odi/tsbs/2022/MC-10215750-9999.pdf)).
  - Slow startup and "vehicle identification" that takes minutes [CK].

### 2.10 ICOM family (hardware, context)
- ICOM A (OBD/K-line/D-CAN/Ethernet), ICOM B (MOST/USB), ICOM C (20-pin), then ICOM A2, A3, and **ICOM Next** (ACTIA I+ME; [user guide](https://bmwtechinfo.bmwgroup.com/equipment_manual/ICOM_Next_User_Guide_ENG.pdf)). ICOMs are network devices that ISTA reserves through a web UI / iToolRadar. EdiabasLib can auto-allocate them (`EnetIcomAllocate=1`) ([EdiabasLib config](https://github.com/uholeschak/ediabaslib/blob/master/docs/EdiabasLib.config_file.md)). Clone ICOM A2s are common and of variable quality.

---

### 2.11 Third-party commercial tools

| Tool | Platform | Chassis | Interface | Model / notes |
|---|---|---|---|---|
| **BimmerCode** (SG Software) | iOS 13+, Android 6+, desktop (needs internet to code) | E (some), F, G, I, MINI, Supra | BT (OBDLink CX/MX+, vLinker, Veepeak), Wi-Fi ENET (MHD, THOR…), wired ENET, DCAN USB | Paid unlock per car. Basic vs Expert mode. Auto-backup of each ECU read. G-series needs diagnostic mode (press start 3×). Some new-G ECUs work only with specific adapters ([manual](https://bimmercode.app/manual)). Reports of features no longer working after 03/2023 I-step and of iDrive 8 lockout ([g30 bimmerpost](https://g30.bimmerpost.com/forums/showthread.php?p=30471353); [bmwi bimmerpost](https://bmwi.bimmerpost.com/forums/showthread.php?p=30337667)). |
| **BimmerLink** (same vendor) | iOS/Android | E/F/G | Same adapters | Live data, fault codes, DPF regen, CBS/service resets, exhaust flap. |
| **Carly** | iOS/Android | E/F/G (G coverage limited) | Carly's own adapter (others often refused) | Subscription. App Store IAPs ~$59.99 BMW full ([App Store](https://apps.apple.com/us/app/id467344155)). G20 owners reported reaching only two ECUs ([g20 bimmerpost](https://g20.bimmerpost.com/forums/showthread.php?p=25130425)). |
| **ProTool** (BimmerGeeks) | Mobile/Windows | F/G (+E) | ENET, K+DCAN | Described as "a mobile ESYS" with deep FDL options (e.g. M2CS DSC/EPS) ([f15 bimmerpost](https://f15.bimmerpost.com/forums/showthread.php?p=31130816); [wifitalents](https://wifitalents.com/best/car-coding-software/)). |
| **BimmerUtility** (Robert Hebb) | iOS/macOS + PC | F/G/I | ENET/Wi-Fi | Free. FA/VO and FDL editing "based on latest data used by professional coders". Cloud reliability complaints ([App Store](https://apps.apple.com/us/app/bimmerutility/id1659309891)). |
| **Bootmod3 / MHD** (tuning context) | Mobile/cloud | F/G (B48/B58/S55/S58…) | ENET/Wi-Fi | Flash tunes. DMEs made **06/2020 or later** are hard-locked and need bench, FEMTO or Autotuner unlock ([MODE unlock](https://modeautoconcepts.com/products/mode-pro-tuning-bmw-dme-bench-unlock-service-for-bosch-locked-06-2020-current-s58-s63tu-b46-b48-b58-n63tu-f-g-series); [MHD unlocker guide](https://cdn.shopify.com/s/files/1/0267/3678/7565/files/MHD_Unlocker_Guide.pdf)). |
| **Autologic** (Opus IVS) | Windows tablet/AssistPlus | E/F/(G) | Own VCI ("BlueBox") | Professional, near dealer-level for independents, with coding and flashing. Historically $9k–$59k ([vehicleservicepros](https://vehicleservicepros.com/11034487); [aftermarketnews](https://www.aftermarketnews.com/autologic-diagnostics-introduces-programming-assistplus/)). |

**Key commercial insight:** BimmerCode/Carly-style apps do **not** use BMW's SGBDs or PSdZData at runtime on the phone. They ship **their own curated coding databases**: per-ECU, per-CAFD parameter maps with human-readable names. That is the defensible, clean-room model to copy.

### 2.12 Open-source projects

| Project | Lang / licence | What it gives you |
|---|---|---|
| **EdiabasLib / Deep OBD** ([uholeschak/ediabaslib](https://github.com/uholeschak/ediabaslib)) | C#, **GPL-3.0** | Full EDIABAS interpreter (reads `.prg`/`.grp`, runs BEST/2), drop-in `api32.dll` (tested with Tool32, INPA, Rheingold), FTDI K+DCAN, ELM327 replacement firmware, ENET/HSFZ, **DoIP** settings, ICOM allocation. Deep OBD Android app (100k+ installs, Android Auto). **Does not ship SGBDs**; the user supplies them. |
| **EdiabasX docs** ([emdzej.github.io/ediabasx-docs](https://emdzej.github.io/ediabasx-docs/reference/interfaces/xenet32-analysis.html)) | docs | Reverse-engineered BEST/1/2 opcodes, VM, XEnet32/OBD32 drivers, SGBD reference. |
| **python-udsoncan** ([PyPI](https://pypi.org/project/udsoncan)) | Python, **MIT** | Clean ISO 14229 client: services, DID codecs, security-access hooks, pluggable transport. A good design reference for a C# UDS layer. |
| **python-doipclient** ([github.com/jacobschaer/python-doipclient](https://github.com/jacobschaer/python-doipclient); [fork](https://github.com/noamraph/python-doipclient)) | Python, MIT | DoIP client with routing activation and vehicle discovery. Pairs with udsoncan. |
| **Scapy automotive** ([HSFZ](https://scapy.readthedocs.io/en/stable/api/scapy.contrib.automotive.bmw.hsfz.html)) | Python, GPL-2 | HSFZ, DoIP, UDS and ISO-TP dissectors. Ideal for test fixtures and pcap analysis. |
| **bmw-f / opendbc-BMW** ([jokinawa/bmw-f](https://github.com/jokinawa/bmw-f); [dzid26/opendbc-BMW-E8x-E9x](https://github.com/dzid26/opendbc-BMW-E8x-E9x)) | misc | Community CAN/coding notes and DBC files. |
| **BMWConnectedAnalysis** ([bimmergestalt](https://bimmergestalt.github.io/BMWConnectedAnalysis/authentication)) | docs | Head-unit (ConnectedDrive) auth analysis. Context only. |
| **OpenDiag / ODX tooling** | various | Generic ODX/PDX tooling such as `odxtools` (Mercedes-Benz, MIT) [CK]. Useful if BMW publishes ODX under 2026/699 obligations. |

---

## 3. Newer platforms: G-series late I-steps, I-series, Neue Klasse (NA)

- **Secure Coding / NCD 2.0.** On recent G-series I-steps, coding data (NCD) must be **signed by a BMW backend** before ECUs accept it, so offline FDL edits are rejected. Community commentary describes it as "the car must contact BMW before a change can be made" ([g30 bimmerpost](https://g30.bimmerpost.com/forums/showthread.php?p=30267135)). BMW bulletins show ECUs reporting faults such as *"Coding data not released, signature"* ([NHTSA TSB MC-11029070](https://static.nhtsa.gov/odi/tsbs/2026/MC-11029070-0001.pdf)). Vendor AUTOSAR docs describe signature checks over coding data with backend-sourced keys ([Vector CodingClassic manual](https://c4atchm3n0w.github.io/ElectricPowerSteering_RH850_BMW_FAAR_WE_website/docs/basic-software-autosar/coding/doc/CodingClassic_IntegrationManual.pdf)). Community researchers report only partial progress on "Secure Coding 2.0" module signing ([bmwi bimmerpost](https://bmwi.bimmerpost.com/forums/showthread.php?p=30335303)).
- **Component protection / certificates.** Replacing modules such as the head unit needs a **backend-issued certificate** imported into the car before it will talk to other ECUs ([NHTSA TSB MC-10179748](https://static.nhtsa.gov/odi/tsbs/2020/MC-10179748-9999.pdf)).
- **FSC / SFA.** **FSC** (*Freischaltcode*) codes unlock navigation maps and retrofit functions. **SFA** (Secure Feature Activation) tokens back BMW's ConnectedDrive Store / Functions on Demand. Both are VIN-bound, BMW-signed tokens that a third party **cannot legitimately generate** [CK].
- **DME locking.** Bosch MG1/MD1 ("MDG1") DMEs made from **06/2020** are hard-locked against reflash, and tuners rely on paid unlock exploits ([MODE](https://modeautoconcepts.com/products/mode-pro-tuning-bmw-dme-bench-unlock-service-for-bosch-locked-06-2020-current-s58-s63tu-b46-b48-b58-n63tu-f-g-series)). This is out of scope for a legitimate diagnostics app.
- **DoIP with certificates.** Expect TLS-authenticated DoIP on new platforms (see the Deep OBD 2026 "DoIP certificate import" release, [APKPure](https://apkpure.net/deep-obd/de.holeschak.bmw_deep_obd)).
- **CBS (Condition Based Service).** CBS resets (oil, brakes, microfilter, vehicle check) are standard UDS routines or KWP jobs. Third-party apps (BimmerLink, Carly) do them today, so they are **safe, high-value MVP functions** on all generations.

**What a third-party app can realistically and lawfully do on 2022+ cars:**

| Function | Feasible? |
|---|---|
| Read VIN, FA, SVT, ECU identification, DTCs + freeze frames, live data (UDS 0x22/0x19), clear DTCs (0x14) | Yes. Unauthenticated read services remain open. |
| Service functions: CBS reset, battery registration, EPB service mode, DPF regen | Mostly yes, with some security access (0x27). |
| Coding (CAFD/NCD writes) | Restricted wherever secure coding is enforced. Possible on older I-steps. |
| Flashing | Requires signed SWEs. Only with BMW's own data and authorisation. |
| Feature unlocks (FSC/SFA/FoD) | **No.** Do not attempt; this is circumvention plus commercial harm to BMW. |

---

## 4. Legal landscape

- **EU Regulation 2018/858**, Annex X (OBD and RMI access) ([EUR-Lex](https://eur-lex.europa.eu/eli/reg/2018/858)). Manufacturers must give independent operators non-discriminatory access to RMI and OBD. **Delegated Reg. (EU) 2026/699** rewrites Annex X ([EUR-Lex](https://eur-lex.europa.eu/eli/reg_del/2026/699/oj/eng); [Noerr analysis](https://www.noerr.com/en/insights/delegated-regulation-sets-out-new-guidelines-for-secure-gateways-obd-access-and-rmi)):
  - Security measures (certificates, tokens) are allowed only within the limits of **Appendix 4**, and must be proportionate and non-discriminatory. The regulation entered into force 23 June 2026.
  - **Tool makers** may be authenticated. OEMs must progressively supply software, web services, implementation info and **APIs**: 23 Dec 2026 for tools, 23 Jun 2027 for VIN packages and the electronic maintenance record, and 23 Jun 2028 for software-update activities. Content now includes **variant coding** and software updates.
  - **CJEU C-296/22 (*Carglass*)**: OEMs may not impose conditions beyond the regulation, such as mandatory registration or a server connection, on independent operators.
- **SERMI** (Security-Related RMI; Delegated Reg. (EU) 2021/1244, applying from 1 Aug 2023 [CK]; ISO 18541 Annex A ([iteh summary](https://standards.iteh.ai/catalog/directive/e7d8193d-b330-41bb-b771-91e27560eeb1/2018-858))). Access to anti-theft and immobiliser functions requires accredited, vetted individuals. Avoid these functions entirely in a consumer product.
- **BMW AOS** ([aos.bmwgroup.com](https://aos.bmwgroup.com/basic/ui)) is the official, paid channel for independents: ISTA, ISTA/P, WebISTA and KSD2. The US/Canada equivalent is bmwtechinfo.bmwgroup.com. A product could **integrate with**, not replace, an AOS subscription for programming and secure coding.
- **USA.** The DMCA §1201 exemption for vehicle **diagnosis, repair and lawful modification** was renewed in Oct 2024, and a new exemption covers accessing and sharing vehicle **operational data** ([AutoCare](https://www.autocare.org/news/blog/advocacy-in-action/post/aina/2024/11/01/new-exemption-to-digital-millennium-copyright-act-broadens-protection-for-vehicle-data-access); [vehicleservicepros](https://vehicleservicepros.com/industry-news/news/55240760/new-dmca-exemptions-grants-data-access-to-vehicle-owners)). The exemption protects **acts of circumvention by owners and those acting for them**. It does **not** clearly protect **trafficking** in circumvention tools (§1201(a)(2)/(b)) and never covers copying BMW's copyrighted data.
- **Copyright / trade secrets.** SGBDs, PSdZData (CAFD/SWE), ISTA databases, INPA scripts and E-Sys are BMW (or Softing/ACTIA) copyrighted works distributed under licence. **Redistributing them** (bundling, hosting, auto-downloading) is plain infringement and exposes the project to DMCA takedowns (GitHub, app stores) and civil claims. Token generators and launcher patches add §1201 / EU InfoSoc Art. 6 circumvention exposure.
- **Interoperability.** EU Software Directive 2009/24/EC Art. 6 permits decompilation **to achieve interoperability** of an independently created program, under strict conditions [CK]. Observing the protocol on the wire (pcap of HSFZ/DoIP/UDS traffic from your own car) is the cleanest basis.

---

## 5. Feature matrix

Legend: ✅ yes · ◐ partial/limited · ❌ no · W = Windows · M = macOS · L = Linux · i = iOS · A = Android

| Tool | E | F | G | G late / NA | OS | K+DCAN | ENET (HSFZ) | ICOM | DoIP | Diag/DTC | Live data | Service fns | Coding | Flash | Guided tests / docs | Data needed | Legal status |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| EDIABAS | ✅ | ✅ | ✅ | ◐ | W | ✅ | ✅ | ✅ | ◐ | (runtime) | (runtime) | (runtime) | (runtime) | (runtime) | ❌ | SGBDs | Proprietary; leaked |
| INPA | ✅ | ◐ | ❌ | ❌ | W | ✅ | ◐ | ✅ | ❌ | ✅ | ✅ | ◐ | ❌ | ❌ | ❌ | SGBD + .ipo | Proprietary; leaked |
| Tool32 | ✅ | ✅ | ✅ | ◐ | W | ✅ | ✅ | ✅ | ◐ | ✅ | ✅ | ✅ (raw) | ◐ | ❌ | ❌ | SGBDs | Proprietary; leaked |
| NCS Expert | ✅ | ❌ | ❌ | ❌ | W | ✅ | ❌ | ✅ | ❌ | ❌ | ❌ | ❌ | ✅ | ❌ | ❌ | SP-Daten | Proprietary; leaked |
| NCS Dummy | ✅ | ❌ | ❌ | ❌ | W | (via NCS) | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ✅ (UI) | ❌ | ❌ | NCS daten | Freeware |
| WinKFP | ✅ | ❌ | ❌ | ❌ | W | ✅ | ❌ | ✅ | ❌ | ❌ | ❌ | ❌ | ❌ | ✅ | ❌ | SP-Daten | Proprietary; leaked |
| E-Sys | ❌ | ✅ | ✅ | ◐ (secure coding) | W (Java) | ❌ | ✅ | ✅ | ◐ | ◐ | ❌ | ❌ | ✅ VO/FDL | ✅ | ❌ | PSdZData 1–100+ GB | Proprietary; token hacks |
| ISTA-D / ISTA 4 | ✅ | ✅ | ✅ | ✅ | W 10/11 x64 | via emulator | via emulator | ✅ | ✅ (ICOM Next) | ✅ | ✅ | ✅ | ✅ (VO) | ✅ | ✅ | 30–250 GB | Dealer / AOS paid; leaked |
| ISTA-P | ✅ | (legacy) | ❌ | ❌ | W | ◐ | ◐ | ✅ | ❌ | ❌ | ❌ | ◐ | ✅ | ✅ | ❌ | ~100 GB | Dealer / AOS |
| BimmerCode | ◐ | ✅ | ✅ | ◐ | i/A/desktop | ✅ (USB) | ✅ | ❌ | ◐ | ❌ | ❌ | ❌ | ✅ curated | ❌ | ❌ | Vendor DB (cloud) | Commercial |
| BimmerLink | ✅ | ✅ | ✅ | ◐ | i/A | ✅ | ✅ | ❌ | ◐ | ✅ | ✅ | ✅ | ❌ | ❌ | ❌ | Vendor DB | Commercial |
| Carly | ✅ | ✅ | ◐ | ◐ | i/A | own adapter | ◐ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ curated | ❌ | ❌ | Vendor DB | Commercial (subscription) |
| ProTool | ◐ | ✅ | ✅ | ◐ | A/W | ✅ | ✅ | ❌ | ◐ | ✅ | ✅ | ✅ | ✅ FDL/VO | ◐ | ❌ | Vendor DB | Commercial |
| BimmerUtility | ❌ | ✅ | ✅ | ◐ | i/M/W | ❌ | ✅ | ❌ | ◐ | ✅ | ◐ | ◐ | ✅ FA/FDL | ❌ | ❌ | Vendor cloud | Free (data provenance unclear) |
| bootmod3 / MHD | ❌ | ✅ | ✅ | ◐ (locked DME) | i/A/W | ❌ | ✅ | ❌ | ◐ | ◐ | ✅ | ❌ | ❌ | ✅ DME only | ❌ | Tunes | Commercial |
| Autologic | ✅ | ✅ | ◐ | ? | W tablet | own VCI | own VCI | ❌ | ? | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | Vendor DB | Commercial professional |
| EdiabasLib / Deep OBD | ✅ | ✅ | ✅ | ◐ (DoIP + certs) | W/L/Mono, A | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ◐ | ❌ | ❌ | ❌ | User-supplied SGBDs | GPL-3 open source |
| udsoncan / doipclient | n/a | ✅ | ✅ | ◐ | any | ❌ | (adapter) | ❌ | ✅ | lib | lib | lib | lib | lib | ❌ | none | MIT |

---

## 6. Top 15 user pain points (ranked)

Ranking weighs how often each issue appears in forum and search evidence against how much it blocks users.

1. **Windows-only.** Nothing official runs on macOS or Linux, so users run Parallels/VMware with USB/Ethernet passthrough, and Apple Silicon needs Windows-on-ARM plus x86 emulation of 32-bit DLLs.
2. **Install and setup complexity.** Multi-component installs (EDIABAS, INPA, NCS, SP-Daten, E-Sys, PSdZData, ISTA, loaders), INI editing, COM-port renumbering, and .NET/VC++ prerequisites ([bimmerpost install failures](https://g42.bimmerpost.com/forums/showthread.php?p=28143908)).
3. **Huge downloads and disk use.** 250 GB recommended for ISTA ([BMW](https://bmwtechinfo.bmwgroup.com/assets/system_requirements.pdf)); PSdZData Full 30–100+ GB; torrents and file-locker mirrors of dubious provenance.
4. **Version mismatches.** E-Sys ↔ PSdZData, ISTA ↔ SDP ↔ I-step, INPA scripts ↔ SGBD, and car I-step newer than data, which yields "CAFD not found", "SGBD not found" and failed TAL.
5. **ICOM and emulator networking.** IP/DHCP conflicts, ICOM reservation, emulator loaders, link-local addressing, Wi-Fi instability ([diag.net](https://diag.net/discussion/szbowj43femyqyz7inmlwbq8z4); [tahoeyukonforum](https://tahoeyukonforum.com/threads/solved-bmw-icom-next-cannot-connect-to-e-sys.151015)).
6. **Cryptic errors.** `IFH-0009`, `IFH-0018`, `EDIABAS_SYS-0005`, E-Sys `C065`, ISTA "network error" with no actionable remedy.
7. **Coding needs FDL/German expertise.** Parameter names like `ASK_HOME_SCREEN`, dependencies between ECUs, and since PSdZData 54.2, no descriptions in CAFDs.
8. **Legitimacy and safety of software.** Leaked copies, malware risk, token generators, VMs with backdated clocks ([TokenMaster](https://tokenmaster.blogspot.com/2015/07/e-sys-launcher-c157-f999etc.html)).
9. **Fear of bricking.** No dry-run, weak backups (E-Sys), "Code Default Values" traps, flashing with no power-supply checks.
10. **New-car lockouts.** Secure coding and iDrive 8 lockouts kill previously working options after OTA I-steps ([g30 bimmerpost](https://g30.bimmerpost.com/forums/showthread.php?p=30471353)).
11. **Slow ISTA workflow.** Long startup, minutes-long vehicle identification and test plans, and occasional disconnects mid-session.
12. **Fragmented tooling per generation.** Different tools for E, F and G, so users must learn 4–6 apps.
13. **Cable and adapter confusion.** K+DCAN switch positions, pin 7/8 bridges, FTDI clones and driver issues, ENET vs Wi-Fi ENET vs Bluetooth, adapter-specific ECU coverage ([BimmerCode manual](https://bimmercode.app/manual)).
14. **Closed, locked-in consumer apps.** Per-car or subscription pricing, a proprietary adapter (Carly), and cloud dependence (BimmerCode desktop needs internet; BimmerUtility cloud failures).
15. **Poor documentation and UX.** German UI remnants, tiny dialogs, no search, no explanation of what a job or parameter does, and no history or audit log.

---

## 7. Recommended architecture & tech stack

### 7.1 Goals
- macOS-first (Apple Silicon), also Windows and Linux. Optional mobile later.
- One app across E/F/G (and NA where lawful), with a clear capability matrix per vehicle.
- **Zero bundled BMW proprietary data.** Ship a clean-room "knowledge pack" format and let users optionally point the app at their own licensed BMW installation.
- Safety first: mandatory backups, dry-run diffs, battery-voltage guard, transaction log.

### 7.2 Front-end choice

| Option | Pros | Cons | Verdict |
|---|---|---|---|
| **.NET 10 + Avalonia 11** | Native C# end-to-end, true desktop on macOS/Win/Linux, excellent Rider support, MVVM (CommunityToolkit.Mvvm/ReactiveUI), DataGrid and charts (LiveCharts2/ScottPlot) for live data, single-process access to serial/sockets | Smaller ecosystem than web; mobile support exists but is less mature | **Recommended** |
| .NET MAUI | iOS/Android/macOS (Catalyst)/Windows | No Linux; Mac Catalyst limits low-level USB/serial; desktop UX weaker | Use only if mobile is the primary target |
| Tauri / Electron + .NET sidecar | Web UI velocity | Two runtimes, IPC for high-rate live data, signing complexity | Not worth it for a C# team |

### 7.3 Layered architecture

```
┌──────────────────────────────────────────────────────────────┐
│ UI (Avalonia): Vehicle dashboard · DTCs · Live data · Service │
│ functions · Coding editor (diff/undo) · Logs · Settings      │
├──────────────────────────────────────────────────────────────┤
│ Application services: VehicleSession, IdentificationService, │
│ DtcService, LiveDataService, ServiceFunctionRunner,          │
│ CodingService (backup → diff → write → verify), AuditLog     │
├──────────────────────────────────────────────────────────────┤
│ Knowledge layer (clean-room):                                │
│  • Own YAML/JSON "ECU profiles" (DIDs, routines, DTC texts,  │
│    coding param maps) – signed, versioned, community-editable│
│  • Optional adapters: ODX/PDX importer (for OEM data under   │
│    2026/699), "bring-your-own" SGBD runner (user's files)    │
├──────────────────────────────────────────────────────────────┤
│ Protocol core (pure C#, netstandard/net10, no UI deps):      │
│  UDS (ISO 14229) · KWP2000 (ISO 14230) · DS2 · ISO-TP 15765  │
│  BMW-FAST/D-CAN framing · HSFZ · DoIP (ISO 13400, +TLS)      │
├──────────────────────────────────────────────────────────────┤
│ Transport adapters (IDiagTransport):                         │
│  • EnetTransport: TCP 6801/6811, UDP discovery, link-local   │
│  • DoIpTransport: UDP/TCP 13400, routing activation, TLS 3496│
│  • KDcanTransport: FTDI via System.IO.Ports (AppleUSBFTDI    │
│    /dev/cu.usbserial-*) or libftd2xx P/Invoke for latency/   │
│    bit-bang (DTR/RTS line control for K vs D-CAN)            │
│  • Elm/STN BLE & Wi-Fi (later) · Simulator/Replay transport  │
└──────────────────────────────────────────────────────────────┘
```

**Key technical notes:**
- **macOS FTDI.** macOS 11+ ships Apple's `AppleUSBFTDI` dext, so standard-VID/PID K+DCAN cables appear as `/dev/cu.usbserial-*` without a driver install ([Parallax](https://www.parallax.com/?p=5664); [FTDI VCP](https://ftdichip.com/drivers/vcp%20drivers/)). Latency-timer control under Apple's driver is undocumented ([Apple forums](https://developer.apple.com/forums/thread/690306)), so for K-line timing (DS2 inter-byte timing, 5-baud/fast init) provide a **libftd2xx P/Invoke path** ([D2XX](https://ftdichip.com/?p=701)) that sets latency to 1 ms and bit-bangs if needed. Study EdiabasLib's FTDI/K-line handling as a *reference* only; it is GPL.
- **ENET on macOS.** Use any USB-C Ethernet adapter. The car self-assigns 169.254.x.x and so must the Mac (IPv4 link-local). Discover the ZGW with HSFZ vehicle-ID broadcast (UDP 6811) or DoIP vehicle identification (UDP 13400). No admin rights are needed. Handle macOS Local Network privacy prompts.
- **Async I/O.** Use `System.IO.Pipelines` and `Channel<T>` for frame parsing. Every request gets a `CancellationToken` and P2/P2* timeouts. Handle response-pending (`0x78`) loops. Run a tester-present keep-alive on a background timer.
- **Determinism and testing.** Add a **Replay/Simulator transport** that plays pcap or JSON captures, so CI runs without a car. Unit-test codecs against Scapy-generated fixtures. Build a "virtual ZGW" (HSFZ/DoIP server) for integration tests.
- **Safety.** Before any write: read battery voltage (where available), confirm ignition/diagnostic mode (G-series: press start 3×), auto-backup coding (NCD/raw), show a diff, write, then verify by read-back. Keep an append-only SQLite audit log per VIN.
- **Persistence.** SQLite (Microsoft.Data.Sqlite) for sessions, backups and knowledge-pack cache. Knowledge packs ship as signed zip of YAML/JSON, updated via a CDN with semantic versions and per-I-step compatibility ranges.
- **Packaging.** Native AOT where feasible for the CLI/core. Avalonia app packaged as notarized `.app` / `.dmg`, MSIX/Inno on Windows, AppImage/Flatpak on Linux. Auto-update via Velopack.
- **Extensibility.** A plugin API for transports and knowledge packs. Optionally a **headless CLI** (`bmwdiag scan`, `bmwdiag dtc read`) for power users and CI.
- **Licensing of dependencies.** Avoid linking EdiabasLib if you want a permissive or commercial licence. If you want to reuse it, the product becomes GPL-3. A middle ground is an **optional, separately distributed GPL "SGBD bridge" plugin** that talks to the core over a process boundary (get legal review first).

### 7.4 Suggested solution layout (Rider)
```
src/
  Bmw.Diag.Core/          // abstractions, models (VIN, FA, SVT, DTC)
  Bmw.Diag.Protocols/     // UDS, KWP2000, DS2, ISO-TP, HSFZ, DoIP
  Bmw.Diag.Transports/    // Enet, DoIp(+TLS), Ftdi/Serial, Replay
  Bmw.Diag.Knowledge/     // pack loader, schema, ODX importer (later)
  Bmw.Diag.Services/      // identification, DTC, live data, CBS, coding
  Bmw.Diag.App/           // Avalonia UI
  Bmw.Diag.Cli/           // System.CommandLine
tests/
  Bmw.Diag.Protocols.Tests/  Bmw.Diag.Transports.Tests/  Bmw.Diag.Simulator/
```

---

## 8. MVP feature list & phased roadmap

### MVP (Phase 1, F/G over ENET on macOS; ~3–4 months for a small team)
1. Connection wizard: detect Ethernet adapter, link-local IP, HSFZ discovery, and show VIN. Give clear, human error messages with fixes ("No gateway found: check ignition is ON; ENET cable pin 8 activation; adapter has 169.254 address").
2. Vehicle identification: VIN, I-step (shipment/current), ECU list via functional UDS 0x22 (`F190`, `F101` SVK reads) [CK on DIDs].
3. DTC read/clear across all ECUs with freeze frames, plus a **clean-room** DTC text database (community-built; generic P-codes from SAE J2012).
4. Live data dashboard with charting and CSV export for a curated set of DIDs (engine, battery, temperatures).
5. Service functions: CBS reset, battery registration, using routines verified on test cars.
6. Session log, pcap-like trace export, and replay mode.
7. Safety framework (voltage guard, confirmations), even before coding exists.

### Phase 2: coding (F/G pre-secure-coding)
- Read the FA/SVT. Read and back up coding blocks (raw NCD).
- **Curated coding catalogue** (clean-room, human-readable: "Disable seatbelt chime") built from your own experimentation (diffing your car's coding before and after a change made via the car's own menus), community contributions under a CLA, and **no CAFD redistribution**.
- Raw/expert byte editor with diff, undo, and restore-from-backup.
- VO-style "option code" helper only where it needs no BMW data.

### Phase 3: E-series (K+DCAN)
- FTDI transport (Apple driver + D2XX path), DS2/KWP2000/BMW-FAST.
- DTC, live data and service resets for popular E9x/E6x/E7x ECUs (DME/DDE, DSC, KOMBI).
- E-series coding via clean-room parameter maps (NCS-Dummy-style UX without NCS data).

### Phase 4: DoIP / G-late / NA
- DoIP + TLS transport, with certificate handling as Appendix 4 of 2026/699 permits once BMW publishes tool-maker information (due 23 Dec 2026).
- Read-only diagnostics on NA platforms first.
- **Integration track:** if BMW exposes APIs or authenticated tool access under 2026/699, implement official authentication for secure coding and programming rather than bypasses.

### Phase 5: pro and ecosystem
- Optional "bring your own BMW install" bridge (user-licensed ISTA/EDIABAS/SGBD), process-isolated and GPL-separated if it uses EdiabasLib.
- ODX/PDX importer.
- Mobile companion (Avalonia mobile or MAUI) with BLE adapters.
- Shop features: customer/VIN history, PDF reports.
- Plugin marketplace for knowledge packs.

---

## 9. Legal risks & mitigations

| Risk | Severity | Mitigation |
|---|---|---|
| Redistributing BMW files (SGBD `.prg/.grp`, PSdZData CAFD/SWE, ISTA SQLite DBs, INPA scripts, SP-Daten) | **High.** Copyright infringement; takedowns from GitHub/app stores; damages | Never bundle, host, link to, or auto-download them. Build an original knowledge format. Data-provenance policy plus CI check (hash-blocklist of known BMW files). Contributor licence agreement attesting original authorship. |
| Circumvention (E-Sys tokens, ISTA licence patches, secure-coding signature bypass, FSC/SFA generation, DME unlocks) | **High.** DMCA §1201 trafficking (US); EU InfoSoc Art. 6; unfair competition | Do not implement. Refuse unsigned-coding writes to ECUs that require signatures. Document this stance publicly. |
| Reverse engineering for interoperability | Medium | Clean-room process: "dirty" team documents observed wire protocols (pcaps of your own cars) into specs; "clean" team implements from specs only. No decompilation of BMW binaries into the product. Rely on ISO standards (14229, 13400, 14230, 15765) as the primary basis. Keep records. |
| Trademarks ("BMW", "ISTA", "MINI", roundel) | Medium | Use a neutral product name and nominative use only ("compatible with BMW vehicles"). No logos. Clear "not affiliated" disclaimer. |
| GPL contamination (EdiabasLib, Scapy) | Medium (business) | Don't link GPL code into a proprietary core. Use process-separated optional plugins, or license the whole product GPL-3. MIT-licensed references (udsoncan, doipclient) can be ported freely with attribution. |
| Product liability (bricked ECUs, disabled safety functions, emissions tampering) | Medium–High | Safety framework, mandatory backups, a curated list that excludes emissions-, airbag- and ADAS-relevant parameters, ToS/EULA disclaimers, no DME tuning features. Emissions defeat is illegal (US Clean Air Act §203; EU type-approval). |
| Security-related RMI (immobiliser, key programming, odometer) | **High.** SERMI accreditation needed in the EU; odometer tampering is a criminal offence in many jurisdictions | Exclude entirely from scope. |
| OEM terms of use (AOS) if you integrate with BMW portals | Medium | Use only through the user's own AOS account, following the terms ([AOS terms](https://aos.bmwgroup.com/terms-of-use)). Seek official tool-maker access under 2026/699 Appendix 4. |
| App store policies (Apple/Google takedowns after OEM complaints) | Medium | Desktop-first distribution (notarized direct download). Keep clean provenance records to contest takedowns. |

**Recommended stance:** "Independent, standards-based diagnostics for vehicle owners and repairers, under right-to-repair law. We ship no manufacturer data and bypass no security." Get a short opinion from an EU/US IP lawyer before public launch, especially on the coding catalogue's provenance and any SGBD-bridge feature.

---

## 10. Source list (key URLs)

- EdiabasLib / Deep OBD: https://github.com/uholeschak/ediabaslib · config docs: https://github.com/uholeschak/ediabaslib/blob/master/docs/EdiabasLib.config_file.md · adapter types: https://uholeschak.github.io/ediabaslib/docs/AdapterTypes.html · Deep OBD: https://uholeschak.github.io/ediabaslib/docs/Deep_OBD_for_BMW_and_VAG.html
- EdiabasX reverse-engineering docs: https://emdzej.github.io/ediabasx-docs/reference/interfaces/xenet32-analysis.html
- HSFZ: https://scapy.readthedocs.io/en/stable/api/scapy.contrib.automotive.bmw.hsfz.html · https://quantexlab.com/en/develop/elm327_hsfz.html
- udsoncan: https://pypi.org/project/udsoncan · doipclient: https://github.com/jacobschaer/python-doipclient
- BMW ISTA requirements: https://bmwtechinfo.bmwgroup.com/assets/system_requirements.pdf · https://aos.bmwgroup.com/technical-requirements · AOS terms: https://aos.bmwgroup.com/terms-of-use · ISTA IO manual: https://onl-osmc-b2i.bmwgroup.com/static/ista/ISTA_UserManual_Independent_Operators_de-DE.pdf · ICOM Next guide: https://bmwtechinfo.bmwgroup.com/equipment_manual/ICOM_Next_User_Guide_ENG.pdf
- BMW training (coding & programming): https://bmwtechinfo.bmwgroup.com/tech_training_manual/ST406%20Coding%20&%20Programming.pdf
- NHTSA BMW TSBs: https://static.nhtsa.gov/odi/tsbs/2020/MC-10179748-9999.pdf · https://static.nhtsa.gov/odi/tsbs/2026/MC-11029070-0001.pdf · https://static.nhtsa.gov/odi/tsbs/2022/MC-10215750-9999.pdf
- NCS Dummy: https://www.bimmerforums.com/forum/showthread.php?p=19766272
- E-Sys tokens/launcher: https://tokenmaster.blogspot.com/2015/07/e-sys-launcher-c157-f999etc.html
- BimmerCode manual: https://bimmercode.app/manual · BimmerUtility: https://apps.apple.com/us/app/bimmerutility/id1659309891 · Carly: https://apps.apple.com/us/app/id467344155 · ProTool review: https://f15.bimmerpost.com/forums/showthread.php?p=31130816
- Autologic: https://vehicleservicepros.com/11034487
- DME lock: https://modeautoconcepts.com/products/mode-pro-tuning-bmw-dme-bench-unlock-service-for-bosch-locked-06-2020-current-s58-s63tu-b46-b48-b58-n63tu-f-g-series
- EU law: https://eur-lex.europa.eu/eli/reg/2018/858 · https://eur-lex.europa.eu/eli/reg_del/2026/699/oj/eng · https://www.noerr.com/en/insights/delegated-regulation-sets-out-new-guidelines-for-secure-gateways-obd-access-and-rmi
- DMCA 2024: https://www.autocare.org/news/blog/advocacy-in-action/post/aina/2024/11/01/new-exemption-to-digital-millennium-copyright-act-broadens-protection-for-vehicle-data-access
- macOS FTDI: https://developer.apple.com/forums/thread/690306 · https://ftdichip.com/?p=701
- Forum pain points: https://diag.net/discussion/szbowj43femyqyz7inmlwbq8z4 · https://g42.bimmerpost.com/forums/showthread.php?p=28143908 · https://tahoeyukonforum.com/threads/solved-bmw-icom-next-cannot-connect-to-e-sys.151015 · https://g30.bimmerpost.com/forums/showthread.php?p=30471353 · https://bmwi.bimmerpost.com/forums/showthread.php?p=30335303
