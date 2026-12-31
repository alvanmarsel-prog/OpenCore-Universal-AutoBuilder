# AutoBuilder • automatizaciones en evaluación

Código acumulativo sobre [v2.2.0](https://github.com/alvanmarsel-prog/OpenCore-Universal-AutoBuilder/tree/d5a9ee94ebdaa6db5b4aa77ec41e2aa38c3806ce). No usar para sustituir una EFI de producción. Esta guía y VALIDACION.es.md tienen prioridad sobre el README original.

## Primer uso

En macOS abre **Comparar hardware**. La primera captura guarda la referencia. Conecta un dispositivo y usa **Monitor USB / TB / HDMI** siguiendo el diálogo para observar sus cambios. Para iniciar con el dispositivo desconectado, desconéctalo antes de aceptar. Las siete muestras se toman con dos segundos de espera entre ellas, más el tiempo del inventario. Una conexión muy breve puede pasar inadvertida. La GUI espera al finalizar. No se fuerza suspensión ni se cambia la salida de sonido.

Desde el código fuente también se puede ejecutar sin administrador. El último argumento de collect.zsh puede ser una carpeta de resultados distinta para cada equipo.

```sh
zsh macos-app/collect.zsh before
zsh macos-app/collect.zsh watch
zsh macos-app/collect.zsh after
zsh macos-app/universal-gui-helper.sh video-test
```

Por defecto los registros quedan en ~/Library/Application Support/UniversalHackintosh/Observaciones. before reemplaza la referencia. watch compara muestras sucesivas y after compara con la referencia. Cada muestra contiene devices.tsv, diff.txt, summary.txt, usb.tsv y observados.tsv. La interfaz guarda una referencia al iniciar la instalación. El agente de inicio de sesión ya incluido compara cuando existe una referencia de ese usuario. Este flujo posterior al reinicio no se probó físicamente.

**Windows**. Usa primero Exportar EFI en una carpeta vacía. El EXE de evaluación requiere privilegios de administrador. Formatear borra el USB seleccionado. La versión compilada en macOS no se ejecutó en Windows. No se ensayaron WMI, DiskPart, la descarga de Recovery ni la instalación real. La aplicación macOS ahora lee la EFI vecina, sin modificar sus recursos firmados. Conserva juntas la app y la carpeta EFI. Pendiente comprobar FAT32 y permisos en un USB físico.

## Alcance de las ocho automatizaciones

1. **USB**. Cruza puertos activos y vacíos con la jerarquía XHCI de IORegistry. Conserva ubicaciones observadas con dispositivos. Exporta USBMap.draft.plist solo con relaciones inequívocas y hasta 15 puertos por controlador. Refleja lo que macOS ya expone. No descubre puertos ocultos, no identifica físicamente lados de USB-C y no instala el borrador. Comprobar USB 2, USB 3, ambas orientaciones y periféricos internos antes de convertirlo en un mapa definitivo.
2. **Gráficos**. Selección según combinación de generación e ID de Intel en Windows, y AMD compatible ya clasificada en sobremesa. La lista conservadora procede de los perfiles del proyecto. Sin coincidencia o con varios IDs Intel se ofrece exportación VESA para revisión. Los presets son hipótesis y no autorizan la instalación automática sin modelo de CPU coincidente. En el T14 con XeGfx preexistente se mantiene el modo de revisión.
3. **Pantallas**. Compara HDMI, DisplayPort y otras rutas externas reportadas, resolución y estado. No atribuye una ruta DP a un conector concreto.
4. **Audio**. Detecta salidas digitales, canales y selección predeterminada. Si aparece HDMI sin salida digital advierte de la discrepancia. No certifica que se escuche el monitor.
5. **Suspensión**. Examina las últimas 5000 líneas de pmset, empareja eventos visibles y marca fallos y demoras. No demuestra S3 ni permite inferir causalidad a partir de coincidencias.
6. **Thunderbolt y USB4**. Compara buses, receptáculos, estado de enlace y dispositivos. La velocidad anunciada no es una medición de caudal ni garantiza TB4.
7. **Antes y después**. Se comparan inventarios por usuario. El diff conserva altas y bajas. Los cambios de nombre, versión del sistema o dispositivos conectados también pueden producir diferencias.
8. **Recuperación asistida**. Si existía OC con BOOTx64.efi y configuración válida con el validador incluido, el instalador guarda respaldo, huella, UUID de partición y sesión. Tras verificar manualmente el arranque desde el SSD usa Recuperación → Confirmar arranque. Si no inicia, usa el USB de rescate para arrancar la misma instalación de macOS, abre la app y selecciona Recuperación → Restaurar EFI previa. Tras confirmación y autorización verifica el respaldo y la partición, guarda el estado rechazado y recupera OC y BOOTx64.efi. No restaura paquetes gráficos, NVRAM ni ajustes del sistema. Sin respaldo previo o sin acceso a macOS no hay restauración por esta vía. No hay reversión autónoma en firmware ni detección fiable de la EFI que arrancó. Guardar siempre un USB de rescate independiente.

## Evidencia

* T14, macOS 15.8.5. Los 13 puertos de XHCI coincidieron en nombre, registro y tipo con el mapa del proyecto. TXHC mostró otros dos. Cuatro ubicaciones ocupadas. Dos buses Thunderbolt/USB4 sin enlace externo. Sin pantalla externa ni audio digital durante la captura. Cero diferencias en los sondeos estables.
* H.264 y HEVC siguen dando 30/30 por software tras codificar con XeGfx directo. Se probaron en el sistema instalado.
* Ocho perfiles por tres configuraciones y tres variantes VESA del caso ambiguo pasaron ocvalidate 1.0.8. Las 24 configuraciones de perfil también pasaron la verificación de referencias. Roslyn 4.11, .NET Framework 4.8, advertencia CS1701 para System.IO.Compression. Los tests de generación usan .NET 8 sin WMI ni macserial. El EXE reutiliza componentes de la publicación v2.2.0 y sustituye la app macOS. Integridad comprobada de 283 entradas.
* Firma local ad hoc, sin notarización. EXE sin firma de distribución. Las pruebas de conexión, pantallas, audio digital y recuperación se hicieron con datos simulados y directorios temporales. No se alteró el arranque del equipo.
