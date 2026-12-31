#!/bin/zsh
set -eu
cd "${0:A:h}/.."
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
# Load definitions only, never dispatch an installer action.
sed '/^case "${1:-}" in/,$d' macos-app/universal-gui-helper.sh > "$tmp/defs"
source "$tmp/defs"
diskutil() {
  case "$1" in
    info) echo "$root_fixture" ;;
    list) echo "$disk_fixture" ;;
    *) return 1 ;;
  esac
}
root_fixture='{"Internal":true,"APFSPhysicalStores":[{"APFSPhysicalStore":"disk7s4"}]}'
disk_fixture='{"AllDisksAndPartitions":[{"DeviceIdentifier":"disk0"},{"DeviceIdentifier":"disk7","Content":"GUID_partition_scheme","Partitions":[{"Content":"EFI","DeviceIdentifier":"disk7s2"},{"Content":"Apple_APFS","DeviceIdentifier":"disk7s4"}]}]}'
[[ "$(find_internal_efi)" == disk7s2 ]]
echo PASS-multi-disk
original="$root_fixture"
for root_fixture in '{}' "${original/true/false}" "${original/disk7/disk9}" '{"Internal":true,"APFSPhysicalStores":[{"APFSPhysicalStore":"disk7s4"},{"APFSPhysicalStore":"disk3s2"}]}'; do
  if find_internal_efi; then exit 1; fi
done
root_fixture="$original"
disk_fixture="${disk_fixture/Apple_APFS/EFI}"
if find_internal_efi; then exit 1; fi
echo PASS-invalid-external-missing-fusion-duplicate
base="$tmp/EFI"
mkdir -p "$base"/{Microsoft,BOOT,OC} "$tmp/fail/OC" "$tmp/ok/OC"
touch "$base/Microsoft/keep" "$base/OC/old" "$base/BOOT/BOOTx64.efi" "$tmp/ok/OC/new" "$tmp/ok/BOOTx64.efi"
if commit_efi "$base" "$tmp/fail" 2>/dev/null; then exit 1; fi
[[ -e "$base/OC/old" && -e "$base/Microsoft/keep" ]]
echo PASS-rollback
commit_efi "$base" "$tmp/ok"
[[ -e "$base/OC/new" && -e "$base/Microsoft/keep" && -e "$tmp/ok/previous/OC/old" ]]
echo PASS-replace
GEN_EFI="$base"
OCVAL="$PWD/engine/tools/ocvalidate"
echo fixture > "$base/BOOT/BOOTx64.efi"
echo fixture > "$base/OC/OpenCore.efi"
cp engine/templates/config-base.plist "$base/OC/config.plist"
check_source
echo broken > "$base/OC/config-install.plist"
if check_source >/dev/null 2>&1; then exit 1; fi
echo PASS-reject-broken-config
echo '{"CpuModel":140,"GraphicsReview":false}' > "$tmp/profile.json"
profile_matches_cpu "$tmp/profile.json" 140
if profile_matches_cpu "$tmp/profile.json" 154; then exit 1; fi
echo '{"CpuModel":0}' > "$tmp/profile.json"
if profile_matches_cpu "$tmp/profile.json" 140; then exit 1; fi
echo PASS-profile
echo '{"CpuModel":140,"GraphicsReview":true}' > "$tmp/profile.json"
if profile_matches_cpu "$tmp/profile.json" 140; then exit 1; fi
STATE_DIR="$tmp/state"
BACKUP_ROOT="$STATE_DIR/backups"
mkdir -p "$BACKUP_ROOT/EFI.12345678"
backup="$BACKUP_ROOT/EFI.12345678"
cp -R "$base" "$backup/EFI"
echo original > "$backup/EFI/OC/old-version"
echo original > "$backup/EFI/BOOT/BOOTx64.efi"
echo keep > "$base/Microsoft/keep"
sysctl(){ echo fixture; }
prepare_recovery "$backup" test-id
if verify_recovery "$backup" other-id; then exit 1; fi
echo tampered > "$backup/EFI/OC/old-version"
if verify_recovery "$backup" test-id; then exit 1; fi
echo original > "$backup/EFI/OC/old-version"
restore_files "$base" "$backup" test-id
[[ "$(<"$base/OC/old-version")" == original && "$(<"$base/BOOT/BOOTx64.efi")" == original ]]
[[ "$(<"$base/Microsoft/keep")" == keep ]]
echo PASS-recovery-integrity-and-isolation
