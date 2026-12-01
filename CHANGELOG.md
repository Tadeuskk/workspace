# Cambios

Formato de versiones: cambio chico → `x.y.Z`, función nueva → `x.Y.0`, reescritura o cambio de formato de datos → `X.0.0`.

## 2.0.0
- Reescritura completa en C#/.NET 10 con WPF (antes Electron): menos memoria y la API de Windows se llama directamente, sin PowerShell.
- Instalador con Inno Setup: instalación por usuario, desinstalador registrado en Windows que pregunta si borrar los espacios guardados.
- Conserva el archivo `workspaces.json` de la versión 1.

## 1.x
- Versión en Electron: espacios con apps, carpetas, URLs y URIs, disposición de ventanas, atajos globales, activación en paralelo con «Ya abrió» y «Cancelar», y recordar el último archivo usado.
