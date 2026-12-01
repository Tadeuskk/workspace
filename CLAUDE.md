# Guía del proyecto para Claude Code

Workspace Launcher: app de escritorio para Windows en C#/.NET 10 + WPF, en español.

## Compilar y probar
- Probar: `dotnet run --project src\WorkspaceLauncher`
- Instalador: `powershell -ExecutionPolicy Bypass -File .\build.ps1` (necesita Inno Setup 6). Sale en `dist\`.
- Antes de decir que algo está listo: compilar sin errores, abrir la app y activar un espacio de prueba con Bloc de notas y Calculadora.

## Reglas
- Responder en español, en lenguaje simple (el dueño está aprendiendo).
- Los datos del usuario están en `%APPDATA%\Workspace Launcher\workspaces.json`. Nunca borrarlos ni romper su formato. Si el formato cambia, migrar automáticamente y subir la versión mayor.
- Versión en `<Version>` del `.csproj`: cambio chico → x.y.Z; función nueva → x.Y.0; reescritura o cambio de formato → X.0.0. Actualizar `CHANGELOG.md` y crear la etiqueta git `vX.Y.Z`.
- Nada personal en el código ni en el repositorio: sin correos, teléfonos, nombres completos, rutas con el nombre de usuario de Windows, tokens ni el `workspaces.json` real. Revisarlo antes de cada commit y push.
- Pedir confirmación antes de hacer push, borrar archivos o instalar programas.
