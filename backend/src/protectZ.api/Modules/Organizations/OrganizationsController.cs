using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Modules.Organizations;
using protectZ.domain.Modules.Organizations;

namespace protectZ.api.Modules.Organizations;

[ApiController]
[Route("api/v1/organizations")]
public sealed class OrganizationsController(IOrganizationService organizations, IInvitationService invitations) : ControllerBase
{
    [HttpGet]
    public async Task<Page<OrganizationResponse>> List(int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await organizations.ListAsync(HttpContext.Actor(), size, after, ct)).Map(OrganizationResponse.From);
    }

    [HttpPost]
    [ProducesResponseType<OrganizationResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateOrganizationRequest request, CancellationToken ct)
    {
        var kind = request.Kind == "personal" ? OrganizationKind.Personal : OrganizationKind.Organization;
        var created = await organizations.CreateAsync(HttpContext.Actor(), request.Name, kind, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, OrganizationResponse.From(created));
    }

    [HttpGet("{id:guid}")]
    public async Task<OrganizationDetailsResponse> Get(Guid id, CancellationToken ct) =>
        OrganizationDetailsResponse.From(await organizations.GetAsync(id, HttpContext.Actor(), ct));

    [HttpPatch("{id:guid}")]
    public async Task<OrganizationDetailsResponse> Update(Guid id, UpdateOrganizationRequest request, CancellationToken ct) =>
        OrganizationDetailsResponse.From(await organizations.UpdateAsync(id, HttpContext.Actor(), request.Name, request.SettingsText(), ct));

    [HttpGet("{id:guid}/invitations")]
    public Task<Page<InvitationInfo>> ListInvitations(Guid id, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return invitations.ListAsync(id, HttpContext.Actor(), size, after, ct);
    }

    [HttpPost("{id:guid}/invitations"), IdempotencyKey]
    [ProducesResponseType<InvitationInfo>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Invite(Guid id, InviteRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await invitations.InviteAsync(id, HttpContext.Actor(), request.Email, request.RoleId!.Value, ct));

    [HttpDelete("{id:guid}/invitations/{invitationId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CancelInvitation(Guid id, Guid invitationId, CancellationToken ct)
    {
        await invitations.CancelAsync(id, HttpContext.Actor(), invitationId, ct);
        return NoContent();
    }

    [HttpPost("/api/v1/invitations/accept"), EnableRateLimiting(ApiExtensions.CredentialsPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AcceptInvitation(AcceptInvitationRequest request, CancellationToken ct)
    {
        await invitations.AcceptAsync(HttpContext.Actor(), request.Token, ct);
        return NoContent();
    }
}
