[Setup]
AppId=WinPulsePro
AppName=WinPulse Pro
AppVersion={#AppVersion}
AppVerName=WinPulse Pro {#AppVersion}
AppPublisher=Deathvks
AppPublisherURL=https://github.com/Deathvks/winpulse-pro
AppSupportURL=https://github.com/Deathvks/winpulse-pro/issues
AppUpdatesURL=https://github.com/Deathvks/winpulse-pro/releases/latest
VersionInfoVersion={#AppVersion}
VersionInfoProductName=WinPulse Pro
VersionInfoDescription=Instalador de WinPulse Pro
DefaultDirName={commonpf64}\WinPulse Pro
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
CreateAppDir=yes
Uninstallable=yes
UninstallDisplayName=WinPulse Pro
UninstallDisplayIcon={app}\WinPulseOptimizer.exe
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
CloseApplications=yes
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no
SetupIconFile=..\Assets\WinPulse.ico
OutputBaseFilename=WinPulseSetup
Compression=lzma2/fast
SolidCompression=no
WizardStyle=modern

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Files]
#ifdef OfflineRuntimeInstaller
Source: "{#OfflineRuntimeInstaller}"; DestName: "WindowsDesktopRuntime-x64.exe"; Flags: dontcopy
#endif
Source: "{#AppDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{commonprograms}\WinPulse Pro"; Filename: "{app}\WinPulseOptimizer.exe"; WorkingDir: "{app}"; IconFilename: "{app}\WinPulseOptimizer.exe"

[UninstallDelete]
Type: files; Name: "{app}\Uninstall-*.exe"

[Run]
Filename: "{app}\WinPulseOptimizer.exe"; WorkingDir: "{app}"; Description: "Abrir WinPulse Pro"; Flags: postinstall nowait runasoriginaluser skipifsilent

[Code]
#ifndef OfflineRuntimeInstaller
var
  RuntimeDownloadPage: TDownloadWizardPage;
#endif

const
  LegacyUninstallKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WinPulsePro';
  AutoStartRunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  AutoStartRunValue = 'WinPulsePro';
  LegacyAutoStartTask = 'WinPulseProAutoStart';

function HasRuntimeFiles(const FrameworkName, RequiredFile: String): Boolean;
var
  FrameworkRoot, Version: String;
  Entry: TFindRec;
  MinimumVersion, InstalledVersion: Int64;
begin
  Result := False;
  FrameworkRoot := ExpandConstant('{commonpf64}\dotnet\shared\') + FrameworkName + '\';
  if not StrToVersion('{#RuntimeVersion}.0', MinimumVersion) then
    exit;
  if not FindFirst(FrameworkRoot + '10.*', Entry) then
    exit;
  try
    repeat
      Version := Entry.Name;
      if ((Entry.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and
         StrToVersion(Version + '.0', InstalledVersion) and
         (ComparePackedVersion(InstalledVersion, MinimumVersion) >= 0) and
         FileExists(FrameworkRoot + Version + '\' + RequiredFile) and
         FileExists(FrameworkRoot + Version + '\' + FrameworkName + '.deps.json') then
      begin
        Result := True;
        exit;
      end;
    until not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

function DesktopRuntimeAvailable: Boolean;
begin
  Result := FileExists(ExpandConstant('{commonpf64}\dotnet\dotnet.exe')) and
    HasRuntimeFiles('Microsoft.NETCore.App', 'coreclr.dll') and
    HasRuntimeFiles('Microsoft.WindowsDesktop.App', 'PresentationFramework.dll');
end;

procedure InitializeWizard;
begin
#ifdef OfflineRuntimeInstaller
  WizardForm.WelcomeLabel2.Caption :=
    'Este asistente instalará o actualizará WinPulse Pro. Si Windows necesita .NET 10 Desktop Runtime x64, el asistente instalará la copia oficial de Microsoft incluida en este paquete.';
#else
  WizardForm.WelcomeLabel2.Caption :=
    'Este asistente instalará o actualizará WinPulse Pro. Si Windows necesita .NET 10 Desktop Runtime x64, el asistente lo descargará desde Microsoft.';
  RuntimeDownloadPage := CreateDownloadPage('Preparando WinPulse Pro',
    'Descargando el runtime oficial de Microsoft…', nil);
  RuntimeDownloadPage.ShowBaseNameInsteadOfUrl := True;
#endif
end;

procedure PrepareDesktopRuntimeFile;
begin
#ifdef OfflineRuntimeInstaller
  ExtractTemporaryFile('WindowsDesktopRuntime-x64.exe');
#else
  RuntimeDownloadPage.Clear;
  RuntimeDownloadPage.Add('{#RuntimeUrl}', 'WindowsDesktopRuntime-x64.exe', '{#RuntimeSha256}');
  RuntimeDownloadPage.Show;
  try
    RuntimeDownloadPage.Download;
  finally
    RuntimeDownloadPage.Hide;
  end;
#endif
end;

procedure CleanupLegacyInstallation;
var
  Entry: TFindRec;
  LegacyHelper, AppDir: String;
begin
  AppDir := ExpandConstant('{app}');
  if FindFirst(AppDir + '\Uninstall-*.exe', Entry) then
  begin
    try
      repeat
        if (Entry.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
          DeleteFile(AppDir + '\' + Entry.Name);
      until not FindNext(Entry);
    finally
      FindClose(Entry);
    end;
  end;

  if RegQueryStringValue(HKLM64, LegacyUninstallKey, 'WinPulseUninstaller', LegacyHelper) then
    RegDeleteKeyIncludingSubkeys(HKLM64, LegacyUninstallKey);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  try
    if not DesktopRuntimeAvailable then
    begin
      PrepareDesktopRuntimeFile;
      WizardForm.PreparingLabel.Caption := 'Instalando Microsoft .NET 10 Desktop Runtime x64…';
      if not Exec(ExpandConstant('{tmp}\WindowsDesktopRuntime-x64.exe'), '/install /quiet /norestart',
                  ExpandConstant('{sys}'), SW_SHOWNORMAL, ewWaitUntilTerminated, ExitCode) then
      begin
        Result := 'No se pudo iniciar el instalador de Microsoft .NET. ' + SysErrorMessage(ExitCode);
        exit;
      end;
      if (ExitCode = 3010) or (ExitCode = 1641) then
      begin
        NeedsRestart := True;
        Result := 'Microsoft .NET necesita reiniciar Windows. Guarda tu trabajo y vuelve a abrir el instalador de WinPulse después.';
        exit;
      end;
      if (ExitCode <> 0) and not DesktopRuntimeAvailable then
      begin
        Result := 'Microsoft .NET no pudo instalarse. Código: ' + IntToStr(ExitCode) + '.';
        exit;
      end;
      if not DesktopRuntimeAvailable then
      begin
        Result := 'Windows todavía no detecta .NET 10 Desktop Runtime x64. Reinicia el equipo y vuelve a abrir el instalador.';
        exit;
      end;
    end;
  except
    Result := 'No se pudo completar la preparación de la instalación. ' + GetExceptionMessage;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    CleanupLegacyInstallation;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RunValue: String;
  ExitCode: Integer;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    if RegQueryStringValue(HKCU, AutoStartRunKey, AutoStartRunValue, RunValue) and
       (Pos('winpulseoptimizer.exe', Lowercase(RunValue)) > 0) then
      RegDeleteValue(HKCU, AutoStartRunKey, AutoStartRunValue);
    Exec(ExpandConstant('{sys}\schtasks.exe'), '/delete /tn ' + LegacyAutoStartTask + ' /f',
         ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, ExitCode);
  end;
end;
