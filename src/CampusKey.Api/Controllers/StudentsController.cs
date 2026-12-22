using CampusKey.Api.Authorization;
using CampusKey.Application.Cards;
using CampusKey.Application.Students;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusKey.Api.Controllers;

[Route("api/v1/students")]
public class StudentsController : ApiControllerBase
{
    private readonly IStudentAccountService _students;
    private readonly ICardService _cards;

    public StudentsController(IStudentAccountService students, ICardService cards)
    {
        _students = students;
        _cards = cards;
    }

    /// <summary>Students in the administrator's department (Super Admin sees all).</summary>
    [HttpGet]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<IReadOnlyList<StudentAccountDto>>> List(CancellationToken ct) =>
        Ok(await _students.ListAsync(CurrentUserId, ct));

    /// <summary>Create a student account with one-time temporary credentials.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<CreateStudentResult>> Create(
        CreateStudentRequest request,
        CancellationToken ct)
    {
        var result = await _students.CreateAsync(
            request, CurrentUserId, ClientIp, ClientUserAgent, ct);

        return Created($"/api/v1/students/{result.Student.Id}", result);
    }

    /// <summary>Bulk import students from CSV/Excel rows, skipping duplicates while creating all remaining valid students.</summary>
    [HttpPost("bulk")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<BulkImportStudentsResult>> BulkCreate(
        BulkImportStudentsRequest request,
        CancellationToken ct) =>
        Ok(await _students.BulkCreateAsync(
            request, CurrentUserId, ClientIp, ClientUserAgent, ct));

    /// <summary>Generate a new one-time temporary password for an existing student.</summary>
    [HttpPost("{id:guid}/reset-credentials")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<ResetStudentCredentialsResult>> ResetCredentials(
        Guid id,
        CancellationToken ct) =>
        Ok(await _students.ResetCredentialsAsync(
            id, CurrentUserId, ClientIp, ClientUserAgent, ct));

    /// <summary>Admin preview of a student's digital card, including a live rotating QR when Active (never returns signing secrets or face data).</summary>
    [HttpGet("{id:guid}/card-preview")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<AdminStudentCardPreviewDto>> GetCardPreview(
        Guid id,
        CancellationToken ct) =>
        Ok(await _cards.GetAdminCardPreviewAsync(
            id, CurrentUserId, ClientIp, ClientUserAgent, ct));

    /// <summary>Issue an Active digital card directly for a student (Super Admin, or Department Admin in the student's department).</summary>
    [HttpPost("{id:guid}/card/issue")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<AdminStudentCardPreviewDto>> IssueCard(
        Guid id,
        CancellationToken ct) =>
        Ok(await _cards.IssueCardForStudentAsync(
            id, CurrentUserId, ClientIp, ClientUserAgent, ct));
}
