<p align="center">
  <img src="PcOptimizer/Assets/app-icon.png" alt="PC Optimizer" width="96" />
</p>

<h1 align="center">PC Optimizer</h1>

<p align="center">
  Utilitário desktop para Windows focado em otimização de desempenho, memória, limpeza de disco e jogos, construído em <strong>.NET 8 WPF</strong> com interface moderna (Fluent / Mica).
</p>

---

## Funcionalidades

- **Visão Geral (Dashboard):** monitoramento e informações de hardware do sistema.
- **Biblioteca de Jogos:** detecção automática de jogos instalados e **Game Booster** para priorizar desempenho durante a partida.
- **Serviços do Windows:** gerenciamento seguro de serviços do sistema para reduzir consumo em segundo plano.
- **Inicialização:** controle dos aplicativos iniciados junto com o Windows.
- **Memória RAM:** análise e liberação de memória RAM sob demanda.
- **Desempenho & Gaming Tweaks:** ajustes de registro, rede e planos de energia voltados para menor latência e maior FPS.
- **Limpeza & SSD:** remoção de arquivos temporários e otimização de rede/disco.
- **Backup:** criação e restauração de backups antes de aplicar alterações no sistema.

## Tecnologias

- [.NET 8](https://dotnet.microsoft.com/) (`net8.0-windows`, `win-x64`)
- **WPF** + [WPF-UI](https://github.com/lepoco/wpfui) (Fluent Design / Mica)
- [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)
- `System.Management` & `System.ServiceProcess.ServiceController`

## Requisitos

- **Para executar a versão portátil (self-contained):** Windows 10 ou Windows 11 (64-bit) com privilégios de Administrador.
- **Para compilar a partir do código-fonte:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) no Windows.

## Como compilar e executar

```powershell
# Clonar o repositório
git clone https://github.com/<seu-usuario>/<seu-repositorio>.git
cd <seu-repositorio>

# Restaurar e compilar a solução
dotnet build PcOptimizer.sln -c Release

# Executar em desenvolvimento
dotnet run --project PcOptimizer/PcOptimizer.csproj
```

## Publicação e distribuição

### 1. Executável único portátil (sem exigir .NET 8 instalado)

```powershell
dotnet publish PcOptimizer/PcOptimizer.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -p:DebugSymbols=false `
  -o dist/PcOptimizer
```

### 2. Script de publicação e assinatura digital

O repositório inclui o script [`scripts/publish-and-sign.ps1`](scripts/publish-and-sign.ps1) com suporte a publicação e assinatura digital via **Azure Trusted Signing**, certificado **.PFX** ou **Thumbprint** (repositório do Windows / token USB):

```powershell
# Apenas publicar em dist/PcOptimizer
.\scripts\publish-and-sign.ps1 -SigningMode None -SelfContained

# Publicar e assinar com Azure Trusted Signing
.\scripts\publish-and-sign.ps1 `
  -SigningMode AzureTrustedSigning `
  -TrustedSigningDlibPath "C:\tools\Azure.CodeSigning.Dlib.dll" `
  -MetadataJsonPath ".\scripts\trusted-signing-metadata.json"
```

> Use [`scripts/trusted-signing-metadata.example.json`](scripts/trusted-signing-metadata.example.json) como modelo para criar seu `scripts/trusted-signing-metadata.json` local (ignorado pelo Git).

## Estrutura do projeto

```text
.
├── .github/workflows/       # Pipeline de CI (build automático no Windows)
├── PcOptimizer/
│   ├── Assets/              # Ícones da aplicação
│   ├── Converters/          # Conversores de binding WPF
│   ├── Helpers/             # Utilitários de animação e UI
│   ├── Models/              # Modelos de domínio
│   ├── Resources/           # Estilos e tema visual XAML
│   ├── Services/            # Serviços de sistema, registro, jogos, limpeza e backup
│   ├── ViewModels/          # ViewModels (MVVM)
│   └── Views/               # Janela principal e páginas XAML
├── scripts/                 # Scripts de publicação e assinatura digital
├── PcOptimizer.sln          # Solução .NET
├── LICENSE
└── README.md
```

## Aviso

Este aplicativo realiza alterações em configurações do Windows (registro, serviços, planos de energia e arquivos temporários) e requer execução como **Administrador**. Utilize a aba **Backup** antes de aplicar otimizações avançadas.

## Licença

Distribuído sob a licença MIT. Veja o arquivo [LICENSE](LICENSE) para mais detalhes.
