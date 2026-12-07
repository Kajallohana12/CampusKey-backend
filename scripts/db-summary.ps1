# CampusKey (DUID) — Interactive Database Explorer & Health Summary
# Run this anytime in PowerShell: .\scripts\db-summary.ps1

$ErrorActionPreference = 'Stop'
$connectionString = 'Server=KAJAL-LOHANA\SQLEXPRESS;Database=CampusKeyDb;Trusted_Connection=True;TrustServerCertificate=True;'

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "     CAMPUSKEY (DUID) — MICROSOFT SQL SERVER SUMMARY        " -ForegroundColor Yellow
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "Connecting to KAJAL-LOHANA\SQLEXPRESS -> CampusKeyDb..." -ForegroundColor DarkGray

try {
    $conn = New-Object System.Data.SqlClient.SqlConnection($connectionString)
    $conn.Open()
    Write-Host "Connected successfully! Database is healthy and online." -ForegroundColor Green
    Write-Host ""

    # 1. Total records overview
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = @"
SELECT 
    t.name AS TableName,
    p.rows AS TotalRows
FROM sys.tables t
INNER JOIN sys.partitions p ON t.object_id = p.object_id
WHERE p.index_id IN (0, 1) AND p.rows > 0
ORDER BY p.rows DESC, t.name ASC;
"@
    $adapter = New-Object System.Data.SqlClient.SqlDataAdapter($cmd)
    $table = New-Object System.Data.DataTable
    $adapter.Fill($table) | Out-Null

    Write-Host "--- ACTIVE TABLES & RECORD COUNTS ---" -ForegroundColor Yellow
    $table | Format-Table -AutoSize

    # 2. Key entities summary
    function Get-Scalar($query) {
        $c = $conn.CreateCommand()
        $c.CommandText = $query
        return $c.ExecuteScalar()
    }

    $usersCount = Get-Scalar "SELECT COUNT(*) FROM Users"
    $studentsCount = Get-Scalar "SELECT COUNT(*) FROM StudentProfiles"
    $cardsCount = Get-Scalar "SELECT COUNT(*) FROM DigitalCards"
    $borrowCount = Get-Scalar "SELECT COUNT(*) FROM BorrowPosts"
    $auditCount = Get-Scalar "SELECT COUNT(*) FROM AuditLogs"
    $deptCount = Get-Scalar "SELECT COUNT(*) FROM Departments"

    Write-Host "--- QUICK CAMPUS METRICS ---" -ForegroundColor Yellow
    Write-Host "  Registered Accounts:     $usersCount" -ForegroundColor White
    Write-Host "  Student Profiles:        $studentsCount" -ForegroundColor White
    Write-Host "  Digital ID Cards:        $cardsCount" -ForegroundColor White
    Write-Host "  Borrow & Lend Requests:  $borrowCount" -ForegroundColor White
    Write-Host "  Security Audit Events:   $auditCount" -ForegroundColor White
    Write-Host "  Academic Departments:    $deptCount" -ForegroundColor White
    Write-Host ""

    # 3. Recent 5 audit logs
    Write-Host "--- RECENT AUDIT LOGS (SECURITY TRAIL) ---" -ForegroundColor Yellow
    $cmd.CommandText = @"
SELECT TOP 5
    Action,
    COALESCE(u.FullName, u.Username, 'System') AS Actor,
    a.CreatedAtUtc AS [Timestamp]
FROM AuditLogs a
LEFT JOIN Users u ON a.UserId = u.Id
ORDER BY a.CreatedAtUtc DESC;
"@
    $auditTable = New-Object System.Data.DataTable
    $adapter.SelectCommand = $cmd
    $adapter.Fill($auditTable) | Out-Null
    $auditTable | Format-Table -AutoSize

    $conn.Close()
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "To view in SSMS, open: CAMPUSKEY_EASY_VIEWER.sql" -ForegroundColor Green
    Write-Host "============================================================" -ForegroundColor Cyan
}
catch {
    Write-Host "Error connecting to SQL Server: $_" -ForegroundColor Red
    Write-Host "Make sure the SQL Server (SQLEXPRESS) service is started in services.msc." -ForegroundColor Yellow
}
