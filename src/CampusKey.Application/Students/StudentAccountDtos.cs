namespace CampusKey.Application.Students;

/// <summary>
/// Student account creation by a Department Admin or Super Admin.
/// Username is locked to the student's registration number and starts with a
/// one-time temporary password requiring password change on first sign-in.
/// </summary>
public sealed record CreateStudentRequest(
    string FullName,
    string RegNo,
    Guid? DepartmentId = null,
    string? Email = null,
    string? Phone = null,
    string? Program = null,
    string? Batch = null,
    int? Semester = null);

public sealed record StudentAccountDto(
    Guid Id,
    string Username,
    string FullName,
    string? Email,
    string? Phone,
    Guid? DepartmentId,
    string? DepartmentName,
    string? Program,
    string? Batch,
    int? Semester,
    bool MustChangePassword,
    string Status,
    DateTime CreatedAtUtc,
    bool HasFace = false,
    bool HasActiveCard = false);

/// <summary>
/// Returned once to the creating administrator. The temporary password is not
/// stored in plain text and cannot be retrieved later. <see cref="EmailSent"/>
/// reports whether the credentials email was accepted by SMTP; when false the
/// administrator must share the password manually.
/// </summary>
public sealed record CreateStudentResult(
    StudentAccountDto Student,
    string Username,
    string TemporaryPassword,
    bool EmailSent = false);

/// <summary>
/// Returned once when an administrator resets a student's temporary credentials.
/// </summary>
public sealed record ResetStudentCredentialsResult(
    StudentAccountDto Student,
    string Username,
    string TemporaryPassword,
    bool EmailSent = false);

public sealed record BulkImportStudentRowRequest(
    int RowNumber,
    string FullName,
    string RegNo,
    Guid? DepartmentId = null,
    string? DepartmentCode = null,
    string? Program = null,
    string? Batch = null,
    int? Semester = null,
    string? Email = null,
    string? Phone = null);

public sealed record BulkImportStudentsRequest(
    Guid? DefaultDepartmentId,
    IReadOnlyList<BulkImportStudentRowRequest> Students,
    bool SendEmails = true);

public sealed record BulkImportStudentRowResult(
    int RowNumber,
    string FullName,
    string RegNo,
    string? Email,
    string? DepartmentName,
    string Status,
    string? ErrorCode,
    string? Message,
    Guid? StudentId = null,
    string? TemporaryPassword = null,
    bool EmailSent = false);

public sealed record BulkImportStudentsResult(
    int TotalRows,
    int CreatedCount,
    int DuplicateCount,
    int ErrorCount,
    IReadOnlyList<BulkImportStudentRowResult> Results);
