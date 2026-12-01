; Instalador de Workspace (Inno Setup 6)
; Se compila con build.ps1, que pasa la versión corta: ISCC /DAppVersion=2.2

#ifndef AppVersion
  #define AppVersion "0.0"
#endif

; Nombres que usa la app para su instancia única y para pedirle que se cierre (ver App.xaml.cs).
#define AppInstanceId "Workspace-6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14"

[Setup]
; Mismo AppId de siempre: así reemplaza a las versiones anteriores y no quedan dos instaladas.
AppId={{6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14}
AppName=Workspace
AppVersion={#AppVersion}
AppVerName=Workspace {#AppVersion}
AppPublisher=Tadeuskk
UninstallDisplayName=Workspace
UninstallDisplayIcon={app}\Workspace.exe
; Se propone la carpeta de la instalación anterior (si la elegiste a mano, se actualiza ahí y no quedan dos copias).
; Si no hay instalación anterior, o tenía el nombre viejo del programa, se propone ...\Programs\Workspace.
DefaultDirName={code:GetDefaultDir}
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
; Si la app está abierta, primero se le pide que guarde y se cierre (CloseRunningApp). Si es una versión vieja
; que no entiende ese pedido, Windows la cierra con el "Administrador de reinicio" (solo el Workspace.exe de esta carpeta).
CloseApplications=yes
CloseApplicationsFilter=Workspace.exe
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
; La clave lleva el nombre del autor: "Software\Workspace" a secas podría ser de otro programa (y el desinstalador la borraría).
Root: HKCU; Subkey: "Software\Tadeuskk\Workspace"; ValueType: string; ValueName: "Language"; ValueData: "{language}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Tadeuskk"; Flags: uninsdeletekeyifempty

[Run]
Filename: "{app}\Workspace.exe"; Description: "{cm:OpenApp}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  UninstKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14}_is1';
  LegacyLangKey = 'Software\Workspace';
  QuitEventName = 'Local\{#AppInstanceId}.Quit';
  InstanceMutex = 'Local\{#AppInstanceId}.Instance';
  EVENT_MODIFY_STATE = $0002;

var
  OldAppDir: String;

function OpenEvent(DesiredAccess: DWORD; InheritHandle: Integer; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Handle: THandle): Integer;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Integer;
  external 'CloseHandle@kernel32.dll stdcall';

// Pide a Workspace (2.2 o más nuevo) que guarde y se cierre solo, y espera hasta 5 segundos.
// Antes se usaba "taskkill /IM Workspace.exe /F", que cerraba sin guardar y también cualquier otro programa llamado Workspace.exe.
procedure CloseRunningApp();
var
  H: THandle;
  I: Integer;
begin
  H := OpenEvent(EVENT_MODIFY_STATE, 0, QuitEventName);
  if H <> 0 then
  begin
    SetEvent(H);
    CloseHandle(H);
  end;
  I := 0;
  while CheckForMutexes(InstanceMutex) and (I < 50) do
  begin
    Sleep(100);
    I := I + 1;
  end;
end;

// Nombres de carpeta que usaban las versiones anteriores (solo esas se borran, por seguridad).
function IsOldFolderName(Dir: String): Boolean;
var
  Name: String;
begin
  Name := Lowercase(ExtractFileName(RemoveBackslashUnlessRoot(Dir)));
  Result := ((Name = 'workspacelauncher') or (Name = 'workspace launcher'))
    and (FileExists(AddBackslash(Dir) + 'unins000.exe') or FileExists(AddBackslash(Dir) + 'Workspace.exe'));
end;

// Carpeta propuesta: la de la instalación anterior, salvo que tuviera el nombre viejo del programa.
function GetDefaultDir(Param: String): String;
var
  Prev: String;
begin
  Result := ExpandConstant('{localappdata}\Programs\Workspace');
  if RegQueryStringValue(HKCU, UninstKey, 'Inno Setup: App Path', Prev) then
    if (Prev <> '') and DirExists(Prev) and (not IsOldFolderName(Prev)) then
      Result := Prev;
end;

// Antes de instalar: cerrar el programa si está abierto y anotar dónde estaba instalada la versión anterior.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  CloseRunningApp();
  // La versión 1.x/2.0 tenía otro nombre de archivo (y no entiende el pedido de cierre): se cierra solo ese nombre.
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
    // Idioma guardado por versiones anteriores en la clave sin autor: solo se quita ese valor (y la clave si quedó vacía).
    RegDeleteValue(HKCU, LegacyLangKey, 'Language');
    RegDeleteKeyIfEmpty(HKCU, LegacyLangKey);
    // Carpeta del programa de la versión anterior (solo el programa; los espacios están en otra carpeta).
    if (OldAppDir <> '') and DirExists(OldAppDir) then
      DelTree(OldAppDir, True, True, True);
  end;
end;

function InitializeUninstall(): Boolean;
begin
  CloseRunningApp();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir, OldDataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKCU, LegacyLangKey, 'Language');
    RegDeleteKeyIfEmpty(HKCU, LegacyLangKey);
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
