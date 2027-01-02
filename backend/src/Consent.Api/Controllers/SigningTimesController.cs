using Consent.Api.Infrastructure;
using Consent.Application.SigningTimes;
using Consent.Domain.SigningTimes;
using Microsoft.AspNetCore.Mvc;

namespace Consent.Api.Controllers;

/// <summary>
/// Đề xuất thời gian ký của nhân viên (quyết định 176): đề xuất trên phiếu đang chờ mình ký, Trưởng khoa rồi Phòng KHTH duyệt. Quyền
/// (<c>signingtime.propose</c>, <c>signingtime.approve_department</c>, <c>signingtime.approve_planning</c>), phạm vi khoa và lượt ký do nghiệp vụ kiểm tra.
/// </summary>
[ApiController]
[Route("api/v1/signing-times")]
[Produces("application/json")]
public sealed class SigningTimesController(SigningTimeService signingTimes) : ControllerBase
{
    /// <summary>Người duyệt: đề xuất đang chờ (mặc định), hoặc 200 đề xuất gần nhất không còn chờ (<paramref name="pending"/> = false).</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] bool? pending, CancellationToken cancellationToken) =>
        this.ToActionResult(await signingTimes.ListAsync(pending ?? true, cancellationToken).ConfigureAwait(false));

    /// <summary>Đề xuất của một phiếu, và người đang đăng nhập có đề xuất được hay không.</summary>
    [HttpGet("subject/{subject}/{subjectId:guid}")]
    public async Task<IActionResult> ForSubject(SigningTimeSubject subject, Guid subjectId, CancellationToken cancellationToken) =>
        this.ToActionResult(await signingTimes.GetForSubjectAsync(subject, subjectId, cancellationToken).ConfigureAwait(false));

    [HttpPost]
    public async Task<IActionResult> Create(CreateSigningTimeRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await signingTimes.CreateAsync(request, cancellationToken).ConfigureAwait(false));

    /// <summary>Duyệt (<c>approve</c> = true) hoặc không duyệt kèm lý do, cho bước đang chờ.</summary>
    [HttpPost("{id:guid}/decide")]
    public async Task<IActionResult> Decide(Guid id, DecideSigningTimeRequest request, CancellationToken cancellationToken) =>
        this.ToActionResult(await signingTimes.DecideAsync(id, request, cancellationToken).ConfigureAwait(false));

    /// <summary>Người đề xuất rút đề xuất chưa dùng.</summary>
    [HttpPost("{id:guid}/withdraw")]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken cancellationToken) =>
        this.ToActionResult(await signingTimes.WithdrawAsync(id, cancellationToken).ConfigureAwait(false));
}
