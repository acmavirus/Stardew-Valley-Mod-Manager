; Inno Setup 6 Script - Stardew Valley Mod Manager (Windows x64 / arm64)
#ifndef MyAppVersion
  #define MyAppVersion "1.2.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64-standalone"
#endif
#ifndef OutputDir
  #define OutputDir "..\release-assets"
#endif
#ifndef ArchTag
  #define ArchTag "x64"
#endif
#ifndef ArchAllowed
  #define ArchAllowed "x64compatible"
#endif

#define MyAppName "Stardew Valley Mod Manager"
#define MyAppPublisher "Stardew Valley Mod Manager"
#define MyAppExeName "StardewModManager.App.exe"
#define MyAppURL "https://github.com/acmavirus/Stardew-Valley-Mod-Manager"

[Setup]
AppId={{8E9D4F21-7C3B-4A12-9F5E-1B8A2D4C6E90}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed={#ArchAllowed}
ArchitecturesInstallIn64BitMode={#ArchAllowed}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#OutputDir}
OutputBaseFilename=StardewValleyModManager-v{#MyAppVersion}-win-{#ArchTag}-setup
SetupIconFile=..\src\StardewModManager.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=Cài đặt %1
WelcomeLabel1=Chào mừng đến với trình cài đặt [name]
WelcomeLabel2=Trình cài đặt sẽ cài [name/ver] lên máy tính của bạn.%n%nBản cài đặt đã tích hợp sẵn toàn bộ thư viện cần thiết, cài xong có thể mở dùng ngay.
ButtonNext=&Tiếp tục >
ButtonBack=< &Quay lại
ButtonInstall=&Cài đặt
ButtonFinish=&Hoàn tất
ButtonCancel=&Hủy
FinishedHeadingLabel=Hoàn tất cài đặt [name]
FinishedLabelNoIcons=Đã cài đặt xong [name] lên máy tính của bạn.
FinishedLabel=Đã cài đặt xong [name] lên máy tính của bạn. Bạn có thể mở ứng dụng từ biểu tượng vừa tạo.

[Tasks]
Name: "desktopicon"; Description: "Tạo biểu tượng ngoài màn hình (Desktop)"; GroupDescription: "Lối tắt bổ sung:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Mở {#MyAppName} ngay sau khi cài đặt"; Flags: nowait postinstall skipifsilent
