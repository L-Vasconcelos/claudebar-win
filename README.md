# ClaudeBar for Windows

Mostra o uso do seu plano do Claude (Pro/Max) como **dois anéis na barra de tarefas**, colados à
esquerda da bandeja do Windows:

- **anel de dentro**: sessão de 5 horas
- **anel de fora**: semana (7 dias)

Cores: verde-água até 70%, âmbar a partir de 70%, vermelho a partir de 90% e cinza quando a leitura
está velha (mais de 30 min). Sem janela, sem dashboard.

| Ação | Resultado |
|---|---|
| Passar o mouse | Tooltip com % e reset de cada janela |
| Clique | Painel com 5h, 7d, Opus/Sonnet (quando o plano tem), fonte e hora da leitura |
| Botão direito | Atualizar agora · Iniciar com o Windows · Sair |
| Passar de 90% | Aviso do Windows, uma vez por janela (rearma abaixo de 85%) |

## Instalar

1. Baixe o `ClaudeBar-Setup-x.y.z.exe` (na aba Releases ou com quem te mandou) e execute.
   Não pede administrador: instala só para o seu usuário.
2. O Windows pode mostrar "O Windows protegeu o computador" (SmartScreen), porque o instalador não
   tem assinatura digital. Clique em **Mais informações → Executar assim mesmo**.
3. Deixe marcado "Iniciar o ClaudeBar junto com o Windows" e conclua. Os anéis aparecem ao lado da
   bandeja.

Para funcionar, o Claude Code precisa estar logado na sua conta Pro/Max (`claude` no terminal, uma
vez). Para desinstalar: Configurações → Aplicativos → ClaudeBar. A desinstalação remove o atalho de
inicialização e o estado salvo, e não toca em `~/.claude`.

## De onde vem o uso

1. **API da Anthropic** (`GET api.anthropic.com/api/oauth/usage`), o mesmo endpoint do `/usage` do
   Claude Code, com o token que o Claude Code deixa em `~/.claude/.credentials.json`.
   - **Só leitura**: o app nunca renova o token nem grava nada em `~/.claude`. Se o token vencer,
     o painel avisa e o Claude Code renova sozinho na próxima vez que for usado.
   - Lê a cada 5 min. Num 429, pausa pelo tempo pedido (mínimo 5 min), e a pausa sobrevive a
     reinícios do app.
2. **Claude Desktop** (`%APPDATA%\Claude\plan-usage-history.json`), como reserva quando a API não
   responde. Só traz 5h e 7d, com reset estimado, filtrado pela organização logada no Claude Code.

A última leitura fica em `%APPDATA%\ClaudeBarWin\state.json`, para o app abrir já com dados.

## Requisitos

- Windows 11 com a barra de tarefas na horizontal (em cima ou embaixo). Com barra vertical, ou se
  a barra não for encontrada, o app usa um ícone comum da bandeja com os mesmos anéis.
- Claude Code logado com uma conta Pro/Max.
- .NET 9 (o executável publicado já vem com o runtime).

## Rodar e publicar

```powershell
.\run.ps1            # compila e roda (Release)
.\run.ps1 publish    # exe único em .\publish\ClaudeBarWin.exe
dotnet test ClaudeBarWin.Tests
```

Gerar o instalador (precisa do Inno Setup 6: `winget install JRSoftware.InnoSetup --scope user`):

```powershell
powershell -File scripts\release.ps1 -Version 0.4.0            # roda testes, publica e gera dist\ClaudeBar-Setup-0.4.0.exe
powershell -File scripts\release.ps1 -Version 0.4.0 -Publish   # idem e cria a release no GitHub
```

Para conferir o visual sem abrir o app:

```powershell
ClaudeBarWin.exe --preview C:\caminho\da\pasta
```

gera PNGs dos anéis (4 estados, 100% e 150%, barra escura e clara) e do painel em várias situações.

## Estrutura

```
Program.cs            instância única e modo --preview
TrayContext.cs        timers, menu, aviso e ligação entre as partes
Data/                 leitura do uso (sem interface): conta, API, Claude Desktop, estado, textos
Tray/                 janela dos anéis sobre a barra, painel, cores e desenho
Infra/                DPI, gravação atômica, atalho de inicialização
Resources/app.ico     ícone do exe e do instalador
installer/            script do Inno Setup
scripts/release.ps1   testes + publish + instalador (+ release no GitHub)
```

Projeto derivado de [Yovancas/claudebar-win](https://github.com/Yovancas/claudebar-win).
