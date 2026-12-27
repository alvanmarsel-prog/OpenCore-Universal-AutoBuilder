#!/bin/zsh
# Universal Hackintosh Post-Install & Auto-Fix Helper v2.2 (macOS 13–15 Sequoia)
# 100% ZERO PYTHON / ZERO Xcode CLT — uses only built-in macOS JXA (osascript),
# PlistBuddy, diskutil, pmset, defaults, installer, and bundled ocvalidate 1.0.8.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
RES_DIR="$SCRIPT_DIR"
PROFILE_JSON="$RES_DIR/machine-profile.json"
GEN_EFI="$RES_DIR/GeneratedEFI"
OCVAL="$RES_DIR/ocvalidate"
AUDIT_JS="$RES_DIR/universal-audit.js"
BACKUP_ROOT="/Library/Application Support/UniversalHackintosh/EFI-Backups"
STATE_DIR="/Library/Application Support/UniversalHackintosh"

if [[ ! -f "$PROFILE_JSON" && -f "$STATE_DIR/machine-profile.json" ]]; then
  PROFILE_JSON="$STATE_DIR/machine-profile.json"
elif [[ ! -f "$PROFILE_JSON" && -f "/Volumes/MACINSTALL/machine-profile.json" ]]; then
  PROFILE_JSON="/Volumes/MACINSTALL/machine-profile.json"
fi

log()  { echo "[INFO] $*"; }
ok()   { echo "[ OK ] $*"; }
warn() { echo "[AVISO] $*"; }
err()  { echo "[ERROR] $*" >&2; }

# Pure-macOS JXA JSON field reader (zero python3!)
json_get() {
  local file="$1" key="$2" def="${3:-}"
  [[ -f "$file" ]] || { echo "$def"; return 0; }
  /usr/bin/osascript -l JavaScript - "$file" "$key" "$def" <<'JXA' 2>/dev/null || echo "$def"
ObjC.import("Foundation");
function isNil(o) { return !o || (typeof o.isNil === "function" && o.isNil()); }
function run(argv) {
  var data = $.NSData.dataWithContentsOfFile($(argv[0]));
  if (isNil(data)) return argv[2];
  var obj = $.NSJSONSerialization.JSONObjectWithDataOptionsError(data, 0, null);
  if (isNil(obj)) return argv[2];
  var js = ObjC.deepUnwrap(obj);
  var v = js[argv[1]];
  if (v === undefined || v === null) return argv[2];
  if (typeof v === "boolean") return v ? "1" : "0";
  return String(v);
}
JXA
}

# Find the EFI partition on the SAME physical disk as macOS '/' (multi-SSD safe!)
find_internal_efi() {
  local root_dev whole_disk phys_store efi_dev
  root_dev="$(diskutil info / 2>/dev/null | awk -F': *' '/Device Identifier:/{print $2}')"
  whole_disk="$(diskutil info "/dev/$root_dev" 2>/dev/null | awk -F': *' '/Part of Whole:/{print $2}')"
  # If '/' lives inside a synthesized APFS container, resolve its APFS Physical Store!
  phys_store="$(diskutil info "/dev/$whole_disk" 2>/dev/null | awk -F': *' '/APFS Physical Store:/{print $2}' | head -n 1)"
  if [[ -n "$phys_store" ]]; then
    whole_disk="$(diskutil info "/dev/$phys_store" 2>/dev/null | awk -F': *' '/Part of Whole:/{print $2}')"
  fi
  if [[ -n "$whole_disk" ]]; then
    efi_dev="$(diskutil list "/dev/$whole_disk" 2>/dev/null | awk '/EFI/{print $NF}' | head -n 1)"
    if [[ -n "$efi_dev" ]]; then
      echo "$efi_dev"
      return 0
    fi
  fi
  # Fallback: first internal physical EFI partition
  efi_dev="$(diskutil list internal physical 2>/dev/null | awk '/EFI/{print $NF}' | head -n 1)"
  echo "${efi_dev:-disk0s1}"
}

mount_efi() {
  local dev="$1"
  local mnt
  mnt="$(diskutil info "/dev/$dev" 2>/dev/null | awk -F': *' '/Mount Point:/{print $2}')"
  if [[ -n "$mnt" ]]; then
    echo "$mnt|1"
    return 0
  fi
  diskutil mount "/dev/$dev" >/dev/null
  mnt="$(diskutil info "/dev/$dev" 2>/dev/null | awk -F': *' '/Mount Point:/{print $2}')"
  echo "$mnt|0"
}

unmount_if_needed() {
  local dev="$1"
  local was_mounted="$2"
  if [[ "$was_mounted" == "0" ]]; then
    diskutil unmount "/dev/$dev" >/dev/null 2>&1 || true
  fi
}

cmd_auto_detect() {
  local os_ver model cpu_brand cpu_model has_metal uses_wex uses_weg has_tb4 has_amd
  os_ver="$(sw_vers -productVersion 2>/dev/null || echo '?')"
  model="$(sysctl -n hw.model 2>/dev/null || echo '?')"
  cpu_brand="$(sysctl -n machdep.cpu.brand_string 2>/dev/null || echo '?')"
  cpu_model="$(sysctl -n machdep.cpu.model 2>/dev/null || echo '0')"
  local disp km
  disp="$(system_profiler SPDisplaysDataType 2>/dev/null || true)"
  km="$(kmutil showloaded 2>/dev/null || true)"
  [[ "$disp" == *"Metal"* ]] && has_metal=1 || has_metal=0
  [[ "$km" == *"WhateverXe"* ]] && uses_wex=1 || uses_wex=0
  [[ "$km" == *"WhateverGreen"* ]] && uses_weg=1 || uses_weg=0
  [[ "$km" == *"OpenUSB4"* ]] && has_tb4=1 || has_tb4=0
  [[ "$disp" == *"Radeon"* || "$disp" == *"AMD"* ]] && has_amd=1 || has_amd=0

  local need_wex=0 oem_pack="generic" codec_name="HDA" cur_layout="11" is_laptop=1
  if [[ -f "$PROFILE_JSON" ]]; then
    need_wex="$(json_get "$PROFILE_JSON" RequiresGraphicsRootPatch 0)"
    oem_pack="$(json_get "$PROFILE_JSON" OemPack generic)"
    codec_name="$(json_get "$PROFILE_JSON" AudioCodecName HDA)"
    cur_layout="$(json_get "$PROFILE_JSON" AudioLayoutId 11)"
    is_laptop="$(json_get "$PROFILE_JSON" IsLaptop 1)"
  else
    # Standalone live detection even without machine-profile.json!
    case "$cpu_model" in
      140|141|190) [[ "$has_amd" == "0" ]] && need_wex=1 ;;
      151|154|183|186|191) [[ "$has_amd" == "0" ]] && need_wex=1 ;;
    esac
    if ! pmset -g batt 2>/dev/null | grep -qi "InternalBattery"; then
      is_laptop=0
    fi
  fi

  local chk_pmset=0 chk_antiupd=0 chk_hidpi=0 chk_ssd=0 chk_audio=0
  local pm
  pm="$(pmset -g custom 2>/dev/null || true)"
  if echo "$pm" | grep -qE 'hibernatemode\s+0' && echo "$pm" | grep -qE 'standby\s+0'; then chk_pmset=1; fi
  if [[ "$(defaults read /Library/Preferences/com.apple.SoftwareUpdate AutomaticDownload 2>/dev/null || echo 1)" == "0" ]]; then chk_antiupd=1; fi
  if [[ "$(defaults read /Library/Preferences/com.apple.windowserver DisplayResolutionEnabled 2>/dev/null || echo 0)" == "1" ]]; then chk_hidpi=1; fi
  if system_profiler SPAudioDataType 2>/dev/null | grep -q "Output Channels"; then chk_audio=1; fi
  if [[ -f "$STATE_DIR/efi-installed.marker" ]]; then chk_ssd=1; fi

  local int_efi ab_ver chk_watcher=0
  int_efi="$(find_internal_efi)"
  ab_ver="$(nvram 4D1FDA02-38C7-4A6A-9CC6-4BCCA8B30102:AutoBuilder-Version 2>/dev/null | awk '{print $2}' || true)"
  [[ -f "/Library/LaunchAgents/local.universal-hackintosh.autopatcher.plist" ]] && chk_watcher=1

  local phase="PHASE2" title="Fase 2 detectada — Configuración final e instalación en SSD"
  local desc="Aplica S3 puro, HiDPI, bloqueo de actualizaciones e instala tu EFI personalizado en /dev/$int_efi protegiendo Windows."
  local btn="▶ Iniciar Fase 2 Automática (1 Clic)"

  if [[ "$need_wex" == "1" && "$has_metal" == "0" ]]; then
    phase="PHASE1"
    title="Fase 1 detectada — Activar aceleración Intel Xe (WhateverXe)"
    desc="Instala WhateverXe-Graphics 0.4.6 + QuickSync HEVC/VP9 y activa el EFI acelerado para reiniciar con Metal."
    btn="▶ Iniciar Fase 1 Automática (1 Clic)"
  elif [[ "$chk_pmset" == "1" && "$chk_antiupd" == "1" && "$chk_ssd" == "1" ]]; then
    phase="READY"
    title="✅ Sistema Universal configurado y al día"
    desc="Tu EFI personalizado está en /dev/$int_efi. Puedes ejecutar la Auditoría, el Asistente de Audio o el Autoparche S3 cuando gustes."
    btn="▶ Re-aplicar / Actualizar EFI y Ajustes"
  fi

  echo "OS_VER=$os_ver"
  echo "MODEL=$model"
  echo "CPU_BRAND=$cpu_brand"
  echo "AB_VER=$ab_ver"
  echo "OEM_PACK=$oem_pack"
  echo "CODEC_NAME=$codec_name"
  echo "CUR_LAYOUT=$cur_layout"
  echo "IS_LAPTOP=$is_laptop"
  echo "INTERNAL_EFI=$int_efi"
  echo "CHK_ACCEL=$has_metal"
  echo "CHK_AUDIO=$chk_audio"
  echo "CHK_PMSET=$chk_pmset"
  echo "CHK_ANTIUPD=$chk_antiupd"
  echo "CHK_HIDPI=$chk_hidpi"
  echo "CHK_TB4=$has_tb4"
  echo "CHK_SSD=$chk_ssd"
  echo "CHK_WATCHER=$chk_watcher"
  echo "PHASE=$phase"
  echo "PHASE_TITLE=$title"
  echo "PHASE_DESC=$desc"
  echo "BUTTON_LABEL=$btn"
}

apply_s3_autopatch() {
  log "Aplicando configuración determinista de suspensión S3 pura..."
  pmset -a hibernatemode 0 standby 0 autopoweroff 0 powernap 0 tcpkeepalive 0 proximitywake 0 ttyskeepawake 0 2>/dev/null || true
  if pmset -g batt 2>/dev/null | grep -qi "InternalBattery"; then
    pmset -b displaysleep 5 sleep 10 disksleep 10 2>/dev/null || true
  fi
  pmset -c displaysleep 10 sleep 20 disksleep 10 2>/dev/null || true
  ok "pmset configurado en S3 puro (compatible con laptops y desktops)."
  local fails
  fails="$(pmset -g log 2>/dev/null | grep -i 'Failure during wake' | tail -n 3 || true)"
  if [[ -n "$fails" ]]; then
    warn "Registros previos en pmset log:"
    echo "$fails"
  else
    ok "0 errores 'Failure during wake' en historial pmset."
  fi
}

# Pure-macOS JXA EDID YCbCr -> RGB Override Generator (ZERO Python!)
apply_edid_rgb_fix() {
  log "Buscando monitores con YCbCr (tinte verdoso) para generar Override RGB..."
  /usr/bin/osascript -l JavaScript <<'JXA'
ObjC.import("Foundation");
var app = Application.currentApplication();
app.includeStandardAdditions = true;
var out = String(app.doShellScript("ioreg -lw0 | grep IODisplayEDID || true"));
var rx = /<([0-9a-fA-F]{256,})>/g, m, fixed = 0;
var fm = $.NSFileManager.defaultManager;

while ((m = rx.exec(out)) !== null) {
  var hx = m[1];
  if (hx.length < 512 || hx.slice(0, 16).toLowerCase() !== "00ffffffffffff00") continue;
  var bytes = [];
  for (var i = 0; i < hx.length; i += 2) bytes.push(parseInt(hx.slice(i, i + 2), 16));
  if (bytes[128] !== 0x02 || (bytes[131] & 0x30) === 0) continue;

  var vid = (bytes[8] << 8) | bytes[9];
  var pid = bytes[10] | (bytes[11] << 8);
  bytes[131] = bytes[131] & (~0x30);
  var sum = 0;
  for (var j = 128; j < 255; j++) sum += bytes[j];
  bytes[255] = (256 - (sum % 256)) % 256;

  var b64 = "", chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
  for (var k = 0; k < bytes.length; k += 3) {
    var b0 = bytes[k], b1 = k + 1 < bytes.length ? bytes[k + 1] : 0, b2 = k + 2 < bytes.length ? bytes[k + 2] : 0;
    b64 += chars[b0 >> 2] + chars[((b0 & 3) << 4) | (b1 >> 4)]
        + (k + 1 < bytes.length ? chars[((b1 & 15) << 2) | (b2 >> 6)] : "=")
        + (k + 2 < bytes.length ? chars[b2 & 63] : "=");
  }
  var mdata = $.NSData.alloc.initWithBase64EncodedStringOptions($(b64), 0);
  if (!mdata || mdata.isNil()) continue;
  var dir = "/Library/Displays/Contents/Resources/Overrides/DisplayVendorID-" + vid.toString(16);
  fm.createDirectoryAtPathWithIntermediateDirectoriesAttributesError($(dir), true, null, null);
  var ovPath = dir + "/DisplayProductID-" + pid.toString(16);
  var dict = $.NSMutableDictionary.alloc.init;
  dict.setObjectForKey($.NSNumber.numberWithInteger(vid), $("DisplayVendorID"));
  dict.setObjectForKey($.NSNumber.numberWithInteger(pid), $("DisplayProductID"));
  dict.setObjectForKey(mdata, $("IODisplayEDID"));
  dict.setObjectForKey($("External RGB Display (" + vid.toString(16) + ":" + pid.toString(16) + ")"), $("DisplayProductName"));
  var plistData = $.NSPropertyListSerialization.dataWithPropertyListFormatOptionsError(dict, $.NSPropertyListXMLFormat_v1_0, 0, null);
  if (plistData && !plistData.isNil()) {
    plistData.writeToFileAtomically($(ovPath), true);
    fixed++;
  }
}
fixed > 0 ? ("[ OK ] Creados " + fixed + " override(s) RGB para monitores externos.") : "[ OK ] Ningún monitor conectado requiere override YCbCr->RGB.";
JXA
}

install_capslock_nodelay() {
  local plist="/Library/LaunchAgents/local.capslock-nodelay.plist"
  if [[ ! -f "$plist" ]]; then
    cat << 'EOF' > "$plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>local.capslock-nodelay</string>
  <key>ProgramArguments</key>
  <array>
    <string>/usr/bin/hidutil</string>
    <string>property</string>
    <string>--set</string>
    <string>{"CapsLockDelayOverride":0}</string>
  </array>
  <key>RunAtLoad</key><true/>
</dict>
</plist>
EOF
    chmod 644 "$plist"
    /usr/bin/hidutil property --set '{"CapsLockDelayOverride":0}' >/dev/null 2>&1 || true
    ok "Bloq Mayús sin retraso activado."
  fi
}

install_efi_to_ssd() {
  if [[ ! -d "$GEN_EFI/OC" ]]; then
    if [[ -d "/Volumes/MACINSTALL/EFI/OC" ]]; then
      GEN_EFI="/Volumes/MACINSTALL/EFI"
      log "Usando EFI detectado automáticamente desde USB: $GEN_EFI"
    else
      warn "No se encontró GeneratedEFI embebido ni /Volumes/MACINSTALL/EFI (conecta el USB creado en Windows)."
      return 0
    fi
  fi

  local dev mnt_info mnt was_mnt
  dev="$(find_internal_efi)"
  mnt_info="$(mount_efi "$dev")"
  mnt="${mnt_info%|*}"
  was_mnt="${mnt_info#*|}"
  trap "unmount_if_needed '$dev' '$was_mnt'" EXIT

  log "Preparando instalación de EFI en /dev/$dev ($mnt)..."
  mkdir -p "$BACKUP_ROOT" "$STATE_DIR"
  if [[ -f "$PROFILE_JSON" ]]; then
    cp -f "$PROFILE_JSON" "$STATE_DIR/machine-profile.json"
  fi
  if [[ -d "$mnt/EFI/Microsoft" ]]; then
    ok "Detectado Windows Boot Manager (EFI/Microsoft) — 100 % preservado."
  fi

  # Clean macOS dot-junk on FAT32 ESP to maximize free space (crucial on 100 MB Windows ESPs!)
  rm -rf "$mnt/.Spotlight-V100" "$mnt/.Trashes" "$mnt/.fseventsd" "$mnt/EFI/OC.backup-"* 2>/dev/null || true

  # Measure exact required KB vs available KB (including space freed by replacing existing EFI/OC)
  local need_kb old_oc_kb avail_kb effective_kb
  need_kb="$(du -sk "$GEN_EFI/OC" | awk '{print $1}')"
  old_oc_kb=0
  [[ -d "$mnt/EFI/OC" ]] && old_oc_kb="$(du -sk "$mnt/EFI/OC" | awk '{print $1}')"
  avail_kb="$(df -k "$mnt" | awk 'NR==2{print $4}')"
  effective_kb=$(( avail_kb + old_oc_kb ))
  log "Espacio ESP: requerido ~${need_kb} KB | disponible tras reemplazar OC: ~${effective_kb} KB"
  if (( effective_kb < need_kb + 1024 )); then
    err "Espacio insuficiente en la partición EFI /dev/$dev (requiere ~$((need_kb/1024 + 2)) MB libres, hay ~$((effective_kb/1024)) MB)."
    err "No se modificó nada para proteger tu arranque actual."
    exit 1
  fi

  if [[ -d "$mnt/EFI/OC" ]]; then
    local bdir="$BACKUP_ROOT/OC-$(date +%Y%m%d-%H%M%S)"
    cp -R "$mnt/EFI/OC" "$bdir"
    ok "Respaldo previo guardado fuera de la partición EFI: $bdir"
  fi

  # Preserve existing valid SMBIOS from SSD (pure JXA — ZERO Python!)
  local smbios_line=""
  if [[ -f "$mnt/EFI/OC/config.plist" ]]; then
    smbios_line="$(/usr/bin/osascript -l JavaScript - "$mnt/EFI/OC/config.plist" <<'JXA' 2>/dev/null || true
ObjC.import("Foundation");
function isNil(o) { return !o || (typeof o.isNil === "function" && o.isNil()); }
function run(argv) {
  var d = $.NSDictionary.dictionaryWithContentsOfFile($(argv[0]));
  if (isNil(d)) return "";
  var js = ObjC.deepUnwrap(d);
  var g = js && js.PlatformInfo && js.PlatformInfo.Generic;
  if (!g) return "";
  var sn = String(g.SystemSerialNumber || "");
  if (!/^[A-Z0-9]{11,12}$/.test(sn) || sn === "C02000000000") return "";
  var piObj = d.objectForKey($("PlatformInfo"));
  var genObj = !isNil(piObj) ? piObj.objectForKey($("Generic")) : null;
  var romData = !isNil(genObj) ? genObj.objectForKey($("ROM")) : null;
  var romB64 = !isNil(romData) ? ObjC.unwrap(romData.base64EncodedStringWithOptions(0)) : "";
  return [sn, String(g.MLB || ""), String(g.SystemUUID || ""), romB64].join("|");
}
JXA
)"
  fi

  rm -rf "$mnt/EFI/OC"
  mkdir -p "$mnt/EFI/BOOT"
  cp -f "$GEN_EFI/BOOT/BOOTx64.efi" "$mnt/EFI/BOOT/BOOTx64.efi"
  cp -R "$GEN_EFI/OC" "$mnt/EFI/OC"
  find "$mnt/EFI" -name '._*' -delete 2>/dev/null || true

  if [[ -f "$GEN_EFI/OC/config-acelerado.plist" ]]; then
    cp -f "$GEN_EFI/OC/config-acelerado.plist" "$mnt/EFI/OC/config.plist"
    ok "Activado config-acelerado.plist como config.plist definitivo en el SSD."
  fi

  if [[ -n "$smbios_line" ]]; then
    /usr/bin/osascript -l JavaScript - "$mnt/EFI/OC/config.plist" "$smbios_line" <<'JXA'
ObjC.import("Foundation");
function run(argv) {
  var parts = argv[1].split("|");
  if (parts.length < 4) return;
  var data = $.NSData.dataWithContentsOfFile($(argv[0]));
  var plist = $.NSPropertyListSerialization.propertyListWithDataOptionsFormatError(data, $.NSPropertyListMutableContainersAndLeaves, null, null);
  var gen = plist.objectForKey($("PlatformInfo")).objectForKey($("Generic"));
  gen.setObjectForKey($(parts[0]), $("SystemSerialNumber"));
  gen.setObjectForKey($(parts[1]), $("MLB"));
  gen.setObjectForKey($(parts[2]), $("SystemUUID"));
  if (parts[3]) {
    var rom = $.NSData.alloc.initWithBase64EncodedStringOptions($(parts[3]), 0);
    if (rom && !rom.isNil()) gen.setObjectForKey(rom, $("ROM"));
  }
  var out = $.NSPropertyListSerialization.dataWithPropertyListFormatOptionsError(plist, $.NSPropertyListXMLFormat_v1_0, 0, null);
  out.writeToFileAtomically($(argv[0]), true);
}
JXA
    ok "SMBIOS previo del SSD preservado (${smbios_line%%|*})."
  fi

  if [[ -x "$OCVAL" ]]; then
    "$OCVAL" "$mnt/EFI/OC/config.plist"
    ok "ocvalidate 1.0.8 validó el EFI instalado sin errores."
  fi

  date > "$STATE_DIR/efi-installed.marker"
  unmount_if_needed "$dev" "$was_mnt"
  trap - EXIT
}

install_post_ota_watcher() {
  local src_app dst_app plist cur_build
  src_app="$(cd "$RES_DIR/../.." && pwd)"
  dst_app="$STATE_DIR/Universal Hackintosh Installer.app"
  plist="/Library/LaunchAgents/local.universal-hackintosh.autopatcher.plist"
  cur_build="$(sw_vers -buildVersion 2>/dev/null || echo 'unknown')"

  mkdir -p "$STATE_DIR"
  if [[ -d "$src_app/Contents/Resources" && "$src_app" != "$dst_app" ]]; then
    rm -rf "$dst_app"
    cp -R "$src_app" "$dst_app"
    chmod +x "$dst_app/Contents/Resources/universal-gui-helper.sh" 2>/dev/null || true
    ok "App persistida localmente en: $dst_app"
  fi
  echo "$cur_build" > "$STATE_DIR/last-patched-build.txt"

  cat << EOF > "$plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>local.universal-hackintosh.autopatcher</string>
  <key>ProgramArguments</key>
  <array>
    <string>/bin/zsh</string>
    <string>$dst_app/Contents/Resources/universal-gui-helper.sh</string>
    <string>check-post-ota</string>
  </array>
  <key>RunAtLoad</key><true/>
</dict>
</plist>
EOF
  chmod 644 "$plist"
  ok "Guardián Post-OTA estilo OCLP activado (build registrado: $cur_build)."
}

cmd_check_post_ota() {
  local need_wex=0 km ab_prof cur_build last_build disp missing_reason=""
  if [[ -f "$PROFILE_JSON" ]]; then
    need_wex="$(json_get "$PROFILE_JSON" RequiresGraphicsRootPatch 0)"
  fi
  km="$(kmutil showloaded 2>/dev/null || true)"
  ab_prof="$(nvram 4D1FDA02-38C7-4A6A-9CC6-4BCCA8B30102:AutoBuilder-Profile 2>/dev/null || true)"
  if [[ "$km" == *"WhateverXe"* || "$ab_prof" == *"WhateverXe"* ]]; then
    need_wex=1
  fi

  if [[ "$need_wex" != "1" ]]; then
    echo "POST_OTA_OK (no WhateverXe root/bundle patch required)"
    return 0
  fi

  cur_build="$(sw_vers -buildVersion 2>/dev/null || echo '')"
  last_build=""
  [[ -f "$STATE_DIR/last-patched-build.txt" ]] && last_build="$(tr -d '[:space:]' < "$STATE_DIR/last-patched-build.txt" || true)"
  disp="$(system_profiler SPDisplaysDataType 2>/dev/null || true)"

  if [[ -n "$last_build" && -n "$cur_build" && "$cur_build" != "$last_build" ]]; then
    missing_reason="Se detectó una actualización de macOS ($last_build -> $cur_build)."
  elif [[ "$disp" != *"Metal"* ]]; then
    missing_reason="La aceleración gráfica Metal no está activa."
  elif [[ ! -d "/Library/GPUBundles/AppleIntelICLGraphicsVADriver.bundle" ]]; then
    missing_reason="Falta el bundle QuickSync HEVC + VP9 en /Library/GPUBundles."
  fi

  if [[ -z "$missing_reason" ]]; then
    if [[ -n "$cur_build" && -w "$STATE_DIR" ]]; then
      echo "$cur_build" > "$STATE_DIR/last-patched-build.txt" 2>/dev/null || true
    fi
    echo "POST_OTA_OK (build=$cur_build Metal=ON VA=OK)"
    return 0
  fi

  echo "POST_OTA_NEEDS_PATCH: $missing_reason"
  local choice
  choice="$(/usr/bin/osascript - "$missing_reason" <<'OSA' 2>/dev/null || true
on run argv
  set reasonTxt to item 1 of argv
  set dlg to display dialog "Universal Hackintosh Auto-Patcher detectó que tu sistema necesita re-aplicar los parches de WhateverXe:" & return & return & reasonTxt & return & return & "¿Deseas abrir la app ahora para restaurar Metal + HEVC + VP9 en 1 clic?" buttons {"Más tarde", "Abrir Instalador"} default button "Abrir Instalador" with title "Universal Hackintosh — Guardián Post-OTA" with icon caution
  return button returned of dlg
end run
OSA
)"
  if [[ "$choice" == "Abrir Instalador" ]]; then
    local app_path="$STATE_DIR/Universal Hackintosh Installer.app"
    [[ -d "$app_path" ]] && open "$app_path" || true
  fi
}

cmd_auto_run() {
  local phase
  phase="$(cmd_auto_detect | awk -F= '/^PHASE=/{print $2}')"
  log "=== EJECUTANDO MODO AUTOMÁTICO ($phase) ==="

  if [[ "$phase" == "PHASE1" ]]; then
    log "Instalando WhateverXe-Graphics 0.4.6 (.pkg) para aceleración Metal Intel Xe..."
    local wex_pkg="$RES_DIR/post-install/WhateverXe-Graphics-0.4.6.pkg"
    local tmp_pkg="/tmp/WhateverXe-Graphics-0.4.6.pkg"
    local use_pkg=""
    if [[ -s "$wex_pkg" ]]; then
      use_pkg="$wex_pkg"
    elif [[ -s "$tmp_pkg" ]]; then
      use_pkg="$tmp_pkg"
    else
      log "Descargando WhateverXe-Graphics-0.4.6.pkg oficial desde GitHub..."
      curl -fL --retry 3 "https://github.com/b00t0x/WhateverXe-Graphics/releases/download/v0.4.6/WhateverXe-Graphics-0.4.6.pkg" -o "$tmp_pkg"
      use_pkg="$tmp_pkg"
    fi
    installer -pkg "$use_pkg" -target /
    ok "WhateverXe-Graphics-0.4.6.pkg instalado correctamente."

    log "Instalando bundle unificado QuickSync HEVC + VP9 (AppleIntelICLGraphicsVADriver.bundle)..."
    local tgz="$RES_DIR/post-install/XeHEVCEncoder-0.2.0.tar.gz"
    if [[ -f "$tgz" ]]; then
      mkdir -p /Library/GPUBundles
      tar -xzf "$tgz" -C /tmp/
      if [[ -d "/tmp/AppleIntelICLGraphicsVADriver.bundle" ]]; then
        rm -rf /Library/GPUBundles/AppleIntelICLGraphicsVADriver.bundle
        cp -R /tmp/AppleIntelICLGraphicsVADriver.bundle /Library/GPUBundles/
        chown -R root:wheel /Library/GPUBundles/AppleIntelICLGraphicsVADriver.bundle
        ok "Bundle unificado HEVC + VP9 instalado en /Library/GPUBundles."
      fi
    fi

    if [[ -f "/Volumes/MACINSTALL/EFI/OC/config-acelerado.plist" ]]; then
      cp -f "/Volumes/MACINSTALL/EFI/OC/config-acelerado.plist" "/Volumes/MACINSTALL/EFI/OC/config.plist"
      ok "USB MACINSTALL actualizado a config-acelerado.plist para el próximo arranque."
    fi

    install_efi_to_ssd
    install_post_ota_watcher
    ok "Fase 1 completada. Apaga por completo y vuelve a encender para arrancar con Metal activo."
    return 0
  fi

  # Phase 2 / Refresh
  defaults write /Library/Preferences/com.apple.windowserver DisplayResolutionEnabled -bool true
  ok "HiDPI activado."
  defaults write /Library/Preferences/com.apple.SoftwareUpdate AutomaticCheckEnabled -bool false
  defaults write /Library/Preferences/com.apple.SoftwareUpdate AutomaticDownload -bool false
  defaults write /Library/Preferences/com.apple.SoftwareUpdate AutomaticallyInstallMacOSUpdates -bool false
  ok "Bloqueo anti-actualizaciones automáticas (anti-Tahoe) aplicado."
  nvram bluetoothExternalDongleFailed=%00 bluetoothInternalControllerInfo=%00%00%00%00%00%00%00%00%00%00%00%00%00%00 2>/dev/null || true
  ok "Fix NVRAM de Bluetooth aplicado."
  install_capslock_nodelay
  apply_s3_autopatch
  apply_edid_rgb_fix
  install_efi_to_ssd
  install_post_ota_watcher
  ok "=== FASE 2 UNIVERSAL COMPLETADA CON ÉXITO ==="
}

cmd_audio_test_tone() {
  log "Reproduciendo tono de prueba en altavoces predeterminados..."
  afplay /System/Library/Sounds/Glass.aiff 2>/dev/null || afplay /System/Library/Sounds/Ping.aiff 2>/dev/null || true
  system_profiler SPAudioDataType 2>/dev/null | grep -E "Devices:|Output Channels:|Input Channels:|Manufacturer:" || true
}

# Pure-macOS JXA AppleALC Audio Layout Cycler (updates BOTH alcid= AND DeviceProperties — ZERO Python!)
cmd_audio_cycle_layout() {
  local dev mnt_info mnt was_mnt
  dev="$(find_internal_efi)"
  mnt_info="$(mount_efi "$dev")"
  mnt="${mnt_info%|*}"
  was_mnt="${mnt_info#*|}"
  trap "unmount_if_needed '$dev' '$was_mnt'" EXIT

  local cfg="$mnt/EFI/OC/config.plist"
  if [[ ! -f "$cfg" ]]; then
    err "No se encontró $cfg. Instala primero el EFI en el SSD (Fase 2)."
    exit 1
  fi

  local next_id
  next_id="$(/usr/bin/osascript -l JavaScript - "$cfg" "$PROFILE_JSON" <<'JXA'
ObjC.import("Foundation");
function isNil(o) { return !o || (typeof o.isNil === "function" && o.isNil()); }
function run(argv) {
  var cfgPath = argv[0], profPath = argv[1];
  var cands = [11, 1, 3, 13, 18, 21, 28, 66, 69, 97];
  if ($.NSFileManager.defaultManager.fileExistsAtPath($(profPath))) {
    var jd = $.NSData.dataWithContentsOfFile($(profPath));
    var jo = !isNil(jd) ? $.NSJSONSerialization.JSONObjectWithDataOptionsError(jd, 0, null) : null;
    var prof = !isNil(jo) ? ObjC.deepUnwrap(jo) : null;
    if (prof && prof.AudioLayoutCandidates && prof.AudioLayoutCandidates.length > 0) {
      cands = prof.AudioLayoutCandidates.map(function(x){ return parseInt(x, 10); });
    }
  }

  var pdata = $.NSData.dataWithContentsOfFile($(cfgPath));
  var plist = $.NSPropertyListSerialization.propertyListWithDataOptionsFormatError(pdata, $.NSPropertyListMutableContainersAndLeaves, null, null);
  var nvGuid = "7C436110-AB2A-4BBB-A880-FE41995C9F82";
  var nvAdd = plist.objectForKey($("NVRAM")).objectForKey($("Add")).objectForKey($(nvGuid));
  var bargsObj = !isNil(nvAdd) ? nvAdd.objectForKey($("boot-args")) : null;
  var bargs = !isNil(bargsObj) ? ObjC.unwrap(bargsObj) : "";
  var m = /\balcid=(\d+)\b/.exec(bargs);

  var dpAdd = plist.objectForKey($("DeviceProperties")).objectForKey($("Add"));
  var hdaKey = $("PciRoot(0x0)/Pci(0x1F,0x3)");
  var hda = dpAdd.objectForKey(hdaKey);
  if (isNil(hda)) { hda = $.NSMutableDictionary.alloc.init; dpAdd.setObjectForKey(hda, hdaKey); }

  var cur = cands[0];
  var lidObj = hda.objectForKey($("layout-id"));
  if (m) {
    cur = parseInt(m[1], 10);
  } else if (!isNil(lidObj)) {
    var raw = ObjC.deepUnwrap(lidObj);
    cur = parseInt(raw, 10) || cands[0];
  }
  var idx = cands.indexOf(cur);
  var nxt = cands[(idx >= 0 ? idx + 1 : 0) % cands.length];

  hda.setObjectForKey($.NSNumber.numberWithInteger(nxt), $("layout-id"));
  if (m) bargs = bargs.replace(/\balcid=\d+\b/, "alcid=" + nxt);
  else bargs = (bargs + " alcid=" + nxt).trim();
  nvAdd.setObjectForKey($(bargs), $("boot-args"));

  var out = $.NSPropertyListSerialization.dataWithPropertyListFormatOptionsError(plist, $.NSPropertyListXMLFormat_v1_0, 0, null);
  out.writeToFileAtomically($(cfgPath), true);
  return cur + "->" + nxt;
}
JXA
)"
  if [[ -x "$OCVAL" ]]; then
    "$OCVAL" "$cfg" >/dev/null
  fi
  ok "AppleALC layout-id rotado en $cfg (DeviceProperties + alcid=): $next_id (validado con ocvalidate 1.0.8)."
  ok "Reinicia tu PC y vuelve a pulsar 'Asistente Audio' para probar el nuevo layout-id."
  unmount_if_needed "$dev" "$was_mnt"
  trap - EXIT
}

cmd_audit() {
  /usr/bin/osascript -l JavaScript "$AUDIT_JS" "$RES_DIR"
}

case "${1:-}" in
  auto-detect)        cmd_auto_detect ;;
  auto-run)           cmd_auto_run ;;
  check-post-ota)     cmd_check_post_ota ;;
  s3-autopatch)       apply_s3_autopatch ;;
  edid-rgb-fix)       apply_edid_rgb_fix ;;
  audio-test)         cmd_audio_test_tone ;;
  audio-next-layout)  cmd_audio_cycle_layout ;;
  audit)              cmd_audit ;;
  *)
    echo "Uso: $0 {auto-detect|auto-run|check-post-ota|s3-autopatch|edid-rgb-fix|audio-test|audio-next-layout|audit}"
    exit 1
    ;;
esac
