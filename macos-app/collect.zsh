#!/bin/zsh
set -eu
umask 077
(( EUID != 0 )) || { print -u2 'Ejecutar el inventario sin privilegios.'; exit 1; }
res="${0:A:h}"
store="${2:-$HOME/Library/Application Support/UniversalHackintosh/Observaciones}"
mkdir -p "$store"
capture() (
  set -eu
  local mode="$1" sample prev
  sample="$(mktemp -d "$store/$(date +%Y%m%d-%H%M%S).XXXXXXXX")"
  trap 'rm -f "$sample"/{raw.json,ports,power,previous,controllers}' EXIT
  if [[ "$mode" == before ]]; then
    : > "$sample/previous"
  else
    prev=baseline
    if [[ "$mode" == watch ]]; then prev=last; fi
    cp "$store/$prev" "$sample/previous"
  fi
  system_profiler -json SPDisplaysDataType SPAudioDataType SPThunderboltDataType SPUSBDataType > "$sample/raw.json"
  ioreg -r -c AppleUSBHostPort -d 2 -l > "$sample/ports"
  ioreg -r -c AppleUSBXHCIPCI -d 2 -l > "$sample/controllers"
  pmset -g log | tail -n 5000 > "$sample/power"
  osascript -l JavaScript "$res/hardware.js" "$sample" "$mode" "$(sysctl -n hw.model)"
  if [[ -s "$sample/USBMap.draft.plist" ]]; then
    plutil -lint "$sample/USBMap.draft.plist" >/dev/null
  fi
  if [[ "$mode" == before ]]; then
    cp "$sample/devices.tsv" "$sample/base"
    mv "$sample/base" "$store/baseline"
  fi
  cp "$sample/devices.tsv" "$sample/current"
  mv "$sample/current" "$store/last"
  # Union of observed occupied ports. Never infer that an empty port is unused.
  awk -F '\t' 'NR>1 && $7==1 {print $0}' "$sample/usb.tsv" >> "$store/seen.log"
  LC_ALL=C sort -u "$store/seen.log" > "$sample/observados.tsv"
  print -r -- "Informe $sample"
)
case "${1:-scan}" in
  before) capture before ;;
  after|scan)
    if [[ ! -s "$store/baseline" ]]; then
      print 'Primera captura. Se establece la referencia.'
      capture before
    else capture after; fi ;;
  watch)
    if [[ -s "$store/baseline" ]]; then capture after; else capture before; fi
    print 'Conecta y desconecta el dispositivo. Se comparan muestras sucesivas.'
    for i in {1..6}; do sleep 2; capture watch; done ;;
  *) exit 2 ;;
esac
