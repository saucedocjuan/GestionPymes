#ifndef AppVersion
  #define AppVersion "0.4.0"
#endif

[Setup]
AppId={{7C1D6E52-9B4A-4F2E-8D31-5A6F0C2B9E74}
AppName=Gestión PYME
AppVersion={#AppVersion}
AppVerName=Gestión PYME {#AppVersion}
AppPublisher=Gestión PYME
DefaultDirName={localappdata}\Programs\GestionPymes
DefaultGroupName=Gestión PYME
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=dist
OutputBaseFilename=GestionPymes-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\GestionPymes.UI.exe
SetupLogging=yes
CloseApplications=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"

[Files]
Source: "_build\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Gestión PYME"; Filename: "{app}\GestionPymes.Launcher.exe"; WorkingDir: "{app}"
Name: "{group}\Desinstalar Gestión PYME"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Gestión PYME"; Filename: "{app}\GestionPymes.Launcher.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\GestionPymes.Launcher.exe"; Description: "Abrir Gestión PYME"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\GestionPymes.Launcher.exe"; Parameters: "--detener"; Flags: runhidden waituntilterminated; RunOnceId: "DetenerBaseLocal"

[UninstallDelete]
Type: files; Name: "{app}\pgsql-local.json"

[Code]
function DetenerBaseAnterior(): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  if not FileExists(ExpandConstant('{app}\GestionPymes.Launcher.exe')) then
    Exit;
  Exec(ExpandConstant('{app}\GestionPymes.Launcher.exe'), '--detener', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  DetenerBaseAnterior();
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    if not Exec(ExpandConstant('{app}\GestionPymes.Launcher.exe'), '--preparar', '',
        SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      RaiseException('No se pudo ejecutar la preparación de la base de datos local.')
    else if ResultCode <> 0 then
      RaiseException('No se pudo preparar la base de datos local. Revise ' +
        ExpandConstant('{localappdata}') + '\GestionPymes\instalacion.log');
  end;
end;
