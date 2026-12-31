namespace protectZ.domain.Modules.Organizations.Contracts;

public static class Permissions
{
    public const string OrgRead = "org.read";
    public const string OrgManage = "org.manage";
    public const string OrgDelete = "org.delete";
    public const string MemberRead = "member.read";
    public const string MemberManage = "member.manage";
    public const string AssetRead = "asset.read";
    public const string AssetWrite = "asset.write";
    public const string ScanRun = "scan.run";
    public const string ScanAuthorizeActive = "scan.authorize_active";
    public const string BaselineApprove = "baseline.approve";
    public const string ActionApprove = "action.approve";
    public const string AuditRead = "audit.read";
}
