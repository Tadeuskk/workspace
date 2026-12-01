# Cambios

Formato de versiones: cambio chico → `x.y.Z`, función nueva → `x.Y.0`, reescritura o cambio de formato de datos → `X.0.0`.

## 2.1
- Los espacios ahora se guardan en `%APPDATA%\Workspace`. Al abrir la app, los de la carpeta anterior se mueven solos; no se pierde nada.
- El instalador instala en `...\Programs\Workspace` y, al actualizar, borra la carpeta del programa de la versión anterior (los espacios no se tocan).
- Al instalar por primera vez hay un solo espacio de ejemplo, con cosas que trae cualquier Windows (Documentos y Bloc de notas), en lugar de ejemplos con programas que quizá no tengas.
- El enlace a GitHub ahora es github.com/Tadeuskk/workspace.
- Estilo nuevo inspirado en Configuración de Windows 11: usa el color de acento de Windows, interruptores en la configuración, esquinas y tipografía como las del sistema. En modo claro las tarjetas de los espacios son gris claro.
- Editor más legible: cada campo tiene su etiqueta, se quitó «Argumentos» y «Activar ahora» está debajo de la vista previa.
- El instalador siempre deja elegir la carpeta de instalación.
- Al salir desde la bandeja con cambios sin guardar en el editor, se pregunta antes de cerrar.
- El programa ahora se llama **Workspace** (antes *Workspace Launcher*). Al actualizar se reemplazan el acceso directo y el inicio con Windows; los espacios se conservan.
- El editor trabaja sobre una copia: los cambios se aplican con el botón **Guardar cambios** (arriba a la derecha). Si sales sin guardar, pregunta qué hacer. Arriba se muestra solo el nombre, y se actualiza mientras lo escribes.
- Al crear un espacio nuevo, el botón dice **Crear** (sin «Eliminar» ni «Activar ahora») y «Volver» lo descarta sin preguntar.
- **Modo claro y oscuro**: botón junto a minimizar (barra de título propia) y opción en Configuración. Por defecto sigue al tema de Windows, también en vivo.
- **Español e inglés**: se cambia en vivo desde Configuración. Por defecto usa el idioma elegido en el instalador o, si no, el de Windows. El instalador pregunta el idioma.
- Selector de color propio de la app (cuadro de tono/brillo, barra de colores y código hexadecimal) para elegir cualquier color.
- Activar un espacio con un atajo o desde la bandeja ya no muestra la ventana de progreso: solo aparece si algo no se abrió o no se acomodó bien.
- Nueva pantalla de **Configuración** (tuerca en lugar de la casilla «Iniciar con Windows»): apariencia e idioma, iniciar con Windows, seguir en la bandeja al cerrar, avisos al terminar una activación, exportar/importar espacios, salir del programa y créditos.
- Los textos largos de los campos ya no se cortan con la ventana angosta (pasan a otra línea) y el nombre de cada elemento ya no desaparece.
- Mucho más liviana: usa .NET Framework 4.8, que ya viene con Windows 10 y 11, así que no hay que instalar nada. El programa pasa de 67 MB a 1,4 MB y el instalador de 65 MB a 2,4 MB.
- Mucho menos RAM: unos 40 MB con la ventana abierta y 2-3 MB en la bandeja (antes más de 200 MB). Dibuja sin la tarjeta gráfica y devuelve la memoria ociosa al quedar en la bandeja.
- Nueva versión portable (`Workspace-x.y.exe`): un solo archivo que se abre sin instalar.
- Espacios de ejemplo para quien instala por primera vez: «Estudio» y «Modo Gaming».
- Los iconos quedan centrados en su recuadro (el de Modo Gaming se veía bajo) y las casillas marcadas tienen la marca centrada y sin rendijas en las esquinas.
- La versión se muestra centrada abajo como «Workspace 2.1» y acompaña a la ventana al cambiar su tamaño (el tercer número solo aparece si no es 0).
- Se quitó el botón «Archivo de datos».
- La app ya no puede acomodar su propia ventana por error durante una activación.

## 2.0.0
- Reescritura completa en C#/.NET 10 con WPF (antes Electron): menos memoria y la API de Windows se llama directamente, sin PowerShell.
- Instalador con Inno Setup: instalación por usuario, desinstalador registrado en Windows que pregunta si borrar los espacios guardados.
- Conserva el archivo `workspaces.json` de la versión 1.

## 1.x
- Versión en Electron: espacios con apps, carpetas, URLs y URIs, disposición de ventanas, atajos globales, activación en paralelo con «Ya abrió» y «Cancelar», y recordar el último archivo usado.
