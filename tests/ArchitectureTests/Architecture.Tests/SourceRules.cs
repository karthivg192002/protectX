using System.Text.RegularExpressions;

/// <summary>Text checks for rules that project references cannot express, because modules are folders.</summary>
static partial class SourceRules
{
    public static IEnumerable<string> Violations(string path, string text, IEnumerable<string> modules)
    {
        if (MinimalApi().IsMatch(text)) yield return "minimal API endpoint; use a controller";

        foreach (Match m in Interface().Matches(text))
        {
            var name = m.Groups[1].Value;
            if (!Regex.IsMatch(text, $@"\b(class|record|struct)\s+\w+[^{{;]*:[^{{;]*\b{name}\b"))
                yield return $"{name} and its implementation must be in the same file";
        }

        // <project>/<file> is the composition root and may use every module.
        var parts = path.Split('/');
        if (parts.Length == 2) yield break;
        // Generated from the whole model.
        if (parts[0] == "protectZ.application" && parts[1] == "Migrations") yield break;
        var inModule = parts[1] == "Modules" && parts.Length > 3;
        if (!inModule && parts[1] != "Common")
        {
            yield return "files belong in Modules/<Name>/ or Common/";
            yield break;
        }

        foreach (var other in modules.Where(m => !inModule || m != parts[2]))
        {
            var allowed = inModule ? @"(?!\.Contracts\b)" : "";
            if (Regex.IsMatch(text, $@"\bModules\.{other}\b{allowed}|(?<![\w.]){other}\.(?!Contracts\b)\w"))
                yield return inModule ? $"only {other}.Contracts may be used from another module" : $"Common must not use module {other}";
        }
    }

    [GeneratedRegex(@"\.Map(Get|Post|Put|Delete|Patch|Methods|Group|Fallback|HealthChecks)?\s*(<[^>]*>)?\(\s*(""|@""|\$"")")]
    private static partial Regex MinimalApi();

    [GeneratedRegex(@"\binterface\s+(I\w+)")]
    private static partial Regex Interface();
}
