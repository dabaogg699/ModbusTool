; © 2026 工控菜鸡刘 · ModbusTool · MIT License
; ModbusTool Inno Setup 6 安装脚本
; 由 scripts/publish.ps1 -Installer 调用，通过 /D 传入变体、版本与源目录。
; net8 安装包要求 Windows 10 1809+；net6 安装包支持 Windows 7 SP1+。

#ifndef AppVariant
  #define AppVariant "net8"
#endif

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

#ifndef SourceDir
  #define SourceDir "..\publish\net8-framework-dependent"
#endif

#ifndef OutputDir
  #define OutputDir "..\publish"
#endif

#ifndef OutputBaseFilename
  #define OutputBaseFilename "ModbusTool-setup"
#endif

#ifndef MinWindows
  #define MinWindows "10.0.17763"
#endif

#ifndef RuntimeMajor
  #define RuntimeMajor "8.0"
#endif

#ifndef RuntimeName
  #define RuntimeName ".NET 8 Desktop Runtime"
#endif

#ifndef SourceRevision
  #define SourceRevision ""
#endif

#define MyAppName "ModbusTool"
#define MyAppPublisher "工控菜鸡刘"
#define MyAppURL "https://github.com/dabaogg699/ModbusTool"

[Setup]
; net6 与 net8 使用不同 AppId；两个变体共用同一程序目录，安装前检测另一变体并阻断，避免互相覆盖（发布前硬伤：双变体互斥）。
#if AppVariant == "net6"
AppId={{2C9A5E71-6B4D-4A83-8F0E-5D7C1B3A9E42}
#else
AppId={{6D1B7F3E-3A5C-4C0E-9C2B-8F1D2A7E4B10}
#endif
AppName={#MyAppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
#if SourceRevision != ""
VersionInfoProductTextVersion={#AppVersion}+{#SourceRevision}
#endif
AppVerName={#MyAppName} {#AppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\ModbusTool
DefaultGroupName=ModbusTool
DisableProgramGroupPage=no
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseFilename}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
CloseApplications=yes
CloseApplicationsFilter=ModbusMaster.exe,ModbusSlave.exe
MinVersion={#MinWindows}
UninstallDisplayIcon={app}\ModbusMaster.exe
UninstallDisplayName={#MyAppName} {#AppVersion}
SetupIconFile=..\src\ModbusMasterApp\Assets\app.ico
LicenseFile=..\LICENSE

[Languages]
; 若本机 Inno Setup 6 的 Languages 目录缺少 ChineseSimplified.isl，可删除本段改用默认语言。
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked
Name: "associate"; Description: "关联 .mbwork 工作区文件"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\ModbusMaster"; Filename: "{app}\ModbusMaster.exe"; WorkingDir: "{app}"
Name: "{group}\ModbusSlave"; Filename: "{app}\ModbusSlave.exe"; WorkingDir: "{app}"
Name: "{group}\卸载 ModbusTool"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ModbusMaster"; Filename: "{app}\ModbusMaster.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{autodesktop}\ModbusSlave"; Filename: "{app}\ModbusSlave.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.mbwork"; ValueType: string; ValueName: ""; ValueData: "ModbusTool.Workspace"; Flags: uninsdeletevalue; Tasks: associate
Root: HKA; Subkey: "Software\Classes\ModbusTool.Workspace"; ValueType: string; ValueName: ""; ValueData: "ModbusTool 工作区"; Flags: uninsdeletekey; Tasks: associate
Root: HKA; Subkey: "Software\Classes\ModbusTool.Workspace\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\ModbusMaster.exe,0"; Tasks: associate
Root: HKA; Subkey: "Software\Classes\ModbusTool.Workspace\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\ModbusMaster.exe"" ""%1"""; Tasks: associate

[Run]
Filename: "{app}\ModbusMaster.exe"; Description: "启动 ModbusMaster"; Flags: nowait postinstall skipifsilent
Filename: "{app}\ModbusSlave.exe"; Description: "启动 ModbusSlave"; Flags: nowait postinstall skipifsilent unchecked

[UninstallRun]
; Inno 的 CloseApplications 只覆盖安装阶段；卸载前先优雅关闭安装目录下运行中的主从站实例（保留现场），超时再强制结束（Q-20）。
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Get-Process -Name ModbusMaster,ModbusSlave -ErrorAction Ignore | Where-Object {{ try {{ $_.Path -like '{app}\*' } catch {{ $false } } | ForEach-Object {{ if ($_.CloseMainWindow()) {{ if (-not $_.WaitForExit(5000)) {{ $_.Kill() } } else {{ $_.Kill() } }; exit 0"""; Flags: runhidden waituntilterminated; RunOnceId: "StopRunningInstances"

[Code]
var
  DownloadPage: string;

function IsOtherVariantInstalled(): Boolean;
var
  OtherAppId: String;
  UninstallPath: String;
begin
#if AppVariant == "net6"
  OtherAppId := '{6D1B7F3E-3A5C-4C0E-9C2B-8F1D2A7E4B10}_is1';
#else
  OtherAppId := '{2C9A5E71-6B4D-4A83-8F0E-5D7C1B3A9E42}_is1';
#endif
  UninstallPath := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + OtherAppId;
  Result := RegKeyExists(HKLM64, UninstallPath)
    or RegKeyExists(HKLM32, UninstallPath)
    or RegKeyExists(HKLM, UninstallPath)
    or RegKeyExists(HKCU, UninstallPath);
end;

function RuntimeInstalled(const Major: string): Boolean;
var
  RuntimeDir: string;
  TempFile: string;
  Lines: TArrayOfString;
  I: Integer;
  ResultCode: Integer;
begin
  Result := False;
  RuntimeDir := ExpandConstant('{commonpf}\dotnet\shared\Microsoft.WindowsDesktop.App');
  if not DirExists(RuntimeDir) then
    Exit;

  TempFile := ExpandConstant('{tmp}\modbustool-dotnet-runtimes.txt');
  if not Exec(ExpandConstant('{sys}\cmd.exe'),
              '/c dir /b "' + RuntimeDir + '" > "' + TempFile + '" 2>nul',
              '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Exit;

  if not LoadStringsFromFile(TempFile, Lines) then
    Exit;

  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    if Pos(Major + '.', Trim(Lines[I])) = 1 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
  MessageText: String;
begin
  Result := True;
  if IsOtherVariantInstalled() then
  begin
    MessageText := '检测到本机已安装另一运行时版本的 ModbusTool（net6 / net8 共用同一程序目录）。' + #13#10 +
      '请先在“应用和功能”中卸载已安装的版本，再安装本版本；同一台机器只需安装一个变体。';
    if WizardSilent then
      Log('检测到另一变体已安装，中止安装：' + MessageText)
    else
      MsgBox(MessageText, mbError, MB_OK);
    Result := False;
    Exit;
  end;

  if RuntimeInstalled('{#RuntimeMajor}') then
    Exit;

  if MsgBox('未检测到 {#RuntimeName}。' + #13#10 + #13#10 +
            '本安装包为框架依赖版本，需要先安装对应运行时。' + #13#10 +
            '是否现在打开官方下载页面？',
            mbConfirmation, MB_YESNO) = IDYES then
  begin
    if '{#AppVariant}' = 'net6' then
      DownloadPage := 'https://dotnet.microsoft.com/download/dotnet/6.0'
    else
      DownloadPage := 'https://dotnet.microsoft.com/download/dotnet/8.0';
    ShellExec('open', DownloadPage, '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
  end;

  Result := False;
end;
