# Cambios

Formato de versiones: cambio chico → `x.y.Z`, función nueva → `x.Y.0`, reescritura o cambio de formato de datos → `X.0.0`.

## 2.4
El formato de `workspaces.json` no cambia: la 2.4 lee y escribe el mismo archivo que la 2.3.

**Diseño renovado**
- Se rediseñó la tarjeta para crear un espacio: ahora se ve como las demás, con un círculo «+» del color de Windows.
- Las tarjetas de los espacios ya no tienen la franja de color a la izquierda. El color del espacio sigue en su ícono y en «Activar».
- La vista previa de cada espacio muestra una barra de tareas como la de Windows 11, con un ícono por cada app que abre.
- Al presionar una tarjeta, se achica un poco para que se note el clic.
- Los interruptores de Configuración se deslizan en lugar de saltar.
- Pasar del modo oscuro al claro (o al revés) ahora es un cambio suave.
- Los avisos y la ventana de progreso aparecen y desaparecen con un fundido, y su texto se ve más nítido.
- Se ajustaron detalles: los botones con ícono quedan mejor equilibrados y los nombres de «Posición de la ventana» ya no se cortan.

**Más cómodo de usar**
- La ventana de progreso ya no aparece cuando todo se abre bien. Aparece solo si algo falla, o si una app tarda más de 4 segundos (para poder cancelar o dejar de esperarla).
- El botón «atrás» del mouse vuelve del editor o de Configuración a la pantalla principal.
- Al moverte con la tecla Tab, un borde marca claramente en qué botón o control estás.

Si en Windows están desactivadas las animaciones, todos estos cambios se ven al instante.

## 2.3
El formato de `workspaces.json` no cambia: la 2.3 lee y escribe el mismo archivo que la 2.2 (solo agrega `"restoreTabs": true` en las URL que usan la opción nueva; la 2.2 lo ignora).

**Retomar donde lo dejaste**
- VS Code ya no pierde tu carpeta: antes se le pasaba un «último archivo» sacado de Recientes de Windows (que muchas veces ni siquiera era el que estabas usando), y al recibir un archivo VS Code abría solo ese, sin la carpeta, y además olvidaba la sesión anterior. Ahora se abre sin archivo y recupera solo la carpeta y los archivos que tenías abiertos. Si ya estaba abierto, se usa esa ventana en lugar de abrir otra vacía. Vale también para VS Code Insiders y VSCodium. El `{ultimo}` que quedaba en sus argumentos se quita solo al abrir la app, así el apartado «Argumentos» ya no aparece si no tiene nada más.
- Nueva opción en los elementos «URL web»: **Recuperar las pestañas de la última vez**. Si el navegador está cerrado, se abren las pestañas que tenías al cerrarlo (aunque el navegador esté configurado para abrir una pestaña nueva al iniciar) en lugar de la dirección, así no se acumula una copia en cada activación. Si ya está abierto, se abre la dirección como siempre. Funciona con Edge, Chrome y Brave (Firefox no lo permite).

## 2.2
El formato de `workspaces.json` no cambia: la 2.2 lee y escribe el mismo archivo que la 2.1.

**Tus datos, más protegidos**
- Si `workspaces.json` está en uso un momento al arrancar (antivirus, OneDrive, inicio de Windows), ya no se reemplaza por el ejemplo: se reintenta y, si sigue sin poder leerse, la app avisa y no guarda nada hasta volver a abrirla.
- Si el archivo de verdad está dañado, se guarda una copia con fecha (`workspaces.json.corrupto-AAAAMMDD-HHMMSS`), nunca encima de una anterior, y la app avisa dónde quedó.
- Cada vez que se guarda queda una copia de la versión anterior (`workspaces.json.bak`), y el archivo se escribe de forma segura aunque se corte la luz.
- Si el archivo lo guardó una versión más nueva de Workspace, se usa sin sobrescribirlo.
- La carpeta de la versión anterior ya no se borra nunca: si tenía espacios distintos, se guarda dentro de `%APPDATA%\Workspace\version-anterior-…` y se avisa.
- Si un espacio usa un monitor que hoy no está conectado (por ejemplo, la notebook sin el dock), conserva su elección y se muestra como «Pantalla no conectada». Los monitores se reconocen aunque cambie su orden al reiniciar, y la lista se actualiza al conectar o desconectar uno.

**Seguridad**
- Los argumentos de cada app vuelven a verse en el editor («+ Argumentos»): nunca se ejecuta nada que no se vea.
- Al importar espacios se muestra todo lo que van a abrir y cerrar antes de agregarlos.
- Los enlaces peligrosos (`file:`, `ms-msdt:`, `search-ms:`…) ya no se abren como «Juego / URI».
- «Cerrar programas antes de empezar» nunca cierra programas de Windows (como `explorer.exe`) ni el antivirus.
- Si Workspace se ejecuta como administrador, pregunta antes de activar un espacio y muestra lo que va a abrir. Ya no recomienda ejecutarlo como administrador.

**Funciona mejor**
- Los programas a cerrar primero reciben el pedido de cerrarse (como al tocar la X) y solo si en 3 segundos siguen abiertos se cierran a la fuerza.
- Al cerrar un programa con sus procesos hijos, ya no se puede cerrar por error otro programa que heredó un número de proceso viejo.
- Ya no acomoda ventanas de programas que ya estaban abiertos (por ejemplo, un chat que aparece justo en ese momento). Las apps de la Tienda, como la Calculadora, se siguen acomodando.
- Los programas que abre Workspace ven los cambios de variables de entorno (por ejemplo, si instalas algo que se agrega al PATH) sin tener que reiniciar Workspace.
- Las rutas se comprueban en segundo plano: una carpeta de red apagada ya no congela la ventana mientras escribes.
- Activar desde la bandeja ya no rehace el menú mientras se está usando, y los atajos solo se vuelven a registrar cuando cambian.
- Con la app en la bandeja, avisos como «ya hay un espacio activándose» aparecen como globo de la bandeja.
- El menú del ícono de la bandeja es más angosto: mide lo justo para el texto, sin espacios vacíos a los lados.
- La tarjeta de cada espacio cuenta solo los programas que de verdad se cierran, y el progreso muestra cuáles se cerraron aunque haya avisos.
- Los mensajes de error están siempre en el idioma de la app y sin textos técnicos.
- Los errores quedan en un registro local (`%APPDATA%\Workspace\workspace.log`) para poder ver qué pasó. Nunca se envía a ningún lado.

**Programa e instalador**
- El programa pasa de 1,4 MB a 0,2 MB: ya no usa System.Text.Json (7 DLL que se cargaban desde memoria, algo que los antivirus miran con sospecha).
- El inicio con Windows solo se escribe en el registro cuando cambia, no en cada arranque.
- El instalador pide a la app que guarde y se cierre (ya no usa `taskkill`, que también cerraba cualquier otro programa llamado `Workspace.exe`).
- Al actualizar se propone la carpeta donde ya estaba instalada, para no dejar dos copias.
- El idioma del instalador se guarda en `HKCU\Software\Tadeuskk\Workspace` (la clave vieja sin autor podía ser de otro programa).
- Junto a los archivos se genera `SHA256SUMS.txt` para comprobar que la descarga no fue modificada.

**Para quien desarrolla**
- 68 pruebas automáticas (`dotnet test`): datos, seguridad, atajos, posiciones, procesos, motor de activación y traducciones.
- GitHub compila y prueba cada cambio; con una etiqueta de versión crea un borrador de Release.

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
