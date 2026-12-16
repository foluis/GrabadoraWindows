# Grabadora Windows

**[Descargar la última versión de Grabadora Windows para Windows 11 x64](https://github.com/foluis/GrabadoraWindows/releases/latest/download/GrabadoraWindows-Setup-x64.exe)**

Graba el micrófono y el sonido del equipo en un solo archivo. Puedes añadir video de un área, una ventana o una pantalla completa. Todo se procesa en tu equipo.

### Sugerencias y errores

Abre **Ayuda → Acerca de Grabadora Windows** para consultar la versión instalada. Pulsa **Ver el README en GitHub** para abrir esta guía o **Copiar enlace** para compartirla.

¿Qué te gustaría cambiar? Inicia sesión en GitHub para [sugerir una mejora](https://github.com/foluis/GrabadoraWindows/issues/new?template=mejora.yml) o [reportar un error](https://github.com/foluis/GrabadoraWindows/issues/new?template=error.yml). Los formularios están en español.

Si [alguien ya lo propuso](https://github.com/foluis/GrabadoraWindows/issues), puedes reaccionar con 👍 o comentar cómo te ayudaría. Los reportes son públicos. Usa ejemplos de prueba y evita compartir grabaciones, capturas de reuniones o datos personales.

## App de escritorio

### Instalar o actualizar

Ejecuta `GrabadoraWindows-Setup-x64.exe` y abre **Grabadora Windows** desde **Start**. El instalador es para Windows 11 x64 y aún no tiene firma digital. La instalación se realiza para tu cuenta de Windows e incluye .NET y el instalador offline de WebView2, que se usa si falta el runtime.

- **Audio y video**. Deja marcada la opción de FFmpeg. El asistente descarga 34 MB del proveedor y verifica el paquete y el ejecutable mediante SHA-256.
- **Solo audio**. Puedes desmarcar FFmpeg para omitir la descarga. Para añadir video más adelante, vuelve a ejecutar el instalador y marca esa opción.
- **Video sin conexión**. Descarga antes [ffmpeg-8.1.1-essentials_build.7z](https://github.com/GyanD/codexffmpeg/releases/download/8.1.1/ffmpeg-8.1.1-essentials_build.7z) y colócalo junto al instalador, sin extraerlo ni cambiarle el nombre. Deja marcada la opción de FFmpeg.

Para actualizar, cierra la grabadora y ejecuta el instalador nuevo con la misma cuenta de Windows. El asistente propone la carpeta de instalación anterior. La configuración y las grabaciones se guardan fuera de esa carpeta.

### Grabar y elegir el nombre del archivo

1. Elige el micrófono y la salida por la que escuchas la reunión. La mezcla incluye todos los sonidos que se reproducen en esa salida, incluso al grabar una sola ventana.
2. Elige el modo y pulsa **Grabar**. La app abre en **Solo audio**, que empieza de inmediato. Para los modos de video, elige el contenido y confirma con **Iniciar**. Puedes cancelar la selección con **Esc**.
3. Al grabar video, la ventana principal se minimiza. Puedes mover la barra arrastrando el contador. Si quieres elegir el nombre, restaura la app desde la barra de tareas. Evita colocarla dentro de la zona grabada.
4. Mientras grabas puedes sustituir el nombre sugerido, por ejemplo `Grabacion_2026-12-14_14-30`. La app añade la extensión correspondiente.
5. Para interrumpir el audio o el video, pulsa **Pausar** y espera a que aparezca **En pausa**. La app detiene las fuentes de audio, la captura de pantalla y el contador. Pulsa **Reanudar** para continuar en el mismo archivo. En video también puedes usar la barra flotante. Conserva la ventana o el monitor elegido mientras dure la pausa.
6. Pulsa **Detener** en la barra flotante o en la ventana principal, incluso si estás en pausa. En cuanto se liberen los dispositivos podrás volver a pulsar **Grabar**. El indicador **Procesando** muestra el archivo que se está guardando y cuántos quedan en espera.
7. Cuando aparezca el nombre definitivo, pulsa **Abrir carpeta** junto a ese archivo. El Explorador de Windows se abrirá con la grabación seleccionada.

Las grabaciones se procesan en segundo plano, en el orden en que se detuvieron. Cada una conserva su nombre, formato y carpeta. Si cierras la app, se detiene la captura activa y la ventana espera a que terminen todos los guardados antes de cerrarse.

| Modo de video | Selección | Qué se guarda |
| --- | --- | --- |
| Área | Arrastra un rectángulo dentro de un monitor. | Todo lo que aparezca en esas coordenadas, incluidas otras ventanas y notificaciones. |
| Ventana | Elige una ventana visible de la lista. | La ventana elegida, aunque la muevas. Mantenla abierta y sin minimizar. El tamaño inicial del video se conserva, por lo que agrandar la ventana puede dejar parte del contenido fuera. |
| Pantalla completa | Haz clic en un monitor. | Todo lo que aparezca en ese monitor. |

Graba únicamente contenido autorizado. Una aplicación o un escritorio remoto pueden impedir la captura. Haz una prueba corta antes de una reunión importante y verifica tanto la imagen como las dos voces.

Si dejas el campo vacío o el nombre contiene caracteres inválidos, la app usa el nombre predeterminado. Si el nombre ya existe, agrega un sufijo como `_2` o `_3` para conservar las grabaciones anteriores.

En **Archivo → Configuración** se guardan por separado el formato de solo audio y el de video. Escribe una ruta completa o usa **Examinar** para cambiar la carpeta inicial `C:\Temp\Gravaciones`. Los cambios se aplican a las grabaciones nuevas y se conservan al cerrar la app.

| Formato | Imagen | Audio |
| --- | --- | --- |
| Solo audio | Sin video | FLAC sin pérdida por defecto o WAV |
| MKV predeterminado | VP9 RGB sin pérdida a 15 FPS y una pista H.264 para Media Player | FLAC estéreo a 48 kHz |
| MP4 | H.264 a 30 FPS con compresión con pérdida. Se añade un píxel de margen si el ancho o el alto es impar. | AAC estéreo a 128 kb/s |

Desde la versión 0.2.1, cada MKV tiene dos pistas de imagen sincronizadas en un mismo archivo. [Media Foundation reproduce la primera pista de video de MKV](https://learn.microsoft.com/en-us/windows/win32/medfound/mkv-support). La primera usa H.264 con compresión con pérdida para evitar la pantalla verde que puede aparecer con VP9 RGB en Windows. La segunda, **Original sin pérdida (RGB)**, está marcada como predeterminada para VLC. Puedes seleccionarla manualmente en **Video → Video Track**. Conserva los píxeles RGB de 8 bits a la resolución de captura. Ambas comparten la mezcla FLAC. El perfil MP4 sigue usando una sola pista de video.

La pista compatible añade procesamiento y espacio en disco. El tamaño varía con el contenido y puede crecer considerablemente si hay mucho movimiento. La actualización se aplica a las grabaciones nuevas y no altera los archivos existentes.

Al detener, la app combina el video y la mezcla sin volver a codificar la imagen. Reserva espacio para el video temporal y el archivo final en la carpeta de destino, además de la mezcla y hasta unos 2,1 GB para las pistas WAV en la carpeta temporal de Windows. Si falla la unión, revisa el aviso con los archivos de recuperación. Si falla la captura de video, se intenta conservar el audio disponible.

**El límite es de dos horas de grabación efectiva por sesión**. El tiempo en pausa se excluye del archivo y del límite. Al alcanzarlo, la captura se detiene automáticamente y comienza el guardado.

### Ejecutar desde el código

La interfaz usa Windows Forms y Blazor Hybrid sobre .NET 10. El motor usa WASAPI mediante NAudio y Windows Graphics Capture mediante FFmpeg.

Con el SDK de .NET 10 y el runtime Microsoft Edge WebView2 instalados, abre PowerShell en la raíz del proyecto. Para probar el video desde el código instala FFmpeg 8.1.1 con `gfxcapture`, `libvpx-vp9` y `libx264` en el PATH.

```powershell
dotnet run --project alternativas/blazor-hybrid
```

## Diagnóstico de video

Con `ffmpeg` y `ffprobe` en el PATH, ejecuta la prueba desde una sesión gráfica de Windows.

```powershell
dotnet run --project prueba-video -c Release
```

La prueba captura solo una ventana propia de 641 × 361 píxeles y mezcla dos tonos sintéticos. Comprueba la detención durante la pausa, las reanudaciones, el tiempo activo, el color antes y después de la pausa en cada pista, la integridad del audio de MKV y la recuperación ante un error de guardado. También verifica que los dispositivos se liberen mientras hay un guardado pendiente y que dos grabaciones con el mismo nombre se conserven en orden. No usa el micrófono ni captura la salida de Windows.

## Consola de diagnóstico de audio

`prueba-consola` usa el mismo motor que la app. Permite comprobar qué dispositivos detecta Windows y escuchar cada fuente por separado cuando falta una voz o hay problemas de sincronía.

Para listar los dispositivos sin grabar, ejecuta este comando desde la raíz del proyecto.

```powershell
dotnet run --project prueba-consola -- --list
```

Para grabar una prueba desde PowerShell, usa el siguiente comando.

```powershell
dotnet run --project prueba-consola
```

1. Conecta tu diadema y abre Horizon con la configuración que usas normalmente.
2. Selecciona el número del micrófono de la diadema y el de la salida por la que escuchas Horizon.
3. Pulsa **Enter** para grabar. Para una comprobación rápida, reproduce una grabación de prueba dentro de Horizon y di una frase mientras suena.
4. Pulsa **Enter** o **Ctrl+C** para detener la grabación. La consola muestra las rutas de `microfono.wav`, `salida.wav` y `reunion.wav` cuando termina de guardarlos.
5. Escucha `reunion.wav`. Tu voz debe quedar al centro y las otras voces conservar su posición estéreo. Si falta alguna voz, escucha las pistas separadas para identificar la fuente.

Los WAV se guardan en una carpeta por sesión dentro de `%LOCALAPPDATA%\GrabadoraWindows\grabaciones` y usan PCM de 16 bits a 48 kHz. El micrófono se guarda en mono. La salida y la mezcla se guardan en estéreo. La mezcla aplica una ganancia fija del 45 % a cada fuente para dejar margen cuando coinciden. La grabación usa un reloj común y rellena los silencios, con una aproximación cuando el controlador no proporciona marcas de tiempo fiables.

Para validar la mezcla, graba una llamada autorizada de 10 a 15 minutos. Alterna frases al inicio y al final e incluye unos segundos en que ambos hablen a la vez. En `reunion.wav`, comprueba que se entiendan ambas voces, que las pausas se mantengan y que no se perciban desfase ni distorsión.

## Generar el instalador

Con el SDK de .NET 10 e Inno Setup, ejecuta el siguiente comando en PowerShell desde la raíz del proyecto.

```powershell
.\installer\Build-Installer.ps1
```

El script genera `dist\GrabadoraWindows-Setup-<versión>-x64.exe` y una copia idéntica con el nombre fijo `dist\GrabadoraWindows-Setup-x64.exe`. Descarga y reutiliza el instalador offline de WebView2. El asistente obtiene [FFmpeg 8.1.1 Essentials](https://github.com/GyanD/codexffmpeg/releases/tag/8.1.1) al instalar el componente de video y conserva la licencia, los créditos y los [avisos](installer/Avisos-FFmpeg.txt) en la carpeta `ffmpeg`.

Para elegir la versión local, pasa el número al script con `-Version`.

## Publicar una versión en GitHub

Desde el commit que quieras publicar, crea un tag nuevo con el formato `vX.Y.Z` y súbelo a GitHub. Sustituye `v0.1.2` por la versión que corresponda.

```powershell
git tag v0.1.2
git push origin v0.1.2
```

El [workflow del instalador](https://github.com/foluis/GrabadoraWindows/actions/workflows/release.yml) compila el código del tag con la versión indicada, sube `GrabadoraWindows-Setup-x64.exe` a un borrador y verifica su SHA-256. Después publica el release como **Latest**. El enlace de descarga al inicio del README apunta a ese archivo.

Para probar la compilación sin publicar, abre **Actions → Instalador de Grabadora Windows → Run workflow**. La prueba usa la versión `0.0.0` y muestra el SHA-256 en el resumen de la ejecución.
