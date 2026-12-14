#ifndef AppVersion
  #define AppVersion "0.1.1"
#endif

[Setup]
AppId={{6C438B2B-28D6-45EE-9920-59E0F04BBEEB}
AppName=Grabadora Windows
AppVersion={#AppVersion}
AppVerName=Grabadora Windows {#AppVersion}
DefaultDirName={localappdata}\Programs\Grabadora Windows
UsePreviousAppDir=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
SetupIconFile=..\alternativas\blazor-hybrid\Assets\Grabadora.ico
UninstallDisplayIcon={app}\Grabadora.BlazorHybrid.exe
OutputDir={#InstallerOutput}
OutputBaseFilename=GrabadoraWindows-Setup-{#AppVersion}-x64
Compression=lzma2
SolidCompression=no
WizardStyle=modern
SetupLogging=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Files]
Source: "{#PublishDirectory}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#WebView2Installer}"; DestName: "MicrosoftEdgeWebView2RuntimeInstallerX64.exe"; Flags: dontcopy nocompression

[Icons]
Name: "{autoprograms}\Grabadora Windows"; Filename: "{app}\Grabadora.BlazorHybrid.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\Grabadora.BlazorHybrid.exe"; WorkingDir: "{app}"; Description: "Abrir Grabadora Windows"; Flags: nowait postinstall skipifsilent

[Code]
const
  WebView2Client = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebView2File = 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe';

function HasRuntimeVersion(RootKey: Integer): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(RootKey, WebView2Client, 'pv', Version)
    and (Trim(Version) <> '') and (Trim(Version) <> '0.0.0.0');
end;

function WebView2Installed: Boolean;
begin
  Result := HasRuntimeVersion(HKLM32) or HasRuntimeVersion(HKCU);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  if WebView2Installed then
  begin
    Log('WebView2 Runtime detected. Offline installer not needed.');
    Exit;
  end;

  Log('WebView2 Runtime missing. Extracting bundled offline installer.');
  try
    ExtractTemporaryFile(WebView2File);
    if not Exec(ExpandConstant('{tmp}\' + WebView2File), '/silent /install', '',
      SW_HIDE, ewWaitUntilTerminated, ExitCode) then
    begin
      Result := 'No se pudo iniciar el instalador offline de Microsoft Edge WebView2.';
      Exit;
    end;

    Log(Format('WebView2 offline installer exit code: %d.', [ExitCode]));
    if WebView2Installed then
      Exit;

    NeedsRestart := (ExitCode = 3010) or (ExitCode = 1641);
    if NeedsRestart then
      Result := 'Reinicia Windows para completar la instalación de WebView2 y vuelve a ejecutar este programa.'
    else
      Result := Format('No se pudo confirmar la instalación de WebView2 (código %d).', [ExitCode]);
  except
    Result := 'No se pudo extraer el instalador offline de WebView2. ' + GetExceptionMessage;
  end;
end;
