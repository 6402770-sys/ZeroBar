; Origen: ZeroStart/installer/ZeroStart.iss
; Instalador de ZeroBar (Inno Setup 6). Se compila con installer\build.ps1, que pasa AppVersion, PublishDir y OutputDir.
; Instala por usuario (sin admin) en %LOCALAPPDATA%\Programs\ZeroBar, con acceso en el menú Inicio y entrada en
; Configuración → Aplicaciones. Antes de instalar y al desinstalar corre `ZeroBar.exe --restore-taskbar`: cierra la ZeroBar que
; corre, espera a que salga y deja la barra nativa visible (SPEC §Invariante de seguridad). Nunca taskkill: mataría también al
; watchdog y la barra nativa podría quedar oculta.
; El comportamiento del botón Zero con ZeroStart cerrado no se pregunta acá: está en Configuración → General (default: arrancar ZeroStart).

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{6C1E3B52-8F0A-4D47-9B6E-2A51C3D9E7F4}
AppName=ZeroBar
AppVersion={#AppVersion}
AppVerName=ZeroBar {#AppVersion}
AppPublisher=6402770-sys
AppPublisherURL=https://github.com/6402770-sys/ZeroBar
AppSupportURL=https://github.com/6402770-sys/ZeroBar/issues
AppUpdatesURL=https://github.com/6402770-sys/ZeroBar/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\ZeroBar
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 11 23H2
MinVersion=10.0.22631
OutputDir={#OutputDir}
OutputBaseFilename=ZeroBar-Setup-{#AppVersion}
SetupIconFile=..\src\ZeroBar.App\Assets\zerostart.ico
UninstallDisplayIcon={app}\ZeroBar.exe
UninstallDisplayName=ZeroBar
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; Restart Manager no: cerrar ZeroBar a la fuerza dejaría la barra nativa oculta. La cierra --restore-taskbar (PrepareToInstall).
CloseApplications=no
RestartApplications=no
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage

[Languages]
; El primero es el que se usa si Windows no está en español ni en inglés (igual que la app).
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
en.LaunchApp=Open ZeroBar
es.LaunchApp=Abrir ZeroBar
en.DeleteData=Also delete your ZeroBar data (settings, widgets, pinned apps and notes)?
es.DeleteData=¿Borrar también tus datos de ZeroBar (configuración, widgets, apps fijadas y notas)?

[Files]
; El exe publicado se llama ZeroBar.App.exe; se instala como ZeroBar.exe. Las DLL nativas van al lado (no se extraen a %TEMP%).
Source: "{#PublishDir}\ZeroBar.App.exe"; DestDir: "{app}"; DestName: "ZeroBar.exe"; Flags: ignoreversion
Source: "{#PublishDir}\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\ZeroBar"; Filename: "{app}\ZeroBar.exe"

[Run]
Filename: "{app}\ZeroBar.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ Cierra la ZeroBar que corre y deja la barra nativa visible. --restore-taskbar espera hasta 3 s a que salga. }
procedure RestoreTaskbar(const Exe: String);
var
  Code: Integer;
begin
  if FileExists(Exe) then
    Exec(Exe, '--restore-taskbar', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

{ El exe al que apunta "Iniciar con Windows" (por ejemplo una copia suelta o la de artifacts\publish), sin comillas ni argumentos. }
function RunKeyExe(): String;
var
  Value: String;
  Q: Integer;
begin
  Result := '';
  if not RegQueryStringValue(HKEY_CURRENT_USER, RunKey, 'ZeroBar', Value) then exit;
  Value := Trim(Value);
  if (Length(Value) > 1) and (Value[1] = '"') then
  begin
    Delete(Value, 1, 1);
    Q := Pos('"', Value);
    if Q > 0 then Value := Copy(Value, 1, Q - 1);
  end;
  Result := Value;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Other: String;
begin
  Result := '';
  { Cualquier copia sirve para cerrar la que corre (le habla por el pipe); se prueban la instalada y la de "Iniciar con Windows". }
  RestoreTaskbar(ExpandConstant('{app}\ZeroBar.exe'));
  Other := RunKeyExe();
  if (Other <> '') and (CompareText(Other, ExpandConstant('{app}\ZeroBar.exe')) <> 0) then
    RestoreTaskbar(Other);
  { El watchdog sale apenas ve la salida limpia: margen para que suelte el exe antes de reemplazarlo. }
  Sleep(1000);
end;

{ Si "Iniciar con Windows" estaba activo (quizá apuntando a una copia suelta), pasa a apuntar a la instalada.
  La app también lo sincroniza al arrancar, pero así no queda la copia vieja arrancando con Windows. }
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and RegValueExists(HKEY_CURRENT_USER, RunKey, 'ZeroBar') then
    RegWriteStringValue(HKEY_CURRENT_USER, RunKey, 'ZeroBar', '"' + ExpandConstant('{app}\ZeroBar.exe') + '"');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    RestoreTaskbar(ExpandConstant('{app}\ZeroBar.exe'));
    Sleep(1000);
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'ZeroBar');
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    { Solo la carpeta propia: %LOCALAPPDATA%\Zero\theme.json es compartido con ZeroStart y se deja. }
    if not UninstallSilent then
      if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(ExpandConstant('{localappdata}\ZeroBar'), True, True, True);
  end;
end;
