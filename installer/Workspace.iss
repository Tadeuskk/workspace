; Instalador de Workspace (Inno Setup 6)
; Se compila con build.ps1, que pasa la versión corta: ISCC /DAppVersion=2.1

#ifndef AppVersion
  #define AppVersion "0.0"
#endif

[Setup]
; Mismo AppId de siempre: así reemplaza a las versiones anteriores y no quedan dos instaladas.
AppId={{6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14}
AppName=Workspace
AppVersion={#AppVersion}
AppVerName=Workspace {#AppVersion}
AppPublisher=Tadeuskk
UninstallDisplayName=Workspace
UninstallDisplayIcon={app}\Workspace.exe
; Siempre se propone ...\Programs\Workspace (aunque una versión anterior estuviera en otra carpeta).
DefaultDirName={localappdata}\Programs\Workspace
UsePreviousAppDir=no
DisableProgramGroupPage=yes
; Siempre se puede elegir la carpeta de instalación.
DisableDirPage=no
PrivilegesRequired=lowest
; Windows 10 1903 o más nuevo: desde ahí .NET Framework 4.8 ya viene incluido, no hay que instalar nada.
MinVersion=10.0.18362
; Mismo modo que la versión 2.0, así al actualizar se reutiliza el mismo desinstalador.
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Workspace-Setup-{#AppVersion}
SetupIconFile=..\src\Workspace\Assets\icon.ico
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
; Accesos directos que dejaban las versiones anteriores (con el nombre anterior del programa).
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
  UninstKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14}_is1';

var
  OldAppDir: String;

// Nombres de carpeta que usaban las versiones anteriores (solo esas se borran, por seguridad).
function IsOldFolderName(Dir: String): Boolean;
var
  Name: String;
begin
  Name := Lowercase(ExtractFileName(RemoveBackslashUnlessRoot(Dir)));
  Result := ((Name = 'workspacelauncher') or (Name = 'workspace launcher'))
    and (FileExists(AddBackslash(Dir) + 'unins000.exe') or FileExists(AddBackslash(Dir) + 'Workspace.exe'));
end;

// Antes de instalar: cerrar el programa si está abierto y anotar dónde estaba instalada la versión anterior.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Workspace.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM WorkspaceLauncher.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  OldAppDir := '';
  if RegQueryStringValue(HKCU, UninstKey, 'Inno Setup: App Path', OldAppDir) then
    if (not IsOldFolderName(OldAppDir)) or (CompareText(RemoveBackslashUnlessRoot(OldAppDir), RemoveBackslashUnlessRoot(ExpandConstant('{app}'))) = 0) then
      OldAppDir := '';
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Old: String;
begin
  Old := '';
  if CurStep = ssPostInstall then
  begin
    // "Iniciar con Windows" con el nombre viejo: se pasa al nombre y la carpeta nuevos.
    if RegQueryStringValue(HKCU, RunKey, 'Workspace Launcher', Old) then
      RegDeleteValue(HKCU, RunKey, 'Workspace Launcher');
    if (Old <> '') or RegValueExists(HKCU, RunKey, 'Workspace') then
      RegWriteStringValue(HKCU, RunKey, 'Workspace', '"' + ExpandConstant('{app}\Workspace.exe') + '" --hidden');
    // Carpeta del programa de la versión anterior (solo el programa; los espacios están en otra carpeta).
    if (OldAppDir <> '') and DirExists(OldAppDir) then
      DelTree(OldAppDir, True, True, True);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir, OldDataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{userappdata}\Workspace');
    // Por si la app nunca se abrió después de actualizar y los espacios siguen en la carpeta vieja.
    OldDataDir := ExpandConstant('{userappdata}\Workspace Launcher');
    if (DirExists(DataDir) or DirExists(OldDataDir)) and (not UninstallSilent) then
      if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
        DelTree(OldDataDir, True, True, True);
      end;
  end;
end;
