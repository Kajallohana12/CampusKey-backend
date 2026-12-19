using System.Security.Cryptography;
using CampusKey.Application.Abstractions;
using CampusKey.Application.Common;
using CampusKey.Domain.Entities;
using CampusKey.Domain.Enums;

namespace CampusKey.Application.Students;

public interface IStudentAccountService
{
    Task<IReadOnlyList<StudentAccountDto>> ListAsync(
        Guid administratorId,
        CancellationToken ct = default);

    Task<CreateStudentResult> CreateAsync(
        CreateStudentRequest request,
        Guid administratorId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<ResetStudentCredentialsResult> ResetCredentialsAsync(
        Guid studentId,
        Guid administratorId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<BulkImportStudentsResult> BulkCreateAsync(
        BulkImportStudentsRequest request,
        Guid administratorId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);
}

/// <summary>
/// Lets Department Admins and Super Admins add university students to CampusKey
/// and reset temporary credentials. Each student starts with a one-time
/// temporary password (stored hashed only) and a forced password change.
/// </summary>
public class StudentAccountService : IStudentAccountService
{
    private const string TemporaryPasswordAlphabet =
        "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IDepartmentRepository _departments;
    private readonly INotificationRepository _notifications;
    private readonly IAuditLogRepository _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordService _passwords;
    private readonly IEmailSender _email;
    private readonly TimeProvider _clock;

    public StudentAccountService(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IDepartmentRepository departments,
        INotificationRepository notifications,
        IAuditLogRepository audit,
        IUnitOfWork unitOfWork,
        IPasswordService passwords,
        IEmailSender email,
        TimeProvider clock)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _departments = departments;
        _notifications = notifications;
        _audit = audit;
        _unitOfWork = unitOfWork;
        _passwords = passwords;
        _email = email;
        _clock = clock;
    }

    public async Task<IReadOnlyList<StudentAccountDto>> ListAsync(
        Guid administratorId,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var administrator = await LoadAdministratorAsync(administratorId, ct);
        var students = await _users.ListStudentsAsync(ScopeOf(administrator), now, ct);
        return students.Select(Map).ToList();
    }

    public async Task<CreateStudentResult> CreateAsync(
        CreateStudentRequest request,
        Guid administratorId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var administrator = await LoadAdministratorAsync(administratorId, ct);

        var fullName = Clean(request.FullName) ?? string.Empty;
        var regNo = (Clean(request.RegNo) ?? string.Empty).ToUpperInvariant();
        var email = Clean(request.Email)?.ToLowerInvariant();
        var phone = Clean(request.Phone);
        var program = Clean(request.Program);
        var batch = Clean(request.Batch);

        if (fullName.Length is < 3 or > 160)
        {
            throw AppException.Validation("INVALID_FULL_NAME", "Full name must be between 3 and 160 characters.");
        }

        if (regNo.Length is < 3 or > 32)
        {
            throw AppException.Validation("INVALID_REG_NO", "Registration number must be between 3 and 32 characters.");
        }

        if (email is { Length: > 160 } || (email is not null && !email.Contains('@')))
        {
            throw AppException.Validation("INVALID_EMAIL", "Enter a valid email address.");
        }

        if (phone is { Length: > 32 })
        {
            throw AppException.Validation("INVALID_PHONE", "Phone number is too long.");
        }

        if (program is { Length: > 128 } || batch is { Length: > 32 })
        {
            throw AppException.Validation("INVALID_PROGRAM", "Program or batch value is too long.");
        }

        if (request.Semester is < 1 or > 16)
        {
            throw AppException.Validation("INVALID_SEMESTER", "Semester must be between 1 and 16.");
        }

        var departmentId = ResolveDepartment(administrator, request.DepartmentId);
        var department = await _departments.GetByIdAsync(departmentId, ct)
            ?? throw AppException.Validation("INVALID_DEPARTMENT", "The selected department does not exist.");

        if (!department.IsActive)
        {
            throw AppException.Validation("INVALID_DEPARTMENT", "The selected department is not active.");
        }

        if (await _users.UsernameExistsAsync(regNo, ct))
        {
            throw AppException.Conflict(
                "REG_NO_IN_USE",
                "An account already exists for this registration number.");
        }

        if (email is not null && await _users.EmailExistsAsync(email, ct))
        {
            throw AppException.Conflict("EMAIL_IN_USE", "An account already uses this email address.");
        }

        var temporaryPassword = NewTemporaryPassword();
        var student = new User
        {
            Username = regNo,
            Role = Role.Student,
            FullName = fullName,
            Email = email,
            Phone = phone,
            DepartmentId = department.Id,
            PasswordHash = _passwords.Hash(temporaryPassword),
            MustChangePassword = true,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        student.StudentProfile = new StudentProfile
        {
            UserId = student.Id,
            RegNo = regNo,
            Program = program,
            Batch = batch,
            DepartmentId = department.Id,
            Semester = request.Semester,
            AdmissionDate = DateOnly.FromDateTime(now),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await _users.AddAsync(student, ct);

        await _notifications.AddAsync(new Notification
        {
            UserId = student.Id,
            Title = "CampusKey account created",
            Body = $"Welcome to CampusKey, {student.FullName}. Your account is {student.Username}. "
                + "Sign in with the temporary password sent to your email or provided by your department and choose a new password.",
            Type = NotificationType.Approval,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _audit.AddAsync(new AuditLog
        {
            UserId = administrator.Id,
            Action = "student.created",
            Entity = nameof(User),
            EntityId = student.Id.ToString(),
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        var emailSent = false;
        if (email is not null)
        {
            emailSent = await _email.TrySendAsync(
                AccountCredentialsEmail.Create(
                    fullName,
                    email,
                    student.Username,
                    temporaryPassword),
                ct);
        }

        var dto = new StudentAccountDto(
            student.Id,
            student.Username,
            student.FullName,
            student.Email,
            student.Phone,
            department.Id,
            department.Name,
            program,
            batch,
            request.Semester,
            student.MustChangePassword,
            "Imported",
            student.CreatedAtUtc);

        return new CreateStudentResult(
            dto,
            student.Username,
            temporaryPassword,
            emailSent);
    }

    public async Task<ResetStudentCredentialsResult> ResetCredentialsAsync(
        Guid studentId,
        Guid administratorId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var administrator = await LoadAdministratorAsync(administratorId, ct);

        var student = await _users.GetStudentByIdAsync(studentId, ct)
            ?? throw AppException.NotFound("Student");

        if (administrator.Role == Role.DepartmentAdmin)
        {
            var adminDepartmentId = administrator.DepartmentId
                ?? throw AppException.Forbidden("Your account is not assigned to a department.");

            if (student.DepartmentId != adminDepartmentId)
            {
                throw AppException.Forbidden("Department Admins can only manage students in their own department.");
            }
        }

        var temporaryPassword = NewTemporaryPassword();
        student.PasswordHash = _passwords.Hash(temporaryPassword);
        student.MustChangePassword = true;
        student.FailedLoginCount = 0;
        student.LockoutEndUtc = null;
        student.UpdatedAtUtc = now;
        _users.Update(student);

        await _refreshTokens.RevokeAllForUserAsync(student.Id, now, ct);

        await _notifications.AddAsync(new Notification
        {
            UserId = student.Id,
            Title = "CampusKey credentials reset",
            Body = "A university administrator issued a new temporary password for your CampusKey account. "
                + "Sign in with the new temporary password and choose a new personal password.",
            Type = NotificationType.Info,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _audit.AddAsync(new AuditLog
        {
            UserId = administrator.Id,
            Action = "student.credentials_reset",
            Entity = nameof(User),
            EntityId = student.Id.ToString(),
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        var emailSent = false;
        if (!string.IsNullOrWhiteSpace(student.Email))
        {
            emailSent = await _email.TrySendAsync(
                AccountCredentialsEmail.Create(
                    student.FullName ?? student.Username,
                    student.Email,
                    student.Username,
                    temporaryPassword),
                ct);
        }

        return new ResetStudentCredentialsResult(
            Map(student, status: "Imported"),
            student.Username,
            temporaryPassword,
            emailSent);
    }

    public async Task<BulkImportStudentsResult> BulkCreateAsync(
        BulkImportStudentsRequest request,
        Guid administratorId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        if (request.Students is null || request.Students.Count == 0)
        {
            throw AppException.Validation("EMPTY_IMPORT", "The uploaded file does not contain any student rows.");
        }

        if (request.Students.Count > 500)
        {
            throw AppException.Validation("IMPORT_LIMIT_EXCEEDED", "You can import at most 500 students per file.");
        }

        var now = _clock.GetUtcNow().UtcDateTime;
        var administrator = await LoadAdministratorAsync(administratorId, ct);
        var activeDepartments = await _departments.ListActiveAsync(ct);

        var departmentsById = activeDepartments.ToDictionary(d => d.Id);
        var departmentsByCode = activeDepartments
            .GroupBy(d => d.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var departmentsByName = activeDepartments
            .GroupBy(d => d.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        Department? adminDepartment = null;
        if (administrator.Role == Role.DepartmentAdmin)
        {
            var adminDepartmentId = administrator.DepartmentId
                ?? throw AppException.Forbidden("Your account is not assigned to a department.");
            if (!departmentsById.TryGetValue(adminDepartmentId, out adminDepartment))
            {
                throw AppException.Validation("INVALID_DEPARTMENT", "Your assigned department is not active.");
            }
        }

        Department? defaultDepartment = null;
        if (administrator.Role == Role.SuperAdmin
            && request.DefaultDepartmentId is { } defId
            && defId != Guid.Empty)
        {
            departmentsById.TryGetValue(defId, out defaultDepartment);
        }

        var seenRegNos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var seenEmails = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var results = new List<BulkImportStudentRowResult>(request.Students.Count);
        var createdEntries = new List<(int ResultIndex, string FullName, string? Email, string Username, string TemporaryPassword)>();

        var createdCount = 0;
        var duplicateCount = 0;
        var errorCount = 0;

        for (var i = 0; i < request.Students.Count; i++)
        {
            var row = request.Students[i];
            var rowNumber = row.RowNumber > 0 ? row.RowNumber : i + 2;
            var fullName = Clean(row.FullName) ?? string.Empty;
            var regNo = (Clean(row.RegNo) ?? string.Empty).ToUpperInvariant();
            var email = Clean(row.Email)?.ToLowerInvariant();
            var phone = Clean(row.Phone);
            var program = Clean(row.Program);
            var batch = Clean(row.Batch);
            var deptCodeOrName = Clean(row.DepartmentCode);

            if (fullName.Length is < 3 or > 160)
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_FULL_NAME", "Full name must be between 3 and 160 characters."));
                continue;
            }

            if (regNo.Length is < 3 or > 32)
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_REG_NO", "Registration number must be between 3 and 32 characters."));
                continue;
            }

            if (email is { Length: > 160 } || (email is not null && !email.Contains('@')))
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_EMAIL", "Enter a valid email address."));
                continue;
            }

            if (phone is { Length: > 32 })
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_PHONE", "Phone number is too long (max 32 characters)."));
                continue;
            }

            if (program is { Length: > 128 } || batch is { Length: > 32 })
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_PROGRAM", "Program or batch value is too long."));
                continue;
            }

            if (row.Semester is < 1 or > 16)
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_SEMESTER", "Semester must be between 1 and 16."));
                continue;
            }

            Department? department = null;
            string? deptError = null;
            if (administrator.Role == Role.DepartmentAdmin)
            {
                department = adminDepartment;
                if (row.DepartmentId is { } reqDeptId && reqDeptId != Guid.Empty && reqDeptId != adminDepartment!.Id)
                {
                    deptError = "Department Admins can only add students in their own department.";
                }
                else if (deptCodeOrName is not null && !MatchesDepartmentText(deptCodeOrName, adminDepartment!))
                {
                    deptError = $"Department '{deptCodeOrName}' is outside your assigned department ({adminDepartment!.Code}).";
                }
            }
            else
            {
                if (row.DepartmentId is { } reqDeptId && reqDeptId != Guid.Empty)
                {
                    departmentsById.TryGetValue(reqDeptId, out department);
                }
                else if (deptCodeOrName is not null)
                {
                    department = ResolveDepartmentByText(deptCodeOrName, departmentsByCode, departmentsByName)
                        ?? defaultDepartment;
                }
                else
                {
                    department = defaultDepartment;
                }

                if (department is null)
                {
                    deptError = deptCodeOrName is not null
                        ? $"Unknown or inactive department '{deptCodeOrName}'."
                        : "Department is required (set a default department or include a Department column).";
                }
            }

            if (deptError is not null || department is null)
            {
                errorCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, deptCodeOrName,
                    "Error", "INVALID_DEPARTMENT", deptError ?? "Invalid department."));
                continue;
            }

            if (seenRegNos.TryGetValue(regNo, out var firstRegRow))
            {
                duplicateCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, department.Name,
                    "Duplicate", "DUPLICATE_IN_FILE_REG_NO",
                    $"Duplicate registration number in file (same as row {firstRegRow}) — skipped."));
                continue;
            }

            if (email is not null && seenEmails.TryGetValue(email, out var firstEmailRow))
            {
                duplicateCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, department.Name,
                    "Duplicate", "DUPLICATE_IN_FILE_EMAIL",
                    $"Duplicate email address in file (same as row {firstEmailRow}) — skipped."));
                continue;
            }

            if (await _users.UsernameExistsAsync(regNo, ct))
            {
                duplicateCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, department.Name,
                    "Duplicate", "REG_NO_IN_USE",
                    "Duplicate registration number — already registered in CampusKey. Skipped."));
                continue;
            }

            if (email is not null && await _users.EmailExistsAsync(email, ct))
            {
                duplicateCount++;
                results.Add(new BulkImportStudentRowResult(
                    rowNumber, fullName, regNo, email, department.Name,
                    "Duplicate", "EMAIL_IN_USE",
                    "Duplicate email address — already registered in CampusKey. Skipped."));
                continue;
            }

            seenRegNos[regNo] = rowNumber;
            if (email is not null)
            {
                seenEmails[email] = rowNumber;
            }

            var temporaryPassword = NewTemporaryPassword();
            var student = new User
            {
                Username = regNo,
                Role = Role.Student,
                FullName = fullName,
                Email = email,
                Phone = phone,
                DepartmentId = department.Id,
                PasswordHash = _passwords.Hash(temporaryPassword),
                MustChangePassword = true,
                IsActive = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };

            student.StudentProfile = new StudentProfile
            {
                UserId = student.Id,
                RegNo = regNo,
                Program = program,
                Batch = batch,
                DepartmentId = department.Id,
                Semester = row.Semester,
                AdmissionDate = DateOnly.FromDateTime(now),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };

            await _users.AddAsync(student, ct);

            await _notifications.AddAsync(new Notification
            {
                UserId = student.Id,
                Title = "CampusKey account created",
                Body = $"Welcome to CampusKey, {student.FullName}. Your account is {student.Username}. "
                    + "Sign in with the temporary password sent to your email or provided by your department and choose a new password.",
                Type = NotificationType.Approval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            }, ct);

            await _audit.AddAsync(new AuditLog
            {
                UserId = administrator.Id,
                Action = "student.created",
                Entity = nameof(User),
                EntityId = student.Id.ToString(),
                IpAddress = ipAddress,
                UserAgent = userAgent,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            }, ct);

            createdCount++;
            var resultIndex = results.Count;
            results.Add(new BulkImportStudentRowResult(
                rowNumber,
                student.FullName,
                student.Username,
                student.Email,
                department.Name,
                "Created",
                null,
                "Student added successfully.",
                student.Id,
                temporaryPassword,
                EmailSent: false));

            createdEntries.Add((resultIndex, student.FullName, email, student.Username, temporaryPassword));
        }

        if (createdEntries.Count > 0)
        {
            await _audit.AddAsync(new AuditLog
            {
                UserId = administrator.Id,
                Action = "student.bulk_imported",
                Entity = nameof(User),
                MetadataJson = $"{{\"totalRows\":{request.Students.Count},\"created\":{createdCount},\"duplicates\":{duplicateCount},\"errors\":{errorCount}}}",
                IpAddress = ipAddress,
                UserAgent = userAgent,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            }, ct);

            await _unitOfWork.SaveChangesAsync(ct);

            if (request.SendEmails)
            {
                using var emailBudget = CancellationTokenSource.CreateLinkedTokenSource(ct);
                emailBudget.CancelAfter(TimeSpan.FromSeconds(15));

                foreach (var entry in createdEntries)
                {
                    if (entry.Email is null || emailBudget.IsCancellationRequested)
                    {
                        continue;
                    }

                    try
                    {
                        var sent = await _email.TrySendAsync(
                            AccountCredentialsEmail.Create(
                                entry.FullName,
                                entry.Email,
                                entry.Username,
                                entry.TemporaryPassword),
                            emailBudget.Token);

                        if (sent)
                        {
                            results[entry.ResultIndex] = results[entry.ResultIndex] with { EmailSent = true };
                        }
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        break;
                    }
                }
            }
        }

        return new BulkImportStudentsResult(
            request.Students.Count,
            createdCount,
            duplicateCount,
            errorCount,
            results);
    }

    private async Task<User> LoadAdministratorAsync(Guid administratorId, CancellationToken ct)
    {
        var administrator = await _users.GetByIdAsync(administratorId, ct)
            ?? throw AppException.NotFound("Administrator");

        if (administrator.Role is not (Role.DepartmentAdmin or Role.SuperAdmin))
        {
            throw AppException.Forbidden("Only Department Admins and Super Admins can manage student accounts.");
        }

        return administrator;
    }

    private static Guid? ScopeOf(User administrator) => administrator.Role switch
    {
        Role.SuperAdmin => null,
        Role.DepartmentAdmin => administrator.DepartmentId
            ?? throw AppException.Forbidden("Your account is not assigned to a department."),
        _ => throw AppException.Forbidden("Only Department Admins and Super Admins can manage student accounts."),
    };

    private static Guid ResolveDepartment(User administrator, Guid? requestedDepartmentId)
    {
        if (administrator.Role == Role.SuperAdmin)
        {
            return requestedDepartmentId is { } requested && requested != Guid.Empty
                ? requested
                : throw AppException.Validation("INVALID_DEPARTMENT", "Select a department.");
        }

        var departmentId = administrator.DepartmentId
            ?? throw AppException.Forbidden("Your account is not assigned to a department.");

        if (requestedDepartmentId is { } selected && selected != Guid.Empty && selected != departmentId)
        {
            throw AppException.Forbidden("Department Admins can only create students in their own department.");
        }

        return departmentId;
    }

    private static StudentAccountDto Map(StudentListRow student) => new(
        student.Id,
        student.Username,
        student.FullName ?? student.Username,
        student.Email,
        student.Phone,
        student.DepartmentId,
        student.DepartmentName,
        student.Program,
        student.Batch,
        student.Semester,
        student.MustChangePassword,
        DeriveStatus(student.MustChangePassword, student.HasFace, student.HasActiveCard),
        student.CreatedAtUtc,
        student.HasFace,
        student.HasActiveCard);

    private static StudentAccountDto Map(User student, string status) => new(
        student.Id,
        student.Username,
        student.FullName ?? student.Username,
        student.Email,
        student.Phone,
        student.DepartmentId,
        student.Department?.Name,
        student.StudentProfile?.Program,
        student.StudentProfile?.Batch,
        student.StudentProfile?.Semester,
        student.MustChangePassword,
        status,
        student.CreatedAtUtc);

    private static string DeriveStatus(bool mustChangePassword, bool hasFace, bool hasActiveCard)
    {
        if (hasActiveCard)
        {
            return hasFace ? "CardIssued" : "CardIssuedFacePending";
        }

        if (mustChangePassword)
        {
            return "Imported";
        }

        if (hasFace)
        {
            return "FaceRegistered";
        }

        return "Activated";
    }

    private static Department? ResolveDepartmentByText(
        string text,
        IReadOnlyDictionary<string, Department> byCode,
        IReadOnlyDictionary<string, Department> byName)
    {
        var trimmed = text.Trim();
        if (byCode.TryGetValue(trimmed, out var matched) || byName.TryGetValue(trimmed, out matched))
        {
            return matched;
        }

        // Handle "Electrical Engineering (EE)" format -> extract code inside (...) and name prefix
        var openParen = trimmed.LastIndexOf('(');
        var closeParen = trimmed.LastIndexOf(')');
        if (openParen >= 0 && closeParen > openParen + 1)
        {
            var innerCode = trimmed[(openParen + 1)..closeParen].Trim();
            if (byCode.TryGetValue(innerCode, out matched))
            {
                return matched;
            }

            var prefixName = trimmed[..openParen].Trim();
            if (prefixName.Length > 0 && byName.TryGetValue(prefixName, out matched))
            {
                return matched;
            }
        }

        return null;
    }

    private static bool MatchesDepartmentText(string text, Department department)
    {
        var trimmed = text.Trim();
        if (string.Equals(trimmed, department.Code, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, department.Name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var openParen = trimmed.LastIndexOf('(');
        var closeParen = trimmed.LastIndexOf(')');
        if (openParen >= 0 && closeParen > openParen + 1)
        {
            var innerCode = trimmed[(openParen + 1)..closeParen].Trim();
            var prefixName = trimmed[..openParen].Trim();
            return string.Equals(innerCode, department.Code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(prefixName, department.Name, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NewTemporaryPassword() =>
        $"Ck{RandomNumberGenerator.GetString(TemporaryPasswordAlphabet, 7)}1";
}
