using protectZ.application.Common.Messaging;

namespace protectZ.application.Modules.Organizations.Contracts;

public sealed record OrganizationCreated(Guid OrganizationId, string Kind) : MessageData
{
    public const string Type = "organization.created.v1";
    public override string MessageType => Type;
}
