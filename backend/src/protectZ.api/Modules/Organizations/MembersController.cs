using Microsoft.AspNetCore.Mvc;
using protectZ.api.Common;
using protectZ.api.Common.Security;
using protectZ.application.Common;
using protectZ.application.Modules.Organizations;

namespace protectZ.api.Modules.Organizations;

[ApiController]
[Route("api/v1/members")]
public sealed class MembersController(IMemberService members, IOrganizationService organizations) : ControllerBase
{
    [HttpGet]
    public async Task<Page<MemberResponse>> List([OrganizationHeader] Guid organizationId, int? limit, string? cursor, CancellationToken ct)
    {
        var (size, after) = Paging.Parse(limit, cursor);
        return (await members.ListAsync(organizationId, HttpContext.Actor(), size, after, ct)).Map(MemberResponse.From);
    }

    [HttpGet("{id:guid}")]
    public async Task<MemberResponse> Get([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct) =>
        MemberResponse.From(await members.GetAsync(organizationId, HttpContext.Actor(), id, ct));

    [HttpPatch("{id:guid}")]
    public async Task<MemberResponse> ChangeRoles([OrganizationHeader] Guid organizationId, Guid id, ChangeMemberRequest request, CancellationToken ct) =>
        MemberResponse.From(await members.ChangeRolesAsync(organizationId, HttpContext.Actor(), id, request.RoleIds, ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove([OrganizationHeader] Guid organizationId, Guid id, CancellationToken ct)
    {
        await members.RemoveAsync(organizationId, HttpContext.Actor(), id, ct);
        return NoContent();
    }

    [HttpGet("/api/v1/roles")]
    public async Task<ListResponse<RoleInfo>> Roles([OrganizationHeader] Guid organizationId, CancellationToken ct) =>
        new(await organizations.ListRolesAsync(organizationId, HttpContext.Actor(), ct));
}
