; Per-user installer. It needs no administrator rights and leaves nothing behind after uninstalling.
#define AppName "ShareShield"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{6B1E0B59-6F0E-4F5B-9E0B-5C1B3D0A7E42}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Adrian Wolszczak
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
DisableWelcomePage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\publish
OutputBaseFilename=ShareShield-Setup-{#AppVersion}
SetupIconFile=..\src\ShareShield.App\Assets\ShareShield.ico
UninstallDisplayIcon={app}\ShareShield.exe
UninstallDisplayName={#AppName}
WizardStyle=modern
WizardImageFile=Wizard.png
WizardSmallImageFile=WizardSmall.png
Compression=lzma2/max
SolidCompression=yes
; The language question always comes first.
ShowLanguageDialog=yes
UsePreviousLanguage=no
LanguageDetectionMethod=uilanguage
CloseApplications=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "zh"; MessagesFile: "Languages\ChineseSimplified.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
en.OpenApp=Open ShareShield
pl.OpenApp=OtwĂłrz ShareShield
zh.OpenApp=ć‰“ĺĽ€ ShareShield
ru.OpenApp=ĐžŃ‚ĐşŃ€Ń‹Ń‚ŃŚ ShareShield

[Files]
Source: "..\publish\app\ShareShield.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"
Source: "..\src\ShareShield.App\Fonts\OFL.txt"; DestDir: "{app}"; DestName: "Golos-Text-OFL.txt"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\ShareShield.exe"

[Run]
Filename: "{app}\ShareShield.exe"; Description: "{cm:OpenApp}"; Flags: nowait postinstall skipifsilent

[Registry]
; The app creates this value when the user agrees to background work. Uninstalling removes it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: uninsdeletevalue dontcreatekey

[UninstallDelete]
Type: files; Name: "{app}\installed.json"
Type: files; Name: "{userappdata}\{#AppName}\settings.json"
Type: dirifempty; Name: "{userappdata}\{#AppName}"
Type: dirifempty; Name: "{app}"

[Code]
{ Asks a running copy to close, so its file can be replaced or removed. }
procedure CloseApp;
var
  ResultCode: Integer;
begin
  if FileExists(ExpandConstant('{app}\ShareShield.exe')) then
    Exec(ExpandConstant('{app}\ShareShield.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then CloseApp;
end;

{ Tells the app that it is installed and which language was chosen here. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: String;
begin
  if CurStep = ssPostInstall then
  begin
    Code := ActiveLanguage;
    if Code = 'zh' then Code := 'zh-CN';
    SaveStringToFile(ExpandConstant('{app}\installed.json'), '{"language":"' + Code + '"}', False);
  end;
end;
