<div align="center">

# Workspace

**Tus apps, en su lugar, con un solo atajo.**

[English](README.md) · [Descargar](https://github.com/Tadeuskk/workspace/releases/latest)

<img src="docs/principal-oscuro.png" alt="Workspace en modo oscuro" width="760">

</div>

---

Cada vez que te sentás a estudiar, programar o jugar, abrís las mismas apps y acomodás las mismas ventanas. **Workspace lo hace por vos.** Armás un espacio una vez y después lo abrís con un clic o con un atajo como `Ctrl+Alt+1`: todo se abre a la vez y cada ventana queda donde la querés.

## Lo que hace

- 🚀 **Abre todo junto**: programas, carpetas, páginas web y enlaces como `steam://` o `spotify:`.
- 🪟 **Acomoda cada ventana**: pantalla completa, mitades o cuartos, en el monitor que elijas.
- ⌨️ **Atajos globales** que funcionan con la ventana cerrada, mientras Workspace espera en la bandeja.
- 📄 **Retoma donde lo dejaste**: VS Code vuelve con tu carpeta, el navegador puede recuperar tus pestañas y otras apps abren tu último archivo.
- 🧹 **Libera memoria** cerrando antes las apps que no necesitás (ideal para jugar).
- 🌗 **Se siente parte de Windows**: modo claro y oscuro, tu color de acento, español o inglés.

<div align="center">
<img src="docs/editor-oscuro.png" alt="Editor de un espacio" width="760">
</div>

## Liviano y privado

Workspace pesa 0,2 MB y usa unos **39 MB de memoria** con la ventana abierta y **unos 2 MB** en la bandeja.

No se conecta a internet. Tus espacios se guardan en tu PC, en `%APPDATA%\Workspace\workspaces.json`, y desde Configuración podés exportarlos para pasarlos a otra computadora. Mirá la [política de privacidad](PRIVACY.md#español).

> **¿Vas a importar espacios de otra persona?** Un espacio puede abrir cualquier programa. Workspace te muestra todo lo que va a abrir antes de importarlo, pero importá solo archivos de gente en la que confíes.

## Descargar

Bajalo desde [**Releases**](https://github.com/Tadeuskk/workspace/releases/latest):

| | |
|---|---|
| **`Workspace-Setup-x.y.exe`** | Instalador, con acceso en el menú Inicio y desinstalador. |
| **`Workspace-x.y.exe`** | Portable: un solo archivo, doble clic y listo. |

> El programa no está firmado digitalmente, así que Windows puede mostrar un aviso de SmartScreen: tocá **Más información → Ejecutar de todas formas**. Podés comprobar la descarga con `SHA256SUMS.txt` y `Get-FileHash`.

## Primeros pasos

1. Tocá **Nuevo espacio**.
2. Agregá lo que querés abrir y elegí dónde va cada ventana. La vista previa te muestra cómo va a quedar.
3. Poné un atajo, tocá **Crear** y probalo.

<div align="center">
<img src="docs/principal-claro.png" alt="Workspace en modo claro" width="560">
</div>

## Compilarlo

Está hecho en C# con WPF sobre .NET Framework 4.8.

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup   # opcional, solo para el instalador
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

El script corre primero las pruebas y deja los archivos en `dist\`. Los cambios de cada versión están en [CHANGELOG.md](CHANGELOG.md).

---

<div align="center">

Hecho por **Tadeuskk** · Licencia [MIT](LICENSE)

Si te sirve, dejale una ⭐ al repo: me ayuda un montón.

</div>
