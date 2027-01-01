# AutoBuilder • revisión local sobre v2.2.0

Versión de evaluación. Las instrucciones de esta revisión prevalecen sobre las afirmaciones de automatización total del README original. No sustituir una EFI funcional para evaluar este código.

## Diagnóstico sin instalación

Desde el repositorio, ejecutar como usuario normal en macOS.

```sh
zsh tests/safe.zsh
zsh macos-app/universal-gui-helper.sh target
zsh macos-app/universal-gui-helper.sh video-test
```

La primera orden prueba fixtures y la plantilla con ocvalidate. La segunda imprime el único destino interno asociado al volumen APFS raíz y falla si queda ambiguo. No monta discos. La tercera busca FFmpeg en ~/.local/bin, /usr/local/bin y /opt/homebrew/bin. Graba vídeo sintético y registros en una carpeta temporal. Si falta FFmpeg no existe resultado de vídeo. Solo se atribuye XeGfx cuando xevtenc registra los fotogramas. No se fuerza precarga.

## Cambios de comportamiento

* Windows prepara EFI y Recovery en almacenamiento temporal local antes de formatear. Requiere espacio para ambos. El selector exige USB identificable por WMI y Storage. Puede rechazar puentes UASP. Se valida Recovery de nuevo tras copiarlo.
* macOS requiere una EFI completa y un perfil cuyo CpuModel coincida con el modelo visible en macOS. Un perfil offline sin ese valor, una CPU enmascarada o XeGfx existente pasan a revisión. El modelo de CPU por sí solo no acredita compatibilidad del equipo.
* El instalador conserva el USB de rescate. Reserva espacio para almacenar las dos carpetas OC durante el cambio y respalda EFI fuera de la ESP. No hay garantía de recuperación ante corte de alimentación. No se cambia automáticamente la política de actualizaciones, suspensión, EDID, Bluetooth ni teclado. S3 y EDID siguen disponibles manualmente.
* Los hashes de WhateverXe 0.4.6 y XeHEVCEncoder 0.2.0 están fijados en el script. Revisar procedencia y contenido antes de actualizarlos. El paquete de gráficos observado carece de firma.
* El perfil T14 mantiene su mapa USB propio. UTBDefault es provisional en otros equipos. Validar puertos y controladores por placa.

## Antes de publicar

Probar el flujo de Windows, incluido el modo de exportación y el caso de desconexión del USB, en un equipo de laboratorio. Ejecutar los tests de la matriz Windows de release.yml. Verificar la firma de la app después de que Windows agregue recursos y comprobar lanzamiento desde FAT32. Comprobar arranque en USB y recuperación antes de tocar un SSD. Validar suspensión, reactivación, vídeo, audio y conexión en caliente en cada modelo declarado. El flujo de publicación del repositorio es independiente de estas pruebas locales.

## Decodificación VP9 y AV1 con VideoToolbox

La [comparación de la T14](https://github.com/alvanmarsel-prog/ThinkPad-T14-Gen2-Hackintosh-HDMI-Audio/tree/main/metal3/tests/serie31) aporta una prueba que también puede ejecutarse en otros equipos. No instala XeGfx, no sustituye FFmpeg y no modifica la EFI. El perfil T14 y sus ajustes de memoria y colas no se aplican a otros modelos.

```sh
FFMPEG=/ruta/absoluta/ffmpeg zsh tests/video-vectors.zsh /ruta/a/vectores
```

Usa archivos IVF de confianza con una lista de referencia por archivo, por ejemplo video.ivf.md5 con un MD5 por cuadro en la primera columna. La prueba reconoce muestras de 10 bits por b10, vp92 o 10bit en el nombre. Requiere VideoToolbox, hwdownload y framemd5. Devuelve error si faltan referencias o si cambia el número, orden o contenido de los cuadros. Los registros quedan en la carpeta temporal indicada. Una coincidencia valida la salida decodificada y no identifica por sí sola el controlador. La ausencia de soporte del códec en el equipo también puede causar un fallo.
