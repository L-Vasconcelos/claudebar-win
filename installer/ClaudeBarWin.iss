; Instalador do ClaudeBar for Windows: por usuário, sem pedir admin.
; A versão chega por /DMyVersion=x.y.z (scripts/release.ps1).
#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif

[Setup]
; Mesmo AppId das versões anteriores: instalar por cima atualiza em vez de duplicar.
AppId={{A7C3E1F2-5B8D-4E9A-9C1F-3D2E4F6A8B0C}
AppName=ClaudeBar
AppVersion={#MyVersion}
AppVerName=ClaudeBar {#MyVersion}
VersionInfoVersion={#MyVersion}
AppPublisher=L-Vasconcelos
AppPublisherURL=https://github.com/L-Vasconcelos/claudebar-win
AppSupportURL=https://github.com/L-Vasconcelos/claudebar-win/issues
DefaultDirName={localappdata}\Programs\ClaudeBarWin
DefaultGroupName=ClaudeBar
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=ClaudeBar-Setup-{#MyVersion}
SetupIconFile=..\Resources\app.ico
UninstallDisplayIcon={app}\ClaudeBarWin.exe
UninstallDisplayName=ClaudeBar
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; O app aberto é fechado pelo [Code] abaixo, depois da confirmação; sem diálogo do Restart Manager.
CloseApplications=no
RestartApplications=no

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "startup"; Description: "Iniciar o ClaudeBar junto com o Windows"
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; Flags: unchecked

[Files]
Source: "..\publish\ClaudeBarWin.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\ClaudeBar"; Filename: "{app}\ClaudeBarWin.exe"
Name: "{userdesktop}\ClaudeBar"; Filename: "{app}\ClaudeBarWin.exe"; Tasks: desktopicon
; Mesmo nome que o app usa no menu "Iniciar com o Windows", para os dois ficarem em sincronia.
Name: "{userstartup}\ClaudeBarWin"; Filename: "{app}\ClaudeBarWin.exe"; Tasks: startup

[Run]
Filename: "{app}\ClaudeBarWin.exe"; Description: "Abrir o ClaudeBar agora"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; O atalho de inicialização pode ter sido criado pelo próprio app (menu), não só pelo instalador.
Type: files; Name: "{userstartup}\ClaudeBarWin.lnk"
Type: filesandordirs; Name: "{app}"
; Estado salvo pelo app (última leitura e pausa de 429). Nada em ~/.claude é tocado.
Type: filesandordirs; Name: "{userappdata}\ClaudeBarWin"

[Code]
// Fecha o ClaudeBar aberto para poder substituir/remover o exe. Não há nada a perder:
// o app grava o estado de forma atômica a cada leitura.
procedure CloseClaudeBar();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ClaudeBarWin.exe', '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

// Chamado depois que o usuário clica em Instalar (cancelar antes não fecha nada).
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseClaudeBar();
  Result := '';
end;

// Chamado depois da confirmação da desinstalação, antes de remover os arquivos.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    CloseClaudeBar();
end;
