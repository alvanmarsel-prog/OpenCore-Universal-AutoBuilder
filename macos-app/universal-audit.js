// ============================================================================
//  Universal Hackintosh Deep Health Auditor v2.2 (Pure JXA / Foundation)
//  ZERO Python / ZERO Xcode Command Line Tools required on fresh macOS!
// ============================================================================
ObjC.import("Foundation");

function sh(cmd) {
  var app = Application.currentApplication();
  app.includeStandardAdditions = true;
  try {
    return String(app.doShellScript(cmd) || "").trim();
  } catch (e) {
    return "";
  }
}

function isNil(o) { return !o || (typeof o.isNil === "function" && o.isNil()); }

function readJson(path) {
  var fm = $.NSFileManager.defaultManager;
  if (!fm.fileExistsAtPath($(path))) return null;
  var data = $.NSData.dataWithContentsOfFile($(path));
  if (isNil(data)) return null;
  var obj = $.NSJSONSerialization.JSONObjectWithDataOptionsError(data, 0, null);
  return !isNil(obj) ? ObjC.deepUnwrap(obj) : null;
}

function run(argv) {
  var PASS = [], WARN = [], FAIL = [];
  var out = [];
  function log(s) { out.push(String(s)); }
  function hdr(t) {
    var pad = Math.max(2, 64 - t.length);
    log("\n── " + t + " " + "─".repeat(pad));
  }
  function addPass(c, m) { PASS.push([c, m]); }
  function addWarn(c, m, f) { WARN.push([c, m, f || ""]); }
  function addFail(c, m, f) { FAIL.push([c, m, f || ""]); }

  var scriptDir = (argv && argv.length > 0) ? String(argv[0]) : ".";
  var prof = readJson(argv[1] || scriptDir + "/machine-profile.json")
          || readJson("/Library/Application Support/UniversalHackintosh/machine-profile.json")
          || {};

  hdr("1. Sistema, CPU, OpenCore y Perfil");
  var osVer = sh("sw_vers -productVersion");
  var osBld = sh("sw_vers -buildVersion");
  var model = sh("sysctl -n hw.model");
  var cpu = sh("sysctl -n machdep.cpu.brand_string");
  var ocVer = sh("nvram 4D1FDA02-38C7-4A6A-9CC6-4BCCA8B30102:opencore-version 2>/dev/null | awk '{print $2}'");
  var abVer = sh("nvram 4D1FDA02-38C7-4A6A-9CC6-4BCCA8B30102:AutoBuilder-Version 2>/dev/null | awk '{print $2}'");
  var abProf = sh("nvram 4D1FDA02-38C7-4A6A-9CC6-4BCCA8B30102:AutoBuilder-Profile 2>/dev/null | cut -f2-");
  var bargs = sh("nvram boot-args 2>/dev/null | cut -f2-");
  log("  macOS: " + osVer + " (" + osBld + ") | SMBIOS: " + model + " | OpenCore: " + (ocVer || "N/A"));
  log("  CPU  : " + cpu);
  if (abVer || abProf) {
    log("  AutoBuilder NVRAM: v" + (abVer || "?") + (abProf ? " (" + abProf + ")" : ""));
    addPass("AutoBuilder Telemetría", "NVRAM v" + (abVer || "?") + " activo");
  }
  if (prof.Manufacturer || prof.Model) {
    log("  Perfil USB: " + (prof.Manufacturer || "") + " " + (prof.Model || "") + " (" + (prof.CpuGenerationLabel || "") + ")");
  }
  if (ocVer) addPass("OpenCore", "OpenCore activo (" + ocVer + ")");
  else addWarn("OpenCore", "No se leyó versión de OpenCore en NVRAM");

  if (bargs.indexOf("revcpuname") !== -1) {
    addFail("RestrictEvents", "revcpuname activo — riesgo de SIGBUS en Ajustes del Sistema (Sequoia)", "Quitar revcpuname y usar revpatch=sbvmm revcpu=0");
  } else {
    addPass("RestrictEvents", "Sin revcpuname (Ajustes del Sistema protegido en Sequoia)");
  }

  hdr("2. Gráficos, Aceleración Metal y EDID");
  var disp = sh("system_profiler SPDisplaysDataType 2>/dev/null");
  var km = sh("kmutil showloaded 2>/dev/null");
  var hasMetal = disp.indexOf("Metal") !== -1;
  var usesWex = km.indexOf("WhateverXe") !== -1;
  var usesWeg = km.indexOf("WhateverGreen") !== -1;
  log("  Driver GPU: " + (usesWex ? "WhateverXe" : (usesWeg ? "WhateverGreen" : "Nativo/Otro")) + " | Metal: " + hasMetal);
  if (usesWex && usesWeg) {
    addFail("Conflicto GPU", "WhateverXe y WhateverGreen cargados simultáneamente", "Usar solo uno según generación de CPU");
  } else if (hasMetal) {
    addPass("Aceleración Metal", "Metal activo (" + (usesWex ? "WhateverXe" : "WhateverGreen/Nativo") + ")");
  } else {
    addFail("Aceleración Metal", "Sin aceleración Metal (modo VESA)", "Ejecutar Fase 1 o revisar configuración de gráficos");
  }

  if (usesWex) {
    var rootProps = sh("ioreg -d1 -r -n Root | grep -E 'TGLHdmiDisBufReady|WEXHEVCEncReady|WEXVP9Ready|WEXTGLVAPitchFixReady'");
    if (rootProps) {
      log("  WhateverXe Telemetry: " + rootProps.replace(/\s+/g, " "));
      if (rootProps.indexOf("WEXVP9Ready") !== -1) addPass("VP9 HW Decode", "VP9 8/10-bit HDR Decode HW activo (AMFI-safe)");
      if (rootProps.indexOf("WEXHEVCEncReady") !== -1) addPass("HEVC HW Encode", "QuickSync HEVC 8/10-bit 4K HW activo");
      if (rootProps.indexOf("TGLHdmiDisBufReady") !== -1) addPass("Audio HDMI TGL", "Hooks de Audio HDMI + Hotplug + S3 activos");
    }
  }

  var edidLines = sh("ioreg -lw0 | grep IODisplayEDID");
  var rx = /<([0-9a-fA-F]{256,})>/g, m;
  while ((m = rx.exec(edidLines)) !== null) {
    var hx = m[1];
    if (hx.slice(0, 16).toLowerCase() !== "00ffffffffffff00") continue;
    var vid = (parseInt(hx.slice(16, 18), 16) << 8) | parseInt(hx.slice(18, 20), 16);
    var pid = parseInt(hx.slice(20, 22), 16) | (parseInt(hx.slice(22, 24), 16) << 8);
    var ycbcr = hx.length >= 512 && parseInt(hx.slice(256, 258), 16) === 0x02 && ((parseInt(hx.slice(262, 264), 16) & 0x30) !== 0);
    if (ycbcr) addWarn("EDID Monitor", "Monitor VID=0x" + vid.toString(16) + " PID=0x" + pid.toString(16) + " anuncia YCbCr (posible tinte verdoso)", "Pulsar 'Fix EDID RGB' en el instalador");
    else addPass("EDID Monitor", "Monitor VID=0x" + vid.toString(16) + " PID=0x" + pid.toString(16) + " en RGB limpio");
  }

  hdr("3. Audio (AppleALC / HDMI) y Micrófono");
  var aud = sh("system_profiler SPAudioDataType 2>/dev/null");
  var hasOut = aud.indexOf("Output Channels") !== -1;
  var hasIn = aud.indexOf("Input Channels") !== -1;
  log("  Salida de audio: " + (hasOut ? "Sí" : "No") + " | Entrada/Micrófono: " + (hasIn ? "Sí" : "No"));
  if (hasOut) addPass("Audio Salida", "Dispositivo de salida de audio detectado");
  else addFail("Audio Salida", "No se detectó salida de audio", "Usar 'Asistente Audio' para rotar al siguiente layout-id");
  if (hasIn) addPass("Micrófono", "Entrada de micrófono detectada");
  else addWarn("Micrófono", "Sin entrada de micrófono detectada", "Probar otro layout-id con 'Asistente Audio'");

  hdr("4. Suspensión S3, Batería y Estabilidad");
  var pm = sh("pmset -g custom 2>/dev/null");
  if (/hibernatemode\s+0/.test(pm) && /standby\s+0/.test(pm) && /powernap\s+0/.test(pm)) {
    addPass("Energía S3", "pmset optimizado para S3 puro");
  } else {
    addWarn("Energía S3", "pmset no está en S3 puro", "Pulsar 'Autoparche S3'");
  }
  var wakeFail = sh("pmset -g log 2>/dev/null | grep -i 'Failure during wake' | tail -n 1");
  if (wakeFail) addWarn("Wake Log", "Registro en pmset log: " + wakeFail.slice(0, 90), "Si es reciente, ejecutar 'Autoparche S3'");
  else addPass("Wake Log", "0 fallos 'Failure during wake' en pmset log");

  var panics = parseInt(sh("ls /Library/Logs/DiagnosticReports/*.panic 2>/dev/null | wc -l") || "0", 10);
  if (panics === 0) addPass("Kernel Panics", "0 kernel panics registrados");
  else addWarn("Kernel Panics", panics + " archivo(s) .panic en DiagnosticReports");

  hdr("5. Red y Almacenamiento");
  var ifc = sh("ifconfig 2>/dev/null");
  if (ifc.indexOf("status: active") !== -1) addPass("Red", "Al menos una interfaz de red activa");
  else addWarn("Red", "Sin interfaz de red activa en este momento");

  var freeGbStr = sh("df -g / | awk 'NR==2{print $4}'");
  var freeGb = parseInt(freeGbStr || "0", 10);
  log("  Espacio libre en /: " + freeGb + " GB");
  if (freeGb < 12) addWarn("Espacio en Disco", "Poco espacio libre: " + freeGb + " GB");
  else addPass("Espacio en Disco", freeGb + " GB libres");

  hdr("6. Thunderbolt 4 / USB4 (OpenUSB4)");
  if (km.indexOf("OpenUSB4") !== -1) {
    var ioTb = sh("ioreg -r -c OpenUSB4 -d 1 -l 2>/dev/null");
    var modes = (ioTb.match(/"Stage2_ICM_Mode"\s*=\s*"[^"]+"/g) || []).length;
    log("  OpenUSB4 activo (" + modes + " controlador(es) NHI detectados)");
    addPass("Thunderbolt 4", "OpenUSB4.kext activo (" + modes + " NHI)");
  } else {
    log("  OpenUSB4 no cargado (no aplica o desactivado en este equipo).");
  }

  hdr("7. Integridad SSV, Wi-Fi Broadcom Zero-SSV y Guardián Post-OTA (estilo OCLP)");
  var apfsInfo = sh("diskutil apfs list 2>/dev/null | grep -i 'Snapshot Sealed' | head -n 1");
  if (apfsInfo.toLowerCase().indexOf("yes") !== -1) {
    log("  Volumen del Sistema (SSV): SELLADO e intacto (Zero-SSV)");
    addPass("Volumen SSV", "Sealed System Volume intacto (sin parches destructivos en /System)");
  } else {
    log("  Volumen del Sistema (SSV): " + (apfsInfo || "No verificado"));
    addWarn("Volumen SSV", "Snapshot del sistema no aparece como sellado (revisar si hubo parches externos)");
  }

  if (km.indexOf("IO80211FamilyLegacy") !== -1 || km.indexOf("AirportBrcmFixup") !== -1) {
    log("  Broadcom Modern Wireless (OCLP Pure-EFI Zero-SSV): activo");
    addPass("Broadcom Wi-Fi", "Stack OCLP Pure-EFI Zero-SSV cargado");
  } else {
    log("  Broadcom Modern Wireless: no aplica (Wi-Fi Intel / Ethernet / otro).");
  }

  var fm = $.NSFileManager.defaultManager;
  if (fm.fileExistsAtPath($("/Library/LaunchAgents/local.universal-hackintosh.autopatcher.plist"))) {
    log("  Guardián Post-OTA: instalado en /Library/LaunchAgents");
    addPass("Guardián Post-OTA", "LaunchAgent activo (vigila actualizaciones de macOS)");
  } else {
    log("  Guardián Post-OTA: aún no instalado (se activa al ejecutar Fase 1 / Fase 2).");
    addWarn("Guardián Post-OTA", "LaunchAgent aún no instalado", "Ejecutar Fase 2 automática en el instalador");
  }

  log("\n====================================================================");
  log("  AUDITORÍA UNIVERSAL (Zero-Python JXA) — " + sh("date '+%Y-%m-%d %H:%M'"));
  log("====================================================================");
  log("  ✅ PERFECTO : " + PASS.length);
  log("  ⚠️  AVISOS   : " + WARN.length);
  log("  ❌ FALLOS   : " + FAIL.length);
  for (var i = 0; i < FAIL.length; i++) log("  ❌ [" + FAIL[i][0] + "] " + FAIL[i][1] + (FAIL[i][2] ? " -> " + FAIL[i][2] : ""));
  for (var j = 0; j < WARN.length; j++) log("  ⚠️  [" + WARN[j][0] + "] " + WARN[j][1] + (WARN[j][2] ? " -> " + WARN[j][2] : ""));
  log("====================================================================");
  return out.join("\n");
}
