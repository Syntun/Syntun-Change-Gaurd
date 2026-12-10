$ErrorActionPreference = 'Stop'
sqllocaldb start MSSQLLocalDB
if ($LASTEXITCODE) { throw 'LocalDB failed to start' }
$db = "SyntunSetupTest_$([Guid]::NewGuid().ToString('N'))"
$root = (Resolve-Path "$PSScriptRoot/..").Path
$asm = [Reflection.Assembly]::LoadFrom("$root/bin/Release/net48/SyntunChangeGuard.exe")
# LocalDB supports local named pipes only and does not negotiate TLS.
$options = [System.Data.SqlClient.SqlConnectionStringBuilder]::new()
$options.DataSource = '(localdb)\MSSQLLocalDB'
$options.InitialCatalog = $db
$options.IntegratedSecurity = $true
$setup = $asm.GetType('SyntunChangeGuard.DatabaseSetup').GetMethod('PrepareDatabase',[Reflection.BindingFlags]'Static,NonPublic')

$options.InitialCatalog = $db
$setup.Invoke($null,[object[]]@($options.PSObject.BaseObject,[string]$root,''))
$conn = New-Object System.Data.SqlClient.SqlConnection "Server=(localdb)\MSSQLLocalDB;Database=$db;Integrated Security=true"
$conn.Open()
try {
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = "DECLARE @old uniqueidentifier=(SELECT Stamp FROM dbo.ChangeGuardCatalog WHERE Id=1); EXEC dbo.ChangeGuardSave @old, N'{""version"":1,""threshold"":0.92,""topics"":[]}'"
    $stamp = $cmd.ExecuteScalar()
    
$options.InitialCatalog = $db
$setup.Invoke($null,[object[]]@($options.PSObject.BaseObject,[string]$root,''))
    $cmd.CommandText = 'SELECT Stamp FROM dbo.ChangeGuardCatalog WHERE Id=1'
    if ($cmd.ExecuteScalar() -ne $stamp) { throw 'Repeat setup changed existing data' }
} finally { $conn.Dispose() }
