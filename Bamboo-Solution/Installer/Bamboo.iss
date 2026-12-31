; Dibuat lewat build.ps1. Memasang untuk pengguna aktif, tanpa hak administrator.
; Nomor versi dibaca dari Bamboo.exe, jadi cukup diubah di AssemblyInfo.cs.
#define Major
#define Minor
#define Patch
#define Build
#expr GetVersionComponents("Output\app\Bamboo.exe", Major, Minor, Patch, Build)
#define Version Str(Major) + "." + Str(Minor) + (Patch > 0 ? "." + Str(Patch) : "")
#define Site "https://github.com/agnanzakariya/bamboo-ai-personal-assistant"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId={{8C1B7E52-3D0A-4F86-9E27-5B1F0A6C2D41}
AppName=Bamboo
AppVersion={#Version}
AppVerName=Bamboo {#Version}
AppPublisher=Agnan Zakariya
AppPublisherURL={#Site}
AppSupportURL={#Site}/issues
VersionInfoVersion={#Version}
DefaultDirName={autopf}\Bamboo
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
MinVersion=10.0
WizardStyle=modern
WizardImageFile=side-1.bmp,side-2.bmp,side-3.bmp
WizardSmallImageFile=small-1.bmp,small-2.bmp,small-3.bmp
SetupIconFile=..\Bamboo\pet.ico
UninstallDisplayIcon={app}\Bamboo.exe
UninstallDisplayName=Bamboo
OutputDir=Output
OutputBaseFilename=Bamboo-Setup
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no

[Messages]
SetupAppTitle=Pasang Bamboo
SetupWindowTitle=Pasang %1
UninstallAppTitle=Hapus Bamboo
UninstallAppFullTitle=Hapus %1
WelcomeLabel1=Halo, aku Bamboo!
WelcomeLabel2=Aku akan duduk di pojok layarmu untuk mengingatkan, membuka aplikasi, dan menemani ngobrol.%n%nPemasangan ini hanya untuk akun Windows-mu dan tidak perlu hak administrator.
ClickNext=Klik Lanjut untuk meneruskan, atau Batal untuk keluar.
ButtonNext=&Lanjut
ButtonBack=&Kembali
ButtonInstall=&Pasang
ButtonCancel=Batal
ButtonFinish=&Selesai
ButtonYes=&Ya
ButtonNo=&Tidak
ButtonOK=OK
WizardSelectTasks=Pilihan pemasangan
SelectTasksDesc=Atur bagaimana Bamboo dibuka.
SelectTasksLabel2=Pilih yang kamu inginkan, lalu klik Pasang. Semuanya bisa diubah nanti.
WizardPreparing=Bersiap memasang
PreparingDesc=Memeriksa komputermu sebelum Bamboo dipasang.
CannotContinue=Pemasangan belum bisa dilanjutkan. Klik Batal untuk keluar.
WizardInstalling=Memasang
InstallingLabel=Tunggu sebentar, Bamboo sedang dipasang.
FinishedHeadingLabel=Bamboo sudah siap
FinishedLabel=Bamboo sudah terpasang. Klik pandanya untuk mulai ngobrol, atau tekan Ctrl+Alt+B.
FinishedLabelNoIcons=Bamboo sudah terpasang. Klik pandanya untuk mulai ngobrol, atau tekan Ctrl+Alt+B.
ClickFinish=Klik Selesai untuk menutup pemasangan.
ExitSetupTitle=Batalkan pemasangan
ExitSetupMessage=Bamboo belum terpasang. Yakin ingin keluar?
StatusExtractFiles=Menyalin file...
StatusCreateIcons=Membuat pintasan...
StatusCreateRegistryEntries=Menyimpan pengaturan...
StatusSavingUninstall=Menyimpan informasi penghapusan...
StatusRunProgram=Menyelesaikan pemasangan...
StatusUninstalling=Menghapus %1...
ConfirmUninstall=Hapus %1 dari komputer ini?
UninstallStatusLabel=Tunggu sebentar, %1 sedang dihapus.
WizardUninstalling=Status penghapusan
UninstalledAll=%1 sudah dihapus.
UninstalledMost=%1 sudah dihapus. Beberapa file tidak bisa dihapus dan boleh dihapus sendiri.
RunEntryExec=Buka %1

[Tasks]
Name: autostart; Description: "Nyalakan Bamboo setiap kali Windows dimulai"
Name: desktop; Description: "Buat pintasan di desktop"; Flags: unchecked

[Files]
Source: "Output\app\Bamboo.exe"; Flags: dontcopy
Source: "Output\app\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion
Source: "..\Panduan.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\LICENSE"; DestDir: "{app}"; DestName: "Lisensi.txt"; Flags: ignoreversion
Source: "Lisensi-Pustaka.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Bamboo"; Filename: "{app}\Bamboo.exe"; Comment: "Panda asisten di desktopmu"
Name: "{autodesktop}\Bamboo"; Filename: "{app}\Bamboo.exe"; Tasks: desktop

[Registry]
; Nilai yang sama dengan menu "Jalankan saat Windows mulai" di aplikasi.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "Bamboo"; ValueData: """{app}\Bamboo.exe"""; Tasks: autostart
Root: HKCU; Subkey: "{#RunKey}"; ValueType: none; ValueName: "Bamboo"; Flags: deletevalue; Tasks: not autostart

[Run]
Filename: "{app}\Bamboo.exe"; Description: "Buka Bamboo sekarang"; Flags: nowait postinstall skipifsilent
; Dari tombol Update di Bamboo Info: buka lagi setelah selesai.
Filename: "{app}\Bamboo.exe"; Parameters: "--updated"; Flags: nowait; Check: Updating

[Code]
var
  Asked, Stopped, Installed: Boolean;

function Updating: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/UPDATE') = 0 then
      Result := True;
end;

function InitializeSetup: Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('Bamboo memerlukan .NET Framework 4.8. Pasang lewat Windows Update, lalu jalankan pemasangan ini lagi.', mbError, MB_OK, IDOK);
end;

{ Saat memperbarui, hormati pilihan pengguna yang sudah mematikan autostart dari menu Bamboo. }
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
  if (CurPageID = wpSelectTasks) and not Asked then
  begin
    Asked := True;
    if RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8C1B7E52-3D0A-4F86-9E27-5B1F0A6C2D41}_is1') then
      if RegValueExists(HKCU, '{#RunKey}', 'Bamboo') then
        WizardSelectTasks('autostart')
      else
        WizardSelectTasks('!autostart');
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if CheckForMutexes('Bamboo.Desktop.Companion') then
  begin
    ExtractTemporaryFile('Bamboo.exe');
    Exec(ExpandConstant('{tmp}\Bamboo.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(300);
    Stopped := not CheckForMutexes('Bamboo.Desktop.Companion');
    if not Stopped then
      Result := 'Bamboo versi lama masih berjalan. Klik kanan pandanya, pilih Keluar, lalu klik Kembali dan coba lagi.';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    Installed := True;
end;

{ Kalau pembaruan gagal di tengah jalan, nyalakan lagi Bamboo yang lama. }
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if Updating and Stopped and not Installed then
    Exec(ExpandConstant('{app}\Bamboo.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

function InitializeUninstall: Boolean;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{app}\Bamboo.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(300);
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RegDeleteValue(HKCU, '{#RunKey}', 'Bamboo');
end;
