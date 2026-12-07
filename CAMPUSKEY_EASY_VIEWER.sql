-- ================================================================================
-- CAMPUSKEY (DUID) — MASTER DATABASE EXPLORER & ONE-CLICK QUERY VIEWER
-- ================================================================================
-- HOW TO USE:
-- 1. In SSMS, click anywhere inside this file.
-- 2. Highlight ANY section you want to view with your mouse.
-- 3. Press F5 (or click the green [! Execute] button at the top).
-- ================================================================================

USE CampusKeyDb;
GO


-- ================================================================================
-- 📊 QUERY 1: ALL 35 TABLES & THEIR LIVE RECORD COUNTS (OVERVIEW)
-- (Run this first to see every table and how many records exist!)
-- ================================================================================
SELECT 
    t.name AS [Table Name],
    p.rows AS [Total Records]
FROM sys.tables t
INNER JOIN sys.partitions p ON t.object_id = p.object_id
WHERE p.index_id IN (0, 1)
ORDER BY p.rows DESC, t.name ASC;
GO


-- ================================================================================
-- 👥 QUERY 2: ALL USERS & ACCOUNTS (STUDENTS, STAFF, ADMINS)
-- ================================================================================
SELECT 
    Id AS [User ID],
    Username,
    FullName AS [Full Name],
    Email,
    Phone,
    CASE Role
        WHEN 0 THEN 'Student'
        WHEN 1 THEN 'Faculty'
        WHEN 2 THEN 'Department Admin'
        WHEN 3 THEN 'Super Admin'
        WHEN 4 THEN 'Security Guard'
        WHEN 5 THEN 'Library Staff'
        WHEN 6 THEN 'Lab Admin'
        WHEN 7 THEN 'SSC Staff'
        ELSE CAST(Role AS VARCHAR)
    END AS [Role],
    CASE IsActive WHEN 1 THEN 'Active' ELSE 'Disabled' END AS [Status],
    CreatedAtUtc AS [Registered On (UTC)]
FROM Users
ORDER BY CreatedAtUtc DESC;
GO


-- ================================================================================
-- 🎓 QUERY 3: STUDENT PROFILES & ACADEMIC DATA
-- ================================================================================
SELECT 
    sp.RegNo AS [Registration No],
    u.FullName AS [Student Name],
    u.Email AS [University Email],
    sp.Program,
    sp.Batch,
    sp.Semester,
    d.Name AS [Department],
    sp.AdmissionDate AS [Enrolled Date]
FROM StudentProfiles sp
INNER JOIN Users u ON sp.UserId = u.Id
LEFT JOIN Departments d ON sp.DepartmentId = d.Id
ORDER BY sp.RegNo ASC;
GO


-- ================================================================================
-- 💳 QUERY 4: ISSUED DIGITAL STUDENT ID CARDS
-- ================================================================================
SELECT 
    c.CardNumber AS [Card Serial],
    u.FullName AS [Student Name],
    sp.RegNo AS [Reg Number],
    CASE c.Status
        WHEN 0 THEN 'Active (Valid)'
        WHEN 1 THEN 'Pending Approval'
        WHEN 2 THEN 'Revoked'
        ELSE 'Unknown'
    END AS [Card Status],
    c.IssuedAtUtc AS [Issued Date (UTC)],
    c.ExpiresAtUtc AS [Expiry Date (UTC)]
FROM DigitalCards c
INNER JOIN Users u ON c.StudentUserId = u.Id
LEFT JOIN StudentProfiles sp ON u.Id = sp.UserId
ORDER BY c.IssuedAtUtc DESC;
GO


-- ================================================================================
-- 🔄 QUERY 5: BORROW & LEND RESOURCE EXCHANGE POSTS
-- ================================================================================
SELECT 
    p.Title AS [Item Needed],
    p.Category,
    u.FullName AS [Requested By],
    CASE p.Status
        WHEN 0 THEN 'Open (Seeking Lender)'
        WHEN 1 THEN 'Claimed / Offered'
        WHEN 2 THEN 'Completed'
        WHEN 3 THEN 'Cancelled'
        ELSE 'Other'
    END AS [Request Status],
    p.CreatedAtUtc AS [Posted At (UTC)]
FROM BorrowPosts p
INNER JOIN Users u ON p.OwnerUserId = u.Id
ORDER BY p.CreatedAtUtc DESC;
GO


-- ================================================================================
-- 🤝 QUERY 6: PEER LENDING OFFERS & ACTIVE HANDOVERS
-- ================================================================================
SELECT 
    p.Title AS [Item],
    lender.FullName AS [Lender],
    borrower.FullName AS [Borrower],
    h.HandedOverAtUtc AS [Handover Time],
    h.DueAtUtc AS [Return Deadline],
    CASE h.Status
        WHEN 0 THEN 'Active (Borrowed)'
        WHEN 1 THEN 'Overdue ⚠️'
        WHEN 2 THEN 'Returned & Verified'
        ELSE 'Other'
    END AS [Loan Status]
FROM BorrowHandovers h
INNER JOIN BorrowPosts p ON h.PostId = p.Id
INNER JOIN Users lender ON h.LenderUserId = lender.Id
INNER JOIN Users borrower ON h.BorrowerUserId = borrower.Id
ORDER BY h.HandedOverAtUtc DESC;
GO


-- ================================================================================
-- 🛡️ QUERY 7: REAL-TIME SECURITY AUDIT LOGS (SIGN-INS, 2FA, ACTIONS)
-- ================================================================================
SELECT TOP 25
    a.Action AS [Security Event],
    COALESCE(u.FullName, u.Username, 'System Node') AS [Actor],
    a.IpAddress AS [IP Address],
    a.Entity AS [Affected Entity],
    a.CreatedAtUtc AS [Timestamp (UTC)]
FROM AuditLogs a
LEFT JOIN Users u ON a.UserId = u.Id
ORDER BY a.CreatedAtUtc DESC;
GO


-- ================================================================================
-- 🏛️ QUERY 8: UNIVERSITY DEPARTMENTS
-- ================================================================================
SELECT 
    Id,
    Name AS [Department Name],
    Code AS [Department Code],
    CASE IsActive WHEN 1 THEN 'Active' ELSE 'Inactive' END AS [Status]
FROM Departments
ORDER BY Name ASC;
GO


-- ================================================================================
-- 🔐 QUERY 9: ENCRYPTED BIOMETRIC FACE EMBEDDINGS (SECURITY DEMO)
-- ================================================================================
SELECT 
    u.FullName AS [Student Name],
    f.ModelName AS [AI Biometric Model],
    f.LivenessScore AS [Anti-Spoof Score],
    LEFT(f.EmbeddingProtected, 40) + '... [ENCRYPTED VIA DATA PROTECTION]' AS [Protected 512-D Vector],
    f.ConsentAtUtc AS [Consent Given (UTC)]
FROM FaceEmbeddings f
INNER JOIN Users u ON f.UserId = u.Id;
GO
