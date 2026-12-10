$ErrorActionPreference = 'Stop'
sqllocaldb start MSSQLLocalDB
if ($LASTEXITCODE) { throw 'LocalDB failed to start' }
$db = "SyntunSetupTest_$([Guid]::NewGuid().ToString('N'))"
$root = (Resolve-Path "$PSScriptRoot/..").Path
$asm = [Reflection.Assembly]::LoadFrom("$root/bin/Release/net48/SyntunChangeGuard.exe")
$profile = New-Object SyntunChangeGuard.StorageProfile
$profile.Server = '(localdb)\MSSQLLocalDB'
$profile.Database = $db
$profile.TrustCertificate = $true
$setup = $asm.GetType('SyntunChangeGuard.DatabaseSetup').GetMethod('Prepare',[Reflection.BindingFlags]'Static,NonPublic')
$setup.Invoke($null,[object[]]@($profile.PSObject.BaseObject,[string]$root,''))
$conn = New-Object System.Data.SqlClient.SqlConnection "Server=(localdb)\MSSQLLocalDB;Database=$db;Integrated Security=true"
$conn.Open()
try {
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = "DECLARE @old uniqueidentifier=(SELECT Stamp FROM dbo.ChangeGuardCatalog WHERE Id=1); EXEC dbo.ChangeGuardSave @old, N'{""version"":1,""threshold"":0.92,""topics"":[]}'"
    $stamp = $cmd.ExecuteScalar()
    $setup.Invoke($null,[object[]]@($profile.PSObject.BaseObject,[string]$root,''))
    $cmd.CommandText = 'SELECT Stamp FROM dbo.ChangeGuardCatalog WHERE Id=1'
    if ($cmd.ExecuteScalar() -ne $stamp) { throw 'Repeat setup changed existing data' }
} finally { $conn.Dispose() }
