using Microsoft.EntityFrameworkCore;
using protectZ.application.Common.Persistence;

// 1. The real source code follows every rule.
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json"))) root = root.Parent;
var src = Path.Combine(root!.FullName, "backend", "src");
var files = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
    .Select(f => (Path: Path.GetRelativePath(src, f).Replace('\\', '/'), Text: File.ReadAllText(f)))
    .Where(f => !f.Path.Contains("/bin/") && !f.Path.Contains("/obj/") && !f.Path.StartsWith("_boundarytest"))
    .ToList();
Check.That(files.Count > 5, "source files found");
var modules = files.Select(f => f.Path.Split('/')).Where(p => p.Length > 3 && p[1] == "Modules").Select(p => p[2]).ToHashSet();
foreach (var (path, text) in files)
    foreach (var violation in SourceRules.Violations(path, text, modules))
        Check.That(false, $"{path}: {violation}");

// 2. The rules really detect violations.
string[] known = ["Alpha", "Beta"];
void Rejects(string path, string text, string name) => Check.That(SourceRules.Violations(path, text, known).Any(), $"rejects {name}");
void Accepts(string path, string text, string name) => Check.That(!SourceRules.Violations(path, text, known).Any(), $"accepts {name}");
const string AlphaFile = "protectZ.application/Modules/Alpha/A.cs";
Rejects("protectZ.api/Program.cs", "app.MapGet(\"/x\", () => 1);", "minimal API endpoint");
Rejects("protectZ.api/Program.cs", "app.MapGroup(\"/x\");", "minimal API group");
Accepts("protectZ.api/Program.cs", "app.MapControllers();", "controllers");
Rejects(AlphaFile, "public interface IFoo { }", "interface without implementation in the file");
Accepts(AlphaFile, "public interface IFoo { }\npublic sealed class Foo(\n    int x) : Base, IFoo { }", "interface with implementation");
Rejects("protectZ.application/Services/A.cs", "", "file outside Modules and Common");
Rejects("protectZ.application/Modules/A.cs", "", "file outside a module folder");
Rejects(AlphaFile, "using protectZ.domain.Modules.Beta;", "using another module");
Rejects(AlphaFile, "var x = Beta.Rules.Run();", "relative reference to another module");
Accepts(AlphaFile, "using protectZ.domain.Modules.Beta.Contracts;", "contracts of another module");
Accepts(AlphaFile, "using protectZ.domain.Modules.Alpha;", "own module");
Rejects("protectZ.api/Common/A.cs", "using protectZ.domain.Modules.Alpha.Contracts;", "Common using a module");

// 3. Database conventions. The SQL is generated without connecting to a server.
static DbContextOptions Options() => new DbContextOptionsBuilder().UseProtectZDatabase("Host=unused").Options;
using (var db = new ProtectZDbContext(DatabaseNaming.Options<ProtectZDbContext>("Host=unused"))) Check.That(!db.Database.HasPendingModelChanges(), "migrations match the model and the access policy");
using (var db = new ProbeContext(Options(), _ => { }))
{
    var sql = db.Database.GenerateCreateScript();
    Check.That(sql.Contains("CREATE TABLE public.sample_names"), "snake_case table in public schema");
    Check.That(sql.Contains("organization_id uuid") && sql.Contains("CONSTRAINT pk_sample_names"), "snake_case column and key");
    Check.That(!sql.Contains("CREATE SCHEMA"), "no other schema");
}
void RejectsModel(Action<ModelBuilder> configure, string name)
{
    using var db = new ProbeContext(Options(), configure);
    try { _ = db.Model; Check.That(false, $"rejects {name}"); }
    catch (InvalidOperationException e) { Check.That(e.Message.Contains("must be"), $"rejects {name}"); }
}
RejectsModel(m => m.Entity<SampleName>().ToTable("sample_names", "organizations"), "other schema");
RejectsModel(m => m.Entity<SampleName>().ToTable("SampleNames"), "table that is not snake_case");
RejectsModel(m => m.Entity<SampleName>().Property(x => x.OrganizationId).HasColumnName("OrganizationId"), "column that is not snake_case");

return Check.Summary("Architecture");

sealed class SampleName
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
}

sealed class ProbeContext(DbContextOptions options, Action<ModelBuilder> configure) : ProtectZDbContext(options)
{
    public DbSet<SampleName> SampleNames => Set<SampleName>();

    // Each probe has a different model, so the model must not be cached by context type.
    protected override void OnConfiguring(DbContextOptionsBuilder builder) => builder.EnableServiceProviderCaching(false);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        configure(modelBuilder);
    }
}
