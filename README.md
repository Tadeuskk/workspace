# Workspace Launcher

App de escritorio para Windows 10/11 que prepara tu "espacio de trabajo" con un clic o un atajo de teclado global (por ejemplo `Ctrl+Alt+1`).

Cada espacio puede:

- **Cerrar procesos** que molestan (por ejemplo el navegador antes de jugar).
- **Abrir a la vez** aplicaciones, carpetas, páginas web y enlaces de protocolo (`steam://`, `spotify:`…).
- **Acomodar cada ventana** apenas aparece: pantalla completa, mitades o cuadrantes, en el monitor que elijas.
- **Recordar el último archivo** que usaste en ese espacio (un PDF, un proyecto de código…) y volver a abrirlo con el marcador `{ultimo}` en los argumentos.

La app vive en la bandeja del sistema y puede iniciarse con Windows.

## Instalar

1. Descarga `Workspace Launcher Setup x.y.z.exe` desde la sección **Releases** del repositorio, o compílalo tú (ver abajo).
2. Ábrelo. Se instala solo para tu usuario (no pide permisos de administrador), crea accesos directos en el Escritorio y el menú Inicio y queda en **Configuración > Aplicaciones instaladas**.

Como el instalador no está firmado digitalmente, Windows SmartScreen puede mostrar un aviso: elige **Más información > Ejecutar de todas formas**.

- **Actualizar:** ejecuta el instalador de la versión nueva; reemplaza la anterior y conserva tus espacios.
- **Desinstalar:** desde Configuración > Aplicaciones instaladas. Pregunta si quieres borrar también tus espacios guardados (por defecto se conservan).

Tus espacios se guardan en `%APPDATA%\Workspace Launcher\workspaces.json` (botón **Archivo de datos** en la app).

## Uso rápido

1. **Nuevo espacio** → ponle nombre, icono, color y un atajo opcional.
2. **Agregar elemento** → elige el tipo (aplicación, carpeta, URL o juego/URI), la ruta y dónde ubicar la ventana. Hay ejemplos listos en cada tipo.
3. Pulsa la tarjeta del espacio o su atajo. Mientras se activa, cada elemento muestra su estado; puedes pulsar **Ya abrió** para dejar de esperar una ventana o **Cancelar**.

### Recordar el último archivo

En un elemento de tipo aplicación marca **Recordar el último archivo usado en este espacio**, indica las extensiones (por ejemplo `pdf`) y usa `{ultimo}` en los argumentos:

- VS Code: `Code.exe` con argumentos `{ultimo}` y extensiones de código.
- PDF en Edge: `msedge.exe` con argumentos `--new-window {ultimo}` y extensión `pdf`.

Al activar el espacio se busca, en la lista de archivos **Recientes** de Windows, el último archivo de esos tipos abierto desde la activación anterior.

## Compilar desde el código

Requisitos: Windows 10/11 y [Node.js](https://nodejs.org) 22 o superior.

```bash
npm install        # instala dependencias
npm start          # abre la app en modo desarrollo
npm run dist       # crea el instalador en dist/
```

`npm run pack` genera solo la carpeta de la app sin instalador (`dist/win-unpacked`), útil para probar.

## Cómo está hecho

| Parte | Archivo | Qué hace |
|---|---|---|
| Proceso principal | `main.js` | Datos, atajos globales, bandeja, activación en paralelo, recordar archivos |
| Puente seguro | `preload.js` | Expone a la interfaz solo las funciones necesarias |
| Interfaz | `src/` | HTML, CSS y JavaScript sin frameworks, estilo Windows 11 oscuro |
| Motor de ventanas | `engine/worker.ps1` | Proceso PowerShell residente que usa `user32.dll` y `dwmapi.dll` para listar y mover ventanas; se comunica por líneas JSON |
| Instalador | `build/installer.nsh` | Personaliza el instalador NSIS de electron-builder |

Tecnologías: Electron, Node.js, PowerShell + Win32 API, NSIS (electron-builder).

## Limitaciones

- Si una app se abre dentro de una ventana que ya existía, no hay ventana nueva que acomodar (para URL/URI aparece un aviso; usa **Ya abrió**).
- Windows no permite mover ventanas de programas ejecutados como administrador, salvo que Workspace Launcher también lo esté.
- Algunos atajos están reservados por Windows u otras apps; la app avisa cuando no puede registrarlos.

## Versiones

Ver [CHANGELOG.md](CHANGELOG.md).

## Licencia

[MIT](LICENSE) © 2026 Tadeo Roldán
