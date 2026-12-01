; Instalador de Workspace (Inno Setup 6)
; Se compila con build.ps1, que pasa la versión corta: ISCC /DAppVersion=2.1

#ifndef AppVersion
  #define AppVersion "0.0"
#endif

[Setup]
; Mismo AppId de siempre: así instala encima de las versiones anteriores (antes llamadas "Workspace Launcher").
AppId={{6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14}
AppName=Workspace
AppVersion={#AppVersion}
AppVerName=Workspace {#AppVersion}
AppPublisher=Tadeuskk
UninstallDisplayName=Workspace
UninstallDisplayIcon={app}\Workspace.exe
; Instalaciones nuevas van a ...\Programs\Workspace; al actualizar se usa la carpeta que ya existía.
DefaultDirName={localappdata}\Programs\Workspace
DisableProgramGroupPage=yes
; Siempre se puede elegir la carpeta de instalación (al actualizar aparece la que ya se usaba).
DisableDirPage=no
PrivilegesRequired=lowest
; Windows 10 1903 o más nuevo: desde ahí .NET Framework 4.8 ya viene incluido, no hay que instalar nada.
MinVersion=10.0.18362
; Mismo modo que la versión 2.0, así al actualizar se reutiliza el mismo desinstalador.
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Workspace-Setup-{#AppVersion}
SetupIconFile=..\src\WorkspaceLauncher\Assets\icon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
; Al empezar se pregunta el idioma (viene elegido el de Windows). La app usa ese mismo idioma.
ShowLanguageDialog=yes
LanguageDetectionMethod=uilanguage

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
spanish.DesktopIcon=Crear un acceso directo en el escritorio
english.DesktopIcon=Create a desktop shortcut
spanish.Shortcuts=Accesos directos:
english.Shortcuts=Shortcuts:
spanish.OpenApp=Abrir Workspace
english.OpenApp=Open Workspace
spanish.DeleteData=¿Quieres borrar también tus espacios de trabajo guardados?%n%nSi eliges "No", se conservan por si vuelves a instalar Workspace.
english.DeleteData=Do you also want to delete your saved workspaces?%n%nIf you choose "No", they are kept in case you install Workspace again.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; GroupDescription: "{cm:Shortcuts}"

[InstallDelete]
; Restos de versiones anteriores, cuando el programa se llamaba "Workspace Launcher".
Type: files; Name: "{app}\WorkspaceLauncher.exe"
Type: files; Name: "{autoprograms}\Workspace Launcher.lnk"
Type: files; Name: "{autodesktop}\Workspace Launcher.lnk"

[Files]
Source: "..\publish\Workspace.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Workspace"; Filename: "{app}\Workspace.exe"
Name: "{autodesktop}\Workspace"; Filename: "{app}\Workspace.exe"; Tasks: desktopicon

[Registry]
; Al desinstalar se quita "Iniciar con Windows" (la app lo crea solo si el usuario lo activa).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Workspace"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Workspace Launcher"; Flags: uninsdeletevalue dontcreatekey
; Idioma elegido en el instalador: la app lo usa mientras no se elija otro en su Configuración.
Root: HKCU; Subkey: "Software\Workspace"; ValueType: string; ValueName: "Language"; ValueData: "{language}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\Workspace.exe"; Description: "{cm:OpenApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Workspace.exe /F"; Flags: runhidden; RunOnceId: "CerrarApp"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

// Antes de instalar: cerrar la versión anterior si está abierta (su .exe tenía otro nombre).
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM WorkspaceLauncher.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

// Después de instalar: si "Iniciar con Windows" estaba activo con el nombre viejo, pasarlo al nuevo .exe.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Old: String;
begin
  if CurStep = ssPostInstall then
    if RegQueryStringValue(HKCU, RunKey, 'Workspace Launcher', Old) then
    begin
      RegDeleteValue(HKCU, RunKey, 'Workspace Launcher');
      RegWriteStringValue(HKCU, RunKey, 'Workspace', '"' + ExpandConstant('{app}\Workspace.exe') + '" --hidden');
    end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // La carpeta de datos conserva el nombre antiguo a propósito (la comparten todas las versiones).
    DataDir := ExpandConstant('{userappdata}\Workspace Launcher');
    if DirExists(DataDir) and (not UninstallSilent) then
      if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
