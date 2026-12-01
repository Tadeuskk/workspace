; Instalador de Workspace Launcher (Inno Setup 6)
; Se compila con build.ps1, que pasa la versión: ISCC /DAppVersion=x.y.z

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{6E1F2B7C-3A4D-4C8E-9F21-7B5D0A9C3E14}
AppName=Workspace Launcher
AppVersion={#AppVersion}
AppVerName=Workspace Launcher {#AppVersion}
AppPublisher=Workspace Launcher
UninstallDisplayName=Workspace Launcher
UninstallDisplayIcon={app}\WorkspaceLauncher.exe
DefaultDirName={localappdata}\Programs\WorkspaceLauncher
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=WorkspaceLauncher-Setup-{#AppVersion}
SetupIconFile=..\src\WorkspaceLauncher\Assets\icon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"

[Files]
Source: "..\publish\WorkspaceLauncher.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Workspace Launcher"; Filename: "{app}\WorkspaceLauncher.exe"
Name: "{autodesktop}\Workspace Launcher"; Filename: "{app}\WorkspaceLauncher.exe"; Tasks: desktopicon

[Registry]
; Al desinstalar se quita "Iniciar con Windows" (la app lo crea solo si el usuario lo activa).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Workspace Launcher"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\WorkspaceLauncher.exe"; Description: "Abrir Workspace Launcher"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM WorkspaceLauncher.exe /F"; Flags: runhidden; RunOnceId: "CerrarApp"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{userappdata}\Workspace Launcher');
    if DirExists(DataDir) and (not UninstallSilent) then
      if MsgBox('¿Quieres borrar también tus espacios de trabajo guardados?' + #13#10#13#10 +
                'Si eliges "No", se conservan por si vuelves a instalar Workspace Launcher.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
