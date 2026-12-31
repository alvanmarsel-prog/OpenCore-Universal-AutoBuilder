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

# Do not modify the app's sealed Resources after signing.
if [[ "$RES_DIR" == *.app/Contents/Resources && -f "$RES_DIR/../../../EFI/OC/machine-profile.json" ]]; then
  GEN_EFI="$RES_DIR/../../../EFI"
  PROFILE_JSON="$GEN_EFI/OC/machine-profile.json"
elif [[ -f "/Volumes/MACINSTALL/EFI/OC/machine-profile.json" ]]; then
  GEN_EFI="/Volumes/MACINSTALL/EFI"
  PROFILE_JSON="$GEN_EFI/OC/machine-profile.json"
elif [[ ! -f "$PROFILE_JSON" && -f "$STATE_DIR/machine-profile.json" ]]; then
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

# Only an unambiguous internal GPT disk backing the running APFS volume.
field() { /usr/bin/plutil -extract "$2" raw -o - - <<< "$1" 2>/dev/null; }
find_internal_efi() {
  local root store whole table disk part item count=0 result="" i
  root="$(diskutil info -plist /)" || return 1
  [[ "$(field "$root" Internal)" == true ]] || return 1
  store="$(field "$root" APFSPhysicalStores.0.APFSPhysicalStore)" || return 1
  if field "$root" APFSPhysicalStores.1.APFSPhysicalStore >/dev/null; then return 1; fi
  [[ "$store" == disk<->s<-> ]] || return 1
  whole="${store%s*}"
  table="$(diskutil list -plist internal physical)" || return 1
  for ((i=0; i<64; i++)); do
    disk="AllDisksAndPartitions.$i"
    item="$(field "$table" "$disk.DeviceIdentifier")" || break
    [[ "$item" == "$whole" ]] || continue
    [[ "$(field "$table" "$disk.Content")" == GUID_partition_scheme ]] || return 1
    local j found=0
    for ((j=0; j<128; j++)); do
      part="$disk.Partitions.$j"
      item="$(field "$table" "$part.DeviceIdentifier")" || break
      if [[ "$item" == "$store" ]]; then found=1; fi
      if [[ "$(field "$table" "$part.Content")" == EFI ]]; then
        result="$item"
        (( ++count ))
      fi
    done
    [[ $found == 1 && $count == 1 && "$result" == "${whole}s"<-> ]] || return 1
    print -r -- "$result"
    return 0
  done
  return 1
}

mount_efi() {
  local dev="$1" data mnt was=1
  data="$(diskutil info -plist "/dev/$dev")" || return 1
  if ! mnt="$(field "$data" MountPoint)" || [[ -z "$mnt" ]]; then
    diskutil mount "/dev/$dev" >/dev/null || return 1
    was=0
    data="$(diskutil info -plist "/dev/$dev")" || return 1
  fi
  mnt="$(field "$data" MountPoint)" || return 1
  [[ "$mnt" == /Volumes/* && -d "$mnt" && "$(field "$data" DeviceIdentifier)" == "$dev" &&
     "$(field "$data" Internal)" == true && "$(field "$data" Content)" == EFI ]] || return 1
  echo "$mnt|$was"
}

unmount_if_needed() {
  local dev="$1"
  local was_mounted="$2"
  if [[ "$was_mounted" == "0" ]]; then
    diskutil unmount "/dev/$dev" >/dev/null 2>&1 || true
  fi
}

profile_matches_cpu() {
  local expected
  expected="$(json_get "$1" CpuModel invalid)"
  [[ "$(json_get "$1" GraphicsReview 1)" == 0 && "$expected" == <-> && "$expected" != 0 && "$expected" == "$2" ]]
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
  int_efi="$(find_internal_efi || echo sin-identificar)"
  ab_ver="$(nvram 4D1FDA02-38C7-4A6A-9CC6-4BCCA8B30102:AutoBuilder-Version 2>/dev/null | awk '{print $2}' || true)"
  [[ -f "/Library/LaunchAgents/local.universal-hackintosh.autopatcher.plist" ]] && chk_watcher=1

  local phase="PHASE2" title="Fase 2 detectada — Configuración final e instalación en SSD"
  local desc="Aplica HiDPI e instala tu EFI personalizado en /dev/$int_efi protegiendo Windows."
  local btn="▶ Iniciar Fase 2 Automática (1 Clic)"

  if [[ "$need_wex" == "1" && "$has_metal" == "0" ]]; then
    phase="PHASE1"
    title="Fase 1 detectada — Activar aceleración Intel Xe (WhateverXe)"
    desc="Instala WhateverXe-Graphics 0.4.6 + QuickSync HEVC/VP9 y activa el EFI acelerado para reiniciar con Metal."
    btn="▶ Iniciar Fase 1 Automática (1 Clic)"
  elif [[ "$chk_ssd" == "1" ]]; then
    phase="READY"
    title="✅ Sistema Universal configurado y al día"
    desc="Tu EFI personalizado está en /dev/$int_efi. Puedes ejecutar la Auditoría, el Asistente de Audio o el Autoparche S3 cuando gustes."
    btn="▶ Re-aplicar / Actualizar EFI y Ajustes"
  fi

  local source_profile="$GEN_EFI/OC/machine-profile.json"
  if [[ ! -d "$GEN_EFI/OC" ]]; then source_profile="/Volumes/MACINSTALL/EFI/OC/machine-profile.json"; fi
  if [[ "$int_efi" == sin-identificar || -e /Library/GPUBundles/nvmtl-xe/libnmxvt.dylib ]] ||
     ! profile_matches_cpu "$source_profile" "$cpu_model"; then
    phase="REVIEW"
    title="Revisión manual necesaria"
    desc="Destino EFI o CPU sin confirmar, o XeGfx existente. Ejecuta Auditoría antes de cambiar la configuración."
    btn="Auditar sin instalar"
  fi
  if [[ -f "$STATE_DIR/pending-boot" ]]; then
    phase="REVIEW"
    title="Arranque pendiente de confirmación"
    desc="Confirma solo tras arrancar desde el SSD. Si falló, inicia macOS desde el USB y usa Recuperación."
    btn="Auditar sin instalar"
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

check_source() {
  if [[ ! -d "$GEN_EFI/OC" ]]; then GEN_EFI="/Volumes/MACINSTALL/EFI"; fi
  [[ -x "$OCVAL" && -s "$GEN_EFI/BOOT/BOOTx64.efi" && -s "$GEN_EFI/OC/OpenCore.efi" &&
     -s "$GEN_EFI/OC/config.plist" ]] || { err "Falta EFI completa u ocvalidate."; return 1; }
  local cfg
  for cfg in "$GEN_EFI"/OC/config*.plist; do
    "$OCVAL" "$cfg" || return 1
  done
}

# Keep the original folders until both replacements are ready on the same ESP.
commit_efi() {
  local base="$1" stage="$2" prev="$2/previous" boot="BOOT/BOOTx64.efi"
  mkdir "$prev" || return 1
  mkdir -p "$base/BOOT" || return 1
  if [[ -e "$base/OC" ]]; then mv "$base/OC" "$prev/OC" || return 1; fi
  if mv "$stage/OC" "$base/OC"; then
    if mv -f "$stage/BOOTx64.efi" "$base/$boot"; then
      return 0
    fi
    mv "$base/OC" "$stage/OC" || return 1
  fi
  if [[ -d "$prev/OC" ]]; then mv "$prev/OC" "$base/OC" || return 1; fi
  return 1
}

# Recovery restores OC and the fallback boot file only. A missing login is
# ambiguous, so never replace a bootloader solely because of a timeout.
efi_fingerprint() (
  set -eo pipefail
  cd "$1" || return 1
  [[ -s OC/OpenCore.efi && -s OC/config.plist && -s BOOT/BOOTx64.efi ]] || return 1
  [[ ! -L OC && ! -L BOOT && ! -L BOOT/BOOTx64.efi ]] || return 1
  [[ -z "$(find OC -type l -print)" ]] || return 1
  { shasum -a 256 BOOT/BOOTx64.efi &&
    find OC -type f ! -name '._*' ! -name '.DS_Store' -exec shasum -a 256 {} +; } |
    LC_ALL=C sort | shasum -a 256 | cut -d' ' -f1
)

partition_id() {
  local info uuid
  info="$(diskutil info -plist "/dev/$1")" || return 1
  uuid="$(field "$info" DiskUUID)" || return 1
  [[ "$uuid" =~ ^[A-Fa-f0-9-]{36}$ ]] || return 1
  print -r -- "$uuid"
}

prepare_recovery() {
  local backup="$1" uuid="$2" finger
  [[ ! -e "$STATE_DIR/pending-boot" ]] || { err "Arranque pendiente de revisión."; return 1; }
  if [[ ! -d "$backup/EFI/OC" ]]; then
    warn "Primera instalación sin OpenCore previo. Conserva el USB de rescate."
    return 0
  fi
  finger="$(efi_fingerprint "$backup/EFI")" || { err "Respaldo incompleto."; return 1; }
  "$OCVAL" "$backup/EFI/OC/config.plist" || { err "Revisar EFI anterior antes de continuar."; return 1; }
  print -r -- "$finger" > "$backup/digest"
  print -r -- "$uuid" > "$backup/partition"
  sysctl -n kern.boottime > "$backup/session"
  print -r -- "${backup:t}" > "$STATE_DIR/pending-boot"
}

verify_recovery() {
  local backup="$1" uuid="$2" hash
  [[ "$uuid" == "$(<"$backup/partition")" ]] || return 1
  hash="$(efi_fingerprint "$backup/EFI")" || return 1
  [[ -n "$hash" && "$hash" == "$(<"$backup/digest")" ]] || return 1
  "$OCVAL" "$backup/EFI/OC/config.plist" || return 1
}

restore_files() {
  local base="$1" backup="$2" uuid="$3" stage
  verify_recovery "$backup" "$uuid" || { err "No coincide el respaldo con la partición o cambió su contenido."; return 1; }
  stage="$(mktemp -d "$base/.restore.XXXXXXXX")" || return 1
  mkdir "$stage/BOOT" || return 1
  cp -R "$backup/EFI/OC" "$stage/OC" || return 1
  cp "$backup/EFI/BOOT/BOOTx64.efi" "$stage/BOOT/BOOTx64.efi" || return 1
  [[ "$(efi_fingerprint "$stage")" == "$(<"$backup/digest")" ]] || return 1
  mv "$stage/BOOT/BOOTx64.efi" "$stage/BOOTx64.efi" || return 1
  commit_efi "$base" "$stage" || return 1
  [[ "$(efi_fingerprint "$base")" == "$(<"$backup/digest")" ]] || return 1
  rm -rf "$stage"
}

cmd_recovery() {
  local name backup dev uuid info mnt was current
  [[ -f "$STATE_DIR/pending-boot" ]] || { err "Sin respaldo pendiente."; return 1; }
  name="$(<"$STATE_DIR/pending-boot")"
  [[ "$name" =~ ^EFI\.[A-Za-z0-9]{8}$ ]] || return 1
  backup="$BACKUP_ROOT/$name"
  dev="$(find_internal_efi)" || return 1
  uuid="$(partition_id "$dev")" || return 1
  verify_recovery "$backup" "$uuid" || return 1
  if [[ "$1" == confirm-boot ]]; then
    [[ "$(sysctl -n kern.boottime)" != "$(<"$backup/session")" ]] || { err "Todavía no se ha reiniciado."; return 1; }
    [[ -s "$backup/installed" ]] || return 1
  fi
  info="$(mount_efi "$dev")" || return 1
  mnt="${info%|*}"
  was="${info#*|}"
  trap "unmount_if_needed '$dev' '$was'" EXIT
  [[ "$(partition_id "$dev")" == "$uuid" ]] || return 1
  if [[ "$1" == confirm-boot ]]; then
    [[ "$(efi_fingerprint "$mnt/EFI")" == "$(<"$backup/installed")" ]] || { err "EFI modificada."; return 1; }
  else
    current="$(mktemp -d "$BACKUP_ROOT/rejected.XXXXXXXX")"
    cp -R "$mnt/EFI" "$current/EFI"
    export COPYFILE_DISABLE=1
    restore_files "$mnt/EFI" "$backup" "$uuid" || return 1
    rm -f "$STATE_DIR/efi-installed.marker"
    ok "Restaurados OC y BOOTx64.efi. Copia previa en $current."
  fi
  mv "$STATE_DIR/pending-boot" "$backup/$1"
  unmount_if_needed "$dev" "$was"
  trap - EXIT
  ok "Revisión de arranque finalizada."
}

install_efi_to_ssd() {
  check_source
  local dev mnt_info mnt was_mnt
  dev="$(find_internal_efi)" || { err "EFI interna ambigua o no encontrada."; return 1; }
  mnt_info="$(mount_efi "$dev")"
  mnt="${mnt_info%|*}"
  was_mnt="${mnt_info#*|}"
  trap "unmount_if_needed '$dev' '$was_mnt'" EXIT

  log "Preparando instalación de EFI en /dev/$dev ($mnt)..."
  mkdir -p "$BACKUP_ROOT" "$STATE_DIR"
  if [[ -d "$mnt/EFI/Microsoft" ]]; then
    ok "Detectado Windows Boot Manager (EFI/Microsoft) — 100 % preservado."
  fi

  local need_kb avail_kb stage bdir
  need_kb="$(du -sk "$GEN_EFI" | awk '{print $1}')"
  avail_kb="$(df -k "$mnt" | awk 'NR==2{print $4}')"
  (( avail_kb > need_kb + 2048 )) || { err "Espacio insuficiente para preparar EFI sin borrar la actual."; return 1; }
  bdir="$(mktemp -d "$BACKUP_ROOT/EFI.XXXXXXXX")"
  if [[ -d "$mnt/EFI" ]]; then cp -R "$mnt/EFI" "$bdir/EFI"; fi
  log "Respaldo: $bdir"
  mkdir -p "$mnt/EFI"
  stage="$(mktemp -d "$mnt/EFI/.pending.XXXXXXXX")"
  export COPYFILE_DISABLE=1
  cp -R "$GEN_EFI/OC" "$stage/OC"
  cp "$GEN_EFI/BOOT/BOOTx64.efi" "$stage/BOOTx64.efi"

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

  if [[ -f "$GEN_EFI/OC/config-acelerado.plist" ]]; then
    cp -f "$GEN_EFI/OC/config-acelerado.plist" "$stage/OC/config.plist"
    ok "Preparado config-acelerado.plist como config.plist definitivo en el SSD."
  fi

  if [[ -n "$smbios_line" ]]; then
    /usr/bin/osascript -l JavaScript - "$stage/OC/config.plist" "$smbios_line" <<'JXA'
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
  if (!out.writeToFileAtomically($(argv[0]), true)) throw Error("SMBIOS");
}
JXA
    ok "SMBIOS previo del SSD preservado."
  fi

  "$OCVAL" "$stage/OC/config.plist"
  [[ "$(find_internal_efi)" == "$dev" ]] || { err "Cambió el destino EFI"; return 1; }
  local uuid
  uuid="$(partition_id "$dev")"
  if [[ -d "$mnt/EFI/OC" ]]; then
    [[ "$(efi_fingerprint "$mnt/EFI")" == "$(efi_fingerprint "$bdir/EFI")" ]] || return 1
  fi
  prepare_recovery "$bdir" "$uuid"
  commit_efi "$mnt/EFI" "$stage" || { err "Error de sustitución. Revisa $stage y $bdir"; return 1; }
  rm -rf "$stage"
  if [[ -s "$bdir/digest" ]]; then efi_fingerprint "$mnt/EFI" > "$bdir/installed"; fi
  cp -f "$PROFILE_JSON" "$STATE_DIR/machine-profile.json"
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
  if (( EUID != 0 )) && [[ -s "$HOME/Library/Application Support/UniversalHackintosh/Observaciones/baseline" ]]; then
    /bin/zsh "$RES_DIR/collect.zsh" after || warn "No se pudo comparar el inventario."
  fi
  if [[ -s "$STATE_DIR/pending-boot" ]]; then
    /usr/bin/osascript -e 'display notification "Revisa el arranque desde el SSD en Recuperación antes de confirmarlo." with title "AutoBuilder"' || true
  fi
  if [[ -e /Library/GPUBundles/nvmtl-xe/libnmxvt.dylib ]]; then
    echo "XeGfx detectado. Comprueba vídeo con video-test antes de cambiar controladores."
    return 0
  fi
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
  [[ "$(uname -m)" == x86_64 && "$(sysctl -n machdep.cpu.vendor)" == GenuineIntel ]] || { err "Se requiere Intel."; return 1; }
  find_internal_efi >/dev/null || { err "Sin destino EFI inequívoco."; return 1; }
  check_source
  [[ -f "$GEN_EFI/OC/machine-profile.json" ]] || { err "Falta perfil de la EFI."; return 1; }
  PROFILE_JSON="$GEN_EFI/OC/machine-profile.json"
  if [[ -e /Library/GPUBundles/nvmtl-xe/libnmxvt.dylib ]]; then
    err "XeGfx existente. Usa la auditoría y revisa manualmente la compatibilidad antes de sustituir la EFI."
    return 1
  fi
  local phase
  profile_matches_cpu "$PROFILE_JSON" "$(sysctl -n machdep.cpu.model)" ||
    { err "Perfil sin modelo de CPU verificable o CPU distinta. Usa el escaneo de Windows en el equipo destino."; return 1; }
  phase="$(cmd_auto_detect | awk -F= '/^PHASE=/{print $2}')"
  [[ "$phase" == PHASE1 || "$phase" == PHASE2 || "$phase" == READY ]] || { err "Se requiere revisión manual."; return 1; }
  log "=== EJECUTANDO MODO AUTOMÁTICO ($phase) ==="

  if [[ "$phase" == "PHASE1" ]]; then
    log "Instalando WhateverXe-Graphics 0.4.6 (.pkg) para aceleración Metal Intel Xe..."
    local wex_pkg="$RES_DIR/post-install/WhateverXe-Graphics-0.4.6.pkg"
    local scratch
    scratch="$(mktemp -d /private/tmp/autobuilder.XXXXXXXX)"
    local tmp_pkg="$scratch/graphics.pkg"
    local use_pkg=""
    if [[ -s "$wex_pkg" ]]; then
      use_pkg="$wex_pkg"
    else
      log "Descargando WhateverXe-Graphics-0.4.6.pkg oficial desde GitHub..."
      curl -fL --retry 3 "https://github.com/b00t0x/WhateverXe-Graphics/releases/download/v0.4.6/WhateverXe-Graphics-0.4.6.pkg" -o "$tmp_pkg"
      use_pkg="$tmp_pkg"
    fi
    local tgz="$RES_DIR/post-install/XeHEVCEncoder-0.2.0.tar.gz"
    [[ -s "$tgz" && "$(shasum -a 256 "$tgz" | cut -d' ' -f1)" == 1f63a33a6faaa84561aa6a34fbe1440254bfc002f1b0d917ff616e09f25d2d71 ]] ||
      { err "Paquete de vídeo ausente o modificado."; return 1; }
    [[ "$(shasum -a 256 "$use_pkg" | cut -d' ' -f1)" == 70d5045937c3d34dabf6c5b7faf001bec904f6c64b6c1d4d0d350bea62200933 ]] ||
      { err "WhateverXe 0.4.6 modificado."; return 1; }
    installer -pkg "$use_pkg" -target /
    ok "WhateverXe-Graphics-0.4.6.pkg instalado correctamente."

    log "Instalando bundle unificado QuickSync HEVC + VP9 (AppleIntelICLGraphicsVADriver.bundle)..."
    if [[ -f "$tgz" ]]; then
      mkdir -p /Library/GPUBundles
      tar -xzf "$tgz" -C "$scratch"
      if [[ -d "$scratch/AppleIntelICLGraphicsVADriver.bundle" ]]; then
        rm -rf /Library/GPUBundles/AppleIntelICLGraphicsVADriver.bundle
        cp -R "$scratch/AppleIntelICLGraphicsVADriver.bundle" /Library/GPUBundles/
        chown -R root:wheel /Library/GPUBundles/AppleIntelICLGraphicsVADriver.bundle
        ok "Bundle unificado HEVC + VP9 instalado en /Library/GPUBundles."
      else
        err "Bundle de vídeo incompleto."
        return 1
      fi
    else
      err "Falta el archivo de vídeo."
      return 1
    fi
    rm -rf "$scratch"

    # Preserve the original rescue USB.
    install_efi_to_ssd
    install_post_ota_watcher
    ok "Fase 1 completada. Apaga por completo y vuelve a encender para arrancar con Metal activo."
    return 0
  fi

  # Phase 2 / Refresh
  defaults write /Library/Preferences/com.apple.windowserver DisplayResolutionEnabled -bool true
  ok "HiDPI activado."
  # Keep the system update policy under user control.
  log "Se conserva la política de actualizaciones del usuario."
  log "S3 y EDID son opcionales. Bluetooth y teclado conservan sus ajustes."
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
  dev="$(find_internal_efi)" || { err "EFI interna ambigua o no encontrada."; return 1; }
  mnt_info="$(mount_efi "$dev")"
  mnt="${mnt_info%|*}"
  was_mnt="${mnt_info#*|}"
  trap "unmount_if_needed '$dev' '$was_mnt'" EXIT

  local cfg="$mnt/EFI/OC/config.plist"
  if [[ ! -f "$cfg" ]]; then
    err "No se encontró $cfg. Instala primero el EFI en el SSD (Fase 2)."
    exit 1
  fi

  [[ -x "$OCVAL" ]] || return 1
  local candidate
  candidate="$(mktemp "$mnt/EFI/OC/audio.XXXXXXXX")"
  cp "$cfg" "$candidate"
  local next_id
  next_id="$(/usr/bin/osascript -l JavaScript - "$candidate" "$PROFILE_JSON" <<'JXA'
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
  if (!out.writeToFileAtomically($(cfgPath), true)) throw Error("layout-id");
  return cur + "->" + nxt;
}
JXA
)"
  "$OCVAL" "$candidate"
  mv -f "$candidate" "$cfg"
  ok "AppleALC layout-id rotado en $cfg (DeviceProperties + alcid=): $next_id (validado con ocvalidate 1.0.8)."
  ok "Reinicia tu PC y vuelve a pulsar 'Asistente Audio' para probar el nuevo layout-id."
  unmount_if_needed "$dev" "$was_mnt"
  trap - EXIT
}

cmd_video_test() {
  (( EUID != 0 )) || { err "Ejecuta como usuario sin privilegios."; return 1; }
  unset DYLD_INSERT_LIBRARIES
  local ff="" exe codec dir enc dec count backend failures=0
  for exe in "$HOME/.local/bin/ffmpeg" /usr/local/bin/ffmpeg /opt/homebrew/bin/ffmpeg; do
    if [[ -x "$exe" ]]; then ff="$exe"; break; fi
  done
  [[ -n "$ff" ]] || { warn "FFmpeg ausente. Vídeo sin verificar."; return 0; }
  dir="$(mktemp -d "${TMPDIR:-/tmp}/vt-check.XXXXXXXX")"
  log "FFmpeg: $ff | registros: $dir"
  "$ff" -version > "$dir/version"
  for codec in h264 hevc; do
    enc="$dir/$codec-encode.log"
    dec="$dir/$codec-decode.log"
    if ! XEVT_LOG=1 "$ff" -nostdin -nostats -xerror -f lavfi -i testsrc2=size=1280x720:rate=30 \
      -frames:v 30 -c:v "${codec}_videotoolbox" -allow_sw 0 -b:v 8M "$dir/$codec.mov" > "$enc" 2>&1; then
      warn "$codec sin verificar. Falló la generación o codificación. Ver $enc"
      failures=1
      continue
    fi
    backend="VideoToolbox, implementación sin identificar"
    if grep -q '^xevtenc: 30 pictures,' "$enc"; then
      backend="XeGfx confirmado para los fotogramas"
      if grep -q '^xevtenc: 1 pictures,' "$enc"; then backend+=" y sesión breve"; fi
    fi
    if "$ff" -nostdin -nostats -progress pipe:1 -xerror -hwaccel none -c:v "$codec" \
      -i "$dir/$codec.mov" -fps_mode passthrough -f null - > "$dec" 2>&1; then
      count="$(awk -F= '/^frame=[0-9]+$/{n=$2} END{print n}' "$dec")"
      if [[ "$count" == 30 ]] && grep -q '^progress=end' "$dec"; then
        ok "$codec 30/30, $backend"
        continue
      fi
    fi
    warn "$codec decodificación incompleta. Ver $dec"
    failures=1
  done
  return "$failures"
}

cmd_audit() {
  /usr/bin/osascript -l JavaScript "$AUDIT_JS" "$RES_DIR" "$PROFILE_JSON"
}

case "${1:-}" in
  restore-boot|confirm-boot) cmd_recovery "$1" ;;
  before|after|scan|watch) /bin/zsh "$RES_DIR/collect.zsh" "$1" ;;
  target) find_internal_efi ;;
  video-test) cmd_video_test ;;
  auto-detect)        cmd_auto_detect ;;
  auto-run)           cmd_auto_run ;;
  check-post-ota)     cmd_check_post_ota ;;
  s3-autopatch)       apply_s3_autopatch ;;
  edid-rgb-fix)       apply_edid_rgb_fix ;;
  audio-test)         cmd_audio_test_tone ;;
  audio-next-layout)
    [[ ! -e "$STATE_DIR/pending-boot" ]] || { err "Confirma el arranque antes de modificar audio."; exit 1; }
    cmd_audio_cycle_layout ;;
  audit)              cmd_audit ;;
  *)
    echo "Uso: $0 {target|video-test|auto-detect|auto-run|check-post-ota|s3-autopatch|edid-rgb-fix|audio-test|audio-next-layout|audit}"
    exit 1
    ;;
esac
