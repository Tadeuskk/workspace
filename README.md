# Workspace Launcher

App de escritorio para Windows 10/11 que activa **espacios de trabajo** con un clic o un atajo de teclado global (por ejemplo `Ctrl+Alt+1`). Al activar un espacio:

1. Cierra los procesos que molestan (opcional), para liberar memoria.
2. Abre **todo a la vez**: apps (`.exe` o accesos directos), carpetas, páginas web y URIs como `steam://` o `spotify:`.
3. Acomoda cada ventana en su lugar apenas aparece: pantalla completa, mitades o cuadrantes, sobre el área útil del monitor elegido (sin la barra de tareas).

También puede **recordar el último archivo** usado en cada espacio. Por ejemplo, un espacio de programación que abre VS Code a la izquierda con el último archivo de código y Edge a la derecha con el último PDF.

## Características

- Tarjetas grandes para activar cada espacio y editor con vista previa en un mini monitor.
- Botones **Ya abrió** y **Cancelar** durante la activación.
- Atajos globales que funcionan aunque la ventana esté cerrada (la app queda en la bandeja del sistema).
- Opción de iniciar con Windows.
- Configuración guardada automáticamente en `%APPDATA%\Workspace Launcher\workspaces.json`.

## Instalación

Descarga `WorkspaceLauncher-Setup-x.y.z.exe` desde la sección *Releases* y ejecútalo. Se instala solo para tu usuario (no pide administrador) y aparece en *Configuración → Aplicaciones instaladas*, desde donde se puede desinstalar. Al desinstalar pregunta si quieres conservar tus espacios.

## Compilar desde el código

Requisitos: [.NET 10 SDK](https://dotnet.microsoft.com/) e [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

El instalador queda en `dist\`. Para probar sin instalar: `dotnet run --project src\WorkspaceLauncher`.

## Tecnología

- **C# / .NET 10 con WPF** para la interfaz.
- **API de Windows** (`user32.dll`, `dwmapi.dll`) llamada directamente desde C# para encontrar, mover y redimensionar ventanas, con soporte de varios monitores y escalado de pantalla (DPI).
- **Inno Setup** para el instalador y el desinstalador.

## Estructura

| Archivo | Qué hace |
|---|---|
| `Engine.cs` | Activa un espacio: abre todo en paralelo y acomoda cada ventana al aparecer. |
| `Win32.cs` | Llamadas a la API de Windows (ventanas, monitores). |
| `Launch.cs` | Valida rutas, abre apps/carpetas/URLs, cierra procesos, lee archivos recientes. |
| `Hotkeys.cs` | Atajos de teclado globales. |
| `Models.cs`, `Store.cs` | Datos de los espacios y guardado en JSON. |
| `MainWindow.xaml`, `ViewModels.cs` | Interfaz. |

## Limitaciones conocidas

- Si una app abre en una ventana que ya existía (por ejemplo, una pestaña en un navegador ya abierto), no hay ventana nueva que acomodar; la app avisa y ofrece **Ya abrió**.
- Windows no permite mover ventanas de programas ejecutados como administrador, salvo que Workspace Launcher también lo sea.
- «Recordar el último archivo» usa la lista de recientes de Windows; un archivo que no queda registrado ahí no se detecta.
- WPF muestra los emojis de los iconos en un solo color.

## Historial

La versión 1 estaba hecha con Electron. La versión 2 es una reescritura en C#/.NET: más liviana y sin intermediarios para mover ventanas. Conserva el mismo archivo de configuración, así que los espacios creados con la versión 1 se mantienen. Ver [CHANGELOG.md](CHANGELOG.md).
