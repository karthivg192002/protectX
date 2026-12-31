namespace protectZ.application.Common.Email;

public sealed class WebAppOptions
{
    /// <summary>Address of the web application, used in email links.</summary>
    public Uri? PublicUrl { get; set; }

    internal Uri PageUrl(string page) => new($"{PublicUrl!.AbsoluteUri.TrimEnd('/')}/{page}");
}
