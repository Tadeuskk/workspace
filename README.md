<div align="center">

# Workspace

**Tus apps, en su lugar, con un solo atajo.**

[English](README.en.md) · [Descargar](https://github.com/Tadeuskk/workspace/releases/latest)

<img src="docs/principal-oscuro.png" alt="Workspace en modo oscuro" width="760">

</div>

---

¿Te pasa que cada vez que te sentás a estudiar, programar o jugar repetís el mismo ritual? Abrir el editor, buscar el PDF, acomodar el navegador a un costado, cerrar Chrome porque se come la RAM…

**Workspace lo hace por vos.** Armás tus espacios una vez y después los abrís con un clic o con un atajo como `Ctrl+Alt+1`. Todo aparece a la vez y cada ventana cae justo donde la querés.

## Lo que hace

- 🚀 **Abre todo junto**: programas, carpetas, páginas web y enlaces como `steam://` o `spotify:`.
- 🪟 **Acomoda cada ventana**: pantalla completa, mitades o cuartos, en el monitor que elijas y sin tapar la barra de tareas.
- ⌨️ **Atajos globales**: funcionan aunque la ventana esté cerrada. Workspace espera tranquilo en la bandeja.
- 📄 **Recuerda tu último archivo**: por ejemplo, abre VS Code con el último código que tocaste y Edge con el último PDF.
- 🧹 **Libera memoria**: si querés, cierra antes los programas que molestan (ideal para jugar).
- 🌗 **Se siente parte de Windows**: modo claro y oscuro, tu color de acento, y español o inglés. Por defecto sigue lo que uses en Windows.

<div align="center">
<img src="docs/editor-oscuro.png" alt="Editor de un espacio" width="760">
</div>

## Liviano de verdad

Workspace pesa **1,4 MB** y usa unos **40 MB de RAM** con la ventana abierta (y casi nada cuando queda en la bandeja). No necesitás instalar nada extra: funciona con lo que ya trae Windows 10 y 11.

Tampoco se conecta a internet ni junta datos. Tus espacios quedan guardados en tu PC, en `%APPDATA%\Workspace\workspaces.json`, y desde Configuración podés exportarlos para pasarlos a otra computadora.

## Descargar

En [**Releases**](https://github.com/Tadeuskk/workspace/releases/latest) hay dos opciones:

| | |
|---|---|
| **`Workspace-Setup-x.y.exe`** | Instalador. Te deja elegir idioma, crea el acceso en el menú Inicio y se desinstala desde *Configuración → Aplicaciones*. |
| **`Workspace-x.y.exe`** | Portable. Un solo archivo: doble clic y listo. |

> Como el programa no está firmado digitalmente, Windows puede mostrar un aviso de SmartScreen. Tocá **Más información → Ejecutar de todas formas**.

## En 30 segundos

1. Abrí Workspace y tocá **Nuevo espacio**.
2. Agregá lo que querés abrir y elegí dónde va cada ventana (la vista previa te muestra cómo va a quedar).
3. Poné un atajo, tocá **Crear**… y probalo.

<div align="center">
<img src="docs/principal-claro.png" alt="Workspace en modo claro" width="560">
</div>

## Para curiosos

Está hecho en C# con WPF sobre .NET Framework 4.8, y mueve las ventanas hablando directo con la API de Windows. Si querés compilarlo:

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup   # opcional, solo para el instalador
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Los archivos quedan en `dist\`. Los cambios de cada versión están en [CHANGELOG.md](CHANGELOG.md).

## Firma de código (Code signing policy)

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- Autor, revisor y quien aprueba cada firma: [Tadeuskk](https://github.com/Tadeuskk)
- Los archivos que se firman se compilan automáticamente desde este repositorio con [GitHub Actions](.github/workflows/build.yml).

**Privacidad:** este programa no envía información a ningún otro sistema conectado a la red, salvo que la persona que lo usa lo pida (por ejemplo, al abrir un enlace que agregó a un espacio).

---

<div align="center">

Hecho por **Tadeuskk** · Licencia [MIT](LICENSE)

Si te sirve, dejale una ⭐ al repo: me ayuda un montón.

</div>
