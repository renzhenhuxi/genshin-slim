; 原神瘦身 安装脚本（Inno Setup 7）
#define MyAppName "原神瘦身"
#define MyAppVersion "1.0"
#define MyAppExeName "原神瘦身.exe"

[Setup]
AppId={{B6F2A1C4-7D3E-4A9B-9C1F-3E5D8A2B7C61}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppName}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=auto
DisableDirPage=no
UsePreviousAppDir=yes
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=原神瘦身_Setup_v{#MyAppVersion}
SetupIconFile=app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ArchitecturesAllowed=x86 x64compatible

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: checkedonce

[Files]
Source: "原神瘦身.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "校验值.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\使用说明"; Filename: "{app}\使用说明.txt"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 {#MyAppName}"; Flags: nowait skipifsilent postinstall

[UninstallDelete]
Type: files; Name: "{app}\原神瘦身.ini"
Type: files; Name: "{app}\清理日志_*.txt"

[Code]
{ 安装完成后给一句提示。判断要扫所有盘符，不能只看系统盘，否则游戏装在 D/E 盘就会误报"没找到" }
function GameOnRoot(Root: String): Boolean;
begin
  Result :=
    FileExists(Root + '\miHoYo Launcher\games\Genshin Impact Game\YuanShen.exe') or
    FileExists(Root + '\miHoYo Launcher\games\Genshin Impact Game\GenshinImpact.exe') or
    FileExists(Root + '\games\Genshin Impact Game\YuanShen.exe') or
    FileExists(Root + '\games\Genshin Impact Game\GenshinImpact.exe') or
    FileExists(Root + '\Genshin Impact Game\YuanShen.exe') or
    FileExists(Root + '\Genshin Impact Game\GenshinImpact.exe') or
    FileExists(Root + '\Genshin Impact\Genshin Impact Game\GenshinImpact.exe') or
    FileExists(Root + '\Program Files\Genshin Impact\Genshin Impact Game\GenshinImpact.exe');
end;

function AnyGameFound(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := Ord('C') to Ord('Z') do
  begin
    if GameOnRoot(Chr(I) + ':') then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if AnyGameFound() then
      MsgBox('安装完成。程序启动后会自动定位原神目录，直接点「开始扫描」即可。', mbInformation, MB_OK)
    else
      MsgBox('安装完成。这台机器上没有找到常见的原神安装位置；' + #13#10 +
             '如果游戏装在别的盘或别的目录，启动后点「浏览…」选择 Genshin Impact Game 文件夹即可。', mbInformation, MB_OK);
  end;
end;
