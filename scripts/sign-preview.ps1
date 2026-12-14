# Use only on a disposable Windows CI runner. Never publish the private key.
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot\.."
$app = (Resolve-Path 'dist\H-Terminal-win-x64-Portable\H-Terminal.exe').Path
$out = (New-Item -ItemType Directory -Path signed -Force).FullName
$setup = Join-Path $out 'setup.exe'
$cert = New-SelfSignedCertificate -Subject 'CN=H-Terminal Preview (Self-Signed)' -Type CodeSigningCert -KeyExportPolicy NonExportable -KeyLength 3072 -HashAlgorithm SHA256 -CertStoreLocation Cert:\CurrentUser\My
$thumb = $cert.Thumbprint
try {
    $public = Export-Certificate -Cert $cert -FilePath "$out\H-Terminal.cer"
    Import-Certificate -FilePath $public.FullName -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
    function Protect-PreviewBinary([string]$Path) {
        Set-AuthenticodeSignature -FilePath $Path -Certificate $cert -HashAlgorithm SHA256 | Out-Null
        $check = Get-AuthenticodeSignature -FilePath $Path
        if ($check.Status -ne 'Valid' -or $check.SignerCertificate.Thumbprint -ne $thumb) {
            throw "Signature verification failed for $Path ($($check.StatusMessage))"
        }
        Write-Host "Verified $Path against preview certificate $thumb"
    }
    # Keep standard portable packages and their original checksums unchanged.
    $copy = Join-Path $env:RUNNER_TEMP 'original.exe'
    Copy-Item $app $copy
    try {
        Protect-PreviewBinary $app
        & "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" "/O$out" '/Fsetup' 'installer\H-Terminal.iss'
        if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }
        Protect-PreviewBinary $setup
        $hash = (Get-FileHash $setup -Algorithm SHA256).Hash
        Write-Host "Setup SHA256 $hash"
        "$hash  setup.exe" | Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
    } finally { Move-Item $copy $app -Force }
} finally {
    Remove-Item "Cert:\LocalMachine\Root\$thumb" -ErrorAction SilentlyContinue
    Remove-Item "Cert:\CurrentUser\My\$thumb" -DeleteKey
}
