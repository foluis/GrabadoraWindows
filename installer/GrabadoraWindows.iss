#ifndef AppVersion
  #define AppVersion "0.2.1"
#endif
#define VideoPackage "ffmpeg-8.1.1-essentials_build"
#define VideoHash "23ad8969fbe701d44e6e7e2b97c5fae4a71224fc33a2560a9034e5110d029d15"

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
ArchiveExtraction=enhanced/nopassword
SolidCompression=no
WizardStyle=modern
SetupLogging=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "video"; Description: "Instalar FFmpeg 8.1.1 para grabar video (descarga de 34 MB)"; GroupDescription: "Grabación de pantalla"

[Files]
Source: "{#PublishDirectory}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#WebView2Installer}"; DestName: "MicrosoftEdgeWebView2RuntimeInstallerX64.exe"; Flags: dontcopy nocompression
Source: "{tmp}\{#VideoPackage}\bin\ffmpeg.exe"; DestDir: "{app}\ffmpeg"; ExternalSize: 101457920; Hash: "228d7a8556258de907fdb55f36850078ebc7680b84ec30d84ea02e99bec1d1eb"; Flags: external ignoreversion; Tasks: video
Source: "{tmp}\{#VideoPackage}\LICENSE"; DestDir: "{app}\ffmpeg"; ExternalSize: 35147; Flags: external ignoreversion; Tasks: video
Source: "{tmp}\{#VideoPackage}\README.txt"; DestDir: "{app}\ffmpeg"; ExternalSize: 41429; Flags: external ignoreversion; Tasks: video
Source: "Avisos-FFmpeg.txt"; DestDir: "{app}\ffmpeg"; Flags: ignoreversion; Tasks: video

[Icons]
Name: "{autoprograms}\Grabadora Windows"; Filename: "{app}\Grabadora.BlazorHybrid.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\Grabadora.BlazorHybrid.exe"; WorkingDir: "{app}"; Description: "Abrir Grabadora Windows"; Flags: nowait postinstall skipifsilent

[Code]
const
  WebView2Client = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebView2File = 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe';
  VideoArchive = '{#VideoPackage}.7z';
  VideoUrl = 'https://github.com/GyanD/codexffmpeg/releases/download/8.1.1/' + VideoArchive;
var
  VideoPage: TDownloadWizardPage;

procedure InitializeWizard;
begin
  VideoPage := CreateDownloadPage('Preparando la grabación de pantalla',
    'Descargando y verificando FFmpeg desde GitHub (GyanD/codexffmpeg).', nil);
  VideoPage.ShowBaseNameInsteadOfUrl := True;
end;

procedure PrepareVideo;
var
  LocalArchive, Archive: String;
begin
  LocalArchive := ExpandConstant('{src}\') + VideoArchive;
  Archive := ExpandConstant('{tmp}\') + VideoArchive;
  VideoPage.Show;
  try
    if FileExists(LocalArchive) then
    begin
      if not CopyFile(LocalArchive, Archive, False) then
        RaiseException('No se pudo copiar el paquete local de FFmpeg.');
      if CompareText(GetSHA256OfFile(Archive), '{#VideoHash}') <> 0 then
        RaiseException('El SHA-256 del paquete local de FFmpeg no coincide.');
    end
    else
    begin
      VideoPage.Clear;
      VideoPage.Add(VideoUrl, VideoArchive, '{#VideoHash}');
      VideoPage.Download;
    end;
    VideoPage.SetText('Extrayendo FFmpeg...', '');
    ExtractArchive(Archive, ExpandConstant('{tmp}'), '', True, nil);
  finally
    VideoPage.Hide;
  end;
end;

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
  if WizardIsTaskSelected('video') then
  begin
    try
      PrepareVideo;
    except
      Result := 'No se pudo preparar FFmpeg. ' + GetExceptionMessage + #13#10 +
        'Revisa la conexión o vuelve atrás y desmarca FFmpeg para instalar solo audio.';
      Exit;
    end;
  end;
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
