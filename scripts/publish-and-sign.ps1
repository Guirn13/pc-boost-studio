<#
.SYNOPSIS
    Publica o PC Optimizer em Release (win-x64) e assina digitalmente os binários (.exe e .dll).

.DESCRIPTION
    Suporta 3 modos:
      - AzureTrustedSigning : Assina usando Azure Trusted Signing (Microsoft) + signtool.exe.
      - Pfx                 : Assina usando um certificado .pfx/.p12 de uma CA pública (OV/EV).
      - Thumbprint          : Assina usando um certificado instalado no repositório do Windows / token USB (EV).
      - None                : Apenas publica em dist\PcOptimizer sem assinar.

.EXAMPLE
    # Publicar e assinar com Azure Trusted Signing
    .\scripts\publish-and-sign.ps1 -SigningMode AzureTrustedSigning -TrustedSigningDlibPath "C:\tools\Azure.CodeSigning.Dlib.dll" -MetadataJsonPath ".\scripts\trusted-signing-metadata.json"

.EXAMPLE
    # Publicar e assinar com certificado .PFX
    .\scripts\publish-and-sign.ps1 -SigningMode Pfx -PfxPath "C:\certs\certificado.pfx" -PfxPassword "SUA_SENHA"

.EXAMPLE
    # Publicar e assinar com token USB / certificado EV pelo Thumbprint
    .\scripts\publish-and-sign.ps1 -SigningMode Thumbprint -CertThumbprint "AABBCCDD..."

.EXAMPLE
    # Apenas publicar sem assinar
    .\scripts\publish-and-sign.ps1 -SigningMode None
#>

[CmdletBinding()]
param(
    [ValidateSet("AzureTrustedSigning", "Pfx", "Thumbprint", "None")]
    [string]$SigningMode = "None",

    [switch]$SelfContained,

    [string]$OutputDir = "",

    # Azure Trusted Signing
    [string]$TrustedSigningDlibPath = "",
    [string]$MetadataJsonPath = "",

    # PFX
    [string]$PfxPath = "",
    [string]$PfxPassword = "",

    # Certificate Store / Hardware Token (EV)
    [string]$CertThumbprint = "",

    # Timestamp RFC 3161
    [string]$TimestampUrl = "http://timestamp.acs.microsoft.com"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "PcOptimizer\PcOptimizer.csproj"

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "dist\PcOptimizer"
}

function Find-DotNet {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) {
        $sdks = & $cmd.Source --list-sdks 2>$null
        if ($sdks -match "^8\.") {
            return $cmd.Source
        }
    }

    $candidates = @(
        "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe",
        "$env:USERPROFILE\.dotnet\dotnet.exe",
        "C:\Program Files\dotnet\dotnet.exe"
    )

    foreach ($path in $candidates) {
        if (Test-Path $path) {
            $sdks = & $path --list-sdks 2>$null
            if ($sdks -match "^8\.") {
                return $path
            }
        }
    }

    throw "SDK do .NET 8 não encontrado. Instale o .NET 8 SDK antes de publicar."
}

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $kitsRoot = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    if (Test-Path $kitsRoot) {
        $found = Get-ChildItem -Path $kitsRoot -Recurse -Filter "signtool.exe" -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match "\\x64\\signtool\.exe$" } |
            Sort-Object FullName -Descending |
            Select-Object -First 1

        if ($found) {
            return $found.FullName
        }
    }

    throw "signtool.exe não encontrado. Instale o Windows 10/11 SDK (Signing Tools for Desktop Apps)."
}

$dotnet = Find-DotNet
Write-Host "Usando dotnet: $dotnet" -ForegroundColor Cyan

if (Test-Path $OutputDir) {
    Remove-Item -Path $OutputDir -Recurse -Force
}

$selfContainedArg = if ($SelfContained) { "true" } else { "false" }

Write-Host "Publicando PC Optimizer (Release, win-x64, SelfContained=$selfContainedArg)..." -ForegroundColor Cyan
& $dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained $selfContainedArg `
    -o $OutputDir

if ($LASTEXITCODE -ne 0) {
    throw "Falha ao publicar o projeto (código $LASTEXITCODE)."
}

if ($SigningMode -eq "None") {
    Write-Host "Publicação concluída sem assinatura em: $OutputDir" -ForegroundColor Green
    exit 0
}

$signtool = Find-SignTool
Write-Host "Usando signtool: $signtool" -ForegroundColor Cyan

# Assina o executável principal e a DLL gerenciada do projeto (ambos precisam estar assinados para o Smart App Control)
$filesToSign = @(
    (Join-Path $OutputDir "PcOptimizer.dll"),
    (Join-Path $OutputDir "PcOptimizer.exe")
) | Where-Object { Test-Path $_ }

if ($filesToSign.Count -eq 0) {
    throw "Nenhum binário do PC Optimizer encontrado em $OutputDir."
}

foreach ($file in $filesToSign) {
    Write-Host "Assinando: $(Split-Path -Leaf $file)..." -ForegroundColor Yellow

    switch ($SigningMode) {
        "AzureTrustedSigning" {
            if (-not (Test-Path $TrustedSigningDlibPath)) {
                throw "Informe -TrustedSigningDlibPath apontando para Azure.CodeSigning.Dlib.dll."
            }
            if (-not (Test-Path $MetadataJsonPath)) {
                throw "Informe -MetadataJsonPath apontando para o arquivo JSON do Azure Trusted Signing."
            }

            & $signtool sign /v /fd SHA256 `
                /tr $TimestampUrl /td SHA256 `
                /dlib $TrustedSigningDlibPath `
                /dmdf $MetadataJsonPath `
                $file
        }

        "Pfx" {
            if (-not (Test-Path $PfxPath)) {
                throw "Certificado PFX não encontrado em: $PfxPath"
            }

            $tsUrl = if ($TimestampUrl -eq "http://timestamp.acs.microsoft.com") {
                "http://timestamp.digicert.com"
            } else {
                $TimestampUrl
            }

            $signArgs = @("sign", "/v", "/fd", "SHA256", "/f", $PfxPath, "/tr", $tsUrl, "/td", "SHA256")
            if (-not [string]::IsNullOrEmpty($PfxPassword)) {
                $signArgs += @("/p", $PfxPassword)
            }
            $signArgs += $file

            & $signtool @signArgs
        }

        "Thumbprint" {
            if ([string]::IsNullOrWhiteSpace($CertThumbprint)) {
                throw "Informe -CertThumbprint com o thumbprint SHA1 do certificado instalado."
            }

            $tsUrl = if ($TimestampUrl -eq "http://timestamp.acs.microsoft.com") {
                "http://timestamp.digicert.com"
            } else {
                $TimestampUrl
            }

            & $signtool sign /v /fd SHA256 `
                /sha1 $CertThumbprint `
                /tr $tsUrl /td SHA256 `
                $file
        }
    }

    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao assinar $file (código $LASTEXITCODE)."
    }

    Write-Host "Verificando assinatura de $(Split-Path -Leaf $file)..." -ForegroundColor Cyan
    & $signtool verify /pa /v $file
    if ($LASTEXITCODE -ne 0) {
        throw "A assinatura de $file não passou na verificação /pa."
    }
}

Write-Host "Publicação e assinatura concluídas com sucesso em: $OutputDir" -ForegroundColor Green
