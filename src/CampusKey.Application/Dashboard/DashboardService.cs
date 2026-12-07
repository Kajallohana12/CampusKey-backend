using System.Globalization;
using CampusKey.Application.Abstractions;
using CampusKey.Application.Common;
using CampusKey.Domain.Enums;

namespace CampusKey.Application.Dashboard;

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>
/// Builds the role-specific dashboard. The persistence layer returns raw counts;
/// this service decides which cards each role needs and maps audit actions to
/// readable activity labels.
/// </summary>
public class DashboardService : IDashboardService
{
    private readonly IUserRepository _users;
    private readonly IDashboardRepository _dashboard;
    private readonly TimeProvider _clock;

    public DashboardService(
        IUserRepository users,
        IDashboardRepository dashboard,
        TimeProvider clock)
    {
        _users = users;
        _dashboard = dashboard;
        _clock = clock;
    }

    public async Task<DashboardDto> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.GetByIdAsync(userId, ct) ?? throw AppException.NotFound("User");
        var now = _clock.GetUtcNow().UtcDateTime;

        Guid? scope = null;
        if (user.Role == Role.DepartmentAdmin)
        {
            scope = user.DepartmentId
                ?? throw AppException.Forbidden("Your account is not assigned to a department.");
        }

        var karachiDayStartUtc = GetKarachiDayStartUtc(now);

        var snapshot = await _dashboard.GetSnapshotAsync(
            user.Id,
            user.Role,
            scope,
            karachiDayStartUtc,
            ct);

        var stats = BuildStats(user.Role, snapshot.Counts);
        var activity = snapshot.RecentActivity
            .Select(entry => new DashboardActivityDto(
                entry.Action,
                LabelFor(entry.Action),
                entry.Actor,
                DateTime.SpecifyKind(entry.CreatedAtUtc, DateTimeKind.Utc)))
            .ToList();

        var isIdentityAdmin = user.Role is Role.SuperAdmin or Role.DepartmentAdmin;
        var lifecycle = isIdentityAdmin ? BuildLifecycle(snapshot.Counts) : null;
        var security = isIdentityAdmin ? BuildSecurity(snapshot.Counts) : null;

        return new DashboardDto(user.Role.ToString(), now, stats, activity, lifecycle, security);
    }

    private static DateTime GetKarachiDayStartUtc(DateTime utcNow)
    {
        var utc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var tz = ResolveKarachiTimeZone();
        if (tz is not null)
        {
            var localMidnight = TimeZoneInfo.ConvertTimeFromUtc(utc, tz).Date;
            return TimeZoneInfo.ConvertTimeToUtc(localMidnight, tz);
        }

        // Fixed UTC+05:00 fallback (Asia/Karachi does not observe DST).
        var offset = TimeSpan.FromHours(5);
        var localDate = (utc + offset).Date;
        return DateTime.SpecifyKind(localDate - offset, DateTimeKind.Utc);
    }

    private static TimeZoneInfo? ResolveKarachiTimeZone()
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById("Asia/Karachi", out var iana))
        {
            return iana;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById("Pakistan Standard Time", out var windows))
        {
            return windows;
        }

        return null;
    }

    private static IdentityLifecycleDto BuildLifecycle(DashboardCounts counts)
    {
        var total = counts.ImportedStudents
            + counts.ActivatedStudents
            + counts.FaceRegisteredStudents
            + counts.CardIssuedStudents;

        var rawCounts = new[]
        {
            counts.ImportedStudents,
            counts.ActivatedStudents,
            counts.FaceRegisteredStudents,
            counts.CardIssuedStudents,
        };

        var percentages = ComputePercentagesSummingTo100(rawCounts, total);

        var stages = new List<IdentityLifecycleStageDto>
        {
            new("Imported", "Imported", rawCounts[0], percentages[0]),
            new("Activated", "Activated", rawCounts[1], percentages[1]),
            new("FaceRegistered", "Face Registered", rawCounts[2], percentages[2]),
            new("CardIssued", "Card Issued", rawCounts[3], percentages[3]),
        };

        return new IdentityLifecycleDto(
            total,
            rawCounts[0],
            rawCounts[1],
            rawCounts[2],
            rawCounts[3],
            stages);
    }

    /// <summary>
    /// Largest-remainder rounding so non-zero totals always produce integer
    /// percentages that sum to exactly 100%, and zero total returns all zeros.
    /// </summary>
    private static int[] ComputePercentagesSummingTo100(int[] values, int total)
    {
        var result = new int[values.Length];
        if (total <= 0)
        {
            return result;
        }

        var remainders = new (int Index, double Remainder)[values.Length];
        var sum = 0;

        for (var i = 0; i < values.Length; i++)
        {
            var exact = values[i] * 100.0 / total;
            var floored = (int)Math.Floor(exact);
            result[i] = floored;
            remainders[i] = (i, exact - floored);
            sum += floored;
        }

        var missing = 100 - sum;
        foreach (var item in remainders
            .OrderByDescending(r => r.Remainder)
            .ThenBy(r => r.Index)
            .Take(missing))
        {
            result[item.Index]++;
        }

        return result;
    }

    private static DashboardSecurityDto BuildSecurity(DashboardCounts counts) => new(
        counts.FaceVerificationsToday,
        counts.FailedVerificationsToday,
        counts.LivenessBlockedToday,
        counts.FailedVerificationsTotal,
        counts.LivenessBlockedTotal,
        counts.BlockedScansToday,
        counts.BlockedScansTotal,
        "Asia/Karachi",
        "Not tracked yet");

    private static IReadOnlyList<DashboardStatDto> BuildStats(Role role, DashboardCounts counts)
    {
        var departmentHint = role == Role.DepartmentAdmin ? "In your department" : "Across all departments";

        return role switch
        {
            Role.Student =>
            [
                new("card", "Digital card", CardLabel(counts.MyCardStatus), "Digital ID status", "/my-card"),
                Number("my-posts", "My open requests", counts.MyOpenBorrowPosts, "Borrow requests waiting for an offer", "/borrow"),
                Number("my-offers", "Offers received", counts.MyPendingOffers, "Offers waiting for your decision", "/borrow"),
                Number("my-handovers", "Active handovers", counts.MyActiveHandovers, "Items currently on loan", "/borrow"),
            ],

            Role.SuperAdmin =>
            [
                Number("students", "Students", counts.Students, departmentHint, "/students"),
                Number("pending-card-requests", "Card Requests", counts.PendingCardRequests, "Digital ID requests awaiting review", "/card-requests"),
                Number("active-cards", "Active Cards", counts.ActiveCards, "Issued and currently valid", "/students?status=CardIssued"),
                Number("not-yet-activated", "Not Yet Activated", counts.NotYetActivatedStudents, "Students who have not changed their temporary password", "/students?status=Imported"),
            ],

            Role.DepartmentAdmin =>
            [
                Number("students", "Students", counts.Students, departmentHint, "/students"),
                Number("pending-card-requests", "Card Requests", counts.PendingCardRequests, "Digital ID requests awaiting review", "/card-requests"),
                Number("active-cards", "Active Cards", counts.ActiveCards, "Issued and currently valid", "/students?status=CardIssued"),
                Number("not-yet-activated", "Not Yet Activated", counts.NotYetActivatedStudents, "Students who have not changed their temporary password", "/students?status=Imported"),
            ],

            Role.ExamAdmin =>
            [
                Number("active-exam-terms", "Active exam terms", counts.ActiveExamTerms, "Exam sessions currently open"),
                Number("pending-exam-requests", "Pending admit cards", counts.PendingExamRequests, "Requests awaiting your review"),
                Number("issued-admit-cards", "Issued admit cards", counts.IssuedAdmitCards, "Active admit cards on record"),
            ],

            Role.Librarian =>
            [
                Number("active-loans", "Active loans", counts.ActiveBookLoans, "Books currently issued"),
                Number("overdue-loans", "Overdue loans", counts.OverdueBookLoans, "Loans past their due date"),
                Number("available-copies", "Available copies", counts.AvailableBookCopies, "Copies ready to issue"),
                Number("books", "Catalogue titles", counts.Books, "Titles in the catalogue"),
            ],

            Role.LabAdmin =>
            [
                Number("my-labs", "Assigned labs", counts.MyLabs, "Labs assigned to your account"),
                Number("pending-lab-requests", "Password requests", counts.PendingLabRequests, "Requests awaiting a response"),
                Number("active-labs", "Active labs", counts.ActiveLabs, "Labs available on campus"),
            ],

            Role.SecurityGuard =>
            [
                Number("my-scans-today", "My scans today", counts.MyScansToday, "QR checks you performed since midnight"),
                Number("scans-today", "Scans today", counts.ScansToday, "Campus-wide QR checks since midnight"),
                Number("active-cards", "Active cards", counts.ActiveCards, "Digital IDs currently valid"),
                Number("parking-inside", "Vehicles inside", counts.ParkingInside, "Cars currently checked in"),
            ],

            Role.Ssc =>
            [
                Number("active-equipment-loans", "Active loans", counts.ActiveSportsLoans, "Equipment currently issued"),
                Number("overdue-equipment-loans", "Overdue loans", counts.OverdueSportsLoans, "Loans past their due date"),
                Number("available-equipment", "Available equipment", counts.AvailableSportsEquipment, "Units ready to issue"),
                Number("equipment-items", "Equipment items", counts.SportsEquipmentItems, "Active equipment types"),
            ],

            _ =>
            [
                Number("students", "Students", counts.Students, departmentHint),
                Number("active-cards", "Active cards", counts.ActiveCards, "Issued and currently valid"),
                Number("open-borrow-posts", "Open borrow posts", counts.OpenBorrowPosts, "Campus-wide requests"),
            ],
        };
    }

    private static DashboardStatDto Number(
        string key,
        string label,
        int value,
        string? hint,
        string? link = null) =>
        new(
            key,
            label,
            value.ToString("N0", CultureInfo.InvariantCulture),
            hint,
            link);

    private static string CardLabel(string? status) => status switch
    {
        "Active" => "Active",
        "Pending" => "Pending",
        "Revoked" => "Revoked",
        "Expired" => "Expired",
        _ => "Not requested",
    };

    private static string LabelFor(string action) => action switch
    {
        "auth.login" => "Signed in",
        "auth.login_failed" => "Failed sign-in attempt",
        "auth.logout" => "Signed out",
        "auth.password_changed" => "Changed password",
        "setup.completed" => "Initial administrator created",
        "admission.submitted" => "Admission application submitted",
        "admission.approved" => "Admission approved",
        "admission.rejected" => "Admission rejected",
        "student.created" => "Added a student account",
        "student.credentials_reset" => "Reset student temporary credentials",
        "staff.created" => "Created a staff account",
        "staff.activated" => "Enabled a staff account",
        "staff.deactivated" => "Disabled a staff account",
        "card.requested" => "Requested a digital ID card",
        "card.request.approved" => "Approved a digital ID card",
        "card.request.rejected" => "Rejected a digital ID card request",
        "card.revoked" => "Revoked a digital ID card",
        "face.registered" => "Registered face profile",
        "face.verification.succeeded" => "Face verification succeeded",
        "face.verification.failed" => "Face verification failed",
        "department.created" => "Created a department",
        "borrow.post.created" => "Borrow request created",
        "borrow.offer.created" => "Borrow offer submitted",
        "borrow.offer.accepted" => "Borrow offer accepted",
        "borrow.offer.declined" => "Borrow offer declined",
        "borrow.handover.created" => "Borrow handover recorded",
        _ => action.Replace('.', ' ').Replace('_', ' '),
    };
}
