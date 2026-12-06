# C1.12: prepara o backup criptografado. Rode como o SEU usuário (o mesmo do serviço), não precisa ser administrador.
# 1) Confere o 7-Zip.
# 2) Cadastra a senha do backup no Gerenciador de Credenciais (o cmdkey pergunta a senha; ela não passa por arquivo).
# 3) Testa criptografar e abrir um arquivo com essa senha, do jeito que o worker faz (senha pela entrada padrão).
# 4) Dá ao usuário do banco permissão de criar o banco temporário do teste mensal de restauração.
$ErrorActionPreference = "Stop"
$alvo = "PulsarHabits-backup"
$sevenZip = Join-Path $env:ProgramFiles "7-Zip\7z.exe"

if (-not (Test-Path $sevenZip)) {
    Write-Host "7-Zip não encontrado. Instale com:  winget install --id 7zip.7zip -e   e rode este script de novo."
    return
}
Write-Host "7-Zip: ok"

$existe = (cmdkey /list:$alvo) -match "Destino|Target"
if (-not $existe) {
    Write-Host ""
    Write-Host "Escolha a senha do backup. GUARDE-A TAMBÉM FORA DESTE PC (gerenciador de senhas ou papel):"
    Write-Host "se o PC morrer, sem ela os backups no Drive não abrem."
    Write-Host "Use só letras sem acento, números e símbolos comuns (a senha passa pela entrada padrão do 7-Zip)."
    cmdkey /generic:$alvo /user:backup /pass
    if ($LASTEXITCODE -ne 0) { throw "cmdkey falhou." }
}
Write-Host "Senha no Gerenciador de Credenciais: ok ($alvo)"

# Teste de ida e volta: lê a senha pelo mesmo caminho que o worker (CredRead) e passa pela entrada padrão do 7-Zip.
Add-Type -Namespace SP -Name Cred -MemberDefinition @'
[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CredRead(string target, int type, int flags, out IntPtr cred);
[DllImport("advapi32.dll")] public static extern void CredFree(IntPtr buffer);
public static string Ler(string alvo) {
    IntPtr p; if (!CredRead(alvo, 1, 0, out p)) return null;
    try { int tam = Marshal.ReadInt32(p, 32); IntPtr blob = Marshal.ReadIntPtr(p, 40);
          return Marshal.PtrToStringUni(blob, tam / 2); } finally { CredFree(p); }
}
'@
$senha = [SP.Cred]::Ler($alvo)
if (-not $senha) { throw "Não consegui ler a senha cadastrada." }
$tmp = Join-Path $env:TEMP "sp-teste-7z"
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $tmp | Out-Null
"teste" | Set-Content "$tmp\a.txt"
"$senha`n$senha" | & $sevenZip a -t7z -mhe=on "$tmp\t.7z" "$tmp\a.txt" -p -y -bso0 -bsp0
if ($LASTEXITCODE -ne 0) { throw "7-Zip não aceitou a senha pela entrada padrão (código $LASTEXITCODE)." }
"$senha" | & $sevenZip t "$tmp\t.7z" -p -bso0 -bsp0
$ok = $LASTEXITCODE -eq 0
"errada" | & $sevenZip t "$tmp\t.7z" -p -bso0 -bsp0 2>$null
$recusaErrada = $LASTEXITCODE -ne 0
$senha = $null
Remove-Item $tmp -Recurse -Force
if (-not ($ok -and $recusaErrada)) { throw "Teste de criptografia falhou (abre com a certa: $ok; recusa a errada: $recusaErrada)." }
Write-Host "Criptografia: ok (abre com a senha certa, recusa a errada)"

# Permissão de criar banco para o teste mensal de restauração.
$cfg = Get-Content (Join-Path $env:LOCALAPPDATA "PulsarHabits\config.json") -Raw -Encoding UTF8 | ConvertFrom-Json
if ($cfg.POSTGRES_ADMIN_PASSWORD) {
    $env:PGPASSWORD = $cfg.POSTGRES_ADMIN_PASSWORD
    & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h 127.0.0.1 -U postgres -d postgres -q -c "ALTER ROLE pulsar_app CREATEDB"
    Remove-Item Env:PGPASSWORD
    Write-Host "Banco: pulsar_app pode criar o banco temporário do teste de restauração"
}
Write-Host ""
Write-Host "Pronto. O próximo backup (2h30) já sai criptografado. Restauração: docs\restauracao.md"
