; Personalización del instalador y desinstalador NSIS de Workspace Launcher.

; Instalar siempre en la carpeta de programas del usuario.
; Evita reutilizar una carpeta protegida recordada de una instalación vieja
; (por ejemplo dentro de "Program Files"), donde un usuario normal no puede escribir.
!macro customInit
  StrLen $0 "$LOCALAPPDATA\"
  StrCpy $1 $INSTDIR $0
  ${if} $1 != "$LOCALAPPDATA\"
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\${APP_FILENAME}"
  ${endif}
!macroend

; Si no se puede quitar una versión vieja instalada en otra carpeta, seguir igual:
; la nueva se instala en su lugar y reemplaza accesos directos y registro.
!macro customUnInstallCheck
  ClearErrors
  ${if} $R0 != 0
    DetailPrint "No se pudo quitar la versión anterior (código $R0). Se continúa con la instalación."
  ${endif}
!macroend

; Carpeta de datos del usuario (workspaces.json). Electron usa el nombre del producto.
!define WL_DATA "$APPDATA\Workspace Launcher"

; La pregunta se hace al iniciar el desinstalador: después, el desinstalador de un clic
; trabaja en modo silencioso y un MessageBox ya no se mostraría.
; Solo se pregunta si el usuario no pidió modo silencioso (/S) y no es una actualización.
!macro customUnInit
  Var /GLOBAL wlDeleteData
  StrCpy $wlDeleteData "0"
  ${ifNot} ${isUpdated}
    ${GetParameters} $R0
    ClearErrors
    ${GetOptionsS} $R0 "/S" $R1
    ${if} ${Errors}
      ; El usuario no pidió modo silencioso.
      SetSilent normal
      ${if} ${FileExists} "${WL_DATA}\*.*"
        MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "¿Quieres borrar también tus espacios de trabajo guardados?$\r$\n$\r$\nSi eliges No, se conservan y volverán a aparecer si instalas Workspace Launcher de nuevo." IDNO +2
          StrCpy $wlDeleteData "1"
      ${endif}
      SetSilent silent
    ${endif}
  ${endif}
!macroend

!macro customUnInstall
  ${ifNot} ${isUpdated}
    ; Asegurar que la carpeta de instalación quede borrada (si algo la tenía ocupada un instante)
    SetOutPath $TEMP
    StrCpy $R9 0
    wlRmLoop:
      RMDir /r $INSTDIR
      IfFileExists "$INSTDIR\*.*" 0 wlRmDone
      IntOp $R9 $R9 + 1
      IntCmp $R9 10 wlRmDone
      Sleep 500
      Goto wlRmLoop
    wlRmDone:

    ; Quitar "Iniciar con Windows" (nombre actual y el de versiones viejas)
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Workspace Launcher"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" "Workspace Launcher"
    ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "electron.app.Electron"
    ${UnStrStr} $1 $0 "Workspace Launcher.exe"
    ${if} $1 != ""
      DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "electron.app.Electron"
      DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" "electron.app.Electron"
    ${endif}

    ; Datos del usuario: se borran solo si respondió Sí (por defecto se conservan)
    ${if} ${FileExists} "${WL_DATA}\*.*"
      StrCmp $wlDeleteData "1" wlDeleteData
        ; Conservar solo workspaces.json (y sus copias); borrar cachés de la app
        FindFirst $R1 $R2 "${WL_DATA}\*"
        wlLoop:
          StrCmp $R2 "" wlDone
          StrCmp $R2 "." wlNext
          StrCmp $R2 ".." wlNext
          StrCpy $R3 $R2 15
          StrCmp $R3 "workspaces.json" wlNext
          ${if} ${FileExists} "${WL_DATA}\$R2\*.*"
            RMDir /r "${WL_DATA}\$R2"
          ${else}
            Delete "${WL_DATA}\$R2"
          ${endif}
        wlNext:
          FindNext $R1 $R2
          Goto wlLoop
        wlDone:
        FindClose $R1
        Goto wlEnd
      wlDeleteData:
        RMDir /r "${WL_DATA}"
      wlEnd:
    ${endif}
  ${endif}
!macroend

!ifdef BUILD_UNINSTALLER
  !include StrFunc.nsh
  ${UnStrStr}
!endif
