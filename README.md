# Grabadora Windows

**[Descargar la última versión de Grabadora Windows para Windows 11 x64](https://github.com/foluis/GrabadoraWindows/releases/latest/download/GrabadoraWindows-Setup-x64.exe)**

Aplicación de escritorio para grabar reuniones bajo demanda. Captura al mismo tiempo un micrófono y el audio que Windows reproduce en la salida seleccionada, y guarda una sola mezcla en el equipo. La interfaz usa Windows Forms y Blazor Hybrid sobre .NET 10. El motor `captura-dotnet` usa WASAPI mediante NAudio.

## App de escritorio

### Instalar o actualizar

Ejecuta el archivo descargado `GrabadoraWindows-Setup-x64.exe` y abre **Grabadora Windows** desde **Start**. El asistente instala la app para la cuenta de Windows que lo ejecuta e incluye .NET y el instalador offline x64 de WebView2, que se usa si falta el runtime.

Para actualizar, cierra la grabadora y ejecuta el instalador nuevo con la misma cuenta de Windows. El asistente propone la carpeta de instalación anterior. La configuración y las grabaciones se guardan fuera de esa carpeta.

El 14 de diciembre de 2026 se confirmó la instalación en un segundo PC. En esa prueba se generó y reprodujo el archivo `reunion_2026-12-14_10-03-34-946.flac`.

### Grabar y elegir el nombre del archivo

1. Elige el micrófono y la salida por la que escuchas la reunión.
2. Pulsa **Grabar**. El campo **Nombre de la grabación** muestra un nombre basado en la fecha y hora de inicio, por ejemplo `Grabacion_2026-12-14_14-30`.
3. Mientras grabas, puedes reemplazar el nombre completo. La app añade la extensión `.flac` o `.wav` según tu configuración.
4. Pulsa **Detener**. La app guarda la mezcla y muestra el nombre final del archivo. Pulsa **Abrir carpeta** para localizarlo en File Explorer.

Si dejas el campo vacío o el nombre contiene caracteres inválidos, la app usa el nombre predeterminado. Si el nombre ya existe, agrega un sufijo como `_2` o `_3` para conservar las grabaciones anteriores.

En **Archivo → Configuración**, elige **FLAC (sin pérdida)** o **WAV**. FLAC es el formato predeterminado y usa el codificador local de Windows. Escribe una ruta completa o usa **Examinar** para cambiar la carpeta inicial `C:\Temp\Gravaciones`. Los cambios se aplican a las grabaciones nuevas y se conservan al cerrar la app.

**El límite es de dos horas por sesión**, tanto en la app de escritorio como en la consola de diagnóstico. Al alcanzarlo, la captura se detiene automáticamente y comienza el guardado de la mezcla.

### Ejecutar desde el código

Con el SDK de .NET 10 y el runtime Microsoft Edge WebView2 instalados, abre PowerShell en la raíz del proyecto y ejecuta el siguiente comando.

```powershell
dotnet run --project alternativas/blazor-hybrid
```

## Consola de diagnóstico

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

El script genera `dist\GrabadoraWindows-Setup-<versión>-x64.exe` y una copia idéntica con el nombre fijo `dist\GrabadoraWindows-Setup-x64.exe`. Descarga el instalador offline de WebView2 al construir el paquete y reutiliza la copia local en compilaciones posteriores.

Para elegir la versión local, pasa el número al script con `-Version`.

## Publicar una versión en GitHub

Desde el commit que quieras publicar, crea un tag nuevo con el formato `vX.Y.Z` y súbelo a GitHub. Sustituye `v0.1.2` por la versión que corresponda.

```powershell
git tag v0.1.2
git push origin v0.1.2
```

El [workflow del instalador](https://github.com/foluis/GrabadoraWindows/actions/workflows/release.yml) compila el código del tag con la versión indicada, sube `GrabadoraWindows-Setup-x64.exe` a un borrador y verifica su SHA-256. Después publica el release como **Latest**. El enlace de descarga al inicio del README apunta a ese archivo.

Para probar la compilación sin publicar, abre **Actions → Instalador de Grabadora Windows → Run workflow**. La prueba usa la versión `0.0.0` y muestra el SHA-256 en el resumen de la ejecución.
