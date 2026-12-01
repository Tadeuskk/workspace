# Guía del proyecto para Claude Code

Workspace: app de escritorio para Windows en C# + WPF sobre .NET Framework 4.8 (incluido en Windows 10/11), en español.
Objetivo: que quien la descarga no tenga que instalar nada extra, que el programa pese menos de 100 MB y que use menos de 100 MB de RAM. No volver a .NET moderno ni agregar dependencias pesadas sin medir antes.

## Compilar y probar
- Probar: `dotnet run --project src\Workspace`
- Pruebas automáticas: `dotnet test` (proyecto `tests\Workspace.Tests`). Las advertencias cuentan como errores.
- Probar sin tocar los espacios reales (solo en Debug): `$env:WORKSPACE_DATA_DIR = '<carpeta temporal>'` antes de abrir la app.
- Versión portable e instalador: `powershell -ExecutionPolicy Bypass -File .\build.ps1` (primero corre las pruebas; el instalador necesita Inno Setup 6; sin él se genera solo la portable). Salen en `dist\` junto con `SHA256SUMS.txt`.
- Antes de decir que algo está listo: `dotnet test` sin fallos, abrir la app y activar un espacio de prueba con Bloc de notas y Calculadora.
- Si la terminal está elevada, la app también lo estará y preguntará antes de activar (es a propósito).

## Reglas
- Responder en español, en lenguaje simple (el dueño está aprendiendo).
- Los datos del usuario están en `%APPDATA%\Workspace\workspaces.json` (antes estaban en otra carpeta; la app los mueve sola al abrir). Nunca borrarlos ni romper su formato. Si el formato cambia, migrar automáticamente y subir la versión mayor.
- El JSON se lee y escribe con `Json.cs` + `Store.ToJson/FromJson` (sin System.Text.Json). Un campo nuevo va en los dos lados y en `StoreTests`. Si `Store.ReadOnly` es true, no se guarda nada (archivo en uso o de una versión más nueva).
- Errores: registrar con `Log.Error("Clase.Método", e)` (queda en `%APPDATA%\Workspace\workspace.log`) y mostrar al usuario `Launch.Friendly(e)`, nunca `ex.Message`.
- Seguridad: nada se ejecuta sin verse en el editor; `Launch.Validate` se aplica también al abrir; esquemas bloqueados en `Launch.BlockedSchemes` y procesos protegidos en `Launch.ProtectedProcesses`. Nunca sugerir ejecutar la app como administrador.
- Versión en `<Version>` del `.csproj` (siempre con tres números): cambio chico → x.y.Z; función nueva → x.Y.0; reescritura o cambio de formato → X.0.0. Actualizar `CHANGELOG.md` y crear la etiqueta git.
- Al mostrar la versión (app, CHANGELOG, instalador, etiqueta git, Release) el tercer número solo va si no es 0: `2.1`, `2.1.3`, `3.0`. La etiqueta es `v2.1`, `v2.1.3`, etc.
- Idiomas: todo texto visible se escribe en español y pasa por `Loc.T("...")` / `Loc.F("...", ...)` en C# o `{local:T '...'}` en XAML. Cada texto nuevo lleva su traducción al inglés en `Strings.cs` (la prueba `LocTests` falla si falta una o si sobra una que ya no se usa).
- Estilo: inspirado en Configuración de Windows 11 (Fluent): acento de Windows, esquinas de 4 px en controles y 8 px en tarjetas, filas de configuración con interruptores, íconos de Segoe Fluent Icons.
- Colores: en XAML siempre `{DynamicResource XxxBrush}` (nunca colores fijos ni StaticResource), con sus valores oscuro/claro en `Theme.cs`. Así funcionan los dos temas.
- Nada personal en el código ni en el repositorio: sin correos, teléfonos, nombres completos, rutas con el nombre de usuario de Windows, tokens ni el `workspaces.json` real. Revisarlo antes de cada commit y push.
- Pedir confirmación antes de hacer push, borrar archivos o instalar programas.
